using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using TrueBase.Core.Common;
using TrueBase.Core.Http;

namespace TrueBase.Core.Data
{
    /// <summary>
    /// 메모리에서 바뀐 값을 알아챘을 때 서버에 남깁니다(RPC <c>ts_cheat_report</c>). 운영 콘솔 「조작 의심」에만 보입니다.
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
    }
}
