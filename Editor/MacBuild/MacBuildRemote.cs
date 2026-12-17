using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TrueBase.Unity;
using UnityEngine;
using UnityEngine.Networking;

namespace TrueBase.Editor.MacBuild
{
    /// <summary>
    /// 맥 접속 값을 운영 콘솔에서 받는다. 맥 하나를 모든 게임이 같이 써서 게임 서버가 아니라 트루베이스 저장소에 한 벌만 있다.
    /// 게임 서버에서 발급한 생성기 토큰을 보내면 저장소가 그 게임 서버에 물어 확인한 뒤 돌려준다.
    /// </summary>
    internal static class MacBuildRemote
    {
        internal static string HubUrl = "https://base.truesoft.kr/hub";

        private const int TimeoutSeconds = 20;

        // 받은 값으로 ssh 를 실행한다. 저장소도 같은 검사를 하지만 "-" 로 시작하는 값 등이 ssh 옵션으로 읽히지 않게 여기서도 막는다.
        private static readonly Regex HostRule = new Regex(@"\A[A-Za-z0-9]([A-Za-z0-9.-]*[A-Za-z0-9])?\z");
        private static readonly Regex UserRule = new Regex(@"\A[A-Za-z0-9_][A-Za-z0-9._-]*\z");
        private static readonly Regex CommandRule = new Regex(@"\A(~/|/)[A-Za-z0-9._/~ -]+\z");

        public static SupabaseSettings Settings => Resources.Load<SupabaseSettings>("SupabaseSettings");

        public static bool HasToken => !string.IsNullOrWhiteSpace(GeneratorEditorCommon.GetGeneratorToken());

        /// <summary>콘솔 값을 받아 이 PC 에 저장한다. 성공하면 null, 실패하면 창에 보일 까닭.</summary>
        public static async Task<string> RefreshAsync()
        {
            var settings = Settings;
            if (settings == null || string.IsNullOrWhiteSpace(settings.projectUrl))
                return "SupabaseSettings 에 프로젝트 URL 을 넣으세요.";
            if (!HasToken)
                return "생성기 토큰을 넣으면 맥 연결 값을 저절로 받습니다.";

            var body = JsonConvert.SerializeObject(new Dictionary<string, object>
            {
                ["action"] = "macBuild.forEditor",
                ["params"] = new Dictionary<string, object> { ["projectUrl"] = PostgrestOpenApiUserSaveClass.NormalizeProjectUrl(settings.projectUrl) },
            });

            using var request = new UnityWebRequest(HubUrl, "POST")
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)),
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = TimeoutSeconds,
            };
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", "Bearer " + PostgrestOpenApiUserSaveClass.NormalizeApiKey(GeneratorEditorCommon.GetGeneratorToken()));

            var operation = request.SendWebRequest();
            while (!operation.isDone)
                await Task.Delay(50);

            JObject reply = null;
            try
            {
                reply = JObject.Parse(request.downloadHandler.text ?? "");
            }
            catch (JsonException)
            {
                // 아래에서 연결 오류로 알린다.
            }

            if (reply == null || reply.Value<bool?>("ok") != true)
            {
                if (request.responseCode == 401)
                    return "생성기 토큰이 만료됐거나 이 게임의 토큰이 아닙니다. 운영 콘솔 설정 › 서비스 연결 › Supabase 에서 새로 발급해 넣으세요.";
                var error = reply?.Value<string>("error");
                return "운영 콘솔에서 맥 연결 값을 받지 못했습니다. " + (string.IsNullOrWhiteSpace(error) ? $"{request.error} (HTTP {request.responseCode})" : error);
            }

            if (!(reply["data"] is JObject data))
                return "운영 콘솔에 맥 연결 값이 없습니다. 마스터가 「트루베이스 설정」에서 넣으세요.";

            var host = data.Value<string>("host") ?? "";
            var user = data.Value<string>("user") ?? "";
            var command = data.Value<string>("command") ?? "";
            if (!HostRule.IsMatch(host) || !UserRule.IsMatch(user) || !CommandRule.IsMatch(command))
                return "운영 콘솔의 맥 연결 값에 쓸 수 없는 글자가 있습니다. 「트루베이스 설정」에서 고치세요.";

            MacBuildSettings.Host = host;
            MacBuildSettings.User = user;
            MacBuildSettings.RemoteCommand = command;
            return null;
        }
    }
}
