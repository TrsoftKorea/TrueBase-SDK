# 데이터 변조 방지

메모리 조작 앱이나 고친 앱으로 재화·스펙을 바꾸는 플레이어를 찾아냅니다. 의심되는 계정은 운영 콘솔 **조작 의심**에 모이고, SDK가 저장을 막거나 계정을 정지하지는 않습니다.

## 값 보호 {#protect-values}

클래스 생성기의 **값 보호**를 켜면(기본) `int`·`long`·`float`·`double`·`bool` 데이터 필드가 암호화된 채로 메모리에 있습니다. 조작 앱이 값을 찾아 바꾸면 SDK가 알아채고 운영 콘솔에 알립니다. 필드를 고르거나 기준값을 정할 필요는 없습니다.

서버에는 지금처럼 보통 숫자로 저장되므로, 이미 저장된 데이터와 운영 콘솔은 그대로입니다. 글자와 날짜, `short`·`ulong` 같은 그 밖의 숫자 타입은 보호하지 않습니다.

숫자 하나짜리 필드는 게임 코드에서 보이는 타입도 그대로입니다. 리스트와 딕셔너리는 담는 값의 타입이 바뀝니다.

| 끄고 만들 때 | 켜고 만들 때 |
|---|---|
| `AutoList<int>` | `AutoList<SafeInt>` |
| `AutoDict<string, long>` | `AutoDict<string, SafeLong>` |
| `AutoList2D<bool>` | `AutoList2D<SafeBool>` |

`SafeInt`·`SafeLong`·`SafeFloat`·`SafeDouble`·`SafeBool`은 원래 타입과 서로 저절로 바뀌므로 읽고 쓰는 코드는 대부분 그대로 둡니다.

```csharp
int count = PlayerSave.Inventory[3];
PlayerSave.Inventory[3] += 1;
```

## 고쳐야 하는 코드 {#fix-code}

리스트나 딕셔너리를 통째로 넘기는 곳은 컴파일 오류가 납니다. 받는 쪽의 타입을 바꾸거나 값을 하나씩 옮깁니다.

```csharp
// 받는 쪽을 바꿀 때
void ShowInventory(AutoList<SafeInt> items) { }

// 보통 리스트가 필요할 때
List<int> copy = PlayerSave.Inventory.Select(x => (int)x).ToList();
```

## 직접 만든 클래스 {#custom-class}

리스트나 딕셔너리에 게임의 클래스를 담았으면 생성기가 그 안까지 바꾸지 않습니다. 지킬 숫자의 타입을 직접 바꿉니다. 저장된 데이터는 그대로 읽힙니다.

```csharp
public sealed class Hero
{
    public SafeInt Level;
    public SafeInt Star;
    public string  Skin;
}
```

## 정품 앱 확인 {#app-check}

스토어에서 받은 원본 앱인지 로그인한 뒤 기기의 스토어 기능으로 확인합니다. 게임이 부를 함수는 없고, 결과와 상관없이 게임은 그대로 진행됩니다. 개발 빌드에서는 확인하지 않습니다.

**Android**

Play Console에서 게임마다 한 번 연결합니다.

1. Play Console에서 게임을 고르고 왼쪽 메뉴의 **Protected with Play**를 엽니다.
2. **Play Integrity API** 옆의 **Get started**를 누릅니다.
3. **Link Cloud project**를 눌러 Google 로그인에 쓰는 Cloud 프로젝트를 고릅니다.

API를 따로 켤 필요는 없습니다. 연결하면 저절로 켜집니다.

운영 콘솔 **설정 › 서비스 연결**에는 [Android 결제](/guide/start/database-setup#google-play)의 패키지 이름과 서비스 계정 키가 있어야 합니다. 서비스 계정 키는 위에서 연결한 Cloud 프로젝트의 것이어야 합니다.

**iOS**

iOS 14 이상에서 확인합니다. 운영 콘솔 **설정 › 서비스 연결**에 [iOS 결제](/guide/start/database-setup#app-store)의 번들 ID와 [Apple 로그인](/guide/start/database-setup#apple-login)의 Team ID가 있어야 합니다. Apple 로그인을 쓰지 않는 게임도 Team ID는 넣습니다.

설정이 빠졌거나 연결하지 않은 플레이어는 운영 콘솔 **조작 의심**에 「확인 못 함」으로 남습니다.
