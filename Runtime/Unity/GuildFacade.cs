using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TrueBase.Core.Auth;
using TrueBase.Core.Common;
using TrueBase.Core.Data;

namespace TrueBase.Unity
{
    /// <summary>
    /// 로그인 세션을 사용하는 길드 API. 내 길드가 바뀐 것을 알게 되면 길드 채팅 구독에도 알립니다.
    /// </summary>
    internal sealed class GuildFacade
    {
        private readonly SupabaseGuildService _guild;
        private readonly Func<SupabaseSession> _sessionGetter;
        private readonly Action<string, bool> _onMyGuild;

        /// <param name="onMyGuild">지금 내 길드 ID(없으면 빈 문자열)와, 방금 들어간 것인지. 부르는 사이 계정이 바뀌었으면 부르지 않습니다.</param>
        public GuildFacade(SupabaseGuildService guild, Func<SupabaseSession> sessionGetter, Action<string, bool> onMyGuild)
        {
            _guild = guild ?? throw new ArgumentNullException(nameof(guild));
            _sessionGetter = sessionGetter;
            _onMyGuild = onMyGuild;
        }

        public async Task<SupabaseResult<GuildInfo>> CreateAsync(string name, string group, bool autoJoin, string data, string memberData)
        {
            var account = AccountId;
            var r = await WithToken(t => _guild.CreateAsync(t, name, group, autoJoin, data, memberData));
            if (r.IsSuccess) NoteMyGuild(account, r.Data.Id, entered: true);
            return r;
        }

        public Task<SupabaseResult<GuildInfo>> UpdateAsync(string name, bool? autoJoin, string data) =>
            WithToken(t => _guild.UpdateAsync(t, name, autoJoin, data));

        public Task<SupabaseResult> DeleteAsync() => LeftAfter(t => _guild.DeleteAsync(t));

        public Task<SupabaseResult> CheckNameAsync(string name, string group) =>
            WithToken(t => _guild.CheckNameAsync(t, name, group));

        public Task<SupabaseResult<IReadOnlyList<GuildInfo>>> SearchAsync(string group, string name, GuildOrder order, bool? autoJoin, int limit) =>
            WithToken(t => _guild.SearchAsync(t, group, name, order, autoJoin, limit));

        public async Task<SupabaseResult<GuildDetail>> GetMineAsync()
        {
            var account = AccountId;
            var r = await WithToken(t => _guild.GetAsync(t, null));
            if (r.IsSuccess) NoteMyGuild(account, r.Data.Guild?.Id);
            else if (r.Reason == SupabaseReason.GuildNotJoined) NoteMyGuild(account, null);
            return r;
        }

        public Task<SupabaseResult<GuildDetail>> GetAsync(string guildId) =>
            string.IsNullOrWhiteSpace(guildId)
                ? Task.FromResult(SupabaseResult<GuildDetail>.Fail(SupabaseErrorCode.GuildNotFound))
                : WithToken(t => _guild.GetAsync(t, guildId));

        public async Task<SupabaseResult<GuildJoinOutcome>> JoinAsync(string guildId, string group, string memberData)
        {
            var account = AccountId;
            var r = await WithToken(t => _guild.JoinAsync(t, guildId, group, memberData));
            if (r.IsSuccess && r.Data.Joined) NoteMyGuild(account, guildId, entered: true);
            return r;
        }

        public Task<SupabaseResult> CancelRequestAsync(string guildId) => WithToken(t => _guild.CancelRequestAsync(t, guildId));

        public Task<SupabaseResult<IReadOnlyList<MyGuildRequest>>> GetMyRequestsAsync() => WithToken(t => _guild.GetMyRequestsAsync(t));

        public Task<SupabaseResult> SetMemberDataAsync(string data) => WithToken(t => _guild.SetMemberDataAsync(t, data));

        public Task<SupabaseResult> LeaveAsync() => LeftAfter(t => _guild.LeaveAsync(t));

        public Task<SupabaseResult<IReadOnlyList<GuildApplicant>>> GetRequestsAsync() => WithToken(t => _guild.GetRequestsAsync(t));

        public Task<SupabaseResult> RespondAsync(string accountId, bool accept) => WithToken(t => _guild.RespondAsync(t, accountId, accept));

        public Task<SupabaseResult> KickAsync(string accountId) => WithToken(t => _guild.KickAsync(t, accountId));

        public Task<SupabaseResult> TransferAsync(string accountId) => WithToken(t => _guild.TransferAsync(t, accountId));

        private async Task<SupabaseResult> LeftAfter(Func<string, Task<SupabaseResult>> call)
        {
            var account = AccountId;
            var r = await WithToken(call);
            if (r.IsSuccess) NoteMyGuild(account, null);
            return r;
        }

        private string AccountId => _sessionGetter?.Invoke()?.User?.Id;

        private void NoteMyGuild(string account, string guildId, bool entered = false)
        {
            if (account == AccountId) _onMyGuild?.Invoke(guildId ?? string.Empty, entered);
        }

        private Task<SupabaseResult> WithToken(Func<string, Task<SupabaseResult>> call)
        {
            var token = _sessionGetter?.Invoke()?.AccessToken;
            return string.IsNullOrWhiteSpace(token) ? Task.FromResult(SupabaseResult.Fail(SupabaseErrorCode.NotSignedIn)) : call(token);
        }

        private Task<SupabaseResult<T>> WithToken<T>(Func<string, Task<SupabaseResult<T>>> call)
        {
            var token = _sessionGetter?.Invoke()?.AccessToken;
            return string.IsNullOrWhiteSpace(token) ? Task.FromResult(SupabaseResult<T>.Fail(SupabaseErrorCode.NotSignedIn)) : call(token);
        }
    }
}
