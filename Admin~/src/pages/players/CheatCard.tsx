import type { ProjectTarget } from '../../lib/projectTarget'
import { CardHeader, WhiteCard } from '../../components/ui/Card'
import CheatSignals from '../cheats/CheatSignals'

/** 플레이어 상세 › 기본 정보의 조작 의심 기록 — 판단도 여기서 한다(차단은 아래 차단 정보). */
export default function CheatCard({ target, accountId, onUnauthenticated }: {
  target: ProjectTarget
  accountId: string
  onUnauthenticated: () => void
}) {
  return (
    <WhiteCard className="p-5 space-y-3">
      <CardHeader title="조작 의심" />
      <CheatSignals target={target} accountId={accountId} onUnauthenticated={onUnauthenticated} />
    </WhiteCard>
  )
}
