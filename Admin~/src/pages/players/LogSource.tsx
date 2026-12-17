import { PlayerLink } from '../../components/ui/PlayerLink'

// install.sql 이 변경 로그에 남기는 출처 글자(app.log_source). 게임이 저장한 것과 우편 보상을 서버가 넣어 준 것은 비어 있다.
const COPY_PREFIX = 'copy:' // ts_user_data_copy_from — 뒤는 상대 계정 ID
const ADMIN = 'admin' // ts_admin_user_data_update·reset — 'admin:<운영자 이메일>', 누군지 모르면 'admin' 만
const ROW_DELETED = 'row_deleted' // ts_log_user_data_delete

/** 변경 로그의 출처 칸. 운영자면 누구인지, 데이터 복사면 누구의 데이터인지 둘째 줄에 보인다. */
export function LogSource({ source, name }: { source: string | null; name: string | null | undefined }) {
  if (!source) return <>게임</>
  if (source === ROW_DELETED) return <>데이터 삭제</>
  if (source === ADMIN || source.startsWith(`${ADMIN}:`)) {
    const email = source.slice(ADMIN.length + 1)
    return (
      <>
        <div>운영자</div>
        {email && <div className="text-xs text-neutral-500">{email}</div>}
      </>
    )
  }
  if (source.startsWith(COPY_PREFIX)) {
    return (
      <>
        <div>데이터 복사</div>
        <div className="text-xs"><PlayerLink accountId={source.slice(COPY_PREFIX.length)} name={name} /></div>
      </>
    )
  }
  return <>{source}</>
}
