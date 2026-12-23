using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TrueBase.Core.Common;
using TrueBase.Core.Http;

namespace TrueBase.Core.Data
{
    /// <summary>
    /// Supabase Edge Functions 호출 서비스 (<c>POST /functions/v1/{functionName}</c>).
    /// </summary>
    public sealed class SupabaseEdgeFunctionsService
    {
        private readonly string _supabaseUrl;
        private readonly string _publishableKey;
        private readonly ISupabaseHttpClient _httpClient;
        private readonly ISupabaseJsonSerializer _jsonSerializer;
        private readonly ISupabaseHttpClient _gameFunctionHttp;

        /// <param name="gameFunctionHttp">커스텀 함수 전용. 저절로 다시 보내지 않는 것이어야 합니다 — 답을 못 받은 시도가 있었는지를 부르는 쪽이 알아야 합니다. null이면 <paramref name="httpClient"/>.</param>
        public SupabaseEdgeFunctionsService(
            string supabaseUrl,
            string publishableKey,
            ISupabaseHttpClient httpClient,
            ISupabaseJsonSerializer jsonSerializer,
            ISupabaseHttpClient gameFunctionHttp = null)
        {
            _supabaseUrl = supabaseUrl?.TrimEnd('/') ?? throw new ArgumentNullException(nameof(supabaseUrl));
            _publishableKey = publishableKey ?? throw new ArgumentNullException(nameof(publishableKey));
            _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            _jsonSerializer = jsonSerializer ?? throw new ArgumentNullException(nameof(jsonSerializer));
            _gameFunctionHttp = gameFunctionHttp ?? _httpClient;
        }

        /// <summary>Edge Function을 호출해 상태 코드·본문을 그대로 반환합니다(파싱 없음).</summary>
        /// <param name="functionName">함수 이름(URL 경로 세그먼트). 필수 — 자동으로 URL 인코딩됩니다.</param>
        /// <param name="accessToken">로그인 세션의 access token. null이면 Publishable 키만으로 호출합니다(기본값: null).</param>
        /// <param name="requestBody">JSON으로 직렬화할 요청 본문 객체. null이면 본문 없이 전송(기본값: null).</param>
        public async Task<SupabaseResult<SupabaseFunctionResponse>> InvokeRawAsync(
            string functionName,
            string accessToken = null,
            object requestBody = null)
        {
            if (string.IsNullOrWhiteSpace(functionName))
                return SupabaseResult<SupabaseFunctionResponse>.Fail("function_name_empty");

            var url = $"{_supabaseUrl}/functions/v1/{Uri.EscapeDataString(functionName)}";
            string bodyJson;
            try
            {
                bodyJson = requestBody == null ? null : _jsonSerializer.ToJson(requestBody);
            }
            catch (Exception e)
            {
                return SupabaseResult<SupabaseFunctionResponse>.Fail("function_request_build:" + e.Message);
            }

            var response = await _httpClient.SendAsync(
                method: "POST",
                url: url,
                jsonBody: bodyJson,
                headers: CreateHeaders(accessToken));

            if (response == null)
                return SupabaseResult<SupabaseFunctionResponse>.Fail(SupabaseErrorCode.NetworkError);

            if (response.IsSuccess == false)
                return SupabaseResult<SupabaseFunctionResponse>.Fail(FormatHttpError(response, "function_invoke_failed"));

            var data = new SupabaseFunctionResponse
            {
                StatusCode = response.StatusCode,
                Body = response.Body ?? string.Empty
            };

            return SupabaseResult<SupabaseFunctionResponse>.Success(data);
        }

        /// <summary>Edge Function을 호출하고 응답 JSON을 <typeparamref name="TResponse"/>로 파싱합니다. 배열 루트 응답은 첫 원소를 사용합니다.</summary>
        /// <param name="functionName">함수 이름(URL 경로 세그먼트). 필수.</param>
        /// <param name="accessToken">로그인 세션의 access token. null이면 Publishable 키만으로 호출합니다(기본값: null).</param>
        /// <param name="requestBody">JSON으로 직렬화할 요청 본문 객체. null이면 본문 없이 전송(기본값: null).</param>
        public async Task<SupabaseResult<TResponse>> InvokeAsync<TResponse>(
            string functionName,
            string accessToken = null,
            object requestBody = null)
        {
            var raw = await InvokeRawAsync(functionName, accessToken, requestBody);
            if (raw.IsSuccess == false)
                return SupabaseResult<TResponse>.Fail(raw.ErrorCode ?? "function_invoke_failed");

            if (raw.Data == null || string.IsNullOrWhiteSpace(raw.Data.Body))
                return SupabaseResult<TResponse>.Fail("function_response_empty");

