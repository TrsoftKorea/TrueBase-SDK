using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TrueBase.Core.Common;
using TrueBase.Core.Http;
using TrueBase.Core.Models;

namespace TrueBase.Core.Data
{
    /// <summary>
    /// 메모리에서 바뀐 값을 알아챘을 때(RPC <c>ts_cheat_report</c>)와 게임이 치트를 알아챘을 때(<c>ts_cheat_ban_self</c>) 서버에 알립니다.
    /// 뒤의 것은 콘솔에서 켜 두었으면 부른 계정이 바로 차단됩니다.
    /// </summary>
    internal sealed class SupabaseTamperReportService
    {
        private readonly string _supabaseUrl;
        private readonly string _publishableKey;
        private readonly ISupabaseHttpClient _httpClient;

        public SupabaseTamperReportService(string supabaseUrl, string publishableKey, ISupabaseHttpClient httpClient)
        {
            _supabaseUrl = (supabaseUrl ?? string.Empty).TrimEnd('/');
            _publishableKey = publishableKey ?? string.Empty;
            _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        }

        /// <param name="accessToken">현재 로그인 세션의 액세스 토큰.</param>
        /// <param name="fields">데이터 필드 이름. 어느 필드인지 모르면 <c>unknown</c>.</param>
        public async Task<SupabaseResult> ReportAsync(string accessToken, IEnumerable<string> fields)
        {
            var body = JsonConvert.SerializeObject(new Dictionary<string, object> { ["p_fields"] = fields.ToArray() });
            var r = await SupabaseRestHelpers.CallRpcAsync(
                _httpClient, _supabaseUrl, _publishableKey, accessToken, "ts_cheat_report", body, allowEmptyBody: true);
            return r.IsSuccess ? SupabaseResult.Ok : SupabaseResult.Fail(r.ErrorCode);
        }

        /// <param name="accessToken">현재 로그인 세션의 액세스 토큰. 이 계정만 차단됩니다.</param>
        /// <param name="reason">무엇을 알아챘는지. 콘솔에만 보입니다.</param>
        public async Task<SupabaseResult<CheatReportResult>> BanSelfAsync(string accessToken, string reason)
        {
            var body = JsonConvert.SerializeObject(new Dictionary<string, object> { ["p_reason"] = reason ?? string.Empty });
            var r = await SupabaseRestHelpers.CallRpcAsync(_httpClient, _supabaseUrl, _publishableKey, accessToken, "ts_cheat_ban_self", body);
            if (!r.IsSuccess)
                return SupabaseResult<CheatReportResult>.Fail(r.ErrorCode);

            try
            {
                var o = JObject.Parse(r.Data);
                if (o["banned"]?.Value<bool>() != true)
                    return SupabaseResult<CheatReportResult>.Success(new CheatReportResult(null));

                var rawUntil = o["banned_until"];
                DateTimeOffset? until = null;
                if (rawUntil != null && rawUntil.Type != JTokenType.Null)
                    until = rawUntil.ToObject<DateTimeOffset>();
                return SupabaseResult<CheatReportResult>.Success(new CheatReportResult(
                    new SupabaseBanInfo(o["account_id"]?.Value<string>(), until, o["message"]?.Value<string>())));
            }
            catch (Exception e)
            {
                return SupabaseResult<CheatReportResult>.Fail("cheat_ban_parse:" + e.Message);
            }
        }
    }

    /// <summary>게임이 알린 치트의 처리 결과.</summary>
    public sealed class CheatReportResult
    {
        /// <summary>true면 계정이 차단됐고 로그인이 끊겼습니다. false면 콘솔에 기록만 남았습니다.</summary>
        public bool Banned => BanInfo != null;

        /// <summary>차단 정보. 차단하지 않았으면 null.</summary>
        public SupabaseBanInfo BanInfo { get; }

        internal CheatReportResult(SupabaseBanInfo banInfo) => BanInfo = banInfo;
    }
}
