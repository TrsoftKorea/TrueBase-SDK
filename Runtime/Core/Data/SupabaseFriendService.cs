using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TrueBase.Core.Common;
using TrueBase.Core.Http;

namespace TrueBase.Core.Data
{
    /// <summary>
    /// 친구 RPC. 닉네임 검색 <c>ts_friend_search</c>, 요청 전송·조회·응답·취소, 친구 목록·삭제, 플레이어 차단·신고·공개 데이터.
    /// 친구 관계는 별도 테이블이 아니라 요청 행이 <c>accepted</c> 상태로 남는 것으로 표현됩니다.
    /// </summary>
    public sealed class SupabaseFriendService
    {
        private readonly string _supabaseUrl;
        private readonly string _publishableKey;
        private readonly ISupabaseHttpClient _httpClient;

        public SupabaseFriendService(
            string supabaseUrl,
            string publishableKey,
            ISupabaseHttpClient httpClient)
        {
            _supabaseUrl = (supabaseUrl ?? string.Empty).TrimEnd('/');
            _publishableKey = publishableKey ?? string.Empty;
            _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        }

        /// <summary>닉네임 정확 일치(대소문자 무시)로 유저를 찾습니다. 이미 친구·요청 중인지도 같이 돌려줍니다.</summary>
        public async Task<SupabaseResult<FriendSearchResult>> SearchAsync(string accessToken, string nickname)
        {
            if (string.IsNullOrWhiteSpace(nickname))
                return SupabaseResult<FriendSearchResult>.Fail(SupabaseErrorCode.FriendNicknameEmpty);

            var body = JsonConvert.SerializeObject(new Dictionary<string, object> { ["p_nickname"] = nickname.Trim() });
            var r = await CallRpcAsync(accessToken, "ts_friend_search", body);
            if (!r.IsSuccess)
                return SupabaseResult<FriendSearchResult>.Fail(r.ErrorCode);

            try
            {
                var result = JsonConvert.DeserializeObject<FriendSearchResult>(r.Data);
                return SupabaseResult<FriendSearchResult>.Success(result);
            }
            catch (Exception e)
            {
                return SupabaseResult<FriendSearchResult>.Fail("friend_search_parse:" + e.Message);
            }
        }

        /// <summary>
        /// 친구 요청을 보냅니다. 상대가 이미 나에게 보낸 pending 요청이 있으면 즉시 상호 수락되어
        /// <see cref="FriendRequestSendOutcome.Accepted"/>가 true로 돌아옵니다.
        /// </summary>
        public async Task<SupabaseResult<FriendRequestSendOutcome>> SendRequestAsync(string accessToken, string targetAccountId)
        {
            if (string.IsNullOrWhiteSpace(targetAccountId))
                return SupabaseResult<FriendRequestSendOutcome>.Fail(SupabaseErrorCode.FriendTargetRequired);

            var body = JsonConvert.SerializeObject(new Dictionary<string, object> { ["p_target_account_id"] = targetAccountId.Trim() });
            var r = await CallRpcAsync(accessToken, "ts_friend_request_send", body);
            if (!r.IsSuccess)
                return SupabaseResult<FriendRequestSendOutcome>.Fail(r.ErrorCode);

            try
            {
                var outcome = JsonConvert.DeserializeObject<FriendRequestSendOutcome>(r.Data);
                return SupabaseResult<FriendRequestSendOutcome>.Success(outcome);
            }
            catch (Exception e)
            {
                return SupabaseResult<FriendRequestSendOutcome>.Fail("friend_request_send_parse:" + e.Message);
            }
        }