            try
            {
                var body = raw.Data.Body;
                var trimmed = body?.TrimStart();
                if (string.IsNullOrWhiteSpace(trimmed))
                    return SupabaseResult<TResponse>.Fail("function_response_empty");

                // Unity JsonUtility는 루트 배열(JSON이 []로 시작) 파싱에 취약하므로,
                // 응답이 배열 루트인 경우 첫 번째 원소를 객체 루트처럼 취급합니다.
                if (trimmed.StartsWith("["))
                {
                    var arr = _jsonSerializer.FromJsonArray<TResponse>(trimmed);
                    if (arr == null || arr.Length == 0)
                        return SupabaseResult<TResponse>.Fail("function_response_empty");

                    return SupabaseResult<TResponse>.Success(arr[0]);
                }

                var parsed = _jsonSerializer.FromJson<TResponse>(body);
                return SupabaseResult<TResponse>.Success(parsed);
            }
            catch (Exception e)
            {
                return SupabaseResult<TResponse>.Fail("function_parse_failed:" + e.Message);
            }
        }

        /// <summary>커스텀 함수를 한 번 부릅니다(엣지 함수 <c>game-function</c>).</summary>
        /// <param name="callId">호출마다 새로 만드는 UUID. 답을 못 받아 다시 보낼 때는 같은 값 — 서버가 이미 처리했으면 남긴 결과를 돌려줍니다.</param>
        /// <param name="elementSpec">서버가 지급해도 되는 리스트·딕셔너리 원소 표(<c>DataSchema.GetElementGrantSpec</c>).</param>
        internal Task<GameFunctionReply> CallGameFunctionAsync(
            string accessToken,
            string name,
            string callId,
            JToken input,
            IReadOnlyDictionary<string, object> elementSpec)
        {
            return PostGameFunctionAsync(accessToken, new Dictionary<string, object>
            {
                ["name"] = name,
                ["callId"] = callId,
                ["input"] = input,
                ["elementSpec"] = elementSpec,
            });
        }

        /// <summary>
        /// 답을 못 받은 호출이 어떻게 됐는지 묻습니다. 함수를 새로 돌리지 않습니다 — 처리됐으면 그 결과를, 아니면 그 번호를 실패로 닫고 실패를 돌려줍니다.
        /// 닫힌 번호는 앞서 보낸 요청이 늦게 도착해도 처리되지 않습니다.
        /// </summary>
        internal Task<GameFunctionReply> SettleGameFunctionAsync(string accessToken, string name, string callId) =>
            PostGameFunctionAsync(accessToken, new Dictionary<string, object> { ["name"] = name, ["callId"] = callId, ["settle"] = true });

        private async Task<GameFunctionReply> PostGameFunctionAsync(string accessToken, Dictionary<string, object> body) =>
            GameFunctionReply.From(await _gameFunctionHttp.SendAsync(
                "POST", _supabaseUrl + GameFunctionPath, JsonConvert.SerializeObject(body), CreateHeaders(accessToken)));

        /// <summary>커스텀 함수를 돌리는 엣지 함수의 경로. 데이터 요청처럼 기기 토큰과 앱 버전을 실어야 하는 유일한 엣지 함수입니다.</summary>
        internal const string GameFunctionPath = "/functions/v1/game-function";

        private Dictionary<string, string> CreateHeaders(string accessToken) =>
            SupabaseCoreHelper.BuildApiHeaders(_publishableKey, accessToken);

        private static string FormatHttpError(SupabaseHttpResponse response, string fallback)
        {
            if (response == null)
                return "http_response_null";

            // Supabase Edge Function은 보통 JSON body에 더 자세한 오류를 담습니다.
            var body = response.Body;
            var err = response.ErrorMessage;

            if (string.IsNullOrWhiteSpace(body))
                body = err;

            if (string.IsNullOrWhiteSpace(body))
                body = fallback;

            const int maxLen = 2000;
            body = body.Trim();
            if (body.Length > maxLen)
                body = body.Substring(0, maxLen) + "...(truncated)";

            if (string.IsNullOrWhiteSpace(err) || string.Equals(err, body, StringComparison.Ordinal))
                return $"http_{response.StatusCode}:{body}";

            err = err.Trim();
            if (err.Length > 800)
                err = err.Substring(0, 800) + "...";

            return $"http_{response.StatusCode}:body={body}|error={err}";
        }
    }

    /// <summary>서버가 저장 데이터를 바꾸는 요청(커스텀 함수·우편 받기)의 응답에서, 처리됐는지를 가르는 부분.</summary>
    internal interface IServerAddReply
    {
        /// <summary>성공이면 null.</summary>
        string ErrorCode { get; }

        /// <summary>처리됐는지 알 수 없는 답이면 true. 같은 번호로 다시 물어야 합니다.</summary>
        bool Unsure { get; }

        /// <summary><see cref="Unsure"/> 중에서 처리하는 쪽이 답한 것이 아니라 통신이나 서버가 막힌 것이면 true.</summary>
        bool Unreachable { get; }

        /// <summary>응답 자체를 못 받았으면(통신 끊김) true.</summary>
        bool NoAnswer { get; }
    }

    /// <summary>커스텀 함수의 응답. <see cref="ErrorCode"/>가 null이면 성공입니다.</summary>
    internal sealed class GameFunctionReply : IServerAddReply
    {
        public string ErrorCode { get; private set; }

        /// <summary>함수가 거절한 이유. 거절이 아니면 null.</summary>
        public string RejectReason { get; private set; }

        public bool Unsure { get; private set; }

        public bool Unreachable { get; private set; }

