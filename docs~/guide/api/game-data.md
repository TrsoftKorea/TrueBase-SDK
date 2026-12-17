# 게임 데이터 API

## 유저 데이터

값은 `PlayerSave.Level`처럼 생성한 클래스로 읽고 씁니다. 로드·저장·삭제는 아래 함수로 합니다.

| 멤버 | 설명 |
|------|------|
| [`Supabase.LoadUserSaveAsync`](/guide/user-data/load) | 서버에서 세이브 불러오기 |
| [`Supabase.DeleteUserSaveAsync`](/guide/user-data/delete) | 세이브 삭제 · 기본값 리셋 |
| [`Supabase.CopyUserSaveFromAsync`](/guide/user-data/copy) | 다른 플레이어의 데이터를 내 계정에 덮어쓰기 |
| [`Supabase.SaveNowAsync`](/guide/user-data/save-now) | 변경분 즉시 전송 후 완료 대기 |
| [`Supabase.RequestSave`](/guide/user-data/request-save) | 대기 없이 즉시 전송 요청 |
| [`Supabase.OnSaveStatusChanged`](/guide/user-data/save-status) | 저장 실패와 복구 알림 |

::: tip
데이터 필드를 더하고 클래스를 만드는 방법은 [클래스 생성](/guide/user-data/class-gen)을 참고하세요.
:::

## 원격 설정

| 멤버 | 설명 |
|------|------|
| [`RemoteConfig<T>.GetAsync`](/guide/remote-config/get) | 설정 값 한 번 읽기 |
| [`RemoteConfig<T>.CreateListener`](/guide/remote-config/listener) | 값 변경 콜백 Listener 생성 |

## 서버 시간

| 메서드 | 설명 |
|--------|------|
| [`GetServerNowAsync`](/guide/server-time/now) | 서버 기준 UTC 시각 조회 |
| [`GetServerNow`](/guide/server-time/now-sync) | 캐시된 기준점으로 즉시 반환 |
