namespace TrueBase.Core.Auth
{
    /// <summary>
    /// 세션을 설정할 때의 출처(새 로그인 vs 복원·갱신).
    /// </summary>
    public enum SupabaseSessionChangeKind
    {
        /// <summary>새 로그인(익명·구글 등). 서버에 새 <c>session_token</c>을 등록합니다.</summary>
        NewSignIn,

        /// <summary>저장된 refresh로 복원하거나 토큰 갱신. 로그인하지 않은 상태에서 복원하면 새 로그인처럼 새 <c>session_token</c>을 등록하고, 쓰던 계정의 갱신이면 서버 토큰과 맞춰 보기만 합니다.</summary>
        RestoredOrRefreshed
    }
}
