import type { Tone } from '../components/ui/StatusText'
import { formatDateTime } from '../components/ui/format'
import { platformLabel } from './platforms'
import { own } from './own'

// 조작 의심 — 서버 ts_admin_cheat_* 가 주는 꼴과 화면 이름. 목록·플레이어 상세가 함께 쓴다.

export type CheatKind = 'memory' | 'value' | 'gain' | 'purchase' | 'app'
export type CheatStatus = 'open' | 'normal' | 'confirmed'
export type CheatSignal = {
  id: number; kind: CheatKind; target: string; detail: Record<string, unknown> | null; hits: number
  first_at: string; last_at: string; status: CheatStatus; status_by: string | null; status_at: string | null
}
export type AppCheck = { verdict: string | null; platform: string | null; detail: Record<string, unknown> | null; checked_at: string | null }
export type CheatRow = {
  account_id: string; user_id: string | null; display_name: string | null
  first_at: string; last_at: string; total_paid_krw: number; last_paid_at: string | null; last_activity_at: string | null
  app_check: AppCheck | null; signals: CheatSignal[]
}
export type CheatSummary = {
  open_accounts: number; open_by_kind: Record<string, number>
  checked_fields: number; checked_gain_fields: number
  app_checks: Record<string, number>
  scanned_at: string | null; stats_at: string | null
  memory_report: boolean; app_check: boolean; trusted_signers: string[]
  updated_at: string | null; updated_by: string | null
}

export const CHEAT_KINDS: { v: CheatKind; label: string }[] = [
  { v: 'memory', label: '메모리 변경' }, { v: 'value', label: '과도한 값' }, { v: 'gain', label: '하루 급증' },
  { v: 'purchase', label: '결제 불일치' }, { v: 'app', label: '변조 앱' },
]
export const kindLabel = (k: string) => CHEAT_KINDS.find((x) => x.v === k)?.label ?? k

/** 기록이 가리키는 데이터 필드 이름. SDK 가 어느 필드인지 못 찾은 메모리 변경은 unknown 으로 온다. */
export const targetLabel = (s: CheatSignal) => (s.kind === 'memory' && s.target === 'unknown' ? '필드 모름' : s.target)

export const CHEAT_STATUS: Record<CheatStatus, { label: string; tone: Tone }> = {
  open: { label: '확인 대기', tone: 'warn' },
  normal: { label: '정상', tone: 'ok' },
  confirmed: { label: '조작 확인', tone: 'bad' },
}

/** 정품 앱 확인 결과. */
export const APP_VERDICT: Record<string, { label: string; tone: Tone }> = {
  ok: { label: '정품', tone: 'ok' },
  modified: { label: '변조 앱', tone: 'bad' },
  unknown: { label: '확인 못 함', tone: 'muted' },
}

// app-verify 엣지 함수가 남기는 사유 — 아이폰 쪽 나머지(인증서·서명이 안 맞음)는 한마디로 묶는다.
const APP_REASON: Record<string, string> = {
  not_from_store: '스토어에 올린 앱과 다름',
  request_mismatch: '확인 요청이 바뀜',
  package_mismatch: '패키지 이름이 다름',
  app_id_mismatch: '번들 ID가 다름',
}
export const appReason = (reason: unknown) => own(APP_REASON, String(reason ?? '')) ?? '앱 인증이 맞지 않음'

/**
 * 조작한 값은 10^102 처럼 클 수 있어 1조 이상은 「1.2×10^102」 꼴로 줄인다.
 * null 은 자바스크립트 숫자 한계(약 10^308)를 넘어 서버 응답에서 사라진 값이다.
 */
export function formatBig(v: unknown): string {
  if (v === null || v === undefined) return '10^308 이상'
  const n = Number(v)
  if (!Number.isFinite(n)) return '10^308 이상'
  if (Math.abs(n) < 1e12) return n.toLocaleString('ko-KR', { maximumFractionDigits: 2 })
  const [m = '', e = ''] = n.toExponential(1).split('e')
  return `${m.replace(/\.0$/, '')}×10^${Number(e)}`
}

