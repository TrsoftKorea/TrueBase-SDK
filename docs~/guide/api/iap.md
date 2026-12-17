# 인앱 결제 API

대부분의 게임은 **`CreateIAPAsync` 하나만** 쓰면 됩니다. Android와 iOS를 알아서 구분합니다.

| 메서드 | 설명 |
|--------|------|
| [`SupabaseIAP.CreateIAPAsync`](/guide/iap/usage) | 플랫폼 자동 감지 IAP 생성·초기화 · 권장 |

::: info
영수증 검증은 SDK가 내부에서 자동으로 수행합니다. 중복 지급 방지는 [사용법](/guide/iap/usage#duplicate-grant), 결제 금액 기록은 [결제 금액 기록](/guide/iap/advanced#auto-price-tracking)을 참고하세요.
:::

::: details 플랫폼 전용 생성
한 스토어에만 있는 기능을 쓸 때만 필요합니다. 보통은 위 `CreateIAPAsync`로 충분합니다.

| 메서드 | 설명 |
|--------|------|
| `SupabaseIAP.CreateGooglePlayIAPAsync` | Google Play 전용 |
| `SupabaseIAP.CreateAppleIAPAsync` | Apple 전용 |
:::