        /// <summary>대기 중인 친구 요청 목록(받은 것 또는 보낸 것).</summary>
        public async Task<SupabaseResult<IReadOnlyList<FriendRequestSummary>>> ListRequestsAsync(
            string accessToken, FriendRequestDirection direction = FriendRequestDirection.Incoming)
        {
            var body = JsonConvert.SerializeObject(new Dictionary<string, object>
            {
                ["p_direction"] = direction == FriendRequestDirection.Outgoing ? "outgoing" : "incoming"
            });
            var r = await CallRpcAsync(accessToken, "ts_friend_requests_list", body);
            if (!r.IsSuccess)
                return SupabaseResult<IReadOnlyList<FriendRequestSummary>>.Fail(r.ErrorCode);

            try
            {
                var list = JsonConvert.DeserializeObject<List<FriendRequestSummary>>(r.Data)
                           ?? new List<FriendRequestSummary>();
                return SupabaseResult<IReadOnlyList<FriendRequestSummary>>.Success(list);
            }
            catch (Exception e)
            {
                return SupabaseResult<IReadOnlyList<FriendRequestSummary>>.Fail("friend_requests_list_parse:" + e.Message);
            }
        }

        /// <summary>받은 친구 요청을 수락하거나 거절합니다.</summary>
        public async Task<SupabaseResult> RespondAsync(string accessToken, string requestId, bool accept)
        {
            if (string.IsNullOrWhiteSpace(requestId))
                return SupabaseResult.Fail(SupabaseErrorCode.FriendRequestNotFound);

            var body = JsonConvert.SerializeObject(new Dictionary<string, object> { ["p_request_id"] = requestId.Trim(), ["p_accept"] = accept });
            var r = await CallRpcAsync(accessToken, "ts_friend_request_respond", body);
            return r.IsSuccess ? SupabaseResult.Ok : SupabaseResult.Fail(r.ErrorCode);
        }

        /// <summary>내가 보낸 pending 요청을 취소합니다.</summary>
        public async Task<SupabaseResult> CancelRequestAsync(string accessToken, string requestId)
        {
            if (string.IsNullOrWhiteSpace(requestId))
                return SupabaseResult.Fail(SupabaseErrorCode.FriendRequestNotFound);

            var body = JsonConvert.SerializeObject(new Dictionary<string, object> { ["p_request_id"] = requestId.Trim() });
            var r = await CallRpcAsync(accessToken, "ts_friend_request_cancel", body);
            return r.IsSuccess ? SupabaseResult.Ok : SupabaseResult.Fail(r.ErrorCode);
        }

        /// <summary>내 친구 목록.</summary>
        public async Task<SupabaseResult<IReadOnlyList<FriendSummary>>> ListFriendsAsync(string accessToken)
        {
            var r = await CallRpcAsync(accessToken, "ts_friends_list", "{}");
            if (!r.IsSuccess)
                return SupabaseResult<IReadOnlyList<FriendSummary>>.Fail(r.ErrorCode);

            try
            {
                var list = JsonConvert.DeserializeObject<List<FriendSummary>>(r.Data)
                           ?? new List<FriendSummary>();
                return SupabaseResult<IReadOnlyList<FriendSummary>>.Success(list);
            }
            catch (Exception e)
            {
                return SupabaseResult<IReadOnlyList<FriendSummary>>.Fail("friends_list_parse:" + e.Message);
            }
        }

        /// <summary>친구를 삭제합니다. 이후 다시 요청을 보낼 수 있습니다.</summary>
        public async Task<SupabaseResult> RemoveAsync(string accessToken, string friendAccountId)
        {
            if (string.IsNullOrWhiteSpace(friendAccountId))
                return SupabaseResult.Fail(SupabaseErrorCode.FriendNotFound);

            var body = JsonConvert.SerializeObject(new Dictionary<string, object> { ["p_friend_account_id"] = friendAccountId.Trim() });
            var r = await CallRpcAsync(accessToken, "ts_friend_remove", body);
            return r.IsSuccess ? SupabaseResult.Ok : SupabaseResult.Fail(r.ErrorCode);
        }

        /// <summary>친구 기능 제한값을 읽습니다. 운영 콘솔에서 바뀌므로 화면에 쓸 값은 여기서 받습니다.</summary>
        public async Task<SupabaseResult<FriendLimits>> GetLimitsAsync(string accessToken)
        {
            var r = await CallRpcAsync(accessToken, "ts_friend_limits", "{}");
            if (!r.IsSuccess)
                return SupabaseResult<FriendLimits>.Fail(r.ErrorCode);

            try
            {
                var limits = JsonConvert.DeserializeObject<FriendLimits>(r.Data);
                if (limits == null)
                    return SupabaseResult<FriendLimits>.Fail("friend_limits_parse:empty");
                return SupabaseResult<FriendLimits>.Success(limits);
            }
            catch (Exception e)
            {
                return SupabaseResult<FriendLimits>.Fail("friend_limits_parse:" + e.Message);
            }
        }

