# 초기 설정

게임에 서버 주소를 넣고, 씬에 SDK를 움직이는 오브젝트를 놓습니다.

## 1. 연결 정보 복사 {#connection}

[운영 콘솔의 연결 정보](/guide/start/project#connection)에서 **Project URL**과 **Publishable Key**를 복사합니다.

## 2. 설정 에셋 생성 {#settings}

1. 메뉴 **TrueSoft > Supabase > 설정 에셋 만들기**를 누릅니다. `Assets/Resources/SupabaseSettings.asset`이 만들어집니다.
2. 만들어진 에셋의 Inspector에서 **Project URL**과 **Publishable Key**에 복사한 값을 넣습니다.

::: warning 에셋은 Resources 폴더에 두세요
SDK가 게임을 시작할 때 `Assets/Resources`에서 이 에셋을 찾습니다. 다른 폴더로 옮기면 서버에 연결하지 못합니다.
:::

## 3. 런타임 배치 {#runtime}

1. 게임에서 가장 먼저 열리는 씬을 엽니다.
2. 메뉴 **TrueSoft > Supabase > 씬에 런타임 오브젝트 만들기**를 누릅니다. 지금 열린 씬에 `SupabaseSDK` 오브젝트가 생기고 설정 에셋이 저절로 연결됩니다.
3. 씬을 저장합니다.

이 오브젝트가 자동 저장과 원격 설정 갱신을 맡습니다. 로그인은 저절로 하지 않으므로 게임이 원하는 때에 부릅니다.

이제 [첫 로그인과 저장](/guide/start/first-run)으로 설치가 잘 됐는지 확인합니다.
