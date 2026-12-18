import { useCallback, useEffect, useState } from 'react'
import { Loader2, Trash2 } from 'lucide-react'
import { callHub, NotAuthenticatedError } from '../lib/api'
import { DEFAULT_MAC_COMMAND, macBuildProblem, type MacBuildField, type MacBuildValue } from '../lib/macBuild'
import { Button } from '../components/ui/Button'
import { CardHeader, FormCard } from '../components/ui/Card'
import { ConfirmDialog } from '../components/ui/ConfirmDialog'
import { FormField } from '../components/ui/FormField'
import { RefreshButton } from '../components/ui/FilterBar'
import { inputCls } from '../components/ui/Input'
import { LastEdited } from '../components/ui/LastEdited'

type Stored = MacBuildValue & { updatedAt: string | null; updatedBy: string | null }

const EMPTY: MacBuildValue = { host: '', user: '', command: DEFAULT_MAC_COMMAND }
const FIELDS: { field: MacBuildField; label: string; hint: string; width: string }[] = [
  { field: 'host', label: '주소', hint: '맥의 IP 주소나 호스트 이름을 넣습니다.', width: 'w-72' },
  { field: 'user', label: '계정', hint: '맥에 로그인하는 계정 이름을 넣습니다.', width: 'w-72' },
  { field: 'command', label: '맥 빌드 명령', hint: '맥에 있는 빌드 스크립트의 경로를 ~/ 또는 /로 시작해 넣습니다.', width: 'w-full' },
]

/** 트루베이스 설정 › 맥 빌드(마스터). 맥 한 대를 모든 프로젝트가 함께 쓰므로 저장소(hub)에 한 벌만 둔다. */
export default function MacBuildCard({ report }: { report: (e: unknown, fallback: string) => void }) {
  const [stored, setStored] = useState<Stored | null>(null)
  const [state, setState] = useState<'loading' | 'ready' | 'failed'>('loading')
  const [value, setValue] = useState<MacBuildValue>(EMPTY)
  const [saving, setSaving] = useState(false)
  const [saved, setSaved] = useState(false)
  const [confirming, setConfirming] = useState(false)
  const [clearError, setClearError] = useState('')

  const show = (s: Stored | null) => {
    setStored(s)
    setValue(s ? { host: s.host, user: s.user, command: s.command } : EMPTY)
  }

  const load = useCallback(async () => {
    setState('loading')
    setSaved(false)
    try {
      show(await callHub<Stored | null>('macBuild.get'))
      setState('ready')
    } catch (e: unknown) {
      setState('failed')
      report(e, '맥 빌드 설정을 불러오지 못했습니다.')
    }
  }, [report])

  useEffect(() => { void load() }, [load])

  const trimmed: MacBuildValue = { host: value.host.trim(), user: value.user.trim(), command: value.command.trim() }
  const valid = FIELDS.every(({ field }) => macBuildProblem(field, trimmed[field]) === null)
  const changed = FIELDS.some(({ field }) => trimmed[field] !== (stored?.[field] ?? ''))
  const locked = state !== 'ready' || saving

  const save = async () => {
    setSaving(true)
    setSaved(false)
    try {
      show(await callHub<Stored>('macBuild.set', trimmed))
      setSaved(true)
    } catch (e: unknown) {
      report(e, '맥 빌드 설정을 저장하지 못했습니다.')
    } finally {
      setSaving(false)
    }
  }

  const clear = async () => {
    setSaving(true)
    setClearError('')
    try {
      await callHub('macBuild.clear')
      show(null)
      setSaved(false)
      setConfirming(false)
    } catch (e: unknown) {
      if (e instanceof NotAuthenticatedError) { report(e, ''); return }
      setClearError(e instanceof Error ? e.message : '맥 빌드 설정을 삭제하지 못했습니다.')
    } finally {
      setSaving(false)
    }
  }

  return (
    <FormCard>
      <CardHeader
        title="맥 빌드"
        description="유니티의 「맥에서 빌드」가 접속할 맥을 정합니다. 모든 프로젝트가 함께 씁니다."
        actions={<RefreshButton onClick={() => void load()} loading={state === 'loading'} disabled={saving} />}
      />

      {state === 'failed' ? (
        <p className="text-sm text-red-600">맥 빌드 설정을 불러오지 못했습니다. 새로고침해 주세요.</p>
      ) : (
        <>
          {FIELDS.map(({ field, label, hint, width }) => {
            // 빈 칸은 저장 버튼이 막는다 — 아직 안 넣은 칸에 오류부터 보이지 않게.
            const problem = trimmed[field] === '' ? null : macBuildProblem(field, trimmed[field])
            return (
              <FormField key={field} label={label} hint={hint} error={problem}>
                <input
                  aria-label={label}
                  className={`${inputCls} ${width} max-w-full font-mono ${problem ? 'border-red-400 focus:border-red-400 focus:ring-red-200' : ''}`}
                  value={value[field]}
                  disabled={locked}
                  onChange={(e) => { setValue({ ...value, [field]: e.target.value }); setSaved(false) }}
                  spellCheck={false}
                  autoCapitalize="off"
                  autoComplete="off"
                />
              </FormField>
            )
          })}

          <div className="flex flex-wrap items-center gap-3">
            <Button variant="primary" onClick={() => void save()} disabled={locked || !valid || !changed}>
              {saving && !confirming && <Loader2 className="w-4 h-4 animate-spin" />}
              저장
            </Button>
            {stored && (
              <Button variant="dangerOutline" onClick={() => { setClearError(''); setConfirming(true) }} disabled={locked}>
                <Trash2 className="w-4 h-4" />
                삭제
              </Button>
            )}
            {saved && <span className="text-sm text-green-600 whitespace-nowrap">저장했습니다.</span>}
            {stored && <LastEdited at={stored.updatedAt} by={stored.updatedBy} />}
          </div>
        </>
      )}

      <ConfirmDialog
        open={confirming}
        title="맥 빌드 설정 삭제"
        description="유니티가 맥 주소를 저절로 받지 못합니다. 이미 받은 PC의 값은 그대로 남습니다."
        confirmLabel="삭제"
        danger
        busy={saving}
        error={clearError}
        onConfirm={() => void clear()}
        onCancel={() => setConfirming(false)}
      />
    </FormCard>
  )
}
