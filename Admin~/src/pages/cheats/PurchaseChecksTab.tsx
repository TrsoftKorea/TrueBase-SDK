import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { CircleHelp, Loader2, Pencil, Plus, Trash2 } from 'lucide-react'
import { callAdmin, NotAuthenticatedError } from '../../lib/api'
import type { ProjectTarget } from '../../lib/projectTarget'
import { parseFieldType } from '../../lib/fieldType'
import { SYSTEM_COLS } from '../../lib/userData'
import { TableCard, type Column } from '../../components/ui/DataTable'
import { EditDialog } from '../../components/ui/EditDialog'
import { ConfirmDialog } from '../../components/ui/ConfirmDialog'
import { FormField } from '../../components/ui/FormField'
import { RefreshButton } from '../../components/ui/FilterBar'
import { Button } from '../../components/ui/Button'
import { IconButton } from '../../components/ui/IconButton'
import { Segmented } from '../../components/ui/Segmented'
import { Select } from '../../components/ui/Select'
import { inputCls } from '../../components/ui/Input'
import { formatCount, formatDateTime } from '../../components/ui/format'

type CheckKind = 'period' | 'permanent'
type PurchaseCheck = { product_id: string; target: string; kind: CheckKind; days: number | null; updated_at: string; updated_by: string | null }
type ChecksData = { checks: PurchaseCheck[]; products: string[] }
type Col = { column_name: string; data_type: string; field_type?: string | null }
type Form = { isNew: boolean; product: string; typed: boolean; column: string; element: string; kind: CheckKind; days: string }

const BASE_NOTE = '상품을 처음 추가할 때 이미 켜져 있던 플레이어는 정상으로 봅니다. 그 뒤에 바뀐 것부터 결제 기록과 대조합니다.'
const TYPED = '__typed'
const ELEMENT_HINT: Record<string, string> = {
  list: '몇 번째인지 0부터 센 번호를 넣습니다.',
  dict: '저장된 키를 글자 그대로 넣습니다.',
}

