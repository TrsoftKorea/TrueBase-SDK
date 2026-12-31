using System;
using System.Threading.Tasks;
using TrueBase.Core.Common;
using TrueBase.Core.Data;

namespace TrueBase.Unity
{
    /// <summary>
    /// 서버가 저장 데이터를 바꾸는 요청(커스텀 함수·우편 받기)을 보내고, 처리됐는지 모르는 답을 가려냅니다.
    /// 부르는 쪽은 요청마다 번호를 하나 만들어 다시 보낼 때도 같은 번호를 쓰고, <see cref="IUserSaveOperations.BeginServerAddAsync"/>로 저장과 로드를 세워 둡니다.
    /// </summary>
    internal static class ServerAddCall
    {
        // 서버는 답 없이 끊긴 커스텀 함수를 10초 뒤에 다시 돌린다 — 그때까지 같은 번호로 묻는다(합쳐 15초쯤).
        private static readonly double[] AskAgainSeconds = { 0.5, 1, 2, 3, 4, 5 };
        // 통신이 안 되면 이만큼만 해 보고 게임에 알린다.
        private const int UnreachableTries = 3;
        // 답을 못 받은 요청을 뒤에서 확인하는 간격(초). 마지막 값을 되풀이한다.
        private static readonly double[] SettleSeconds = { 1, 2, 3, 5 };
        // 서버와 통신은 되는데 확인만 안 될 때 이만큼 하고 그만둔다 — 더 막아 두면 저장이 영영 안 나간다.
        private const int SettleTries = 10;

        /// <summary>
        /// 답을 알 때까지 같은 요청을 다시 보냅니다. 한 번이라도 모르는 답이 있었으면, 뒤에 온 로그인·요청 제한·점검 거절은 「처리되지 않았다」는 뜻이
        /// 아니므로 모르는 것으로 돌려줍니다.
        /// </summary>
        /// <param name="accountId">요청한 계정. 기다리는 사이 바뀌었으면 보내지 않습니다.</param>
        public static async Task<T> AskAsync<T>(string accountId, Func<string, Task<T>> send, Func<string, T> fail, Func<T> unknown)
            where T : class, IServerAddReply
        {
            var unsure = false;
            var unreachable = 0;
            for (var i = 0; ; i++)
            {
                var (token, error) = await TokenOfAsync(accountId);
                var reply = error != null ? fail(error) : await send(token);
                if (!reply.Unsure)
                    return unsure && LeavesUnsure(reply) ? unknown() : reply;

                unsure = true;
                if (reply.Unreachable) unreachable++;
                if (i >= AskAgainSeconds.Length || unreachable >= UnreachableTries)
                    return reply;
                await Task.Delay(TimeSpan.FromSeconds(AskAgainSeconds[i]));
            }
        }

        /// <summary>
        /// 답을 못 받은 요청이 어떻게 됐는지 알 때까지 뒤에서 묻습니다. 통신이 안 되는 동안은 저장도 어차피 실패하므로 계속 기다립니다.
        /// </summary>
        /// <param name="what">끝내 모를 때 로그에 적을 이름.</param>
        /// <returns>알아낸 답. 로그아웃했거나 끝내 모르면 null.</returns>
        public static async Task<T> SettleAsync<T>(string accountId, string what, Func<string, Task<T>> send)
            where T : class, IServerAddReply
        {
            for (int i = 0, answered = 0; answered < SettleTries; i++)
            {
                await Task.Delay(TimeSpan.FromSeconds(SettleSeconds[Math.Min(i, SettleSeconds.Length - 1)]));

                var (token, error) = await TokenOfAsync(accountId);
                // 로그아웃했으면 게임 안 값도 비워졌다 — 다음 로드가 서버 값을 가져온다.
                if (error == SupabaseErrorCode.NotSignedIn) return null;
                if (error != null) continue;

                var reply = await send(token);
                if (!reply.Unsure && !LeavesUnsure(reply)) return reply;
                // 요청 제한은 때가 되면 풀린다 — 확인한 것으로 세면 풀리기 전에 포기한다.
                if (!reply.NoAnswer && reply.ErrorCode != SupabaseErrorCode.RequestLimited) answered++;
            }
            UnityEngine.Debug.LogError($"[Supabase.UserData] {what} 요청이 처리됐는지 확인하지 못했습니다. 플레이어 데이터를 다시 로드하면 서버 값에 맞춰집니다.");
            return null;
        }

        // 처리하는 곳까지 가지 못하고 앞에서 거절된 답 — 앞서 보낸 같은 번호가 처리됐는지는 말해 주지 않는다.
        private static bool LeavesUnsure(IServerAddReply reply) =>
            reply.ErrorCode == SupabaseErrorCode.NotAuthenticated || reply.ErrorCode == SupabaseErrorCode.NotSignedIn
            || reply.ErrorCode == SupabaseErrorCode.DuplicateLogin || reply.ErrorCode == SupabaseErrorCode.RequestLimited
            || reply.ErrorCode == SupabaseErrorCode.Maintenance || reply.ErrorCode == SupabaseErrorCode.UpdateRequired
            || reply.ErrorCode == SupabaseErrorCode.NetworkError;

        // 기다리는 사이 토큰이 갱신되거나 끝날 수 있어 보낼 때마다 새로 읽는다.
        private static async Task<(string Token, string Error)> TokenOfAsync(string accountId)
        {
            var gate = await SupabaseSDK.RefreshIfNearExpiryAsync();
            if (gate != null)
                return (null, gate);
            var token = SupabaseSDK.Session?.AccessToken;
            return string.IsNullOrWhiteSpace(token) || accountId == null || accountId != SupabaseSDK.CurrentAccountId
                ? (null, SupabaseErrorCode.NotSignedIn)
                : (token, null);
        }
    }
}
