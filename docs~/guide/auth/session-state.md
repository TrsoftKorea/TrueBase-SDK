# 로그인 후 상태

로그인한 뒤에는 아래 프로퍼티로 지금 상태를 확인합니다. 언제 읽어도 지금 값이 나옵니다.

| 프로퍼티 | 설명 |
|---------|------|
| `Supabase.IsLoggedIn` | 현재 로그인 여부 |
| `Supabase.UserId` | 지금 로그인한 계정의 [계정 ID](/guide/account/ids). 플레이어 ID가 아닙니다 |
| `Supabase.IsAnonymous` | 게스트 계정인지 |
| `Supabase.IsLinkedWithGoogle` | Google 연동 여부 |
| `Supabase.IsLinkedWithApple` | Apple 연동 여부 |

내 프로필은 이 프로퍼티들과 별개로 로그인 결과의 `.Profile`에 담겨 옵니다. 닉네임·서버 코드·탈퇴 상태가 여기 들어 있습니다.
