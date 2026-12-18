using System;
using System.Globalization;
using System.Threading.Tasks;
using TrueBase.Core.Models;
using UnityEngine;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace TrueBase.Unity.Security
{
    /// <summary>
    /// 정품 앱 확인. 기기의 스토어 기능(Android Play Integrity · iOS App Attest)이 만든 증명을 서버(<c>app-verify</c>)에 보낸다.
    /// 판정은 서버가 하고 운영 콘솔 「조작 의심」에만 남는다. 실패해도 게임에는 아무 일도 없다.
    /// </summary>
    /// <remarks>
    /// Android 는 하루 한 번, iOS 는 앱 버전마다 한 번. 애플은 증명 키를 자주 새로 만들지 말라고 하고, 구글은 앱 전체에 하루 호출 한도가 있다.
    /// 개발 빌드(Development Build)와 에디터에서는 하지 않는다.
    /// </remarks>
    internal static class AppIntegrityCheck
    {
        private const string FunctionName = "app-verify";
        private const string DoneKeyPrefix = "TrueBase.AppCheck.";
        // 로그인 직후는 게임이 데이터를 읽느라 바쁘다.
        private const int DelayMilliseconds = 15_000;
        private const int PollMilliseconds = 200;
        private const int TimeoutMilliseconds = 30_000;

        private static bool _running;

        /// <summary>로그인한 뒤 부른다. 기다리지 않아도 된다.</summary>
        /// <param name="functions">서버 함수 호출.</param>
        /// <param name="accountId">지금 계정 ID.</param>
        /// <param name="currentAccountId">보낼 때의 계정 ID. 그사이 계정이 바뀌었으면 보내지 않는다.</param>
        public static async Task RunAsync(ServerFunctionsFacade functions, string accountId, Func<string> currentAccountId)
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            if (_running || functions == null || string.IsNullOrEmpty(accountId) || Debug.isDebugBuild)
                return;
            var mark = DoneMark();
            if (PlayerPrefs.GetString(DoneKeyPrefix + accountId, null) == mark)
                return;

            _running = true;
            try
            {
                await Task.Delay(DelayMilliseconds);
                if (currentAccountId() != accountId) return;

                var start = await functions.InvokeAsync<AppCheckResponse>(FunctionName, new AppCheckRequest { action = "start" });
                // 함수를 아직 올리지 않은 프로젝트거나 확인을 꺼 두었다. 통신 실패가 아니면 오늘은 다시 묻지 않는다.
                if (start == null || !start.IsSuccess || start.Data == null || string.IsNullOrEmpty(start.Data.challenge))
                {
                    if (start != null && start.Reason != TrueBase.Core.Common.SupabaseReason.NetworkError)
                    {
                        PlayerPrefs.SetString(DoneKeyPrefix + accountId, mark);
                        PlayerPrefs.Save();
                    }
                    return;
                }

                var request = await CreateProofAsync(start.Data);
                request.app_version = Application.version;
                if (currentAccountId() != accountId) return;

                var sent = await functions.InvokeAsync<AppCheckResponse>(FunctionName, request);
                // 기기가 증명을 못 만든 때(error)도 보낸 것으로 친다 — 같은 기기는 다시 해도 대개 같다. 내일이나 다음 버전에서 다시 한다.
                if (sent != null && sent.IsSuccess && sent.Data != null && sent.Data.ok)
                {
                    PlayerPrefs.SetString(DoneKeyPrefix + accountId, mark);
                    PlayerPrefs.Save();
                }
            }
            catch (Exception e)
            {
                Debug.Log($"[Supabase.AppCheck] 정품 앱 확인을 건너뜁니다: {e.Message}");
            }
            finally
            {
                _running = false;
            }
#else
            await Task.CompletedTask;
#endif
        }

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        private static string Short(string s) => string.IsNullOrEmpty(s) ? "unknown" : s.Length <= 80 ? s : s.Substring(0, 80);
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
        private static string DoneMark() => DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "|" + Application.version;

        // 라이브러리를 자바 파일로 부르지 않고 이름으로 부른다 — 라이브러리가 빠진 빌드에서 컴파일이 깨지지 않고 확인만 건너뛴다.
        private static async Task<AppCheckRequest> CreateProofAsync(AppCheckResponse start)
        {
            var request = new AppCheckRequest { action = "android" };
            if (!long.TryParse(start.google_project_number, NumberStyles.None, CultureInfo.InvariantCulture, out var projectNumber))
            {
                request.error = "project_number_not_set";
                return request;
            }

            try
            {
                const string Manager = "com.google.android.play.core.integrity.StandardIntegrityManager";
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var context = activity.Call<AndroidJavaObject>("getApplicationContext");
                using var factory = new AndroidJavaClass("com.google.android.play.core.integrity.IntegrityManagerFactory");
                using var manager = factory.CallStatic<AndroidJavaObject>("createStandard", context);

                using var prepareClass = new AndroidJavaClass(Manager + "$PrepareIntegrityTokenRequest");
                using var prepareBuilder = prepareClass.CallStatic<AndroidJavaObject>("builder");
                using var prepareSet = prepareBuilder.Call<AndroidJavaObject>("setCloudProjectNumber", projectNumber);
                using var prepareRequest = prepareSet.Call<AndroidJavaObject>("build");
                using var prepareTask = manager.Call<AndroidJavaObject>("prepareIntegrityToken", prepareRequest);
                request.error = await WaitAsync(prepareTask);
                if (request.error != null) return request;
                using var provider = prepareTask.Call<AndroidJavaObject>("getResult");

                using var tokenClass = new AndroidJavaClass(Manager + "$StandardIntegrityTokenRequest");
                using var tokenBuilder = tokenClass.CallStatic<AndroidJavaObject>("builder");
                using var tokenSet = tokenBuilder.Call<AndroidJavaObject>("setRequestHash", start.challenge);
                using var tokenRequest = tokenSet.Call<AndroidJavaObject>("build");
                using var tokenTask = provider.Call<AndroidJavaObject>("request", tokenRequest);
                request.error = await WaitAsync(tokenTask);
                if (request.error != null) return request;
                using var token = tokenTask.Call<AndroidJavaObject>("getResult");
                request.token = token.Call<string>("token");
            }
            catch (AndroidJavaException e)
            {
                request.error = Short(e.Message);
            }
            return request;
        }

        /// <returns>끝났으면 null, 실패·시간 초과면 이유.</returns>
        private static async Task<string> WaitAsync(AndroidJavaObject task)
        {
            var started = Environment.TickCount;
            while (!task.Call<bool>("isComplete"))
            {
                if (Environment.TickCount - started > TimeoutMilliseconds) return "timeout";
                await Task.Delay(PollMilliseconds);
            }
            if (task.Call<bool>("isSuccessful")) return null;
            using var exception = task.Call<AndroidJavaObject>("getException");
            return Short(exception?.Call<string>("getMessage"));
        }
#elif UNITY_IOS && !UNITY_EDITOR
        private static string DoneMark() => Application.version;

        [DllImport("__Internal")] private static extern void TrueSoftAppAttest_Start(string challenge);
        [DllImport("__Internal")] private static extern int TrueSoftAppAttest_State();
        [DllImport("__Internal")] private static extern string TrueSoftAppAttest_KeyId();
        [DllImport("__Internal")] private static extern string TrueSoftAppAttest_Attestation();
        [DllImport("__Internal")] private static extern string TrueSoftAppAttest_Error();

        private static async Task<AppCheckRequest> CreateProofAsync(AppCheckResponse start)
        {
            var request = new AppCheckRequest { action = "ios" };
            TrueSoftAppAttest_Start(start.challenge);
            var started = Environment.TickCount;
            while (TrueSoftAppAttest_State() == 0)
            {
                if (Environment.TickCount - started > TimeoutMilliseconds)
                {
                    request.error = "timeout";
                    return request;
                }
                await Task.Delay(PollMilliseconds);
            }
            if (TrueSoftAppAttest_State() == 1)
            {
                request.key_id = TrueSoftAppAttest_KeyId();
                request.attestation = TrueSoftAppAttest_Attestation();
            }
            else
            {
                request.error = Short(TrueSoftAppAttest_Error());
            }
            return request;
        }
#endif
    }
}
