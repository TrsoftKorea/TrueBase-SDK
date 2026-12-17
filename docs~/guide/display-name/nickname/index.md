# 닉네임

플레이어의 이름을 정하고 조회하는 기능입니다. 같은 닉네임은 한 명만 쓸 수 있고, 게임 서버가 여러 개여도 마찬가지입니다.

## 내 닉네임 {#mine}

내 닉네임은 로그인 결과 `.Profile`의 `.Name`으로 읽습니다.

::: info 기본 닉네임 자동 부여
처음 로그인하면 `Player_<계정 ID 앞 8자>`가 닉네임으로 들어갑니다. [닉네임 설정](/guide/display-name/nickname/set)으로 바꿀 수 있습니다.
:::

## 메서드

| 메서드 | 설명 |
|--------|------|
| [`IsNameAvailableAsync`](/guide/display-name/nickname/check) | 닉네임 중복 확인 |
| [`SetNameAsync`](/guide/display-name/nickname/set) | 닉네임 설정 |
| [`GetPublicNameAsync`](/guide/display-name/nickname/get-other) | 다른 플레이어 닉네임 조회 |