const isJson = (c: Col | undefined) => c?.data_type === 'jsonb' || c?.data_type === 'json'
/** 리스트·딕셔너리 칸은 원소 하나를 가리켜야 한다. 2차원과 값이 클래스인 칸은 서버가 값을 못 읽어 뺀다. */
const pickable = (c: Col) => {
  if (SYSTEM_COLS.has(c.column_name)) return false
  const t = parseFieldType(c.field_type)
  return !t || ((t.shape === 'list' || t.shape === 'dict') && t.value !== 'class')
}
const isList = (c: Col | undefined, element: string) => {
  const shape = parseFieldType(c?.field_type)?.shape
  return shape ? shape === 'list' : /^\d+$/.test(element)
}
const targetOf = (c: Col | undefined, f: Form) => {
  const e = f.element.trim()
  if (!isJson(c)) return f.column
  return isList(c, e) ? `${f.column}[${e}]` : `${f.column}.${e}`
}
const splitTarget = (t: string): { column: string; element: string } => {
  const m = /^([^[.]+)(?:\[(\d+)\]|\.(.+))?$/.exec(t)
  return { column: m?.[1] ?? t, element: m?.[2] ?? m?.[3] ?? '' }
}

/** 구매 대조 — 상품마다 어느 데이터 필드를 켜는지 한 번 정해 두면, 서버가 저장된 값과 결제 기록을 맞춰 본다. */
export default function PurchaseChecksTab({ target, report, onUnauthenticated }: {
  target: ProjectTarget
  report: (e: unknown, fallback: string) => void
  onUnauthenticated: () => void
}) {
  const [data, setData] = useState<ChecksData | null>(null)
  const [loading, setLoading] = useState(true)
  const [failed, setFailed] = useState(false)
  const [cols, setCols] = useState<Col[] | null>(null)
  const [colsFailed, setColsFailed] = useState(false)
  const [form, setForm] = useState<Form | null>(null)
  const [saving, setSaving] = useState(false)
  const [formError, setFormError] = useState('')
  const [removing, setRemoving] = useState<PurchaseCheck | null>(null)
  const [deleting, setDeleting] = useState(false)
  const [delError, setDelError] = useState('')
  const req = useRef(0)

  const load = useCallback(async () => {
    const n = ++req.current
    setLoading(true)
    try {
      const res = await callAdmin<ChecksData>(target, 'cheats.getPurchaseChecks')
      if (n !== req.current) return
      setData(res)
      setFailed(false)
    } catch (e: unknown) {
      if (n !== req.current) return
      setFailed(true)
      report(e, '구매 대조를 불러오지 못했습니다.')
    } finally {
      if (n === req.current) setLoading(false)
    }
  }, [target, report])
  useEffect(() => { void load() }, [load])

  const loadCols = useCallback(async () => {
    setColsFailed(false)
    try {
      setCols(await callAdmin<Col[]>(target, 'userData.columns'))
    } catch (e: unknown) {
      if (e instanceof NotAuthenticatedError) { onUnauthenticated(); return }
      setColsFailed(true)
    }
  }, [target, onUnauthenticated])
  useEffect(() => { void loadCols() }, [loadCols])

  const checks = useMemo(() => data?.checks ?? [], [data])
  const taken = new Set(checks.map((c) => c.product_id))
  const products = (data?.products ?? []).filter((p) => !taken.has(p))

  const open = (c: PurchaseCheck | null) => {
    setFormError('')
    if (!cols) void loadCols()
    setForm(c
      ? { isNew: false, product: c.product_id, typed: false, ...splitTarget(c.target), kind: c.kind, days: c.days === null ? '' : String(c.days) }
      : { isNew: true, product: '', typed: products.length === 0, column: '', element: '', kind: 'period', days: '30' })
  }

  const col = cols?.find((c) => c.column_name === form?.column)
  const list = isList(col, form?.element.trim() ?? '')
  const days = Number(form?.days)
  const daysOk = form?.kind !== 'period' || (form.days.trim() !== '' && Number.isInteger(days) && days >= 1 && days <= 36500)
  const elementOk = !isJson(col) || (form !== null && form.element.trim() !== '' && (!list || /^\d+$/.test(form.element.trim())))
  const duplicate = !!form?.isNew && taken.has(form.product.trim())
  const canSave = !!form && form.product.trim() !== '' && !duplicate && !!col && daysOk && elementOk

  const save = async () => {
    if (!form || !canSave || saving) return
    setSaving(true)
    setFormError('')
    try {
      setData(await callAdmin<ChecksData>(target, 'cheats.setPurchaseCheck', {
        productId: form.product.trim(), target: targetOf(col, form), kind: form.kind, ...(form.kind === 'period' ? { days } : {}),
      }))
      setForm(null)
    } catch (e: unknown) {
      if (e instanceof NotAuthenticatedError) { onUnauthenticated(); return }
      setFormError(e instanceof Error ? e.message : '저장하지 못했습니다.')
    } finally {
      setSaving(false)
    }
  }

  const remove = async () => {
    if (!removing) return
    setDeleting(true)
    setDelError('')
    try {
      setData(await callAdmin<ChecksData>(target, 'cheats.deletePurchaseCheck', { productId: removing.product_id }))
      setRemoving(null)
    } catch (e: unknown) {
      if (e instanceof NotAuthenticatedError) { onUnauthenticated(); return }
      setDelError(e instanceof Error ? e.message : '삭제하지 못했습니다.')
    } finally {
      setDeleting(false)
    }
  }

  const columns: Column<PurchaseCheck>[] = [
    { key: 'product', header: '상품 ID', kind: 'mono', cardTitle: true, cell: (c) => c.product_id },
    { key: 'target', header: '데이터 필드', kind: 'mono', cell: (c) => c.target },
    { key: 'kind', header: '종류', kind: 'status', cell: (c) => (c.kind === 'permanent' ? '영구' : `${formatCount(c.days)}일 연장`) },
    {
      key: 'updated', header: '수정 시각', kind: 'datetime', cell: (c) => (
        <>{formatDateTime(c.updated_at)}{c.updated_by && <div className="text-xs text-neutral-500">{c.updated_by}</div>}</>
      ),
    },
    {
      key: 'actions', header: '', kind: 'actions', cell: (c) => (
        <span className="inline-flex gap-1.5">
          <IconButton icon={Pencil} label="수정" onClick={() => open(c)} />
          <IconButton icon={Trash2} label="삭제" tone="danger" onClick={() => { setDelError(''); setRemoving(c) }} />
        </span>
      ),
    },
  ]

  return (
    <>
      <TableCard
        title={
          <span className="inline-flex items-center gap-1.5">
            구매 대조
            <span title={BASE_NOTE} aria-label={BASE_NOTE} className="cursor-help text-neutral-400"><CircleHelp className="w-4 h-4" /></span>
          </span>
        }
        description="기간제·영구 상품이 결제 기록 없이 켜져 있는 플레이어를 찾습니다."
        actions={<>
          <RefreshButton onClick={() => void load()} loading={loading} />
          <Button variant="primary" size="compact" onClick={() => open(null)} disabled={!data}><Plus className="w-3.5 h-3.5" />상품 추가</Button>
        </>}
        columns={columns}
        rows={checks}
        rowKey={(c) => c.product_id}
        loading={loading && !data}
        failed={failed && !data}
        emptyText="대조할 상품이 없습니다."
      />

      {form && (
        <EditDialog
          title={form.isNew ? '상품 추가' : '상품 수정'}
          description={form.isNew ? undefined : form.product}
          busy={saving}
          error={formError || undefined}
          onClose={() => setForm(null)}
          footer={<>
            <Button onClick={() => setForm(null)} disabled={saving}>취소</Button>
            <Button variant="primary" onClick={() => void save()} disabled={!canSave || saving}>
              {saving && <Loader2 className="w-3.5 h-3.5 animate-spin" />}저장
            </Button>
          </>}
        >
          {form.isNew && (
            <FormField
              label="상품 ID"
              hint={form.typed ? '스토어에 등록한 상품 ID를 그대로 넣습니다.' : undefined}
              error={duplicate ? '이미 추가한 상품입니다.' : undefined}
            >
              <div className="space-y-2">
                {products.length > 0 && (
                  <Select
                    aria-label="상품 고르기"
                    className="w-full"
                    value={form.typed ? TYPED : form.product}
                    onChange={(v) => setForm({ ...form, typed: v === TYPED, product: v === TYPED ? '' : v })}
                    options={[...products.map((p) => ({ value: p, label: p })), { value: TYPED, label: '직접 입력' }]}
                  />
                )}
                {form.typed && (
                  <input aria-label="상품 ID" value={form.product} onChange={(e) => setForm({ ...form, product: e.target.value })} className={inputCls + ' w-full font-mono'} autoComplete="off" />
                )}
              </div>
            </FormField>
          )}
          <FormField
            label="데이터 필드"
            hint="상품을 사면 켜지거나 기한이 적히는 필드를 고릅니다."
            error={colsFailed ? <>데이터 필드를 불러오지 못했습니다. <button type="button" onClick={() => void loadCols()} className="underline">다시 불러오기</button></> : undefined}
          >
            <Select
              aria-label="데이터 필드"
              className="w-full"
              value={form.column}
              onChange={(v) => setForm({ ...form, column: v, element: '' })}
              options={(cols ?? []).filter(pickable).map((c) => ({ value: c.column_name, label: c.column_name }))}
            />
          </FormField>
          {isJson(col) && (
            <FormField label="원소" hint={ELEMENT_HINT[parseFieldType(col?.field_type)?.shape ?? ''] ?? '리스트면 0부터 센 번호를, 딕셔너리면 키를 넣습니다.'}>
              <input aria-label="원소" value={form.element} onChange={(e) => setForm({ ...form, element: e.target.value })} className={inputCls + ' w-full font-mono'} autoComplete="off" />
            </FormField>
          )}
          <FormField label="종류">
            <Segmented value={form.kind} onChange={(kind) => setForm({ ...form, kind })} options={[{ v: 'period', label: '기간 연장' }, { v: 'permanent', label: '영구' }]} />
          </FormField>
          {form.kind === 'period' && (
            <FormField label="기간" hint="한 번 살 때 늘어나는 일수를 1~36500 사이로 넣습니다." error={daysOk ? undefined : '1~36500 사이의 정수를 넣어 주세요.'}>
              <div className="flex items-center gap-2">
                <input type="number" aria-label="기간" min={1} max={36500} value={form.days} onChange={(e) => setForm({ ...form, days: e.target.value })} className={inputCls + ' w-28'} />
                <span className="text-sm text-neutral-500">일</span>
              </div>
            </FormField>
          )}
        </EditDialog>
      )}

      <ConfirmDialog
        open={!!removing}
        title="상품 삭제"
        description={<>
          <span className="block font-mono">{removing?.product_id}</span>
          <span className="block mt-1">이 상품을 결제 기록과 대조하지 않습니다. 이미 찾은 기록은 남습니다.</span>
        </>}
        confirmLabel="삭제"
        danger
        busy={deleting}
        error={delError || undefined}
        onConfirm={() => void remove()}
        onCancel={() => setRemoving(null)}
      />
    </>
  )
}
