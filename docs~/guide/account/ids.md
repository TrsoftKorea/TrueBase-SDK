# 계정 ID와 플레이어 ID

플레이어 한 사람에게는 ID가 둘 있습니다. 함수마다 받는 ID가 다르므로 파라미터 이름을 보고 고릅니다.

## 둘의 차이 {#difference}

| | 계정 ID | 플레이어 ID |
|---|---|---|
| 코드에서 부르는 이름 | `AccountId`·`accountId` | `UserId`·`userId`·`PlayerUserId` |
| 무엇을 가리키나 | 지금 로그인한 계정 | 게임을 하는 플레이어 |
| 운영 콘솔에서 | 계정 ID | 유저 ID |
| 주로 쓰는 곳 | 친구·차단·채팅·로비·공개 데이터 | 공개 프로필·고객 문의 |

::: warning `Supabase.UserId`는 계정 ID입니다
이름은 `UserId`지만 지금 로그인한 계정의 ID를 돌려줍니다. 계정 ID를 받는 함수에 내 ID를 넣을 때 씁니다.
:::

## 내 ID {#mine}

```csharp
var result = await Supabase.SignInAnonymouslyAsync();

string accountId = Supabase.UserId;               // 내 계정 ID
string playerId  = result.Profile.PlayerUserId;   // 내 플레이어 ID
```

플레이어에게 보여 주거나 문의에 적게 할 ID는 플레이어 ID를 씁니다. 운영 콘솔에서는 유저 ID로 찾습니다.

## 다른 플레이어의 ID {#others}

| 얻는 곳 | 계정 ID | 플레이어 ID |
|---|---|---|
| [채팅 메시지](/guide/chat/subscribe#message) | `AccountId` | `UserId` |
| [순위 조회](/guide/leaderboard/range) | `AccountId` | `UserId` |
| [친구 목록](/guide/friend/list)·[닉네임 검색](/guide/friend/search) | `AccountId` | 없음 |
| [로비 참가자](/guide/match-lobby/list) | `AccountId` | 없음 |

## 어느 ID를 넣나 {#which}

| 하려는 일 | 넣을 ID |
|---|---|
| [닉네임 조회](/guide/display-name/nickname/get-other) | 플레이어 ID. 계정 ID도 됩니다 |
| [공개 프로필 조회](/guide/display-name/profile) | 플레이어 ID만 됩니다 |
| [공개 데이터 읽기](/guide/public-data/get) | 계정 ID |
| [친구 요청](/guide/friend/request-send)·[차단](/guide/block/block)·[신고](/guide/block/report)·[로비 초대](/guide/match-lobby/invite) | 계정 ID |
| [귓속말](/guide/chat/send-direct) | 계정 ID |

친구 목록처럼 계정 ID만 있는 화면에서 레벨이나 대표 캐릭터를 보여 주려면 공개 프로필 대신 [공개 데이터](/guide/public-data/)를 씁니다.
