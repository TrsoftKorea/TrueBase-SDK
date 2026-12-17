# 빠른 시작

원격 설정은 앱을 업데이트하지 않고도 서버에서 게임 수치를 바꿀 수 있는 기능입니다.  
예를 들어 스태미나 최대치, 몬스터 체력 배율, 이벤트 배너 문구를 운영 콘솔에서 바꿉니다.

## 1. 운영 콘솔에 값 입력

1. 운영 콘솔 **게임 설정 › 원격 설정**에서 `gameplay_v1` 키를 추가합니다.
2. 필드마다 이름·타입·값을 넣습니다. 이 예제는 `enabled`, `maxStamina`, `spawnInterval`을 씁니다.
3. **변경 관리**에서 **게시**를 누릅니다. 게시해야 게임이 받습니다.

## 2. 설정 클래스 작성

키에 넣은 필드와 같은 이름의 C# 클래스를 만들고 `[RemoteConfigKey]`에 키 이름을 적습니다. 필드가 많으면 [클래스 생성기](/guide/remote-config/advanced#generator)로 만들 수 있습니다.

```csharp
using Newtonsoft.Json;
using TrueBase.Unity;

[RemoteConfigKey("gameplay_v1")]   // 운영 콘솔에서 만든 키 이름
public class GameplayConfig
{
    public bool  enabled;
    public int   maxStamina;
    public float spawnInterval;
}
```

## 3. 코드에서 사용

```csharp
// 가장 간단한 사용법 — 값이 필요할 때 한 번 읽기
var cfg = await RemoteConfig<GameplayConfig>.GetAsync();
if (cfg.IsSuccess)
{
    maxStamina = cfg.Data.maxStamina;
}
```
