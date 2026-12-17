# 읽기·쓰기

생성한 `PlayerSave`를 일반 변수처럼 읽고 씁니다. [로드](/guide/user-data/load)한 뒤에 씁니다.

## 값 읽기·쓰기

```csharp
int level = PlayerSave.Level;

PlayerSave.Level = 10;
PlayerSave.Coins += 100;
```

값을 바꾸면 잠시 뒤 [저절로 저장](/guide/user-data/#how-it-works)됩니다. 원래와 같은 값을 넣으면 저장하지 않으므로, 매 프레임 같은 값을 넣어도 괜찮습니다.

## 리스트와 딕셔너리 {#collections}

`List`·`Dictionary`와 똑같이 씁니다. 안의 값만 바꿔도 저장됩니다.

```csharp
PlayerSave.Inventory.Add(5);
PlayerSave.Inventory[0] = 9;
PlayerSave.Stats["atk"] = 100;

PlayerSave.Inventory = new AutoList<int> { 1, 2 };   // 통째로 바꾸기
```

없는 자리를 읽어도 오류가 나지 않고 기본값이 나옵니다. 이중 리스트와 자세한 동작은 [자동 확장 컬렉션](/guide/data-types/auto-collections)을, 담을 수 있는 타입은 [지원 타입](/guide/data-types/supported)을 참고하세요.

::: warning 로드하기 전에는 값을 바꾸지 마세요
로드하면 숫자·글자는 서버 값으로 바뀝니다. 로드 전에 미리 넣어 두는 값은 [로드 전 초기값](/guide/user-data/load#preload-fallback)에 적힌 필드만 남습니다.
:::
