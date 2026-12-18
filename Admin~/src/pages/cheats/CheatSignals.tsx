import { useCallback, useEffect, useRef, useState } from 'react'
import { Check, Loader2, Plus, ShieldAlert, Undo2 } from 'lucide-react'
import { callAdmin, NotAuthenticatedError } from '../../lib/api'
import type { ProjectTarget } from '../../lib/projectTarget'
import {
  APP_VERDICT, appReason, bySeverity, CHEAT_STATUS, formatBig, kindLabel, purchaseFacts, signalPairs, targetLabel,
  type AppCheck, type CheatSignal, type CheatStatus,
} from '../../lib/cheats'
import { platformLabel } from '../../lib/platforms'
import { own } from '../../lib/own'
import { GroupBox } from '../../components/ui/Card'
import { DataTable } from '../../components/ui/DataTable'
import { Pairs } from '../../components/ui/Pairs'
import { InfoList, type InfoItem } from '../../components/ui/InfoList'
import { StatusText, Tag, Tags } from '../../components/ui/StatusText'
import { Button } from '../../components/ui/Button'
import { formatCount, formatDateTime, pairsText } from '../../components/ui/format'

/** 이보다 많으면 상자 대신 표로 줄여 보인다 — 조작한 계정은 기록이 수십 건씩 달린다. */
const BOXES_MAX = 3
const NORMAL_NOTE = '정상으로 표시한 기록은 다시 확인 대기로 올라오지 않습니다.'

/** 종류마다 다른 근거 값. */
function evidence(s: CheatSignal): InfoItem[] {
  const d = s.detail ?? {}
  switch (s.kind) {
    case 'value': return [
      { label: '저장된 값', value: formatBig(d['value']) },
      { label: '보통 플레이어', value: formatBig(d['typical']) },
      { label: '상위권 플레이어', value: formatBig(d['high']) },
    ]
    case 'gain': return [
      { label: '늘어난 날', value: typeof d['day'] === 'string' ? `${d['day'].replace(/-/g, '. ')}.` : null },
      { label: '늘어난 양', value: `+${formatBig(d['value'])}` },
      { label: '보통 플레이어', value: `+${formatBig(d['typical'])}` },
      { label: '상위권 플레이어', value: `+${formatBig(d['high'])}` },
    ]
    case 'purchase': {
      const f = purchaseFacts(d)
      return [
        { label: '저장된 값', value: f.saved },
        { label: '결제 기준', value: f.paid },
        { label: '환불', value: d['refunded'] === true ? '환불한 적 있음' : null },
      ]
    }
    case 'app': {
      const codes = [d['app'], d['license'], ...(Array.isArray(d['device']) ? d['device'] : [])].filter((x): x is string => typeof x === 'string')
      return [
        { label: '플랫폼', value: platformLabel(String(d['platform'] ?? '')) },
        { label: '이유', value: appReason(d['reason']) },
        ...(typeof d['signer'] === 'string' ? [{ label: '앱 서명', value: <span className="font-mono text-xs break-all">{d['signer']}</span>, wide: true }] : []),
        ...(codes.length ? [{ label: '스토어 판정', value: <Tags wrap items={codes} />, wide: true }] : []),
      ]
    }
    default: return []
  }
}

/**
 * 한 플레이어의 조작 의심 기록 전부와 판단 버튼 — 목록의 펼친 줄과 플레이어 상세가 함께 쓴다.
 * 목록은 거른 종류·상태만 주므로 근거를 놓치지 않게 여기서 전부 다시 받는다.
 */
