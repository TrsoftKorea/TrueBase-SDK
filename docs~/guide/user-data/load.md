# 로드

## 로드 호출

```csharp
Task<SupabaseLoadResult> Supabase.LoadUserSaveAsync()
```

서버에서 내 유저 데이터를 가져와 `PlayerSave`에 채웁니다. 로그인할 때마다 **로그인이 끝난 뒤 한 번** 부릅니다. 로드가 성공하기 전에는 저장되지 않습니다.

```csharp
await Supabase.SignInAnonymouslyAsync();   // 1. 로그인
await Supabase.LoadUserSaveAsync();        // 2. 로드
levelLabel.text = PlayerSave.Level.ToString();   // 3. 이때부터 값을 씁니다
```

자동 로그인도 로그인만 하므로 성공한 뒤 똑같이 로드합니다. 처음 온 플레이어는 이때 데이터 필드의 기본값으로 데이터가 만들어집니다.

**반환**

`SupabaseLoadResult`를 돌려줍니다.

| 프로퍼티 | 타입 | 설명 |
|---------|------|------|
| `IsNewUser` | `bool` | 처음 온 플레이어인지. [신규 플레이어 후처리](#new-user)에 씁니다 |

**실사용 예시**

시작 버튼에서 로그인한 다음 데이터를 가져오고, 처음 온 플레이어면 튜토리얼로 보냅니다.

```csharp
public async void OnClickGuestStart()
{
    var signIn = await Supabase.SignInAnonymouslyAsync();
    if (!signIn.IsSuccess) { ShowPopup("로그인하지 못했습니다"); return; }

    var load = await Supabase.LoadUserSaveAsync();
    if (!load.IsSuccess)
    {
        ShowRetryPopup("데이터를 불러오지 못했습니다", OnClickGuestStart);   // 로드 전에는 저장도 막혀 있습니다
        return;
    }

    LoadScene(load.IsNewUser ? "Tutorial" : "Lobby");
}
```

## 신규 플레이어 후처리 {#new-user}

로드 결과의 `IsNewUser`가 `true`면 처음 온 플레이어입니다. 튜토리얼이나 시작 선물을 여기서 처리합니다.

```csharp
var result = await Supabase.LoadUserSaveAsync();
if (result.IsNewUser)
    PlayerSave.Coins = 100;   // 시작 선물. 바꾼 값은 저절로 저장됩니다
```

`true`가 오는 때는 다음과 같습니다.

- 저장된 데이터가 없던 플레이어가 처음 로드할 때
- 운영 콘솔에서 저장 데이터를 초기화한 뒤 처음 로드할 때

한 번 받은 결과의 값은 바뀌지 않습니다. 플레이나누를 함께 쓰는 게임의 조건은 [데이터 동기화](/guide/migration/sync#flow)를 참고하세요.

## 계정을 바꿀 때 {#switch-account}

로그아웃하지 않고 다른 계정으로 로그인하면 앞 계정의 변경을 먼저 저장한 뒤 값을 비웁니다. 바꾼 뒤에는 다시 로드합니다.

네트워크 문제로 이때 저장하지 못한 변경은 사라집니다. 꼭 남겨야 하면 바꾸기 전에 [즉시 저장](/guide/user-data/save-now)을 불러 성공했는지 확인하세요.

## 로드 전 초기값 {#preload-fallback}

리스트의 처음 크기처럼 운영 콘솔의 기본값으로 정할 수 없는 값은 로드하기 전에 넣어 둡니다. 로드할 때 서버에 없는 자리만 이 값으로 채워집니다.

```csharp
// 로그인 후, 로드 전
PlayerSave.Stages.EnsureCount(4);         // 스테이지 4개 자리 만들기
PlayerSave.Stages[3] = firstStageState;   // 네 번째 자리의 초기값

await Supabase.LoadUserSaveAsync();
```

스테이지를 3개에서 4개로 늘린 업데이트라면, 기존 플레이어는 원래 있던 3개를 그대로 두고 네 번째만 채워집니다. 채운 값을 서버에 저장하는 것까지 끝난 뒤 로드가 끝납니다.

필드마다 채우는 방식은 다음과 같습니다.

| 필드 | 채우는 방식 |
|---|---|
| `AutoList`·`AutoDict` | 자리마다 따로 봅니다. 서버에 값이 없거나 [기본값](/guide/data-types/auto-collections#default)이 들어 있는 자리만 채웁니다 |
| 그 밖의 리스트·딕셔너리·클래스 | 서버에 값이 아예 없을 때만 통째로 채웁니다 |
| 숫자·글자·`bool` | 채우지 않습니다. 운영 콘솔의 기본값을 쓰세요 |

이중 리스트는 `PlayerSave.Grid.EnsureSize(행, 열)`로 크기를 정합니다.

::: info 다른 계정으로 로그인해도 적용됩니다
넣어 둔 초기값은 앱을 끌 때까지 남아, 다음 계정으로 로그인해 로드할 때도 똑같이 적용됩니다.
:::

::: info 자리에 클래스를 담는 리스트
서버에 클래스가 들어 있으면 내용이 기본값과 같아도 그대로 둡니다. 비어 있는(`null`) 자리만 채웁니다.
:::
