# 첫 로그인과 저장

로그인과 저장을 한 번씩 실행해 설치가 잘 됐는지 확인합니다. [초기 설정](/guide/start/init-setup)을 마친 프로젝트에서 차례로 따라 합니다.

## 1. 로그인 확인 {#login}

1. `Assets` 폴더에 `FirstRun.cs` 파일을 만들고 아래 코드를 전부 넣습니다.

```csharp
using TrueBase.Unity;
using UnityEngine;

public class FirstRun : MonoBehaviour
{
    async void Start()
    {
        var signIn = await Supabase.SignInAnonymouslyAsync();
        if (!signIn.IsSuccess)
        {
            Debug.LogError($"로그인 실패: {signIn.Reason} / {signIn.ErrorCode}");
            return;
        }

        Debug.Log($"로그인 성공: {signIn.Profile.Name}");
    }
}
```

2. [런타임 오브젝트](/guide/start/init-setup#runtime)가 있는 씬에 빈 오브젝트를 만들고 `FirstRun`을 붙입니다.
3. Play를 누릅니다. Console에 아래와 비슷한 줄이 나오면 게임과 서버가 연결된 것입니다.

```text
로그인 성공: Player_3f9a12c7
```

운영 콘솔 **플레이어 목록**에도 같은 닉네임이 보입니다.

## 2. 데이터 필드 추가 {#field}

저장할 값은 운영 콘솔에서 먼저 만듭니다. 새 프로젝트에는 데이터 필드가 하나도 없습니다.

1. 운영 콘솔 **게임 설정 › 데이터 필드**에서 **필드 추가**를 누릅니다.
2. **필드명**에 `coins`, **타입**은 **정수 (int)**, **기본값**에 `0`을 넣고 **변경 관리에 담기**를 누릅니다.
3. **변경 관리**에서 **게시**를 누릅니다. 게시해야 서버에 필드가 생깁니다.

## 3. 세이브 클래스 생성 {#class}

1. 유니티 메뉴 **TrueSoft > Supabase > 클래스 생성 > 유저 데이터**를 엽니다.
2. **생성기 토큰** 칸에 [연결 정보](/guide/start/project#connection)에서 발급한 값을 넣습니다.
3. **필드 목록 가져오기**를 누릅니다. 표에 `coins`가 보입니다.
4. **소스 생성**을 누른 다음 **저장**을 눌러 `Assets` 아래에 저장합니다. `PlayerSave.cs`가 만들어집니다.

## 4. 저장 확인 {#save}

1. `FirstRun.cs`의 내용을 아래 코드로 바꿉니다.

```csharp
using TrueBase.Unity;
using UnityEngine;

public class FirstRun : MonoBehaviour
{
    async void Start()
    {
        var signIn = await Supabase.SignInAnonymouslyAsync();
        if (!signIn.IsSuccess)
        {
            Debug.LogError($"로그인 실패: {signIn.Reason} / {signIn.ErrorCode}");
            return;
        }

        var load = await Supabase.LoadUserSaveAsync();   // 서버에서 내 데이터 가져오기
        if (!load.IsSuccess)
        {
            Debug.LogError($"불러오기 실패: {load.Reason} / {load.ErrorCode}");
            return;
        }

        PlayerSave.Coins += 1;

        var save = await Supabase.SaveNowAsync();        // 바뀐 값을 바로 저장
        if (!save.IsSaved)
        {
            Debug.LogError($"저장 실패: {save.Reason} / {save.ErrorCode}");
            return;
        }

        Debug.Log($"저장 성공: 코인 {PlayerSave.Coins}개");
    }
}
```

2. Play를 두 번 실행합니다. 첫 번째는 1개, 두 번째는 2개가 나오면 값이 서버에 저장되고 다시 불러온 것입니다.

```text
저장 성공: 코인 2개
```

운영 콘솔 **플레이어 데이터**에서도 같은 값을 볼 수 있습니다. 확인이 끝나면 `FirstRun.cs`와 시험용 오브젝트는 지워도 됩니다.

## 안 될 때 {#trouble}

| 보이는 것 | 확인 위치 |
|---|---|
| `Supabase`를 찾을 수 없다는 컴파일 오류 | 파일 맨 위 `using TrueBase.Unity;`가 빠졌거나 [패키지](/guide/start/install)가 설치되지 않았습니다 |
| `PlayerSave`를 찾을 수 없다는 컴파일 오류 | [세이브 클래스 생성](#class)에서 **저장**까지 눌렀는지 확인합니다 |
| `SupabaseSettings를 찾을 수 없습니다` 경고, 30초 뒤 `NotInitialized` | `SupabaseSettings.asset`이 `Assets/Resources`에 있는지 확인합니다 |
| `유효하지 않은 projectUrl`이나 `publishableKey가 비어 있습니다` 오류 | 설정 에셋에 **Project URL**과 **Publishable Key**를 넣습니다 |
| `NetworkError` | 인터넷 연결과 **Project URL**의 오타를 확인합니다 |
| `Invalid API key` 경고와 `NotAuthenticated` | **Publishable Key**를 다시 복사해 넣습니다 |
| 불러오기 실패 | 데이터 필드를 **게시**했는지 확인합니다. 필드를 지웠거나 이름을 바꿨으면 클래스를 다시 생성합니다 |

다른 페이지의 예제를 게임에 옮기기 전에 [예제 읽는 법](/guide/start/reading-examples)을 먼저 보세요.
