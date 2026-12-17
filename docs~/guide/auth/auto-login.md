# 자동 로그인

## 자동 로그인 호출

```csharp
Task<SupabaseSignInResult> Supabase.TriggerAutoLoginAsync()
```

지난번에 로그인한 계정으로 다시 로그인합니다. SDK가 스스로 부르지 않으므로 게임이 시작할 때 부릅니다. 성공 시 `result.Profile`에 내 프로필이 담깁니다.

```csharp
var result = await Supabase.TriggerAutoLoginAsync();
if (result.IsSuccess)
{
    ShowNickname(result.Profile.Name);   // 로그인 결과에 담긴 내 프로필
    // 자동 로그인 성공 — 데이터 로드는 별개 단계입니다.
    await Supabase.LoadUserSaveAsync();
    InitGame();
}
else
{
    // 저장된 세션 없음 (첫 실행 또는 로그아웃 후) → 로그인 화면으로 이동
    ShowLoginScreen();
}
```

**반환**

`.Profile`은 로그인한 내 프로필입니다. 담기는 필드는 [공개 프로필](/guide/display-name/profile)을 참고하세요.

**에러 코드**

| Reason | 설명 |
|--------|------|
| `SupabaseReason.AutoLoginNoToken` | 저장된 토큰이 없거나 로그아웃으로 자동 로그인이 차단되었습니다 |
| `SupabaseReason.AutoLoginFailed` | 저장된 토큰으로 복원을 시도했으나 실패했습니다. 탈퇴 유예가 끝나 서버가 계정을 이미 지운 경우도 여기에 해당합니다. 로그인 화면을 띄우세요 |
| `SupabaseReason.AfterAutoLoginFailed` | 로그인은 됐지만 그 뒤에 SDK가 이어서 하는 준비가 실패했습니다. 다시 시도하세요 |
| `SupabaseReason.UserBanned` | 차단된 계정입니다. 자세한 내용은 `result.BanInfo`에 있습니다 |
| `SupabaseReason.WithdrawalGateBlocked` | 탈퇴 예약 중인 계정입니다. [탈퇴 취소](/guide/withdrawal/cancel)를 참고하세요 |
| `SupabaseReason.WithdrawalDeleted` | 탈퇴 유예가 끝난 계정을 이번 자동 로그인에서 삭제했습니다. 삭제 시각(자정)이 지났는데 서버 정리가 아직 돌기 전일 때만 옵니다. 로그인 화면을 띄우세요 |
| `SupabaseReason.WithdrawalStatusUnconfirmed` | 탈퇴 예약 상태를 확인하지 못해 로그인을 멈췄습니다. 다시 시도하면 이어서 처리합니다 |

첫 실행이나 로그아웃 직후에는 `AutoLoginNoToken`이 정상입니다. 오류로 안내하지 말고 로그인 화면을 띄우세요.

**실사용 예시**

로딩 씬이 시작될 때 저장된 세션으로 들어가고, 막히면 사유에 맞는 화면으로 보냅니다.

```csharp
async void Start()
{
    var result = await Supabase.TriggerAutoLoginAsync();
    if (result.IsSuccess)
    {
        await Supabase.LoadUserSaveAsync();
        SceneManager.LoadScene("Lobby");
        return;
    }

    switch (result.Reason)
    {
        case SupabaseReason.WithdrawalGateBlocked:
            ShowWithdrawalPopup(result.WithdrawnAt, result.WithdrawalCancelToken); break;
        case SupabaseReason.UserBanned:
            ShowBanPopup(result.BanInfo); break;
        default:
            ShowLoginScreen(); break;   // 첫 실행·로그아웃 뒤에도 여기로 옵니다
    }
}
```

## 로그인과 로드는 별개 단계 {#login-load-separate}

`TriggerAutoLoginAsync()`는 로그인만 하고 유저 데이터는 가져오지 않습니다. 다른 로그인과 똑같이 성공한 뒤 [로드](/guide/user-data/load)를 부르세요.

## 게스트로 바로 시작하는 게임 {#guest-first}

로그인 화면 없이 바로 시작하는 게임은 자동 로그인을 먼저 부르고, 저장된 로그인이 없을 때만 [익명 로그인](/guide/auth/anonymous)을 부릅니다.

```csharp
async void Start()
{
    SupabaseSignInResult login = await Supabase.TriggerAutoLoginAsync();
    if (login.Reason == SupabaseReason.AutoLoginNoToken)
        login = await Supabase.SignInAnonymouslyAsync();   // 처음 켠 기기

    if (!login.IsSuccess) { ShowLoginFailed(login); return; }

    await Supabase.LoadUserSaveAsync();
    SceneManager.LoadScene("Lobby");
}
```

::: warning 다른 실패까지 익명 로그인으로 넘기지 마세요
차단·탈퇴 예약·네트워크 오류로 실패했을 때 익명 로그인을 부르면, 하던 계정 대신 새 계정으로 시작할 수 있습니다.
:::
