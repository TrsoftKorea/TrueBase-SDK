# 예제 읽는 법

가이드의 예제는 설명하는 부분만 보여 줍니다. 게임에 옮길 때 무엇을 채워야 하는지 정리했습니다.

## 맨 위에 넣을 선언 {#using}

예제에는 `using`이 빠져 있습니다. SDK를 부르는 파일 맨 위에 아래 세 줄을 넣으면 됩니다.

```csharp
using TrueBase.Unity;         // Supabase, SupabaseIAP, RemoteConfig
using TrueBase.Core.Common;   // SupabaseResult, SupabaseReason
using TrueBase.Core.Data;     // Mail, ChatMessage, AutoList 같은 데이터 타입
```

차단 정보를 담는 `SupabaseBanInfo`를 변수 타입으로 직접 적을 때만 `using TrueBase.Core.Models;`를 더합니다.

::: info 게임 코드를 어셈블리로 나눠 쓴다면
SDK를 부르는 `.asmdef`의 **Assembly Definition References**에 `TrueBase.Unity`와 `TrueBase.Core`를 더합니다. 인앱 결제를 쓰면 `TrueBase.Unity.IAP`도 더합니다. `.asmdef`를 쓰지 않으면 할 일이 없습니다.
:::

## 게임이 만드는 이름 {#game-names}

예제에는 SDK에 없는 이름이 섞여 있습니다. 그 자리에는 게임의 코드를 넣습니다.

| 예제의 이름 | 무엇인지 |
|---|---|
| `Supabase.`·`SupabaseIAP.`·`RemoteConfig<T>.`로 시작하는 것 | SDK가 주는 함수입니다. 그대로 씁니다 |
| `PlayerSave` | 게임이 [생성기로 만드는](/guide/user-data/class-gen) 유저 데이터 클래스입니다 |
| `ArenaLeaderboard`·`GuildLeaderboard` | 게임이 [생성기로 만드는](/guide/leaderboard/columns#generate) 리더보드 클래스입니다 |
| `GameplayConfig`·`ShopConfig` | 게임이 만드는 [원격 설정](/guide/remote-config/quickstart) 클래스입니다 |
| `ShowToast`·`ShowPopup`·`LoadScene`·`InitGame` 등 앞에 아무것도 없는 함수 | 안내 문구를 띄우거나 화면을 옮기는 게임의 함수입니다. SDK에는 없습니다 |
| `shopPanel`·`saveWaitingIcon` 같은 소문자 이름 | 게임 화면의 오브젝트입니다 |

## 기다리는 함수 {#await}

이름이 `Async`로 끝나는 함수는 서버 응답을 기다립니다. 앞에 `await`를 붙이고, 부르는 함수에는 `async`를 붙입니다.

```csharp
// 버튼이나 Start 처럼 유니티가 부르는 함수
public async void OnClickStart()
{
    await SignInAndLoadAsync();
}

// 게임 코드가 부르는 함수
async Task SignInAndLoadAsync()
{
    var result = await Supabase.SignInAnonymouslyAsync();
    if (result.IsSuccess)
        await Supabase.LoadUserSaveAsync();
}
```

`Task`를 쓰는 파일에는 `using System.Threading.Tasks;`를 넣습니다. 기다리는 동안 게임은 멈추지 않으므로, 같은 버튼을 두 번 누르지 못하게 로딩 표시를 띄우세요.

## 결과 다루기 {#result}

SDK 함수는 실패해도 예외를 던지지 않고 결과로 알려 줍니다. 필요한 만큼만 꺼내 씁니다.

| 꺼낼 것 | 쓰는 때 |
|---|---|
| `result.IsSuccess` | 성공했는지 볼 때 |
| `result.Data` | 조회한 값을 쓸 때. 값을 돌려주는 함수에만 있습니다 |
| `result.Reason` | 실패 사유마다 다르게 처리할 때 |
| `result.ErrorCode` | 실패 사유의 원문을 로그로 남길 때 |

```csharp
var result = await Supabase.GetMailsAsync();
if (result.IsSuccess)
{
    ShowMailList(result.Data);
    return;
}

if (result.Reason == SupabaseReason.NetworkError) ShowRetryPopup();
else Debug.LogWarning($"우편 조회 실패: {result.ErrorCode}");
```

성공했는지만 보면 될 때는 `if` 안에 바로 넣을 수 있습니다.

```csharp
if (await Supabase.SignInAnonymouslyAsync())
    StartGame();
```

네트워크 끊김이나 로그인 만료처럼 어느 함수에서나 생길 수 있는 사유는 각 페이지의 에러 코드 표에 적지 않습니다. [공통 사유](/guide/api/fail-reasons#common)를 한 번 보고 한곳에서 처리하세요.
