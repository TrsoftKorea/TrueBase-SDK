using System;
using System.Threading;
using System.Threading.Tasks;

namespace TrueBase.Editor.IosBuild
{
    /// <summary>
    /// <c>TrueSoft &gt; Supabase &gt; iOS 빌드</c>의 첫 단계(Xcode 프로젝트 만들기)를 프로젝트가 직접 맡을 때 구현합니다.
    /// 에디터 어셈블리에 구현 클래스 하나를 두면 SDK 가 찾아 씁니다(매개변수 없는 생성자 필요).
    /// 없으면 SDK 가 지금 에디터에서 바로 iOS 빌드를 만듭니다.
    /// </summary>
    public interface IIosXcodeBuilder
    {
        /// <summary>
        /// Xcode 프로젝트 폴더를 만들고 그 경로를 돌려줍니다. 메인 스레드에서 불립니다.
        /// 실패는 예외로 알립니다 — 예외 메시지가 빌드 창에 그대로 보입니다.
        /// 폴더 이름이 그대로 맥 작업 폴더 아래 이름이 되고 받을 때마다 덮어씁니다. 영문·숫자·<c>._-</c> 로 쓰고
        /// <c>_xcode</c> 로 끝내며, 같은 맥을 쓰는 게임끼리 겹치지 않게 합니다.
        /// </summary>
        Task<string> BuildAsync(IosXcodeBuildContext context);
    }

    /// <summary>Xcode 만들기 단계가 받는 값과 진행 알림 통로.</summary>
    public sealed class IosXcodeBuildContext
    {
        private readonly Action<string, float> _report;

        internal IosXcodeBuildContext(string outputFolder, CancellationToken cancel, Action<string, float> report)
        {
            OutputFolder = outputFolder;
            Cancel = cancel;
            _report = report;
        }

        /// <summary>
        /// SDK 가 권하는 결과 폴더(<c>&lt;프로젝트&gt;/Builds/iOS/&lt;프로젝트 폴더 이름&gt;_xcode</c>, 영문·숫자·<c>._-</c> 밖의 글자는 <c>_</c>).
        /// 다른 곳에 만들어도 됩니다.
        /// </summary>
        public string OutputFolder { get; }

        /// <summary>사용자가 취소를 누르면 켜집니다. 띄운 프로세스를 끄고 <see cref="OperationCanceledException"/> 을 던집니다.</summary>
        public CancellationToken Cancel { get; }

        /// <summary>진행 상황을 창과 로그에 남깁니다. 어느 스레드에서 불러도 됩니다. <paramref name="progress"/> 는 0~1, 모르면 음수.</summary>
        public void Report(string message, float progress = -1f) => _report?.Invoke(message, progress);
    }
}