export default function CheatSignals({ target, accountId, trusted, onTrust, onChanged, onUnauthenticated }: {
  target: ProjectTarget
  accountId: string
  /** 허용 앱 서명. onTrust 와 함께 주면 변조 앱 기록에 「서명 추가」가 보인다. */
  trusted?: string[] | undefined
  onTrust?: ((signal: CheatSignal) => void) | undefined
  onChanged?: ((status: CheatStatus) => void) | undefined
  onUnauthenticated: () => void
}) {
  const [data, setData] = useState<{ signals: CheatSignal[]; app_check: AppCheck | null } | null>(null)
  const [failed, setFailed] = useState(false)
  const [busy, setBusy] = useState<string | null>(null)
  const [error, setError] = useState('')
  const req = useRef(0)

  const load = useCallback(async () => {
    const n = ++req.current
    setFailed(false)
    try {
      const res = await callAdmin<{ signals: CheatSignal[]; app_check: AppCheck | null }>(target, 'cheats.player', { accountId })
      if (n === req.current) setData(res)
    } catch (e: unknown) {
      if (n !== req.current) return
      if (e instanceof NotAuthenticatedError) { onUnauthenticated(); return }
      setFailed(true)
    }
  }, [target, accountId, onUnauthenticated])
  useEffect(() => { setData(null); void load() }, [load])

  const mark = async (key: string, ids: number[], status: CheatStatus) => {
    if (busy) return
    setBusy(key)
    setError('')
    try {
      await callAdmin(target, 'cheats.setStatus', { accountId, ids, status })
      await load()
      onChanged?.(status)
    } catch (e: unknown) {
      if (e instanceof NotAuthenticatedError) { onUnauthenticated(); return }
      setError(e instanceof Error ? e.message : '표시하지 못했습니다.')
    } finally {
      setBusy(null)
    }
  }

  if (failed && !data) {
    return (
      <p className="text-sm text-red-600">
        조작 의심 기록을 불러오지 못했습니다.{' '}
        <button onClick={() => void load()} className="underline hover:text-red-700">다시 불러오기</button>
      </p>
    )
  }
  if (!data) return <div className="py-2 flex justify-center text-neutral-400"><Loader2 className="w-5 h-5 animate-spin" /></div>

  const open = data.signals.filter((s) => s.status === 'open')
  const verdict = own(APP_VERDICT, data.app_check?.verdict ?? null)
  const judge = (key: string, ids: number[], all = false) => (
    <span className="inline-flex gap-1.5">
      <Button size="sm" disabled={busy !== null} title={NORMAL_NOTE} onClick={() => void mark(`${key}:normal`, ids, 'normal')}>
        {busy === `${key}:normal` ? <Loader2 className="w-3 h-3 animate-spin" /> : <Check className="w-3 h-3" />}{all ? '모두 정상' : '정상'}
      </Button>
      <Button size="sm" disabled={busy !== null} onClick={() => void mark(`${key}:confirmed`, ids, 'confirmed')}>
        {busy === `${key}:confirmed` ? <Loader2 className="w-3 h-3 animate-spin" /> : <ShieldAlert className="w-3 h-3" />}{all ? '모두 조작 확인' : '조작 확인'}
      </Button>
    </span>
  )
  const signals = bySeverity(data.signals)
  const statusOf = (s: CheatSignal) => {
    const st = own(CHEAT_STATUS, s.status)
    return <StatusText tone={st?.tone ?? 'plain'}>{st?.label ?? '알 수 없음'}</StatusText>
  }
  const buttonsOf = (s: CheatSignal) => (s.status === 'open' ? judge(String(s.id), [s.id]) : (
    <Button size="sm" disabled={busy !== null} onClick={() => void mark(`${s.id}:open`, [s.id], 'open')}>
      {busy === `${s.id}:open` ? <Loader2 className="w-3 h-3 animate-spin" /> : <Undo2 className="w-3 h-3" />}되돌리기
    </Button>
  ))
  const bodyOf = (s: CheatSignal) => {
    const signer = s.kind === 'app' ? s.detail?.['signer'] : null
    return (
      <div className="space-y-3">
        <InfoList items={[
          ...evidence(s),
          { label: '발견 횟수', value: `${formatCount(s.hits)}회` },
          { label: '처음 발견 시각', value: formatDateTime(s.first_at) },
          { label: '마지막 발견 시각', value: formatDateTime(s.last_at) },
          ...(s.status === 'open' ? [] : [
            { label: '판단 시각', value: s.status_at && formatDateTime(s.status_at) },
            { label: '판단한 운영자', value: s.status_by },
          ]),
        ]} />
        {onTrust && typeof signer === 'string' && trusted && !trusted.includes(signer) && (
          <Button size="sm" onClick={() => onTrust(s)}><Plus className="w-3 h-3" />허용 앱 서명에 추가</Button>
        )}
      </div>
    )
  }

  return (
    <div className="space-y-3">
      {error && <p className="text-sm text-red-600">{error}</p>}
      <div className="flex flex-col gap-3 sm:flex-row sm:items-end sm:justify-between">
        <InfoList className="sm:min-w-0 sm:flex-1" items={[
          { label: '정품 앱 확인', value: verdict ? <StatusText tone={verdict.tone}>{verdict.label}</StatusText> : <span className="text-neutral-400">기록 없음</span> },
          { label: '앱 확인 시각', value: data.app_check?.checked_at && formatDateTime(data.app_check.checked_at) },
        ]} />
        {open.length > 1 && <div className="self-end">{judge('all', open.map((s) => s.id), true)}</div>}
      </div>
      {data.signals.length === 0 && <p className="text-sm text-neutral-500">의심 기록이 없습니다.</p>}
      {signals.length > BOXES_MAX ? (
        <div className="overflow-hidden rounded-lg border border-neutral-200 bg-white">
          <DataTable
            columns={[
              { key: 'kind', header: '종류', kind: 'name', cell: (s: CheatSignal) => <Tag>{kindLabel(s.kind)}</Tag> },
              { key: 'facts', header: '의심 내용', kind: 'text', cardTitle: true, full: (s: CheatSignal) => pairsText(signalPairs(s)), cell: (s: CheatSignal) => <Pairs items={signalPairs(s)} /> },
              { key: 'last', header: '마지막 발견 시각', kind: 'datetime', cell: (s: CheatSignal) => formatDateTime(s.last_at) },
              { key: 'status', header: '상태', kind: 'status', cell: statusOf },
              { key: 'actions', header: '', kind: 'actions', cell: buttonsOf },
            ]}
            rows={signals}
            rowKey={(s) => String(s.id)}
            expand={bodyOf}
            maxHeight="max-h-96"
          />
        </div>
      ) : signals.map((s) => (
          <GroupBox
            key={s.id}
            title={
              <span className="flex flex-wrap items-center gap-x-2 gap-y-1">
                <Tag>{kindLabel(s.kind)}</Tag>
                {s.kind !== 'app' && <span className="font-mono break-all">{targetLabel(s)}</span>}
                {statusOf(s)}
              </span>
            }
            actions={buttonsOf(s)}
          >
            <div className="bg-white p-4">{bodyOf(s)}</div>
          </GroupBox>
      ))}
    </div>
  )
}
