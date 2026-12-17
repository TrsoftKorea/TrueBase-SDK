# 중복 로그인 감지

```csharp
event Action Supabase.OnDuplicateLoginDetected
```

다른 기기에서 같은 계정으로 로그인되면 발행됩니다. 앱 생명주기 전체를 관리하는 Manager에서 한 번만 등록하세요.

```csharp
void Awake()     => Supabase.OnDuplicateLoginDetected += OnDuplicateLogin;
void OnDestroy() => Supabase.OnDuplicateLoginDetected -= OnDuplicateLogin;

void OnDuplicateLogin()
{
    // 강제 로그아웃 후 로그인 화면으로 이동
    _ = Supabase.SignOutFullyAsync();
}
```

**실사용 예시**

다른 기기에서 로그인되면 안내 팝업을 띄워 타이틀로 돌려보내고, 그 사이 실패한 호출은 따로 알리지 않습니다.

```csharp
void OnDuplicateLogin()
{
    ShowPopup("다른 기기에서 로그인되어 접속을 종료합니다", onConfirm: async () =>
    {
        await Supabase.SignOutFullyAsync();
        SceneManager.LoadScene("Title");
    });
}

public async void OnOpenMailbox()
{
    var result = await Supabase.GetMailsAsync();
    if (result.Reason == SupabaseReason.DuplicateLogin) return;   // 안내는 위 이벤트가 띄웁니다
    if (!result.IsSuccess) { ShowToast("우편을 불러오지 못했습니다"); return; }
    RenderMailList(result.Data);
}
```

::: info 감지 시점
데이터를 읽거나 쓸 때마다 서버가 지금 로그인한 기기의 요청인지 확인합니다. 아무것도 하지 않는 동안에도 60초마다, 그리고 앱으로 돌아올 때 확인합니다.

이 확인은 운영 콘솔 대시보드의 동시접속자 집계에도 쓰입니다. 유저 데이터를 저장하면 같은 일을 한 것이라 그 뒤 60초 동안은 따로 보내지 않습니다.
:::

::: info 감지된 뒤의 호출
다른 기기에서 로그인한 뒤에 데이터를 읽거나 쓰면 서버가 거절해 `SupabaseReason.DuplicateLogin`으로 실패하고 `OnDuplicateLoginDetected`가 발행됩니다. 세이브 저장·우편 받기 같은 쓰기뿐 아니라 우편 목록·순위 같은 조회도 같습니다. 자동 로그인으로 되살린 계정이 이미 다른 기기에서 쓰이고 있으면 로그인도 같은 사유로 실패합니다.
:::