        // -------------------------------------------------------------------
        // 차단·신고
        // -------------------------------------------------------------------

        /// <summary>플레이어를 차단합니다. 친구 관계·오가던 요청·대기 초대가 함께 정리됩니다. 이미 차단했으면 그대로 성공.</summary>
        public async Task<SupabaseResult> BlockAsync(string accessToken, string targetAccountId)
        {
            if (string.IsNullOrWhiteSpace(targetAccountId))
                return SupabaseResult.Fail(SupabaseErrorCode.PlayerTargetRequired);

            var body = JsonConvert.SerializeObject(new Dictionary<string, object> { ["p_target_account_id"] = targetAccountId.Trim() });
            var r = await CallRpcAsync(accessToken, "ts_player_block", body);
            return r.IsSuccess ? SupabaseResult.Ok : SupabaseResult.Fail(r.ErrorCode);
        }

        /// <summary>차단을 풉니다. 차단 때 끊긴 친구 관계는 되살아나지 않습니다.</summary>
        public async Task<SupabaseResult> UnblockAsync(string accessToken, string targetAccountId)
        {
            if (string.IsNullOrWhiteSpace(targetAccountId))
                return SupabaseResult.Fail(SupabaseErrorCode.PlayerTargetRequired);

            var body = JsonConvert.SerializeObject(new Dictionary<string, object> { ["p_target_account_id"] = targetAccountId.Trim() });
            var r = await CallRpcAsync(accessToken, "ts_player_unblock", body);
            return r.IsSuccess ? SupabaseResult.Ok : SupabaseResult.Fail(r.ErrorCode);
        }

        /// <summary>내가 차단한 플레이어 목록(최근 차단 순).</summary>
        public async Task<SupabaseResult<IReadOnlyList<BlockedPlayer>>> ListBlocksAsync(string accessToken)
        {
            var r = await CallRpcAsync(accessToken, "ts_player_blocks_list", "{}");
            if (!r.IsSuccess)
                return SupabaseResult<IReadOnlyList<BlockedPlayer>>.Fail(r.ErrorCode);

            try
            {
                var list = JsonConvert.DeserializeObject<List<BlockedPlayer>>(r.Data) ?? new List<BlockedPlayer>();
                return SupabaseResult<IReadOnlyList<BlockedPlayer>>.Success(list);
            }
            catch (Exception e)
            {
                return SupabaseResult<IReadOnlyList<BlockedPlayer>>.Fail("player_blocks_list_parse:" + e.Message);
            }
        }

        /// <summary>넘긴 계정 중 나와 어느 쪽이든 차단이 걸린 계정만 돌려줍니다. 한 번에 200개까지.</summary>
        public async Task<SupabaseResult<IReadOnlyList<string>>> GetBlockedAmongAsync(string accessToken, IEnumerable<string> accountIds)
        {
            var ids = new List<string>();
            if (accountIds != null)
                foreach (var id in accountIds)
                    if (!string.IsNullOrWhiteSpace(id))
                        ids.Add(id.Trim());
            if (ids.Count == 0)
                return SupabaseResult<IReadOnlyList<string>>.Success(new List<string>());
            if (ids.Count > 200)
                return SupabaseResult<IReadOnlyList<string>>.Fail(SupabaseErrorCode.PlayerIdsTooMany);

            var body = JsonConvert.SerializeObject(new Dictionary<string, object> { ["p_account_ids"] = ids });
            var r = await CallRpcAsync(accessToken, "ts_player_blocked_among", body);
            if (!r.IsSuccess)
                return SupabaseResult<IReadOnlyList<string>>.Fail(r.ErrorCode);

            try
            {
                var list = JsonConvert.DeserializeObject<List<string>>(r.Data) ?? new List<string>();
                return SupabaseResult<IReadOnlyList<string>>.Success(list);
            }
            catch (Exception e)
            {
                return SupabaseResult<IReadOnlyList<string>>.Fail("player_blocked_among_parse:" + e.Message);
            }
        }

