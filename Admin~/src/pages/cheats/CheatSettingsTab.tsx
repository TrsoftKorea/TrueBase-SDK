import { useCallback, useEffect, useState } from 'react'
import { Loader2, Plus, Settings, Trash2 } from 'lucide-react'
import { callAdmin, NotAuthenticatedError } from '../../lib/api'
import type { ProjectTarget } from '../../lib/projectTarget'
import { normalizeSigner, type CheatSummary } from '../../lib/cheats'
import { CardHeader, WhiteCard } from '../../components/ui/Card'
import { TableCard } from '../../components/ui/DataTable'
import { EditDialog } from '../../components/ui/EditDialog'
import { ConfirmDialog } from '../../components/ui/ConfirmDialog'
import { FormField } from '../../components/ui/FormField'
import { InfoList } from '../../components/ui/InfoList'
import { StatusText, Tags } from '../../components/ui/StatusText'
import { Button, ButtonLink } from '../../components/ui/Button'
import { IconButton } from '../../components/ui/IconButton'
import { areaCls } from '../../components/ui/Input'
import { formatCount } from '../../components/ui/format'
import { LimitsForm, type LimitField, type LimitToggle } from '../social/LimitsForm'
import { KeyGuideToggle, type StoreKeyStatus } from '../Settings'

const NO_FIELDS: LimitField[] = []
const TOGGLES: LimitToggle[] = [
  { param: 'memoryReport', field: 'memory_report', label: '메모리 변경 기록', hint: '게임이 실행 중에 바뀐 값을 알아채면 목록에 남깁니다.' },
  { param: 'appCheck', field: 'app_check', label: '정품 앱 확인', hint: '스토어에 올린 그대로의 앱인지 확인하고, 변조된 앱이면 목록에 남깁니다.' },
]

// 정품 앱 확인(app-verify 엣지 함수)이 읽는 서비스 연결 값. 이름은 설정 › 서비스 연결의 묶음·줄 이름과 같다.
// keys 는 그중 하나만 있으면 된다(서비스 계정은 결제용이나 푸시용 아무거나).
const NEEDS: { platform: string; service: 'googleplay' | 'appstore'; values: { label: string; keys: string[] }[] }[] = [
  {
    platform: 'Android', service: 'googleplay', values: [
      { label: 'Google Play 패키지 이름', keys: ['GOOGLE_PACKAGE_NAME'] },
      { label: 'Google 로그인 클라이언트 ID', keys: ['GOOGLE_WEB_CLIENT_ID'] },
      { label: 'Google Play 서비스 계정 키', keys: ['GOOGLE_SERVICE_ACCOUNT_JSON', 'FCM_SERVICE_ACCOUNT_JSON'] },
    ],
  },
  {
    platform: 'iOS', service: 'appstore', values: [
      { label: 'App Store 번들 ID', keys: ['APPLE_BUNDLE_ID'] },
      { label: 'Sign in with Apple Team ID', keys: ['APPLE_TEAM_ID'] },
    ],
  },
]

// Play Console 연결은 값으로 확인할 수 없어 안내만 둔다. 버튼 글자는 한국어 화면을 확인하지 못해(2026-12-17) 적지 않았다.
const PLAY_GUIDE = {
  site: { name: 'Google Play Console', url: 'https://play.google.com/console' },
  steps: [
    'Google Play Console에서 게임 앱을 고르고 "Play Integrity API" 설정을 엽니다.',
    'Cloud 프로젝트 연결에서 구글 로그인 클라이언트 ID를 만든 Google Cloud 프로젝트를 고릅니다.',
  ],
  notes: [
    '서비스 계정 키도 같은 Google Cloud 프로젝트의 것이어야 합니다.',
    '연결하지 않으면 Android 플레이어는 모두 「확인 못 함」이 됩니다.',
  ],
}

type StoreState = { rows: StoreKeyStatus[]; services: Record<string, boolean | undefined> }

