using System.Collections.Generic;
using System.Threading.Tasks;
using TrueBase.Core.Common;

namespace TrueBase.Unity
{
    /// <summary>
    /// <see cref="StaticUserSave{TRow}"/>의 조작 API를 Row 타입과 무관하게 노출하는 내부 인터페이스입니다.
    /// <para>
    /// <c>Supabase</c> 파사드는 제네릭이 아니므로 <c>StaticUserSave&lt;TRow&gt;</c>를 직접 참조할 수 없습니다.
    /// 서브클래스는 프로젝트 전체에서 하나뿐이므로, 생성자에서 자신을 <c>SupabaseSDK._userSave</c>에 등록해
    /// 파사드가 이 인터페이스로 위임합니다. 덕분에 게임은 생성된 클래스가 아니라 <c>Supabase.*</c>로 세이브를 다루고,
    /// 생성 파일은 DB 컬럼이 바뀔 때만 다시 만들면 됩니다.
    /// </para>
    /// </summary>
    internal interface IUserSaveOperations
    {
        Task<SupabaseLoadResult> LoadAsync(bool includeUpdatedAt);
        Task<SupabaseSaveResult> SaveNowAsync(int timeoutMs);
        SupabaseResult RequestSave();
        Task<SupabaseResult> DeleteAsync();
        Task<SupabaseResult> CopyFromAsync(string playerId);

        /// <summary>
        /// 서버가 세이브 칸에 직접 더하거나 빼는 요청(우편 받기·커스텀 함수)을 보내기 직전에 부릅니다. 나가 있거나 차례를 기다리는 저장과 읽는 중인 로드가 끝나기를 기다리고,
        /// <see cref="EndServerAdd"/>까지 새 저장과 로드를 세워 둡니다 — 그사이 저장이 나가면 서버가 바꾼 값을 옛 값으로 덮고, 로드가 끼면
        /// 읽은 값에 그 변경이 들었는지 알 수 없어 두 번 더하거나 빠뜨립니다.
        /// </summary>
        /// <returns><see cref="EndServerAdd"/>에 넘길 계정. 기다려도 저장·로드가 안 끝났거나 계정이 바뀌었으면 null이고, 이때는 요청을 보내지 않습니다.</returns>
        Task<string> BeginServerAddAsync();

        /// <summary>세워 둔 저장과 로드를 다시 보냅니다. 서버가 바꾼 값은 그 전에 <see cref="ApplyServerAdd"/>로 맞춥니다.</summary>
        void EndServerAdd(string accountId);

        /// <summary>
        /// 기다리던 로드와 읽는 중인 로드가 끝나기를 기다립니다. 게임이 준 보상처럼 아직 저장되지 않은 값을 넣기 직전에 부릅니다 —
        /// 먼저 넣으면 뒤따라 끝나는 로드가 서버 값으로 덮어 사라집니다.
        /// </summary>
        Task WaitForLoadsAsync();

        /// <summary>
        /// 서버가 이미 더하거나 뺀 값을 로컬 세이브에 맞춥니다. <paramref name="key"/>는 숫자 칸 이름 또는 리스트·딕셔너리 원소(<c>칸[번호]</c>·<c>칸.키</c>)입니다.
        /// </summary>
        /// <returns>로컬에 맞출 칸·원소를 찾지 못하면 false. 로드 전이면 다음 로드가 서버 값을 가져오므로 true.</returns>
        bool ApplyServerAdd(string key, long amount);

        /// <summary>우편 받기에 실어 보내는 원소 표(<c>DataSchema.GetElementGrantSpec</c>). 서버는 이 표에 맞는 원소에만 지급합니다.</summary>
        IReadOnlyDictionary<string, object> ElementGrantSpec { get; }
    }
}