        /// <summary>
        /// 플레이어를 신고합니다. 사유는 게임이 정한 짧은 코드(1~10개, 각 40자). 채팅 메시지 id 를 넘기면
        /// 그 메시지 내용이 신고와 함께 남습니다.
        /// </summary>
        public async Task<SupabaseResult> ReportAsync(
            string accessToken, string targetAccountId, IEnumerable<string> reasons, string memo = null, long? chatMessageId = null)
        {
            if (string.IsNullOrWhiteSpace(targetAccountId))
                return SupabaseResult.Fail(SupabaseErrorCode.PlayerTargetRequired);

            var list = new List<string>();
            if (reasons != null)
                foreach (var reason in reasons)
                    if (!string.IsNullOrWhiteSpace(reason))
                        list.Add(reason.Trim());
            if (list.Count == 0)
                return SupabaseResult.Fail(SupabaseErrorCode.PlayerReportReasonInvalid);

            var body = JsonConvert.SerializeObject(new Dictionary<string, object>
            {
                ["p_target_account_id"] = targetAccountId.Trim(),
                ["p_reasons"] = list,
                ["p_memo"] = string.IsNullOrWhiteSpace(memo) ? null : memo.Trim(),
                ["p_chat_message_id"] = chatMessageId,
            });
            var r = await CallRpcAsync(accessToken, "ts_player_report", body);
            return r.IsSuccess ? SupabaseResult.Ok : SupabaseResult.Fail(r.ErrorCode);
        }

        // -------------------------------------------------------------------
        // 공개 데이터
        // -------------------------------------------------------------------

        /// <summary>한 번에 읽을 수 있는 플레이어 수. 서버(<c>ts_players_public_get</c>)와 같다.</summary>
        private const int MaxPublicDataPlayers = 50;

        // 날짜 꼴 글자를 날짜로 바꾸지 않는다 — 글자 필드에 담으면 모양이 달라진다.
        private static readonly JsonSerializerSettings PublicDataSettings = new JsonSerializerSettings { DateParseHandling = DateParseHandling.None };

        private sealed class PublicDataRow
        {
            [JsonProperty("account_id")] public string AccountId;
            [JsonProperty("display_name")] public string Name;
            [JsonProperty("data")] public JObject Data;
        }

        /// <summary>
        /// 여러 플레이어의 닉네임과 공개 필드를 읽습니다. 50명까지. 없는 계정과 나를 차단한 계정은 결과에서 빠지고 순서는 넘긴 순서입니다.
        /// </summary>
        public async Task<SupabaseResult<IReadOnlyList<PlayerPublicData<T>>>> GetPublicDataAsync<T>(string accessToken, IEnumerable<string> accountIds)
            where T : new()
        {
            var ids = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (accountIds != null)
                foreach (var id in accountIds)
                    if (!string.IsNullOrWhiteSpace(id) && seen.Add(id.Trim()))
                        ids.Add(id.Trim());
            if (ids.Count == 0)
                return SupabaseResult<IReadOnlyList<PlayerPublicData<T>>>.Success(new List<PlayerPublicData<T>>());
            if (ids.Count > MaxPublicDataPlayers)
                return SupabaseResult<IReadOnlyList<PlayerPublicData<T>>>.Fail(SupabaseErrorCode.PlayerIdsTooMany);

            var body = JsonConvert.SerializeObject(new Dictionary<string, object> { ["p_account_ids"] = ids });
            var r = await CallRpcAsync(accessToken, "ts_players_public_get", body);
            if (!r.IsSuccess)
                return SupabaseResult<IReadOnlyList<PlayerPublicData<T>>>.Fail(r.ErrorCode);

            try
            {
                var rows = JsonConvert.DeserializeObject<List<PublicDataRow>>(r.Data, PublicDataSettings) ?? new List<PublicDataRow>();
                var list = new List<PlayerPublicData<T>>(rows.Count);
                foreach (var row in rows)
                {
                    var item = new PlayerPublicData<T> { AccountId = row.AccountId, Name = row.Name ?? string.Empty };
                    item.Data = ReadPublicFields<T>(row.Data, out item.UnreadFields);
                    list.Add(item);
                }
                return SupabaseResult<IReadOnlyList<PlayerPublicData<T>>>.Success(list);
            }
            catch (Exception e)
            {
                return SupabaseResult<IReadOnlyList<PlayerPublicData<T>>>.Fail("public_data_parse:" + e.Message);
            }
        }

