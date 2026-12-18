import { useCallback, useEffect, useState } from 'react'
import { Check, Copy, Loader2, Plus, Trash2 } from 'lucide-react'
import { callHub, NotAuthenticatedError } from '../lib/api'
import { copyToClipboard } from '../lib/clipboard'
import { Button } from '../components/ui/Button'
import { TableCard } from '../components/ui/DataTable'
import { ConfirmDialog } from '../components/ui/ConfirmDialog'
import { EditDialog } from '../components/ui/EditDialog'
import { FormField } from '../components/ui/FormField'
import { IconButton } from '../components/ui/IconButton'
import { inputCls } from '../components/ui/Input'
import { formatDateTime } from '../components/ui/format'

type MacBuildKey = { id: string; name: string; createdAt: string; createdBy: string | null; lastUsedAt: string | null }

const NAME_MAX = 40

/**
 * 트루베이스 설정 › 맥 빌드 토큰(마스터). 맥 빌드 창(별도 패키지)이 이 토큰 하나로 맥 연결 값을 받는다 — 모든 게임이 함께 쓴다.
 * 원문은 발급 창에서 한 번만 보인다(저장소는 해시만 둔다). 폐기하면 그 토큰을 넣은 창은 다음 접속부터 값을 못 받는다.
 */
export default function MacBuildKeysCard({ report }: { report: (e: unknown, fallback: string) => void }) {
  const [rows, setRows] = useState<MacBuildKey[]>([])
  const [loading, setLoading] = useState(true)
  const [failed, setFailed] = useState(false)
  const [issuing, setIssuing] = useState(false)
  const [revokeTarget, setRevokeTarget] = useState<MacBuildKey | null>(null)
  const [revoking, setRevoking] = useState(false)
  const [revokeError, setRevokeError] = useState('')

  const load = useCallback(async () => {
    setLoading(true)
    try {
      setRows(await callHub<MacBuildKey[]>('macBuild.keys.list'))
      setFailed(false)
    } catch (e: unknown) {
      setFailed(true)
      report(e, '맥 빌드 토큰을 불러오지 못했습니다.')
    } finally {
      setLoading(false)
    }
  }, [report])

  useEffect(() => { void load() }, [load])

  const revoke = async (k: MacBuildKey) => {
    setRevoking(true)
    setRevokeError('')
    try {
      await callHub('macBuild.keys.revoke', { id: k.id })
      setRevokeTarget(null)
      void load()
    } catch (e: unknown) {
      if (e instanceof NotAuthenticatedError) { report(e, ''); return }
      setRevokeError(e instanceof Error ? e.message : '토큰을 폐기하지 못했습니다.')
    } finally {
      setRevoking(false)
    }
  }

  return (
    <>
      <TableCard
        title="맥 빌드 토큰"
        description="유니티 「맥에서 빌드」 창에 넣으면 위의 맥 연결 값을 받습니다."
        actions={
          <Button variant="primary" size="compact" onClick={() => setIssuing(true)}>
            <Plus className="w-3.5 h-3.5" />토큰 발급
          </Button>
        }
        columns={[
          { key: 'name', header: '이름', kind: 'name', cardTitle: true, cell: (r) => r.name },
          { key: 'created', header: '발급 시각', kind: 'datetime', cell: (r) => formatDateTime(r.createdAt) },
          { key: 'by', header: '발급한 사람', kind: 'name', cell: (r) => r.createdBy },
          { key: 'used', header: '마지막 사용', kind: 'datetime', cell: (r) => (r.lastUsedAt ? formatDateTime(r.lastUsedAt) : null) },
          {
            key: 'actions', header: '', kind: 'actions', cell: (r) => (
              <IconButton icon={Trash2} label="토큰 폐기" tone="danger" onClick={() => { setRevokeError(''); setRevokeTarget(r) }} />
            ),
          },
        ]}
        rows={rows}
        rowKey={(r) => r.id}
        loading={loading}
        failed={failed}
        emptyText="발급한 토큰이 없습니다."
      />

      <ConfirmDialog
        open={!!revokeTarget}
        title="토큰 폐기"
        description="이 토큰을 넣은 맥 빌드 창은 맥 연결 값을 더 받지 못합니다. 되돌릴 수 없습니다."
        confirmLabel="폐기"
        danger
        busy={revoking}
        error={revokeError}
        onConfirm={() => { if (revokeTarget) void revoke(revokeTarget) }}
        onCancel={() => setRevokeTarget(null)}
      >
        {revokeTarget && (
          <div className="rounded-md bg-neutral-50 border border-neutral-200 px-3 py-2 text-sm text-neutral-800">{revokeTarget.name}</div>
        )}
      </ConfirmDialog>

      {issuing && (
        <IssueKeyDialog
          onClose={() => setIssuing(false)}
          onIssued={() => void load()}
          report={report}
        />
      )}
    </>
  )
}

/** 이름을 받아 토큰을 만들고, 원문을 이 창에서 한 번만 보인다. */
function IssueKeyDialog({ onClose, onIssued, report }: {
  onClose: () => void
  onIssued: () => void
  report: (e: unknown, fallback: string) => void
}) {
  const [name, setName] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [issued, setIssued] = useState<string | null>(null)
  const [copied, setCopied] = useState(false)

  const issue = async () => {
    setBusy(true)
    setError('')
    try {
      const { key } = await callHub<MacBuildKey & { key: string }>('macBuild.keys.issue', { name: name.trim() })
      setIssued(key)
      onIssued()
    } catch (e: unknown) {
      if (e instanceof NotAuthenticatedError) { report(e, ''); return }
      setError(e instanceof Error ? e.message : '토큰을 발급하지 못했습니다.')
    } finally {
      setBusy(false)
    }
  }

  const copy = async () => {
    if (issued && (await copyToClipboard(issued))) setCopied(true)
  }

  return (
    <EditDialog
      title="토큰 발급"
      busy={busy}
      onClose={onClose}
      error={error || undefined}
      footer={issued ? (
        <Button variant="primary" onClick={onClose}>닫기</Button>
      ) : (<>
        <Button variant="outline" onClick={onClose} disabled={busy}>취소</Button>
        <Button variant="primary" onClick={() => void issue()} disabled={busy || !name.trim()}>
          {busy && <Loader2 className="w-4 h-4 animate-spin" />}
          발급
        </Button>
      </>)}
    >
      {issued ? (
        <div className="space-y-3">
          <div className="flex items-center gap-2">
            <code className="flex-1 min-w-0 break-all rounded-md border border-neutral-200 bg-neutral-50 px-3 py-2 font-mono text-sm text-neutral-900 select-all">
              {issued}
            </code>
            <Button variant="outline" onClick={() => void copy()}>
              {copied ? <Check className="w-4 h-4" /> : <Copy className="w-4 h-4" />}
              {copied ? '복사됨' : '복사'}
            </Button>
          </div>
          <p className="text-xs text-neutral-500">이 창을 닫으면 다시 볼 수 없습니다.</p>
        </div>
      ) : (
        <FormField label="이름" hint="어디에 쓰는 토큰인지 알아볼 이름을 넣습니다.">
          <input
            aria-label="이름"
            value={name}
            maxLength={NAME_MAX}
            onChange={(e) => setName(e.target.value)}
            onKeyDown={(e) => { if (e.key === 'Enter' && name.trim() && !busy) void issue() }}
            className={`${inputCls} w-full`}
            autoFocus
          />
        </FormField>
      )}
    </EditDialog>
  )
}
