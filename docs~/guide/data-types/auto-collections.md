# 자동 확장 컬렉션

크기가 저절로 늘어나는 리스트와 딕셔너리입니다. 업데이트로 스테이지가 3개에서 5개로 늘어도 자리를 미리 만들 필요가 없습니다.

## 기본 사용법 {#basic}

운영 콘솔에서 리스트·딕셔너리로 만든 데이터 필드는 [클래스 생성기](/guide/user-data/class-gen)가 `AutoList`·`AutoDict`로 만들어 줍니다. `List`·`Dictionary`처럼 쓰면 됩니다.

```csharp
PlayerSave.StageClears[4] = 1;          // 자리가 3개뿐이어도 5개로 늘려 저장
int clears = PlayerSave.StageClears[9]; // 없는 자리는 기본값이 나옴
```

| 하는 일 | `List`·`Dictionary` | 자동 확장 컬렉션 |
|---|---|---|
| 없는 자리 읽기 | 오류 | 기본값이 나오고 크기는 그대로 |
| 없는 자리에 쓰기 | 리스트는 오류 | 그 자리까지 기본값으로 채운 뒤 저장 |

| 모양 | 타입 |
|---|---|
| 리스트 | `AutoList<int>` |
| 딕셔너리 | `AutoDict<string, int>` |
| 이중 리스트 | `AutoList2D<int>` |
| 이중 딕셔너리 | `AutoDict2D<string, int, int>` |

## 기본값 지정 {#default}

없는 자리를 읽을 때 나올 값은 필드의 `[AutoDefault]`가 정합니다. 적지 않으면 `0`·`false`·`null`입니다.

```csharp
[DataColumn("stage_scores")] [AutoDefault(-1)] internal AutoList<int> stage_scores = new();   // 아직 안 깬 스테이지는 -1
```

