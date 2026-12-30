using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json;
using TrueBase.Core.Common;
using TrueBase.Core.Http;

namespace TrueBase.Core.Data
{
    /// <summary>
    /// 길드 RPC(<c>ts_guild_*</c>). 자격·정원·그룹은 전부 서버가 확인합니다.
    /// </summary>
    internal sealed class SupabaseGuildService
    {
        private readonly string _supabaseUrl;
        private readonly string _publishableKey;
        private readonly ISupabaseHttpClient _http;
        private readonly ISupabaseHttpClient _sendOnce;

        /// <param name="sendOnce">
        /// 다시 보내지 않는 클라이언트. 만들기·가입처럼 두 번째가 다른 답("이미 가입함")을 받는 요청에 씁니다 —
        /// 답을 못 받은 첫 요청이 실제로는 처리됐을 때 성공이 엉뚱한 실패로 보이지 않게 합니다.
        /// </param>
        public SupabaseGuildService(string supabaseUrl, string publishableKey, ISupabaseHttpClient http, ISupabaseHttpClient sendOnce)
        {
            _supabaseUrl = (supabaseUrl ?? string.Empty).TrimEnd('/');
            _publishableKey = publishableKey ?? string.Empty;
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _sendOnce = sendOnce ?? _http;
        }

        public Task<SupabaseResult<GuildInfo>> CreateAsync(string token, string name, string group, bool autoJoin, string data, string memberData) =>
            SendRpcAsync<GuildInfo>(token, "ts_guild_create", new Dictionary<string, object>
            {
                ["p_name"] = name ?? string.Empty,
                ["p_group"] = group ?? string.Empty,
                ["p_auto_join"] = autoJoin,
                ["p_data"] = data ?? string.Empty,
                ["p_member_data"] = memberData ?? string.Empty
            });

        public Task<SupabaseResult<GuildInfo>> UpdateAsync(string token, string name, bool? autoJoin, string data) =>
            SendRpcAsync<GuildInfo>(token, "ts_guild_update", new Dictionary<string, object>
            {
                ["p_name"] = name,
                ["p_auto_join"] = autoJoin,
                ["p_data"] = data
            });

        public Task<SupabaseResult> DeleteAsync(string token) => SendRpcAsync(token, "ts_guild_delete");

        public Task<SupabaseResult> CheckNameAsync(string token, string name, string group) =>
            RunRpcAsync(_http, token, "ts_guild_name_check", new Dictionary<string, object>
            {
                ["p_name"] = name ?? string.Empty,
                ["p_group"] = group ?? string.Empty
            });

        public Task<SupabaseResult<IReadOnlyList<GuildInfo>>> SearchAsync(
            string token, string group, string name, GuildOrder order, bool? autoJoin, int limit) =>
            ReadRpcListAsync<GuildInfo>(token, "ts_guild_search", new Dictionary<string, object>
            {
                ["p_group"] = group ?? string.Empty,
                ["p_name"] = name,
                ["p_order"] = order == GuildOrder.Random ? "random" : "recent",
                ["p_auto_join"] = autoJoin,
                ["p_limit"] = limit
            });

        /// <param name="guildId">null이면 내 길드. 없으면 <c>guild_not_joined</c>로 실패합니다.</param>
        public Task<SupabaseResult<GuildDetail>> GetAsync(string token, string guildId) =>
            CallRpcAsync<GuildDetail>(_http, token, "ts_guild_get", new Dictionary<string, object> { ["p_guild_id"] = guildId });

        public Task<SupabaseResult<GuildJoinOutcome>> JoinAsync(string token, string guildId, string group, string memberData) =>
            SendRpcAsync<GuildJoinOutcome>(token, "ts_guild_join", new Dictionary<string, object>
            {
                ["p_guild_id"] = guildId ?? string.Empty,
                ["p_group"] = group ?? string.Empty,
                ["p_member_data"] = memberData ?? string.Empty
            });

        public Task<SupabaseResult> CancelRequestAsync(string token, string guildId) =>
            SendRpcAsync(token, "ts_guild_join_cancel", new Dictionary<string, object> { ["p_guild_id"] = guildId ?? string.Empty });

