# 결제·로그인 키

스토어 결제와 소셜 로그인에 쓰는 키를 운영 콘솔에 넣습니다. 둘 다 쓰지 않으면 건너뛰어도 됩니다.

## 연결값 입력 {#secrets}

1. 운영 콘솔 **설정 › 서비스 연결**을 엽니다.
2. 쓰는 스토어와 로그인의 **사용** 스위치를 켭니다. 꼭 넣어야 할 값에 빨간 `*`이 붙습니다.
3. 값을 넣고 저장합니다. 1분 안에 적용됩니다.

각 항목의 **가져오는 방법**을 누르면 발급처 화면에서 값을 찾는 단계가 나옵니다.

::: info 사용 스위치는 화면 표시만 바꿉니다
스위치를 꺼도 넣어 둔 값은 지워지지 않고, 서버도 그 값을 그대로 씁니다.
:::

### Google 로그인 {#google-login}

**Supabase** 탭과 **로그인 › Google 로그인**에 넣습니다. Google 쪽에서 준비할 것은 [Google 대시보드 설정](/guide/social/google/setup)에 있습니다.

| 항목 | 설명 |
|---|---|
| 액세스 토큰<br>`SUPABASE_MANAGEMENT_TOKEN` | 로그인 값을 Supabase에 반영할 때 씁니다. 없으면 소셜 로그인과 게스트 연동이 켜지지 않습니다 |
| 클라이언트 ID<br>`GOOGLE_WEB_CLIENT_ID` | 웹 애플리케이션 유형의 클라이언트 ID입니다. 넣으면 게임 밖 고객센터에도 Google 로그인 단추가 보입니다 |
| 클라이언트 보안 비밀번호<br>`GOOGLE_WEB_CLIENT_SECRET` | 위 클라이언트의 비밀번호입니다 |
| iOS 클라이언트 ID<br>`GOOGLE_IOS_CLIENT_ID` | iOS에서 쓸 때만 넣습니다. 없으면 iOS의 Google 로그인이 전부 거절됩니다 |

### Apple 로그인 {#apple-login}

**Supabase** 탭의 액세스 토큰과 **스토어 › App Store**의 번들 ID가 함께 있어야 합니다. 나머지는 **로그인 › Sign in with Apple**에 넣습니다. Apple 쪽에서 준비할 것은 [Apple 대시보드 설정](/guide/social/apple/setup)에 있습니다.

| 항목 | 설명 |
|---|---|
| Team ID<br>`APPLE_TEAM_ID` | Apple Developer 팀 ID, 10자 |
| Key ID<br>`APPLE_KEY_ID` | Sign in with Apple 키의 ID, 10자 |
| Private key<br>`APPLE_PRIVATE_KEY` | 그 키의 `.p8` 파일 내용 전체. `-----BEGIN PRIVATE KEY-----` 줄까지 넣습니다 |
| Services ID<br>`APPLE_SERVICES_ID` | Android에서 쓸 때만 넣습니다. 넣으면 [게임 밖 고객센터](/guide/customer-center/#web)에도 Apple 로그인 단추가 보입니다 |

### Android 결제 {#google-play}

**스토어 › Google Play**에 넣습니다. 두 값이 모두 있어야 결제가 확인됩니다.

| 항목 | 설명 |
|---|---|
| 패키지 이름<br>`GOOGLE_PACKAGE_NAME` | Android 앱의 패키지 이름. 여럿이면 쉼표로 나눕니다. 비우면 결제 확인이 전부 `server_config_error`로 실패하고, 여기 없는 앱의 결제는 `package_name_mismatch`로 거부됩니다 |
| 서비스 계정 키<br>`GOOGLE_SERVICE_ACCOUNT_JSON` | [발급받은](/guide/google-service-account/issue) JSON 파일의 내용 전체 |

### iOS 결제 {#app-store}

**스토어 › App Store**에 넣습니다. 번들 ID는 꼭 넣고, 나머지는 StoreKit 1을 쓸 때만 넣습니다. iOS 14 이하를 지원하거나 플레이나누를 함께 쓰는 게임이 StoreKit 1을 씁니다. 자세한 내용은 [버전별 차이](/guide/iap/versions)를 참고하세요.

| 항목 | 설명 |
|---|---|
| 번들 ID<br>`APPLE_BUNDLE_ID` | iOS 앱의 번들 ID. 여럿이면 쉼표로 나눕니다. 다른 앱의 영수증을 걸러 내는 기준이라 비우면 결제가 전부 거부됩니다 |
| 앱 공유 암호<br>`APPLE_SHARED_SECRET` | StoreKit 1을 쓰면 꼭 필요합니다. 없으면 결제한 뒤 확인이 `server_config_error`로 실패합니다 |
| 앱 내 구입 키 › Issuer ID<br>`APPLE_IAP_ISSUER_ID` | StoreKit 1 결제의 실제 금액을 Apple에 물을 때 씁니다. 아래 둘과 함께 넣으며, 없으면 금액 없이 기록됩니다 |
| 앱 내 구입 키 › Key ID<br>`APPLE_IAP_KEY_ID` | 앱 내 구입 키의 ID, 10자. Sign in with Apple 키와 다른 키입니다 |
| 앱 내 구입 키 › Private key<br>`APPLE_IAP_PRIVATE_KEY` | 그 키의 `.p8` 파일 내용 전체 |

::: details 예전에 Supabase Secrets에 넣은 값
콘솔에 값이 없으면 서버 함수는 Supabase 대시보드 **Edge Functions > Secrets**에서 위 표의 키 이름과 같은 값을 씁니다. 콘솔 화면에는 "콘솔 밖에서 넣은 값 사용 중"으로 보입니다. 콘솔에 넣으면 그 값이 먼저 쓰이고, 콘솔에서 지우면 다시 Secrets 값을 씁니다.

Secrets에 `CANCEL_TOKEN_SECRET`이 있으면 그대로 두세요. 지우면 이미 발급된 탈퇴 취소 토큰이 무효가 됩니다. 새 프로젝트는 이 값을 저절로 만들어 쓰므로 넣지 않습니다.
:::
