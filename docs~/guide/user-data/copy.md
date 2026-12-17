# 플레이어 데이터 복사

```csharp
Task<SupabaseResult> Supabase.CopyUserSaveFromAsync(string playerId)
```

다른 플레이어의 저장 데이터를 내 계정에 덮어씁니다. 특정 플레이어의 진행 상태에서 게임을 시험할 때 쓰며, 그 플레이어의 데이터는 바뀌지 않습니다.

```csharp
var result = await Supabase.CopyUserSaveFromAsync(playerId);
if (result.IsSuccess)
{
    // 덮어쓰기 완료. 타이틀로 돌아가 다시 로드
}
```

운영 콘솔에서 데이터 복사 권한을 켠 [테스트 플레이어](/guide/app-status/#operators)만 쓸 수 있습니다. 권한은 서버가 확인하므로 일반 플레이어가 호출하면 실패합니다.

성공하면 다음 `Supabase.LoadUserSaveAsync()`까지 저장이 멈춥니다. 그 전까지 세이브 클래스에는 덮어쓰기 전 값이 그대로 들어 있습니다. 실패하면 하던 저장이 그대로 이어집니다. 다만 응답을 받지 못한 `SupabaseReason.NetworkError`는 서버에서 이미 덮어썼을 수 있으니 다시 호출하세요.

**파라미터**

| 파라미터 | 설명 |
|----------|------|
| `playerId` | 데이터를 가져올 플레이어의 [유저 ID 또는 계정 ID](/guide/account/ids). 운영 콘솔의 플레이어 화면에서 확인 |

**에러 코드**

| Reason | 설명 |
|--------|------|
| `SupabaseReason.UserSaveCopyNotAllowed` | 내 계정에 데이터 복사 권한이 없습니다 |
| `SupabaseReason.PlayerNotFound` | 그 ID의 플레이어가 없거나 저장 데이터가 없습니다 |
| `SupabaseReason.PlayerTargetSelf` | 내 계정의 ID를 넣었습니다 |
| `SupabaseReason.PlayerTargetRequired` | ID가 비어 있습니다 |
| `SupabaseReason.UserSaveTimeout` | 진행 중인 저장이 5초 안에 끝나지 않아 덮어쓰지 않았습니다. 잠시 뒤 다시 호출하세요 |
| `SupabaseReason.UserSaveNotReady` | 세이브 클래스를 초기화하지 않았거나, 기다리는 사이 로그아웃했습니다 |

**실사용 예시**

시험용 메뉴의 입력칸에 플레이어 ID를 넣고 버튼을 누르면 데이터를 덮어쓰고 타이틀로 돌아갑니다.

```csharp
public async void OnClickCopyPlayerData()
{
    SupabaseResult result = await Supabase.CopyUserSaveFromAsync(playerIdInput.text);
    if (result.IsSuccess)
    {
        LoadScene("Title");   // 타이틀의 로그인·로드 흐름이 덮어쓴 데이터를 불러옵니다
        return;
    }

    ShowPopup(result.Reason switch
    {
        SupabaseReason.UserSaveCopyNotAllowed => "운영 콘솔에서 데이터 복사 권한을 켜 주세요",
        SupabaseReason.PlayerNotFound => "플레이어를 찾지 못했습니다",
        _ => "처리하지 못했습니다. 잠시 뒤 다시 시도해 주세요"
    });
}
```

::: info 복사되는 범위
유저 데이터의 데이터 필드만 복사합니다. 닉네임·우편·결제 기록·친구·리더보드 기록은 내 것이 그대로 남습니다.
:::

::: warning 기기와 계정에 딸린 값도 함께 복사됩니다
기기 번호, 로그인 종류, 길드 번호처럼 그 플레이어에게만 맞는 값을 데이터 필드에 저장하는 게임이면, 다시 로드한 뒤 내 값으로 바꿔 넣으세요. 저장 데이터를 기기 파일에도 따로 저장하는 게임이면 타이틀로 돌아가기 전에 그 파일을 지우세요.
:::

::: tip 덮어쓰기 전으로 되돌리기
덮어쓰기 직전에 서버에 저장돼 있던 값은 변경 기록에 7일 동안 남습니다. 운영 콘솔의 플레이어 화면에서 그 기록을 골라 되돌릴 수 있습니다.
:::

::: tip 시험 계정은 통계에서 빼세요
진행이 많이 된 데이터를 복사하면 리더보드와 통계에 섞일 수 있습니다. 테스트 플레이어의 순위·통계 제외 권한도 함께 켜는 것을 권합니다.
:::

::: info 플레이나누 병행 운영 중이라면
덮어쓴 뒤 다음 로그인에서 플레이나누 데이터도 덮어쓴 데이터로 맞춥니다. 덮어쓴 기기에서 다시 로그인하세요. 트루베이스에 저장 데이터가 없고 플레이나누에만 있는 플레이어의 데이터는 가져올 수 없습니다.
:::
