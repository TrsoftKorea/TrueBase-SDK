import { useCallback, useEffect, useRef, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { AlertTriangle, History, Receipt, Timer, UserRound } from 'lucide-react'
import { callAdmin, NotAuthenticatedError } from '../lib/api'
import type { ProjectTarget } from '../lib/projectTarget'
import { bySeverity, CHEAT_KINDS, CHEAT_STATUS, kindLabel, signalFacts, signalPairs, type CheatKind, type CheatRow, type CheatSignal, type CheatStatus, type CheatSummary } from '../lib/cheats'
import { WhiteCard } from '../components/ui/Card'
import { inputCls } from '../components/ui/Input'
import { PageHeader } from '../components/ui/PageHeader'
import { TableCard, type Column } from '../components/ui/DataTable'
import { TableFooter, usePageSize } from '../components/ui/TableFooter'
import { ConfirmDialog } from '../components/ui/ConfirmDialog'
import { ErrorBanner } from '../components/ui/ErrorBanner'
import { Pairs } from '../components/ui/Pairs'
import { Segmented } from '../components/ui/Segmented'
import { StatusText, Tag } from '../components/ui/StatusText'
import { ButtonLink } from '../components/ui/Button'
import { Tabs } from '../components/ui/Tabs'
import { FilterBar, FilterField, RefreshButton, SearchActions } from '../components/ui/FilterBar'
import { formatCount, formatDateTime, formatKRW, formatTotal, pairsText } from '../components/ui/format'
import { AccountIdCell, PlayerFilterChip, PlayerLink, playerPath, useFilterPlayer, useOnChange, withPlayer } from '../components/ui/PlayerLink'
import CheatSignals from './cheats/CheatSignals'
import PurchaseChecksTab from './cheats/PurchaseChecksTab'
import CheatSettingsTab from './cheats/CheatSettingsTab'

type Tab = 'list' | 'purchases' | 'settings'
type StatusFilter = CheatStatus | 'all'
type KindFilter = CheatKind | 'all'
type ListData = { rows: CheatRow[]; total: number; pageSize: number }

const STATUS_FILTERS: { v: StatusFilter; label: string }[] = [
  ...(['open', 'confirmed', 'normal'] as const).map((v) => ({ v, label: CHEAT_STATUS[v].label })), { v: 'all', label: '전체' },
]
const KIND_FILTERS: { v: KindFilter; label: string }[] = [{ v: 'all', label: '전체' }, ...CHEAT_KINDS]
// 검사는 15분마다 돈다(자동 작업 cheat-scan). 한 시간 넘게 안 돌았으면 목록이 낡은 것이다.
const STALE_MS = 60 * 60_000
const LINES_MAX = 2
const FULL_MAX = 20

const summaryText = (s: CheatSignal) => [kindLabel(s.kind), ...pairsText(signalPairs(s)).split('\n')].join('  ')

/**
 * 보안(조작 의심) — 기기가 알아챈 조작과 서버가 다른 플레이어·결제 기록과 견줘 찾은 이상한 값을 플레이어마다 모아 보인다.
 * 표시는 기록일 뿐 플레이어에게 아무 일도 일어나지 않는다 — 막으려면 플레이어 상세에서 차단한다.
 */
export default function Cheats({ target, onUnauthenticated }: { target: ProjectTarget; onUnauthenticated: () => void }) {
  const [params, setParams] = useSearchParams()
  const tabParam = params.get('tab')
  const tab: Tab = tabParam === 'purchases' || tabParam === 'settings' ? tabParam : 'list'
  const status: StatusFilter = STATUS_FILTERS.find((s) => s.v === params.get('status'))?.v ?? 'open'
  const kind: KindFilter = KIND_FILTERS.find((k) => k.v === params.get('kind'))?.v ?? 'all'
  const filter = useFilterPlayer()
  const setParam = (k: string, v: string) => setParams((p) => { p.set(k, v); return p })

  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const report = useCallback((e: unknown, fallback: string) => {
    if (e instanceof NotAuthenticatedError) { onUnauthenticated(); return }
    setError(e instanceof Error ? e.message : fallback)
  }, [onUnauthenticated])

  // ── 요약(설정·마지막 검사) — 세 탭이 함께 쓴다
  const [summary, setSummary] = useState<CheatSummary | null>(null)
  const [summaryAt, setSummaryAt] = useState(0)
  const loadSummary = useCallback(async () => {
    try {
      setSummary(await callAdmin<CheatSummary>(target, 'cheats.getSummary'))
      setSummaryAt(Date.now())
    } catch (e: unknown) {
      report(e, '조작 의심 설정을 불러오지 못했습니다.')
    }
  }, [target, report])
  useEffect(() => { void loadSummary() }, [loadSummary])
  const stale = summary !== null && (!summary.scanned_at || summaryAt - Date.parse(summary.scanned_at) > STALE_MS)

  // ── 목록
  const [draft, setDraft] = useState('')
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [rowsPerPage, setRowsPerPage] = usePageSize('cheats')
  useOnChange(`${status}|${kind}|${filter.accountId}`, () => setPage(1))
  const [data, setData] = useState<ListData | null>(null)
  const [loading, setLoading] = useState(false)
  const [failed, setFailed] = useState(false)
  const req = useRef(0)
  // quiet: 판단을 표시한 뒤 다시 읽을 때 — 펼쳐 둔 줄이 닫히지 않게 불러오는 중 표시를 띄우지 않는다.
  const loadList = useCallback(async (quiet = false) => {
    const n = ++req.current
    if (!quiet) setLoading(true)
    try {
      const res = await callAdmin<ListData>(target, 'cheats.list', {
        status, kind: kind === 'all' ? '' : kind, search: filter.accountId || search, page, pageSize: rowsPerPage,
      })
      if (n !== req.current) return
      setData(res)
      setFailed(false)
      // 이 페이지의 마지막 줄을 처리하면 빈 페이지가 남는다 — 앞 페이지로 옮긴다.
      if (res.rows.length === 0 && res.total > 0 && page > 1) setPage(Math.max(1, Math.ceil(res.total / res.pageSize)))
    } catch (e: unknown) {
      if (n !== req.current) return
      report(e, '조작 의심 목록을 불러오지 못했습니다.')
      setData(null)
      setFailed(true)
    } finally {
      if (n === req.current) setLoading(false)
    }
  }, [target, status, kind, filter.accountId, search, page, rowsPerPage, report])
  useEffect(() => { if (tab === 'list') void loadList() }, [tab, loadList])

  const total = data?.total ?? 0
  const totalPages = Math.max(1, Math.ceil(total / (data?.pageSize ?? rowsPerPage)))

  // ── 허용 앱 서명 — 목록 전체를 보내는 저장이라, 다른 운영자가 방금 더한 것을 지우지 않게 직전에 다시 읽어 고친다.
  const setTrusted = useCallback(async (change: (now: string[]) => string[]) => {
    const now = await callAdmin<CheatSummary>(target, 'cheats.getSummary')
    setSummary(await callAdmin<CheatSummary>(target, 'cheats.settingsUpdate', { trustedSigners: change(now.trusted_signers) }))
    setSummaryAt(Date.now())
  }, [target])
  const [trusting, setTrusting] = useState<{ accountId: string; signal: CheatSignal } | null>(null)
  const [trustBusy, setTrustBusy] = useState(false)
  const [trustError, setTrustError] = useState('')
  const trustingSigner = typeof trusting?.signal.detail?.['signer'] === 'string' ? trusting.signal.detail['signer'] : ''
  const confirmTrust = async () => {
    if (!trusting || !trustingSigner) return
    setTrustBusy(true)
    setTrustError('')
    try {
      await setTrusted((now) => [...now.filter((x) => x !== trustingSigner), trustingSigner])
      if (trusting.signal.status === 'open') {
        await callAdmin(target, 'cheats.setStatus', { accountId: trusting.accountId, ids: [trusting.signal.id], status: 'normal' })
      }
      setTrusting(null)
      setNotice('허용 앱 서명에 추가했습니다.')
      void loadList()
    } catch (e: unknown) {
      if (e instanceof NotAuthenticatedError) { onUnauthenticated(); return }
      setTrustError(e instanceof Error ? e.message : '추가하지 못했습니다.')
    } finally {
      setTrustBusy(false)
    }
  }

  const noBase = summary ? [...(summary.checked_fields === 0 ? ['value'] : []), ...(summary.checked_gain_fields === 0 ? ['gain'] : [])] : []

  const columns: Column<CheatRow>[] = [
    { key: 'last', header: '마지막 발견 시각', kind: 'datetime', cell: (r) => formatDateTime(r.last_at) },
    { key: 'player', header: '플레이어', kind: 'name', cell: (r) => <PlayerLink accountId={r.account_id} name={r.display_name} userId={r.user_id} /> },
    { key: 'account', header: '계정 ID', kind: 'mono', cell: (r) => <AccountIdCell accountId={r.account_id} /> },
    {
      key: 'signals', header: '의심 내용', kind: 'text',
      full: (r) => bySeverity(r.signals).slice(0, FULL_MAX).map(summaryText).join('\n'),
      cell: (r) => (
        <span className="block space-y-2">
          {bySeverity(r.signals).slice(0, LINES_MAX).map((s) => {
            const f = signalFacts(s)
            return (
              <span key={s.id} className="block space-y-0.5 whitespace-normal">
                <span className="flex flex-wrap items-center gap-x-2">
                  <Tag>{kindLabel(s.kind)}</Tag>
                  <span className="min-w-0 break-all">{f.name}</span>
                  {status === 'all' && <span className="text-xs"><StatusText tone={CHEAT_STATUS[s.status].tone}>{CHEAT_STATUS[s.status].label}</StatusText></span>}
                </span>
                <Pairs wrap items={f.values} />
              </span>
            )
          })}
          {r.signals.length > LINES_MAX && <span className="block text-xs text-neutral-500">그 밖에 {formatCount(r.signals.length - LINES_MAX)}건</span>}
        </span>
      ),
    },
    {
      key: 'paid', header: '누적 결제', kind: 'number', cell: (r) => (r.total_paid_krw > 0 || r.last_paid_at ? (
        <>
          <span className="inline-flex items-center gap-1.5 font-semibold"><Tag tone="brand">결제</Tag>{r.total_paid_krw > 0 ? formatKRW(r.total_paid_krw) : '금액 모름'}</span>
          {r.last_paid_at && <div className="text-xs text-neutral-500">{formatDateTime(r.last_paid_at)}</div>}
        </>
      ) : <span className="text-neutral-400">없음</span>),
    },
    { key: 'active', header: '마지막 접속', kind: 'datetime', cell: (r) => (r.last_activity_at ? formatDateTime(r.last_activity_at) : null) },
  ]

  return (
    <div className="space-y-4">
      <PageHeader title="보안" description="값을 조작한 것으로 보이는 플레이어를 확인합니다. 저절로 차단되지 않습니다." />
      <ErrorBanner message={error} onDismiss={() => setError('')} />
      {stale && (
        <div className="flex flex-wrap items-center gap-3 rounded-md border border-amber-200 bg-amber-50 px-4 py-2.5 text-sm text-amber-700">
          <AlertTriangle className="h-4 w-4 shrink-0" />
          <span className="min-w-0 flex-1">
            {summary?.scanned_at ? `조작 검사가 ${formatDateTime(summary.scanned_at)} 뒤로 멈춰 있습니다.` : '조작 검사가 아직 돈 적이 없습니다.'}
          </span>
          <ButtonLink size="sm" to="/jobs"><Timer className="h-3 w-3" />자동 작업</ButtonLink>
        </div>
      )}
      {notice && <div className="rounded-md border border-emerald-200 bg-emerald-50 px-4 py-2.5 text-sm text-emerald-700">{notice}</div>}

      <Tabs value={tab} onChange={(t) => { setNotice(''); setParam('tab', t) }} tabs={[['list', '의심 목록'], ['purchases', '구매 대조'], ['settings', '설정']]} />

      {tab === 'list' && (
        <>
          <WhiteCard className="p-4">
            <FilterBar>
              <FilterField label="상태"><Segmented value={status} onChange={(v) => setParam('status', v)} options={STATUS_FILTERS} /></FilterField>
              <FilterField label="종류" className="max-w-full"><Segmented value={kind} onChange={(v) => setParam('kind', v)} options={KIND_FILTERS} /></FilterField>
              {filter.accountId ? (
                <FilterField label="플레이어"><PlayerFilterChip accountId={filter.accountId} name={filter.name} onClear={filter.clear} /></FilterField>
              ) : (
                <>
                  <FilterField label="닉네임 또는 ID">
                    <input value={draft} onChange={(e) => setDraft(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter') { setSearch(draft.trim()); setPage(1) } }} className={inputCls + ' w-48'} />
                  </FilterField>
                  <SearchActions onSearch={() => { setSearch(draft.trim()); setPage(1) }} onReset={() => { setDraft(''); setSearch(''); setPage(1) }} loading={loading} />
                </>
              )}
              <RefreshButton className="ml-auto" onClick={() => { void loadList(); void loadSummary() }} loading={loading} />
            </FilterBar>
            {noBase.length > 0 && (
              <p className="mt-3 text-xs text-neutral-500">비교할 플레이어 데이터가 모자라 {noBase.map((k) => `「${kindLabel(k)}」`).join(', ')} 검사는 아직 하지 않습니다.</p>
            )}
          </WhiteCard>
          <TableCard
            columns={columns}
            rows={data?.rows ?? []}
            rowKey={(r) => r.account_id}
            loading={loading}
            failed={failed}
            emptyText={status === 'open' ? '확인 대기 중인 플레이어가 없습니다.' : '기록이 없습니다.'}
            expand={(r) => (
              <div className="space-y-4">
                <CheatSignals
                  target={target}
                  accountId={r.account_id}
                  trusted={summary?.trusted_signers}
                  onTrust={(signal) => { setTrustError(''); setTrusting({ accountId: r.account_id, signal }) }}
                  onChanged={(s) => {
                    setNotice(s === 'open' ? '확인 대기로 되돌렸습니다.' : `「${CHEAT_STATUS[s].label}」으로 표시했습니다.`)
                    void loadList(true)
                  }}
                  onUnauthenticated={onUnauthenticated}
                />
                <div className="flex flex-wrap gap-2">
                  <ButtonLink size="sm" to={playerPath(r.account_id, r.display_name)}><UserRound className="w-3 h-3" />플레이어 상세</ButtonLink>
                  <ButtonLink size="sm" to={withPlayer('/purchases', r.account_id, r.display_name)}><Receipt className="w-3 h-3" />구매 내역</ButtonLink>
                  <ButtonLink size="sm" to={withPlayer('/data-logs', r.account_id, r.display_name)}><History className="w-3 h-3" />데이터 로그</ButtonLink>
                </div>
              </div>
            )}
            footer={<TableFooter summary={formatTotal(total)} page={page} totalPages={totalPages} onPageChange={setPage} pageSize={rowsPerPage} onPageSizeChange={(s) => { setRowsPerPage(s); setPage(1) }} />}
          />
        </>
      )}

      {tab === 'purchases' && <PurchaseChecksTab target={target} report={report} onUnauthenticated={onUnauthenticated} />}
      {tab === 'settings' && (
        <CheatSettingsTab target={target} summary={summary} setTrusted={setTrusted} reload={() => void loadSummary()} report={report} onUnauthenticated={onUnauthenticated} />
      )}

      <ConfirmDialog
        open={!!trusting}
        title="허용 앱 서명 추가"
        description="다음 확인부터 이 서명의 앱은 변조 앱으로 보지 않습니다. 우리가 만든 빌드의 서명일 때만 추가합니다. 이 기록은 정상으로 표시합니다."
        confirmLabel="추가"
        busy={trustBusy}
        error={trustError || undefined}
        onConfirm={() => void confirmTrust()}
        onCancel={() => setTrusting(null)}
      >
        <div className="rounded-md bg-neutral-50 border border-neutral-200 px-3 py-2 font-mono text-xs break-all text-neutral-800">{trustingSigner}</div>
      </ConfirmDialog>
    </div>
  )
}
