using TrueBase.Core.Models;

namespace TrueBase.Core.Common
{
    /// <summary>
    /// 커스텀 함수 호출 결과. 함수가 거절했으면 <see cref="SupabaseResult.IsSuccess"/>가 false이고 <see cref="RejectReason"/>에 이유가 있습니다.
    /// </summary>
    public class SupabaseFunctionResult : SupabaseResult
    {
        /// <summary>
        /// 함수가 거절한 이유. 코드의 <c>ctx.fail("not_friend")</c>에 적은 글자가 그대로 옵니다. 횟수 초과·재화 부족처럼 서버가 거절한 것도
        /// 그 이유가 들어갑니다. 거절이 아니면 null.
        /// </summary>
        public string RejectReason { get; }

        protected SupabaseFunctionResult(bool isSuccess, string errorCode, string rejectReason)
            : base(isSuccess, errorCode, null)
        {
            RejectReason = rejectReason;
        }

        internal static SupabaseFunctionResult Success() => new SupabaseFunctionResult(true, null, null);

        internal static SupabaseFunctionResult Fail(string errorCode, string rejectReason = null)
            => new SupabaseFunctionResult(false, errorCode, rejectReason);

        /// <summary><see cref="SupabaseResult.IsSuccess"/>로의 암묵적 변환.</summary>
        public static implicit operator bool(SupabaseFunctionResult r) => r != null && r.IsSuccess;
    }

    /// <summary>값을 돌려주는 커스텀 함수의 호출 결과. 성공이면 <see cref="Data"/>에 함수가 돌려준 값이 있습니다.</summary>
    public sealed class SupabaseFunctionResult<T> : SupabaseFunctionResult
    {
        /// <summary>함수가 돌려준 값. 실패면 <c>default</c>.</summary>
        public T Data { get; }

        private SupabaseFunctionResult(bool isSuccess, T data, string errorCode, string rejectReason)
            : base(isSuccess, errorCode, rejectReason)
        {
            Data = data;
        }

        internal static SupabaseFunctionResult<T> Success(T data) => new SupabaseFunctionResult<T>(true, data, null, null);

        internal static new SupabaseFunctionResult<T> Fail(string errorCode, string rejectReason = null)
            => new SupabaseFunctionResult<T>(false, default, errorCode, rejectReason);

        /// <summary><see cref="SupabaseResult.IsSuccess"/>로의 암묵적 변환.</summary>
        public static implicit operator bool(SupabaseFunctionResult<T> r) => r != null && r.IsSuccess;
    }
}
