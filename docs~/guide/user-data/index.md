# 유저 데이터

레벨·골드·아이템 같은 게임 진행을 서버에 저장하고, 다른 기기에서도 이어 하게 하는 기능입니다.

## 사용 순서 {#steps}

1. 운영 콘솔 **게임 설정 › 데이터 필드**에서 저장할 값을 필드로 만들고 게시합니다.
2. 유니티에서 [클래스를 생성](/guide/user-data/class-gen)합니다. `PlayerSave`가 만들어집니다.
3. 로그인한 뒤 [로드](/guide/user-data/load)를 한 번 부릅니다.
4. `PlayerSave`의 값을 일반 변수처럼 [읽고 씁니다](/guide/user-data/read-write). 바뀐 값은 저절로 저장됩니다.

```csharp
await Supabase.SignInAnonymouslyAsync();   // 로그인
await Supabase.LoadUserSaveAsync();        // 내 데이터 가져오기

PlayerSave.Coins += 100;                   // 잠시 뒤 저절로 저장됨
```

처음이라면 [첫 로그인과 저장](/guide/start/first-run)을 먼저 따라 해 보세요.

## 자동 저장 {#how-it-works}

값을 바꾸면 SDK가 잠시 모아 두었다가 한 번에 저장합니다. 이 기다리는 시간이 쿨다운입니다. 저장할 때는 바뀐 필드만 보내고, 바뀐 것이 없으면 요청하지 않습니다.

자동 저장은 씬에 [런타임 오브젝트](/guide/start/init-setup#runtime)가 있어야 동작합니다.

## 저장 시점 고르기 {#when-to-save}

자동 저장만으로 충분한 값이 대부분입니다. 결제나 뽑기처럼 잃으면 안 되는 행동은 그 행동이 끝나는 자리에서 직접 저장합니다.

| 상황 | 방법 |
|------|------|
| 대부분의 값 | 자동 저장에 맡깁니다 |
| 방치 보상처럼 자주 바뀌는 값 | 클래스 생성기에서 [저장 주기](/guide/user-data/class-gen#column-list)를 **길게**로 바꿉니다 |
| 잃으면 안 되는 행동을 마쳤을 때 | [`SaveNowAsync`](/guide/user-data/save-now)로 저장이 끝날 때까지 기다립니다 |
| 빨리 저장하고 싶지만 기다릴 필요는 없을 때 | [`RequestSave`](/guide/user-data/request-save)로 저장을 요청만 합니다 |

저장 주기는 값이 바뀐 뒤 언제 저장을 시작할지만 정합니다. 저장이 나갈 때는 그때까지 바뀐 필드가 저장 주기와 상관없이 모두 함께 갑니다.

| 저장 주기 | 기다리는 시간 |
|------|------|
| 짧게 | 1초 |
| 보통 | 5초. 정하지 않으면 이 값입니다 |
| 길게 | 30초 |

**짧게**는 여러 곳에서 드물게 바뀌어 어디서 저장해야 할지 정하기 어려운 값에만 씁니다. 1초 안에도 앱이 꺼질 수 있으므로, 잃으면 안 되는 값이면 직접 저장하세요. 기다리는 시간은 `SupabaseSettings`의 「유저 세이브 저장 주기」에서 바꿀 수 있습니다.

## 여러 값을 함께 바꿀 때 {#together}

뽑기처럼 여러 값이 함께 바뀌는 행동은 값을 먼저 전부 바꾼 뒤 저장합니다. 중간에 연출을 기다리면 재화만 줄어든 상태가 저장될 수 있습니다.

```csharp
PlayerSave.Gems -= cost;
PlayerSave.Items.Add(item);

var result = await Supabase.SaveNowAsync();
if (!result.IsSaved)
    ShowSaveError(result.ErrorCode);

ShowResult(item);   // 연출은 저장이 끝난 뒤에
```

::: warning 결제 아이템 지급은 다릅니다
저장에 실패했다고 지급 콜백에서 `false`를 돌려주면 같은 결제가 두 번 지급될 수 있습니다. [중복 지급 방지](/guide/iap/usage#duplicate-grant)를 참고하세요.
:::

저장이 생각보다 자주 나가면 [저장 횟수 확인](/guide/user-data/save-count)에서 원인이 되는 필드를 찾습니다.

## 메서드

| 메서드 | 설명 |
|--------|------|
| [`LoadUserSaveAsync`](/guide/user-data/load) | 서버에서 세이브 불러오기 |
| [`SaveNowAsync`](/guide/user-data/save-now) | 바뀐 값을 저장하고 끝날 때까지 대기 |
| [`RequestSave`](/guide/user-data/request-save) | 기다리지 않고 저장 요청 |
| [`OnSaveStatusChanged`](/guide/user-data/save-status) | 저장 실패와 복구 알림 |
| [`DeleteUserSaveAsync`](/guide/user-data/delete) | 내 세이브 삭제 |
| [`CopyUserSaveFromAsync`](/guide/user-data/copy) | 다른 플레이어의 데이터를 내 계정에 덮어쓰기 |