[CSV의 기본값 열](/guide/user-data/class-gen-csv#default)에 적으면 생성기가 넣어 줍니다. 생성된 파일에 직접 적어도 다시 생성할 때 유지됩니다.

클래스나 구조체를 담는 필드에는 생성자에 넘길 값을 적습니다. 그 값을 받는 생성자가 있어야 합니다.

```csharp
public class HeroData
{
    public int level;
    public HeroData() { }                                  // 불러올 때 필요
    public HeroData(int level) { this.level = level; }     // AutoDefault(1) 이 부르는 생성자
}

[DataColumn("hero_data")] [AutoDefault(1)] internal AutoDict<HeroName, HeroData> hero_data = new();   // 없는 영웅은 new HeroData(1)
```

## 클래스를 담은 딕셔너리 {#class-value-materializes-on-read}

`[AutoDefault]`가 있는 딕셔너리는 처음 읽는 키에 새 객체를 만들어 넣어 둡니다. 그래서 있는지 확인하지 않고 안의 값을 바로 바꿔도 저장됩니다.

```csharp
PlayerSave.HeroData[hero].level = 5;   // 처음 나온 영웅이어도 저장됩니다
```

읽기만 하고 값을 바꾸지 않았으면 저장하지 않습니다.

::: warning 키가 있는지로 보유 여부를 정하지 마세요
읽기만 한 항목도 `ContainsKey`나 `foreach`에 나올 수 있습니다. 가지고 있는지는 값 클래스에 `bool owned` 같은 필드를 두고 확인하세요.
:::

리스트는 이렇게 동작하지 않습니다. 없는 자리에 클래스를 넣으려면 `PlayerSave.Stages[3] = new StageState();`처럼 직접 넣습니다. 숫자·글자·구조체를 담은 딕셔너리도 읽기만으로는 늘어나지 않습니다.

## 이중 리스트와 이중 딕셔너리 {#nested}

행과 열이 모두 저절로 늘어납니다. 없는 자리를 읽으면 기본값이 나오고, 값을 쓸 때 자리가 만들어집니다.

```csharp
PlayerSave.Scores[5][3] = 100;             // 행 5, 열 3을 만들어 저장
int score = PlayerSave.Scores[5][3];
int same  = PlayerSave.Scores[5, 3];       // 이렇게 써도 같습니다

PlayerSave.Counts["fire"][3] = 10;         // 이중 딕셔너리도 같습니다
int count = PlayerSave.Counts["ice"][9];   // 없으면 기본값
```

행 하나는 리스트처럼, 딕셔너리의 안쪽은 딕셔너리처럼 다룰 수 있습니다.

```csharp
PlayerSave.Scores[5].Add(70);
int sum = PlayerSave.Scores[5].Where(n => n > 0).Sum();
bool has = PlayerSave.Counts["fire"].ContainsKey(3);
```

행을 변수에 담을 때는 `var`나 `AutoRow<int>`로 받습니다. `List<int>`를 받는 함수에 넘겨야 하면 `PlayerSave.Scores.Row(5)`를 씁니다. 이중 딕셔너리의 안쪽은 `AutoDictRow<string, int, int>`로 받고, 원본이 필요하면 `PlayerSave.Counts.Inner("fire")`를 씁니다.

## 크기를 미리 정하기 {#size}

`Count`·`foreach`에는 실제로 넣은 자리만 나옵니다. 화면에 10칸을 모두 그리려면 크기를 먼저 정합니다.

```csharp
PlayerSave.StageClears.EnsureCount(10);    // 10칸 만들기
PlayerSave.Scores.EnsureSize(5, 3);        // 5행 3열 만들기
PlayerSave.Scores[2].EnsureCount(3);       // 한 행만 3열로
```

| 메서드 | 대상 | 설명 |
|--------|------|------|
| `GetOrDefault(i)` | `AutoList` | `i`번째 값. 없으면 기본값 |
| `EnsureCount(n)` | `AutoList`·행 하나 | `n`칸이 되도록 기본값으로 채움 |
| `EnsureRows(n)` | `AutoList2D` | `n`행이 되도록 채움 |
| `EnsureSize(r, c)` | `AutoList2D` | `r`행 `c`열이 되도록 채움 |
| `Row(i)` | `AutoList2D` | `i`번째 행. 없으면 빈 리스트 |
| `SetRow(i, 행)` | `AutoList2D` | 행을 통째로 바꿈 |
| `Cells()` | `AutoList2D` | 모든 칸을 차례로 나열 |
| `Inner(key)` | `AutoDict2D` | 안쪽 딕셔너리 |
| `SetInner(key, 값)` | `AutoDict2D` | 안쪽 딕셔너리를 통째로 바꿈 |

## 주의할 점 {#caution}

::: warning `List`로 바꿔 담지 마세요
`List<int> list = PlayerSave.StageClears;`처럼 담으면 없는 자리를 읽을 때 오류가 납니다. 변수와 파라미터도 `AutoList<int>`로 둡니다. 잘못 담으면 컴파일 경고 `TB0001`이 뜹니다.
:::

::: warning 번호로 찾는 리스트에서 항목을 빼지 마세요
`StageClears[stageId]`처럼 번호에 뜻이 있는 리스트에서 `RemoveAt`·`Insert`·`Sort`를 쓰면 뒤의 번호가 전부 밀립니다. 비우려면 `list[i] = 기본값`으로 덮어씁니다. 잘못 쓰지 않도록 이 함수들에는 경고가 표시됩니다.
:::

::: tip 큰 이중 리스트를 매 프레임 훑는다면
`scores[i][j]` 대신 `scores[i, j]`를 쓰면 메모리 할당이 없습니다. 한 행을 여러 번 읽을 때는 `var row = scores[i];`로 한 번만 받아 씁니다.
:::

::: tip 유니티에서 바로 해 보기
[Examples 샘플](/guide/samples/examples)의 `SampleAutoCollections`를 빈 오브젝트에 붙이고 Play를 누른 뒤 **1~6** 키를 누르면 동작이 Console에 나옵니다. 로그인하지 않아도 됩니다.
:::