        /// <summary>한 플레이어의 닉네임과 공개 필드를 읽습니다. 없는 계정이거나 나를 차단했으면 <c>player_not_found</c>.</summary>
        public async Task<SupabaseResult<PlayerPublicData<T>>> GetPublicDataAsync<T>(string accessToken, string accountId)
            where T : new()
        {
            if (string.IsNullOrWhiteSpace(accountId))
                return SupabaseResult<PlayerPublicData<T>>.Fail(SupabaseErrorCode.PlayerTargetRequired);

            var r = await GetPublicDataAsync<T>(accessToken, new[] { accountId });
            if (!r.IsSuccess)
                return SupabaseResult<PlayerPublicData<T>>.Fail(r.ErrorCode);
            return r.Data.Count == 0
                ? SupabaseResult<PlayerPublicData<T>>.Fail(SupabaseErrorCode.PlayerNotFound)
                : SupabaseResult<PlayerPublicData<T>>.Success(r.Data[0]);
        }

        /// <summary>내 서버 데이터를 읽습니다. 한 번도 바뀌지 않은 필드는 응답에 없어 <typeparamref name="T"/>의 초기값으로 남습니다.</summary>
        /// <returns>값과, 형식이 맞지 않아 초기값으로 둔 필드 이름들(없으면 null).</returns>
        public async Task<SupabaseResult<(T Data, string UnreadFields)>> GetServerDataAsync<T>(string accessToken)
            where T : new()
        {
            var r = await CallRpcAsync(accessToken, "ts_server_data_get", "{}");
            if (!r.IsSuccess)
                return SupabaseResult<(T, string)>.Fail(r.ErrorCode);

            try
            {
                var data = ReadPublicFields<T>(JsonConvert.DeserializeObject<JObject>(r.Data, PublicDataSettings), out var unread);
                return SupabaseResult<(T, string)>.Success((data, unread));
            }
            catch (Exception e)
            {
                return SupabaseResult<(T, string)>.Fail("server_data_parse:" + e.Message);
            }
        }

        // 저장된 값이 없는(null) 필드는 뺀다 — 숫자 칸이면 읽기가 통째로 실패하고, 리스트 칸이면 빈 리스트가 null 로 바뀐다.
        // 형식이 맞지 않는 필드도 뺀다 — 조작한 앱이 이상한 값을 저장한 한 사람 때문에 함께 읽은 모두가 실패하지 않게.
        private static T ReadPublicFields<T>(JObject data, out string unreadFields) where T : new()
        {
            unreadFields = null;
            if (data == null)
                return new T();
            foreach (var p in new List<JProperty>(data.Properties()))
                if (p.Value.Type == JTokenType.Null)
                    p.Remove();
            try { return data.ToObject<T>(); }
            catch (Exception) { }

            var unread = new List<string>();
            foreach (var p in new List<JProperty>(data.Properties()))
            {
                try { new JObject(new JProperty(p)).ToObject<T>(); }
                catch (Exception) { unread.Add(p.Name); p.Remove(); }
            }
            unreadFields = string.Join(", ", unread);
            return data.ToObject<T>();
        }

        // -------------------------------------------------------------------
        // 공통 RPC 호출
        // -------------------------------------------------------------------

        private Task<SupabaseResult<string>> CallRpcAsync(string accessToken, string rpcName, string bodyJson) =>
            SupabaseRestHelpers.CallRpcAsync(_httpClient, _supabaseUrl, _publishableKey, accessToken, rpcName, bodyJson);
    }
}
