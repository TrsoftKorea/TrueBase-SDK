# 클래스 생성

운영 콘솔에서 만든 데이터 필드를 게임 코드에서 쓸 수 있게 `PlayerSave` 클래스로 만듭니다.

## 1. 데이터 필드 추가 {#add-field}

1. 운영 콘솔 **게임 설정 › 데이터 필드**에서 **필드 추가**를 누릅니다.
2. 필드명·타입·기본값을 넣고 **변경 관리에 담기**를 누릅니다.
3. **변경 관리**에서 **게시**를 누릅니다.

필드명은 `stage_best`처럼 영어 소문자와 밑줄로 짓습니다. 코드에서는 `PlayerSave.StageBest`로 쓰게 됩니다.

## 2. 클래스 만들기 {#generate}

1. 유니티 메뉴 **TrueSoft > Supabase > 클래스 생성 > 유저 데이터**를 엽니다.
2. 처음이면 창 위쪽에 [생성기 토큰](/guide/start/project#connection)을 넣습니다.
3. **필드 목록 가져오기**를 누릅니다.
4. 표를 확인하고 **소스 생성**을 누릅니다. 창 아래에 만들어질 코드가 보입니다.
5. **저장**을 누릅니다. 처음에는 저장할 폴더를 고르고, 그다음부터는 같은 파일에 저장됩니다.

## 3. 게임에서 쓰기 {#use}

[로드](/guide/user-data/load)한 뒤 `PlayerSave` 뒤에 필드 이름을 붙여 읽고 씁니다.

```csharp
await Supabase.LoadUserSaveAsync();

levelLabel.text = PlayerSave.Level.ToString();
PlayerSave.Coins += 100;
```

운영 콘솔에서 필드에 적은 설명은 코드에서 프로퍼티에 마우스를 올리면 보입니다.

::: info 다시 생성할 때
운영 콘솔에서 데이터 필드를 더하거나 바꿨을 때만 다시 생성합니다. SDK 버전을 올렸다고 다시 만들 필요는 없습니다. 타입·필드명·저장 주기·기본값 설정은 그대로 이어집니다.
:::

## 표에서 정하는 것 {#column-list}

| 이름 | 설명 |
|----|------|
| **컬럼** | 서버에 저장되는 이름. 운영 콘솔의 필드명과 같습니다 |
| **필드명** | 코드에서 쓸 이름. 정하지 않으면 컬럼 이름과 같습니다 |
| **저장 주기** | 값이 바뀐 뒤 저장하기까지의 간격. [저장 시점 고르기](/guide/user-data/#when-to-save)를 참고하세요 |
| **기본값** | 새 플레이어의 시작값. 운영 콘솔에서 정한 값이 저절로 들어옵니다 |
| **포함** | 끄면 클래스에 넣지 않습니다 |
| **타입** | 코드에서 쓸 타입 |

이 값들은 [CSV로 편집](/guide/user-data/class-gen-csv)합니다. 바꿀 것이 없으면 건너뛰어도 됩니다.

::: warning 기본값이나 타입이 비면 생성되지 않습니다
표에 `⚠`가 보이면 **소스 생성**이 눌리지 않습니다. 창에 어느 필드인지 나오니, 운영 콘솔 **데이터 필드**에서 타입을 정하거나 CSV로 기본값을 채웁니다.
:::

## 리스트·딕셔너리 {#collection-type}

운영 콘솔에서 필드를 만들 때 리스트나 딕셔너리를 고르고, 안에 담을 값의 타입까지 정합니다. 생성기가 그 타입을 그대로 가져옵니다.

| 콘솔에서 고른 것 | 만들어지는 타입 |
|------------------|---------------|
| 리스트, 값 `int` | `AutoList<SafeInt>` |
| 이중 리스트, 값 `bool` | `AutoList2D<SafeBool>` |
| 딕셔너리, 키 `string`, 값 `int` | `AutoDict<string, SafeInt>` |

`AutoList`와 `AutoDict`는 `List`·`Dictionary`와 똑같이 쓰면서 크기가 저절로 늘어나는 타입입니다. [자동 확장 컬렉션](/guide/data-types/auto-collections)을 참고하세요.

`SafeInt`는 메모리 조작을 막는 `int`이고 `int`처럼 쓰면 됩니다. 창의 **값 보호**를 끄면 `AutoList<int>`로 만들어집니다. [데이터 변조 방지](/guide/user-data/protect)를 참고하세요.

담을 값이 게임의 열거형이나 클래스면 콘솔에서는 종류만 고르고, 이름은 [CSV의 타입 열](/guide/user-data/class-gen-csv#custom-type)에 적습니다.

::: warning 이미 쓰는 필드의 타입 바꾸기
출시한 뒤 구조나 값 타입을 바꾸면 이미 저장된 값을 읽지 못할 수 있습니다. 새 필드를 만들어 옮기세요.
:::

## 생성 결과 {#generated-output}

만들어진 파일에는 데이터 필드마다 저장 이름과 프로퍼티가 하나씩 들어 있습니다.

```csharp
public sealed partial class PlayerSave : StaticUserSave<PlayerSave.Row>
{
    public sealed class Row
    {
        [DataColumn("level")]                      internal SafeInt           level     = 1;
        [DataColumn("inventory")] [AutoDefault(0)] internal AutoList<SafeInt> inventory = new AutoList<SafeInt>();
    }

    public static int               Level     { get; set; }   // 실제 파일에는 값이 바뀌면 저장을 예약하는 코드가 들어 있습니다
    public static AutoList<SafeInt> Inventory { get; set; }
}
```

이 파일은 다시 생성하면 덮어쓰이므로 직접 고치지 않습니다. 예외로 `[AutoDefault]`는 손으로 고쳐도 다시 생성할 때 유지됩니다. 함수를 더하고 싶으면 다른 파일에 `public sealed partial class PlayerSave`를 만들어 넣습니다.

로드·저장·삭제는 이 파일이 아니라 `Supabase.LoadUserSaveAsync()`처럼 `Supabase`에 있습니다.

::: info 플레이나누 이관 중이면
플레이나누와 SDK 중 어느 쪽이 최신인지 가릴 때는 저장 시각을 씁니다. 다른 필드로 비교하려면 [비교 필드 커스터마이징](/guide/migration/sync#compare-by)을 참고하세요.
:::
