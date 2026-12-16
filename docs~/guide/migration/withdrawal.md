# 탈퇴 취소

`RequestWithdrawalAsync`로 하는 탈퇴 예약은 SDK 단독 사용과 동일해 이관에서 따로 할 일이 없습니다. **취소도 표준 SDK API 그대로** `Supabase.RedeemWithdrawalCancelAsync()`를 호출하면 됩니다. `PlayNanooRuntime`이 인터셉터로 나누 탈퇴 복구까지 함께 처리합니다. 그래서 플레이나누를 제거해도 이 취소 코드는 그대로 동작합니다.

## 취소 흐름

로그인 결과의 `Reason`이 `SupabaseReason.WithdrawalGateBlocked`이면 탈퇴 예약 상태이므로 취소 UI를 띄우고, 플레이어가 취소를 선택하면 `Supabase.RedeemWithdrawalCancelAsync()`를 호출합니다.

```csharp
var login = await Supabase.SignInAnonymouslyAsync();
if (login.Reason == SupabaseReason.WithdrawalGateBlocked)
{
    // 남은 유예 시간 등을 안내하고, 플레이어가 취소를 선택하면
    var cancelled = await Supabase.RedeemWithdrawalCancelAsync();
    if (cancelled)
        ShowMessage("탈퇴가 취소되었습니다. 다시 로그인해 주세요.");
    else
        ShowError("탈퇴 취소에 실패했습니다.");
}
```

인터셉터가 나누 복구를 먼저 수행하고, 성공하면 Supabase 예약을 철회합니다. 나누 복구가 실패하면 Supabase 예약은 그대로 두고 실패를 반환해 양쪽 상태를 일치시킵니다. 취소 안내를 15분 넘게 열어 두면 어느 쪽도 취소하지 않고 `SupabaseReason.WithdrawalCancelTokenExpired`로 끝나므로 다시 로그인하게 안내하세요.

## 플레이나누에만 탈퇴를 신청한 계정 {#nanoo-only}

SDK를 넣기 전 버전에서 탈퇴를 신청한 플레이어는 플레이나누에만 신청 기록이 있습니다. 이 플레이어가 새 버전에서 로그인하면 트루베이스 계정에도 플레이나누와 같은 시각으로 삭제를 예약하고, 결과는 같은 `WithdrawalGateBlocked`입니다. 취소하지 않으면 두 계정이 함께 지워지고, `RedeemWithdrawalCancelAsync()`를 부르면 둘 다 취소합니다. 위 취소 코드가 그대로 동작해 따로 처리할 것은 없습니다.

로그인 결과의 `WithdrawnAt`은 플레이나누의 삭제 예정 시각입니다. 시각을 조회하지 못하면 운영 콘솔에서 정한 유예 기간으로 예약합니다.

트루베이스에 예약됐는지 확인하지 못하면 로그인은 `SupabaseReason.WithdrawalStatusUnconfirmed`로 끝나고, 다시 로그인하면 이어집니다. 예약되지 않은 것을 확인했으면 플레이나누 신청만 취소할 수 있는 상태로 막고, 다음 로그인에서 다시 예약합니다. 이때 `WithdrawalCancelToken`은 `null`이며 그대로 넘겨도 됩니다. 시각 조회까지 실패하면 `WithdrawnAt`이 `DateTimeOffset.MinValue`이므로 날짜를 빼고 안내하세요.

::: tip 감지 시점 훅
로그인 호출부마다 결과를 검사하기 번거로우면 `TrueBaseNanoo.OnWithdrawalPending` 이벤트에서 취소 UI를 띄울 수 있습니다. 취소할 준비가 끝난 뒤, 로그인 결과가 돌아오기 직전에 발생합니다. 취소 실행은 동일하게 `Supabase.RedeemWithdrawalCancelAsync()`입니다. 정적 이벤트라 구독한 쪽이 사라질 때 `-=`로 해제해야 중복 구독이 쌓이지 않습니다.
:::

::: warning 유예 기간
유예 기간 중의 예약 취소입니다. 유예가 지나 탈퇴가 완료되면 계정이 삭제되어 되돌릴 수 없습니다.

SDK는 유예 N일이 지난 **다음 자정**에 계정을 지우고, 플레이나누는 자기 기준으로 N일을 셉니다. 그래서 마지막 날에는 나누 쪽이 먼저 끝나 취소가 실패할 수 있습니다. 탈퇴 안내 화면에는 마지막 날 전에 취소하라고 적어 두세요.
:::

## 즉시 탈퇴 {#delete-now}

[즉시 탈퇴](/guide/withdrawal/delete-now) `Supabase.DeleteAccountNowAsync()`도 그대로 호출하면 `PlayNanooRuntime`이 나누 탈퇴까지 함께 처리합니다. 다만 플레이나누에는 즉시 탈퇴가 없어 나누 계정은 가장 짧은 **1일 유예**로 탈퇴됩니다. 그 하루 동안 같은 소셜 계정으로 다시 로그인하면 `WithdrawalGateBlocked`로 막히고 탈퇴를 취소할 수 있습니다. 취소하고 로그인하면 플레이나누에 남아 있던 데이터로 이어집니다. 하루가 지나면 새 계정으로 로그인합니다.

나누 탈퇴는 됐는데 Supabase 쪽이 네트워크 문제 등으로 실패하면 실패 결과를 돌려줍니다. 앱을 끄기 전에 같은 화면에서 다시 호출하면 나누는 건너뛰고 Supabase 쪽만 다시 시도하므로, 탈퇴 버튼을 다시 누르게 안내하면 됩니다. 앱을 껐다 켜면 로그인이 `WithdrawalGateBlocked`로 막힙니다. 탈퇴를 취소하고 로그인한 뒤 다시 신청하게 안내하세요. 탈퇴 예약 `RequestWithdrawalAsync`도 같습니다.
