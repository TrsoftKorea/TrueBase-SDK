using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;

namespace TrueBase.Editor.IosBuild
{
    /// <summary>프로젝트가 Xcode 만들기 단계를 두지 않았을 때 — 지금 에디터에서 바로 만든다(그동안 에디터가 멈춘다).</summary>
    internal sealed class DefaultXcodeBuilder : IIosXcodeBuilder
    {
        /// <summary>시작 전에 막을 이유. 없으면 null.</summary>
        public static string BlockReason()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.iOS, BuildTarget.iOS))
                return "이 에디터에 iOS 빌드 모듈이 없습니다. Unity Hub 에서 iOS Build Support 를 설치하세요.";
            // 다른 대상인 채 iOS 로 빌드하면 이미 불러온 에디터 코드의 #if UNITY_IOS 후처리(애플 로그인·푸시 권한 등)가 빠진다.
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.iOS)
                return "빌드 대상을 iOS 로 바꾼 뒤 누르세요. File › Build Settings 에서 바꿉니다.";
            return null;
        }

        public Task<string> BuildAsync(IosXcodeBuildContext context)
        {
            var blocked = BlockReason();
            if (blocked != null)
                throw new IosBuildException(blocked);

            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0)
                throw new IosBuildException("빌드 설정에 켜 둔 씬이 없습니다.");

            // 빌드는 디스크의 씬을 쓴다.
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                throw new OperationCanceledException();

            context.Report("이 에디터에서 Xcode 프로젝트를 만듭니다.");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = context.OutputFolder,
                target = BuildTarget.iOS,
                targetGroup = BuildTargetGroup.iOS,
                options = BuildOptions.None,
            });

            if (report.summary.result == BuildResult.Cancelled)
                throw new OperationCanceledException();
            if (report.summary.result != BuildResult.Succeeded)
                throw new IosBuildException($"Xcode 프로젝트를 만들지 못했습니다({report.summary.result}). 콘솔의 빌드 오류를 보세요.");
            return Task.FromResult(context.OutputFolder);
        }
    }
}
