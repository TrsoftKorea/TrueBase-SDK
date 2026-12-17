# 세션 복원

```csharp
Task<SupabaseSignInResult> Supabase.RestoreSessionAsync()
```

저장된 로그인 정보로 로그인만 되살립니다. 보통은 [자동 로그인](/guide/auth/auto-login)을 쓰세요. 이 함수는 로그아웃으로 자동 로그인이 꺼진 기기에서도 되살리려 하므로, 그 동작이 필요할 때만 씁니다.

```csharp
var result = await Supabase.RestoreSessionAsync();
if (result.IsSuccess)
{
    ShowNickname(result.Profile.Name);
    await Supabase.LoadUserSaveAsync();
    InitGame();
}
else
{
    ShowLoginScreen();
}
```

**반환**

`.Profile`은 복원한 계정의 프로필입니다. 담기는 필드는 [공개 프로필](/guide/display-name/profile)을 참고하세요.

**에러 코드**

| Reason | 설명 |
|--------|------|
| `SupabaseReason.RestoreSessionFailed` | 저장된 토큰이 없거나 복원에 실패했습니다 |

**실사용 예시**

로딩 화면에서 저장된 세션으로 바로 들어가고, 복원하지 못하면 로그인 화면을 띄웁니다.

```csharp
async void Start()
{
    ShowLoading(true);
    var result = await Supabase.RestoreSessionAsync();
    ShowLoading(false);

    if (result.Reason == SupabaseReason.RestoreSessionFailed) { ShowLoginScreen(); return; }
    if (!result.IsSuccess) { ShowRetryPopup(); return; }

    await Supabase.LoadUserSaveAsync();
    SceneManager.LoadScene("Lobby");
}
```

::: info
세션만 복원하므로 유저 데이터는 따로 로드해야 합니다. 로그인과 로드가 별개 단계인 이유는 [로그인과 로드는 별개 단계](/guide/auth/auto-login#login-load-separate)를 참고하세요.
:::