        public Task<SupabaseResult<IReadOnlyList<MyGuildRequest>>> GetMyRequestsAsync(string token) =>
            ReadRpcListAsync<MyGuildRequest>(token, "ts_guild_my_requests", new Dictionary<string, object>());

        public Task<SupabaseResult> SetMemberDataAsync(string token, string data) =>
            RunRpcAsync(_http, token, "ts_guild_member_update", new Dictionary<string, object> { ["p_data"] = data ?? string.Empty });

        public Task<SupabaseResult> LeaveAsync(string token) => SendRpcAsync(token, "ts_guild_leave");

        public Task<SupabaseResult<IReadOnlyList<GuildApplicant>>> GetRequestsAsync(string token) =>
            ReadRpcListAsync<GuildApplicant>(token, "ts_guild_requests", new Dictionary<string, object>());

        public Task<SupabaseResult> RespondAsync(string token, string accountId, bool accept) =>
            Guid.TryParse(accountId, out var id)
                ? SendRpcAsync(token, "ts_guild_request_respond", new Dictionary<string, object> { ["p_account_id"] = id, ["p_accept"] = accept })
                : Task.FromResult(SupabaseResult.Fail(SupabaseErrorCode.GuildRequestNotFound));

        public Task<SupabaseResult> KickAsync(string token, string accountId) =>
            Guid.TryParse(accountId, out var id)
                ? SendRpcAsync(token, "ts_guild_kick", new Dictionary<string, object> { ["p_account_id"] = id })
                : Task.FromResult(SupabaseResult.Fail(SupabaseErrorCode.GuildMemberNotFound));

        public Task<SupabaseResult> TransferAsync(string token, string accountId) =>
            Guid.TryParse(accountId, out var id)
                ? SendRpcAsync(token, "ts_guild_transfer", new Dictionary<string, object> { ["p_account_id"] = id })
                : Task.FromResult(SupabaseResult.Fail(SupabaseErrorCode.GuildMemberNotFound));

        private Task<SupabaseResult> SendRpcAsync(string token, string rpc, Dictionary<string, object> args = null) =>
            RunRpcAsync(_sendOnce, token, rpc, args ?? new Dictionary<string, object>());

        private Task<SupabaseResult<T>> SendRpcAsync<T>(string token, string rpc, Dictionary<string, object> args) where T : class =>
            CallRpcAsync<T>(_sendOnce, token, rpc, args);

        private async Task<SupabaseResult> RunRpcAsync(ISupabaseHttpClient http, string token, string rpc, Dictionary<string, object> args)
        {
            var r = await SupabaseRestHelpers.CallRpcAsync(
                http, _supabaseUrl, _publishableKey, token, rpc, JsonConvert.SerializeObject(args), allowEmptyBody: true);
            return r.IsSuccess ? SupabaseResult.Ok : SupabaseResult.Fail(r.ErrorCode);
        }

        private async Task<SupabaseResult<IReadOnlyList<T>>> ReadRpcListAsync<T>(string token, string rpc, Dictionary<string, object> args)
        {
            var r = await CallRpcAsync<List<T>>(_http, token, rpc, args);
            return r.IsSuccess ? SupabaseResult<IReadOnlyList<T>>.Success(r.Data) : SupabaseResult<IReadOnlyList<T>>.Fail(r.ErrorCode);
        }

        private async Task<SupabaseResult<T>> CallRpcAsync<T>(ISupabaseHttpClient http, string token, string rpc, Dictionary<string, object> args)
            where T : class
        {
            var r = await SupabaseRestHelpers.CallRpcAsync(
                http, _supabaseUrl, _publishableKey, token, rpc, JsonConvert.SerializeObject(args));
            if (!r.IsSuccess)
                return SupabaseResult<T>.Fail(r.ErrorCode);

            try
            {
                var value = JsonConvert.DeserializeObject<T>(r.Data);
                return value == null ? SupabaseResult<T>.Fail(rpc + "_empty_body") : SupabaseResult<T>.Success(value);
            }
            catch (Exception e)
            {
                return SupabaseResult<T>.Fail(rpc + "_parse:" + e.Message);
            }
        }
    }
}
