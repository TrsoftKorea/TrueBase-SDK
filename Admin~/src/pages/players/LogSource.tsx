import { PlayerLink } from '../../components/ui/PlayerLink'

// 게임에서 다른 플레이어의 데이터를 덮어쓴 기록의 출처 — DB 함수 ts_user_data_copy_from 이 이 꼴로 남긴다.
const COPY_PREFIX = 'copy:'

/** 변경 로그의 출처 칸. 데이터 복사면 누구의 데이터인지 둘째 줄에 보인다. */
export function LogSource({ source, name }: { source: string; name: string | null | undefined }) {
  if (!source.startsWith(COPY_PREFIX)) return <>{source}</>
  return (
    <>
      <div>데이터 복사</div>
      <div className="text-xs"><PlayerLink accountId={source.slice(COPY_PREFIX.length)} name={name} /></div>
    </>
  )
}
