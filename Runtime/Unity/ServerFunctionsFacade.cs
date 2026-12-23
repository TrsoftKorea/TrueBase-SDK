using System;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using TrueBase.Core.Auth;
using TrueBase.Core.Common;
using TrueBase.Core.Data;

namespace TrueBase.Unity
{
    /// <summary>
    /// Edge Function 호출 퍼사드.
    /// requireAuth=true면 현재 세션(access_token)이 필요합니다.
    /// </summary>
    internal sealed class ServerFunctionsFacade
    {
        private readonly SupabaseEdgeFunctionsService _functionsService;
        private readonly Func<SupabaseSession> _sessionGetter;

        public ServerFunctionsFacade(SupabaseEdgeFunctionsService functionsService, Func<SupabaseSession> sessionGetter = null)
        {
            _functionsService = functionsService ?? throw new ArgumentNullException(nameof(functionsService));
            _sessionGetter = sessionGetter;
        }

        public async Task<SupabaseResult<SupabaseFunctionResponse>> InvokeRawAsync(
            string functionName,
            object requestBody = null,
            bool requireAuth = true)
        {
            var gate = requireAuth ? await SupabaseSDK.RefreshIfNearExpiryAsync() : null;
            if (gate != null)
                return SupabaseResult<SupabaseFunctionResponse>.Fail(gate);

            var accessToken = ResolveAccessToken(requireAuth, out var errorCode);
            if (errorCode != null)
                return SupabaseResult<SupabaseFunctionResponse>.Fail(errorCode);

            return await _functionsService.InvokeRawAsync(functionName, accessToken, requestBody);
        }

        public async Task<SupabaseResult<TResponse>> InvokeAsync<TResponse>(
            string functionName,
            object requestBody = null,
            bool requireAuth = true)
        {
            // 결제 확인처럼 결제 창에서 돌아온 직후 부르는 호출이 많다 — 그사이 끝난 토큰을 보내지 않게 먼저 갱신한다.
            var gate = requireAuth ? await SupabaseSDK.RefreshIfNearExpiryAsync() : null;
            if (gate != null)
                return SupabaseResult<TResponse>.Fail(gate);

            var accessToken = ResolveAccessToken(requireAuth, out var errorCode);
            if (errorCode != null)
                return SupabaseResult<TResponse>.Fail(errorCode);

            return await _functionsService.InvokeAsync<TResponse>(functionName, accessToken, requestBody);
        }

        public Task<SupabaseResult<TResponse>> InvokeAsSessionAsync<TResponse>(
            SupabaseSession session,
            string functionName,
            object requestBody = null)
        {
            if (session == null || string.IsNullOrWhiteSpace(session.AccessToken))
                return Task.FromResult(SupabaseResult<TResponse>.Fail("auth_not_signed_in"));

            return _functionsService.InvokeAsync<TResponse>(functionName, session.AccessToken, requestBody);
        }

        private readonly System.Threading.SemaphoreSlim _gameFunctionTurn = new System.Threading.SemaphoreSlim(1, 1);

        /// <summary>
        /// 커스텀 함수를 부르고, 서버가 저장 데이터에 더하고 뺀 값을 게임 안 값에 맞춥니다. 밀린 저장을 먼저 보내며, 그 저장이 실패하면
        /// 부르지 않습니다 — 서버가 옛 재화로 계산합니다. 여러 번 겹쳐 부르면 하나씩 차례로 보냅니다.
        /// </summary>
        /// <param name="accountId">부르는 계정. 저장하는 사이 바뀌었으면 부르지 않습니다.</param>
        public async Task<GameFunctionReply> CallGameFunctionAsync(string accountId, string name, JToken input)
        {
            await _gameFunctionTurn.WaitAsync();
            try { return await CallInTurnAsync(accountId, name, input); }
            finally { _gameFunctionTurn.Release(); }
        }

        private async Task<GameFunctionReply> CallInTurnAsync(string accountId, string name, JToken input)
        {
            var save = SupabaseSDK._userSave;
            string held = null;
            if (save != null)
            {
                var saved = await save.SaveNowAsync(5000);
                // 아직 로드하지 않은 게임은 밀린 저장도 없다.
                if (!saved.IsSaved && saved.Reason != SupabaseReason.UserSaveNotReady)
                    return GameFunctionReply.Fail(saved.ErrorCode);
                if (accountId == null || accountId != SupabaseSDK.CurrentAccountId)
                    return GameFunctionReply.Fail(SupabaseErrorCode.NotSignedIn);
                held = await save.BeginServerAddAsync();
                if (held == null)
                    return GameFunctionReply.Fail(SupabaseErrorCode.UserSaveTimeout);
            }

            var settling = false;
            try
            {
                var callId = Guid.NewGuid().ToString();
                var spec = MailboxFacade.ElementSpec(save);
                var reply = await ServerAddCall.AskAsync(accountId,
                    token => _functionsService.CallGameFunctionAsync(token, name, callId, input, spec),
                    error => GameFunctionReply.Fail(error), () => GameFunctionReply.Unknown(unreachable: false));
                if (reply.Unsure && save != null)
                {
                    settling = true;
                    _ = SettleAsync(accountId, name, callId, save, held);
                }
                MailboxFacade.ApplyServerGrants(reply.Granted, save, accountId);
                return reply;
            }
            finally
            {
                if (held != null && !settling)
                    save.EndServerAdd(held);
            }
        }

        // 답을 못 받은 호출이 처리됐는지 뒤에서 확인해 게임 안 값을 맞춘 뒤, 세워 둔 저장과 로드를 푼다. 그냥 풀면 다음 저장이 서버가 바꾼
        // 재화를 옛 값으로 덮는다.
        private async Task SettleAsync(string accountId, string name, string callId, IUserSaveOperations save, string held)
        {
            try
            {
                var reply = await ServerAddCall.SettleAsync(accountId, $"커스텀 함수 '{name}'",
                    token => _functionsService.SettleGameFunctionAsync(token, name, callId));
                MailboxFacade.ApplyServerGrants(reply?.Granted, save, accountId);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogException(e);
            }
            finally
            {
                save.EndServerAdd(held);
            }
        }

        private string ResolveAccessToken(bool requireAuth, out string errorCode)
        {
            errorCode = null;

            if (requireAuth == false)
                return null;

            var session = _sessionGetter?.Invoke();
            if (session == null || string.IsNullOrWhiteSpace(session.AccessToken))
            {
                errorCode = "auth_not_signed_in";
                return null;
            }

            return session.AccessToken;
        }
    }
}