        public bool NoAnswer { get; private set; }

        /// <summary>함수가 돌려준 값.</summary>
        public JToken Result { get; private set; }

        /// <summary>서버가 저장 데이터에 더하고(음수면 뺀) 값.</summary>
        public IReadOnlyList<MailItemPayload> Granted { get; private set; } = Array.Empty<MailItemPayload>();

        public static GameFunctionReply Fail(string errorCode, string rejectReason = null) =>
            new GameFunctionReply { ErrorCode = errorCode, RejectReason = rejectReason };

        public static GameFunctionReply Unknown(bool unreachable) =>
            new GameFunctionReply { ErrorCode = SupabaseErrorCode.NetworkError, Unsure = true, Unreachable = unreachable };

        public static GameFunctionReply From(SupabaseHttpResponse response)
        {
            if (response == null || response.StatusCode == 0)
                return new GameFunctionReply { ErrorCode = SupabaseErrorCode.NetworkError, Unsure = true, Unreachable = true, NoAnswer = true };
            if (response.IsRequestLimited || response.IsDuplicateLogin || response.IsMaintenance || response.IsUpdateRequired)
                return Fail(response.ErrorMessage);

            var body = Parse(response.Body);
            switch (response.StatusCode)
            {
                case 400: return Fail(SupabaseErrorCode.FunctionInputInvalid);
                case 401: return Fail(SupabaseErrorCode.NotAuthenticated);
                case 404: return Fail(SupabaseErrorCode.FunctionUnavailable);
                case 409: // 같은 번호의 앞선 호출이 아직 돌고 있다.
                case 546: // 코드가 서버를 멈추게 해 Supabase 가 끊었다. 서버는 10초 뒤 같은 번호를 다시 돌린다.
                    return Unknown(unreachable: false);
                case 413: return Fail(SupabaseErrorCode.FunctionInputTooLarge);
            }
            // 여기까지 와서 우리 응답이 아니면 처리됐는지 알 수 없다.
            if (!response.IsSuccess || body?["ok"]?.Type != JTokenType.Boolean)
                return Unknown(unreachable: true);

            if (!body.Value<bool>("ok"))
            {
                var reason = body["reason"]?.Type == JTokenType.String ? body.Value<string>("reason") : null;
                return body["rejected"]?.Type == JTokenType.Boolean && body.Value<bool>("rejected")
                    ? Fail(RejectCode(reason, body["detail"]?.Type == JTokenType.String ? body.Value<string>("detail") : null), reason)
                    : Fail(SupabaseErrorCode.FunctionFailed);
            }

            var granted = new List<MailItemPayload>();
            if (body["granted"] is JArray lines)
            {
                foreach (var line in lines)
                    granted.Add(new MailItemPayload { Key = line.Value<string>("key"), Count = line.Value<int>("count"), GrantedByServer = true });
            }
            return new GameFunctionReply { Result = body["result"], Granted = granted };
        }

        private static string RejectCode(string reason, string detail)
        {
            switch (reason)
            {
                case "limit_reached": return SupabaseErrorCode.FunctionLimitReached + ":" + detail;
                case "not_enough": return SupabaseErrorCode.FunctionNotEnough + ":" + detail;
                case SupabaseErrorCode.PlayerNotFound:
                case SupabaseErrorCode.PlayerBlocked:
                case SupabaseErrorCode.BlockedByPlayer:
                case SupabaseErrorCode.MailSendLimited:
                case SupabaseErrorCode.UserSaveNotReady:
                    return reason;
                default: return SupabaseErrorCode.FunctionRejected + ":" + reason;
            }
        }

        // 날짜처럼 생긴 글자를 날짜로 바꾸지 않는다 — 함수가 돌려준 글자를 게임이 그대로 받아야 한다. 깊이 제한(기본 64)도 없앤다 —
        // 깊은 값을 못 읽으면 이미 처리된 호출을 모르는 것으로 본다.
        private static JObject Parse(string body)
        {
            if (string.IsNullOrWhiteSpace(body))
                return null;
            try
            {
                using var reader = new JsonTextReader(new StringReader(body)) { DateParseHandling = DateParseHandling.None, MaxDepth = null };
                return JToken.ReadFrom(reader) as JObject;
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// 익명 객체(<c>new { to = id }</c>)를 막습니다. 유니티 빌드가 그 타입의 속성을 지워 기기에서만 빈 값(<c>{}</c>)으로 나가므로,
    /// 에디터에서 바로 알 수 있게 실패시킵니다.
    /// </summary>
    internal sealed class NoAnonymousObjects : JsonConverter
    {
        public override bool CanRead => false;

        public override bool CanConvert(Type objectType) => objectType.Name.StartsWith("<>f__AnonymousType", StringComparison.Ordinal);

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer) =>
            throw new JsonSerializationException("익명 객체(new { ... })는 기기에서 빈 값으로 나갑니다. 클래스나 Dictionary<string, object> 로 넘기세요.");

        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer) =>
            throw new NotSupportedException();
    }

    [Serializable]
    public sealed class SupabaseFunctionResponse
    {
        public long StatusCode;
        public string Body;
    }
}

