# 탈퇴 취소

```csharp
Task<SupabaseResult> Supabase.RedeemWithdrawalCancelAsync(string cancelToken = null)
```

탈퇴 예약을 취소합니다. 예약된 계정은 로그인이 `WithdrawalGateBlocked`로 막히므로, 로그인하지 않은 상태에서 취소 토큰으로 취소합니다.

**로그인 흐름 안에서 바로 취소**

로그인 결과에 담긴 `WithdrawalCancelToken`을 넘깁니다.

```csharp
var login = await Supabase.TriggerAutoLoginAsync();
if (login.Reason == SupabaseReason.WithdrawalGateBlocked)
{
    // 남은 유예 시간 등을 보여주고, 플레이어가 취소를 선택하면
    var cancel = await Supabase.RedeemWithdrawalCancelAsync(login.WithdrawalCancelToken);
    if (cancel.IsSuccess)
        ShowMessage("탈퇴가 취소되었습니다. 다시 로그인해 주세요.");
    else
        ShowError(cancel.Reason);
}
```

**나중에·다른 화면에서 취소**

로그인 결과를 가지고 있지 않으면 아무것도 넘기지 않습니다. 로그인이 막힐 때 SDK가 저장해 둔 토큰을 씁니다.

```csharp
var cancel = await Supabase.RedeemWithdrawalCancelAsync();   // 저장된 토큰 사용
```

**파라미터**

| 파라미터 | 설명 |
|----------|------|
| `cancelToken` | 취소 토큰. 로그인 결과의 `.WithdrawalCancelToken`을 넘기거나, 비우면 SDK가 저장해 둔 토큰을 사용 (기본값: `null`) |

**에러 코드**

| Reason | 설명 |
|--------|------|
| `SupabaseReason.WithdrawalCancelTokenEmpty` | 저장된 취소 토큰이 없습니다 |
| `SupabaseReason.WithdrawalCancelTokenExpired` | 취소 토큰의 유효 시간 15분이 지났습니다. 다시 로그인하면 새 토큰을 받습니다 |
| `SupabaseReason.WithdrawalCancelJwtVerifyMustBeOff` | 서버 설정 문제로 취소 요청이 거절됐습니다. 게임 코드로는 고칠 수 없습니다 |

**실사용 예시**

탈퇴 예약 안내 팝업의 취소 버튼에서 예약을 취소하고 로그인 화면으로 돌려보냅니다.

```csharp
public async void OnClickCancelWithdrawal()
{
    // _cancelToken 은 막힌 로그인 결과의 WithdrawalCancelToken 입니다
    var result = await Supabase.RedeemWithdrawalCancelAsync(_cancelToken);
    if (result.Reason is SupabaseReason.WithdrawalCancelTokenEmpty or SupabaseReason.WithdrawalCancelTokenExpired)
    {
        ShowToast("취소할 수 있는 시간이 지났습니다. 다시 로그인해 주세요");
        return;
    }
    if (!result.IsSuccess) { ShowToast("탈퇴를 취소하지 못했습니다"); return; }

    CloseWithdrawalPopup();
    ShowPopup("탈퇴가 취소되었습니다. 다시 로그인해 주세요");
    ShowLoginScreen();
}
```

::: info 어느 쪽이든 같은 토큰
같은 기기에서 같은 예약을 취소하면 두 방식이 쓰는 토큰은 같습니다.
:::

::: tip 다른 기기에서 취소
다른 기기에서 받은 토큰으로 취소하려면 그 토큰 문자열을 직접 넘깁니다. 저장된 토큰은 발급된 기기에만 있습니다.
:::