const dateOr = (v: unknown, empty: string) => (typeof v === 'string' ? formatDateTime(v) : empty)

/** 저장된 기한·결제로 계산한 기한. 한 화면 안에서 같은 말을 쓰게 여기 둔다. */
export const purchaseFacts = (d: Record<string, unknown>) => d['check'] === 'permanent'
  ? { saved: '켜짐', paid: '결제 없음' }
  : { saved: dateOr(d['until'], '무기한'), paid: dateOr(d['expected_until'], '결제 없음') }

// 기한은 하루 안쪽 차이를 서버가 넘겨 주므로 날짜만으로 어긋남이 보인다. 시각까지는 펼친 근거(purchaseFacts)에.
const dayOnly = (v: string) => v.replace(/ \d{2}:\d{2}$/, '')

/**
 * 한 줄로 줄인 근거 — 이름(대개 데이터 필드)과 값들. values[0] 이 의심하는 값, 나머지는 견줄 값이다.
 * 필드 이름이 20자를 넘는 게임이 있어 좁은 목록 칸에서는 이름과 값을 두 줄로 나눠 쓴다.
 */
export function signalFacts(s: CheatSignal): { name: string; values: { label: string; value: string }[] } {
  const d = s.detail ?? {}
  const name = targetLabel(s)
  switch (s.kind) {
    case 'value': return { name, values: [{ label: '값', value: formatBig(d['value']) }, { label: '보통', value: formatBig(d['typical']) }] }
    case 'gain': return { name, values: [{ label: '증가', value: `+${formatBig(d['value'])}` }, { label: '보통', value: `+${formatBig(d['typical'])}` }] }
    case 'purchase': {
      const f = purchaseFacts(d)
      return { name, values: [{ label: '저장', value: dayOnly(f.saved) }, { label: '결제 기준', value: dayOnly(f.paid) }] }
    }
    case 'app': return { name: platformLabel(String(d['platform'] ?? '')) || '앱', values: [{ label: '이유', value: appReason(d['reason']) }] }
    default: return { name, values: [{ label: '발견', value: `${s.hits}회` }] }
  }
}

/** 넓은 칸용 — 이름 바로 옆에 의심하는 값, 그 뒤에 견줄 값. */
export function signalPairs(s: CheatSignal): { label: string; value: string }[] {
  const { name, values } = signalFacts(s)
  return values.map((v, i) => (i === 0 ? { label: name, value: v.value } : v))
}

/**
 * 보일 순서 — 종류마다 가장 심한 것을 하나씩 먼저, 나머지는 심한 순서. 조작한 계정은 기록이 수십 건씩 달려
 * 발견 순서대로 두면 앞 몇 줄만 봐서는 왜 의심하는지 안 보인다.
 */
export function bySeverity(signals: CheatSignal[]): CheatSignal[] {
  const ratio = (s: CheatSignal) => {
    const high = Number(s.detail?.['high'] ?? 0)
    const raw = s.detail?.['value']
    const value = raw === null ? Infinity : Number(raw ?? 0)
    return high > 0 ? value / high : s.hits
  }
  const sorted = [...signals].sort((a, b) => ratio(b) - ratio(a) || a.id - b.id)
  const firsts = CHEAT_KINDS.map((k) => sorted.find((s) => s.kind === k.v)).filter((s): s is CheatSignal => !!s)
  return [...firsts, ...sorted.filter((s) => !firsts.includes(s))]
}

// ── 앱 서명 ── 스토어가 주는 값은 인증서 SHA-256 의 base64url(43자). 개발자가 보는 값은 대개 AA:BB:… 꼴이라 둘 다 받는다.
export function normalizeSigner(raw: string): string | null {
  const v = raw.trim().replace(/^SHA-?256:\s*/i, '')
  const hex = v.replace(/[:\s]/g, '')
  if (/^[0-9a-f]{64}$/i.test(hex)) {
    const bytes = hex.match(/../g)!.map((h) => String.fromCharCode(parseInt(h, 16))).join('')
    return btoa(bytes).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '')
  }
  const b64 = v.replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '')
  return /^[A-Za-z0-9_-]{43}$/.test(b64) ? b64 : null
}