export default function CheatSettingsTab({ target, summary, setTrusted, reload, report, onUnauthenticated }: {
  target: ProjectTarget
  summary: CheatSummary | null
  /** 허용 앱 서명 목록을 고쳐 저장한다 — 저장하기 직전의 서버 값에 적용한다. */
  setTrusted: (change: (now: string[]) => string[]) => Promise<void>
  reload: () => void
  report: (e: unknown, fallback: string) => void
  onUnauthenticated: () => void
}) {
  const [store, setStore] = useState<StoreState | null>(null)
  const [storeFailed, setStoreFailed] = useState(false)
  const [adding, setAdding] = useState(false)
  const [text, setText] = useState('')
  const [removing, setRemoving] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')

  const loadStore = useCallback(async () => {
    setStoreFailed(false)
    try {
      const res = await callAdmin<{ rows: StoreKeyStatus[]; services?: StoreState['services'] }>(target, 'settings.getStoreStatus', {})
      setStore({ rows: res.rows, services: res.services ?? {} })
    } catch (e: unknown) {
      if (e instanceof NotAuthenticatedError) { onUnauthenticated(); return }
      setStoreFailed(true)
    }
  }, [target, onUnauthenticated])
  useEffect(() => { void loadStore() }, [loadStore])

  const okKeys = new Set((store?.rows ?? []).filter((r) => r.status === 'ok').map((r) => r.key))
  const needs = NEEDS.map((n) => ({
    ...n,
    off: store?.services[n.service] === false,
    missing: n.values.filter((v) => !v.keys.some((k) => okKeys.has(k))).map((v) => v.label),
  }))
  const missing = store ? needs.filter((n) => !n.off && n.missing.length > 0) : []

  const signer = normalizeSigner(text)
  const signers = summary?.trusted_signers ?? []
  const duplicate = signer !== null && signers.includes(signer)

  const change = async (fn: (now: string[]) => string[], done: () => void, fallback: string) => {
    if (busy) return
    setBusy(true)
    setError('')
    try {
      await setTrusted(fn)
      done()
    } catch (e: unknown) {
      if (e instanceof NotAuthenticatedError) { onUnauthenticated(); return }
      setError(e instanceof Error ? e.message : fallback)
    } finally {
      setBusy(false)
    }
  }
  const add = () => {
    if (!signer || duplicate) return
    void change((now) => [...now.filter((x) => x !== signer), signer], () => setAdding(false), '추가하지 못했습니다.')
  }

  return (
    <div className="space-y-4">
      <LimitsForm
        target={target}
        report={report}
        title="감지 설정"
        description="기기에서 알아챈 조작을 목록에 남길지 정합니다."
        getAction="cheats.getSummary"
        updateAction="cheats.settingsUpdate"
        fields={NO_FIELDS}
        toggle={TOGGLES}
        confirmTitle="감지 설정을 바꿀까요?"
        onSaved={reload}
      />

      <WhiteCard className="p-5 space-y-4">
        <CardHeader
          title="정품 앱 확인"
          description="플레이어마다 마지막으로 확인한 결과입니다."
          actions={<ButtonLink size="compact" to="/settings?tab=store"><Settings className="w-3.5 h-3.5" />서비스 연결</ButtonLink>}
        />
        {storeFailed ? (
          <p className="text-sm text-red-600">
            서비스 연결 상태를 불러오지 못했습니다.{' '}
            <button onClick={() => void loadStore()} className="underline hover:text-red-700">다시 불러오기</button>
          </p>
        ) : !summary || !store ? (
          <div className="py-2 flex justify-center text-neutral-400"><Loader2 className="w-5 h-5 animate-spin" /></div>
        ) : (
          <>
            <InfoList items={[
              { label: '정품', value: `${formatCount(summary.app_checks['ok'] ?? 0)}명` },
              { label: '변조 앱', value: `${formatCount(summary.app_checks['modified'] ?? 0)}명` },
              { label: '확인 못 함', value: `${formatCount(summary.app_checks['unknown'] ?? 0)}명` },
              ...needs.map((n) => ({
                label: `${n.platform} 연결 값`,
                value: n.missing.length === 0 ? <StatusText tone="ok">모두 있음</StatusText>
                  : n.off ? <StatusText tone="muted">사용 안 함</StatusText>
                    : <StatusText tone="warn">빠진 값 있음</StatusText>,
              })),
            ]} />
            {missing.length > 0 && (
              <div className="space-y-3 border-t border-neutral-100 pt-4">
                <p className="text-sm text-amber-700">아래 값이 없어 그 플랫폼은 「확인 못 함」으로만 남습니다.</p>
                {missing.map((n) => (
                  <div key={n.platform} className="space-y-1">
                    <div className="text-xs font-medium text-neutral-500">{n.platform}</div>
                    <Tags wrap items={n.missing} />
                  </div>
                ))}
              </div>
            )}
            <KeyGuideToggle guide={PLAY_GUIDE} label="Android 연결 방법" />
          </>
        )}
      </WhiteCard>

      <TableCard
        title="허용 앱 서명"
        description="스토어 밖에서 나눠 주는 우리 앱의 서명입니다. 이 서명의 앱은 변조 앱으로 보지 않습니다."
        actions={<Button variant="primary" size="compact" disabled={!summary} onClick={() => { setText(''); setError(''); setAdding(true) }}><Plus className="w-3.5 h-3.5" />서명 추가</Button>}
        columns={[
          { key: 'signer', header: '서명', kind: 'mono', cardTitle: true, cell: (s: string) => s },
          { key: 'actions', header: '', kind: 'actions', cell: (s: string) => <IconButton icon={Trash2} label="삭제" tone="danger" onClick={() => { setError(''); setRemoving(s) }} /> },
        ]}
        rows={signers}
        rowKey={(s) => s}
        loading={!summary}
        emptyText="추가한 서명이 없습니다."
      />

      {adding && (
        <EditDialog
          title="서명 추가"
          busy={busy}
          error={error || undefined}
          onClose={() => setAdding(false)}
          footer={<>
            <Button onClick={() => setAdding(false)} disabled={busy}>취소</Button>
            <Button variant="primary" onClick={add} disabled={busy || !signer || duplicate}>
              {busy && <Loader2 className="w-3.5 h-3.5 animate-spin" />}저장
            </Button>
          </>}
        >
          <FormField
            label="서명"
            hint="앱 서명 인증서의 SHA-256 지문을 넣습니다. 쌍점으로 나뉜 값도 그대로 넣습니다."
            error={text.trim() && !signer ? 'SHA-256 지문 형식이 아닙니다.' : duplicate ? '이미 추가한 서명입니다.' : undefined}
          >
            <textarea aria-label="서명" rows={3} value={text} onChange={(e) => setText(e.target.value)} className={areaCls + ' w-full font-mono'} spellCheck={false} autoComplete="off" autoFocus />
          </FormField>
        </EditDialog>
      )}

      <ConfirmDialog
        open={removing !== null}
        title="서명 삭제"
        description={<>
          <span className="block font-mono text-xs break-all">{removing}</span>
          <span className="block mt-1">다음 확인부터 이 서명의 앱이 변조 앱으로 목록에 남습니다.</span>
        </>}
        confirmLabel="삭제"
        danger
        busy={busy}
        error={error || undefined}
        onConfirm={() => void change((now) => now.filter((x) => x !== removing), () => setRemoving(null), '삭제하지 못했습니다.')}
        onCancel={() => setRemoving(null)}
      />
    </div>
  )
}
