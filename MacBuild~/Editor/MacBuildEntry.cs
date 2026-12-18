using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace TrueBase.Editor.MacBuild
{
    /// <summary>
    /// 맥 빌드 명령(build.sh)이 게임마다 따로 정하지 않았을 때 부르는 기본 빌드 함수. 창 없이 돈다.
    /// <code>
    /// Unity -batchmode -quit -projectPath &lt;게임&gt; -buildTarget iOS -executeMethod TrueBase.Editor.MacBuild.MacBuildEntry.Ios -output &lt;Xcode 폴더&gt;
    /// Unity -batchmode -quit -projectPath &lt;게임&gt; -buildTarget Android -executeMethod TrueBase.Editor.MacBuild.MacBuildEntry.Android
    ///       -output &lt;파일&gt; -format aab|apk -versionCode N -signing &lt;서명 JSON&gt;
    /// </code>
    /// 서명 JSON 은 {"keystorePass","aliasPass","keystorePath"(선택)}. 값은 빌드하는 동안만 넣고 끝나면 되돌리며 어디에도 찍지 않는다.
    /// 끝나는 코드: 0 성공, 1 실패, 2 서명 파일 없음. 빌드할 장면은 Build Settings 에 켜 둔 것.
    /// 게임만의 준비(에셋 목록 갱신·스토어 전환 등)가 필요하면 게임이 자기 함수를 만들어 맥의 build.conf 에 적는다.
    /// </summary>
    public static class MacBuildEntry
    {
        private const string Tag = "[MacBuild]";

        [Serializable]
        private class Signing
        {
            public string keystorePass;
            public string aliasPass;
            public string keystorePath;
        }

        public static void Ios() => Exit(RunIos());

        public static void Android() => Exit(RunAndroid());

        private static void Exit(int code)
        {
            if (Application.isBatchMode)
                EditorApplication.Exit(code);
        }

        private static int RunIos()
        {
            var output = Arg("-output");
            if (string.IsNullOrEmpty(output))
            {
                Debug.LogError($"{Tag} -output(Xcode 폴더)이 없습니다.");
                return 1;
            }
            Directory.CreateDirectory(output);
            return Build(BuildTarget.iOS, BuildTargetGroup.iOS, output, BuildOptions.None);
        }

        private static int RunAndroid()
        {
            var output = Arg("-output");
            if (string.IsNullOrEmpty(output))
            {
                Debug.LogError($"{Tag} -output(결과 파일)이 없습니다.");
                return 1;
            }
            if (!TryReadSigning(Arg("-signing"), out var signing))
                return 2;

            var bundle = string.Equals(Arg("-format"), "aab", StringComparison.OrdinalIgnoreCase)
                         || output.EndsWith(".aab", StringComparison.OrdinalIgnoreCase);
            var versionCode = 0;
            if (Arg("-versionCode") is string codeArg && (!int.TryParse(codeArg, out versionCode) || versionCode <= 0))
            {
                Debug.LogError($"{Tag} -versionCode 는 1 이상 정수여야 합니다({codeArg}).");
                return 1;
            }
            if (!string.IsNullOrEmpty(Arg("-store")) && !string.Equals(Arg("-store"), "google", StringComparison.OrdinalIgnoreCase))
                Debug.LogWarning($"{Tag} 스토어 전환은 기본 빌드 함수가 하지 않습니다 — 지금 설정 그대로 빌드합니다({Arg("-store")}).");

            var prevCustom = PlayerSettings.Android.useCustomKeystore;
            var prevKeystore = PlayerSettings.Android.keystoreName;
            var prevKeystorePass = PlayerSettings.Android.keystorePass;
            var prevAliasPass = PlayerSettings.Android.keyaliasPass;
            var prevBundle = EditorUserBuildSettings.buildAppBundle;
            var prevVersionCode = PlayerSettings.Android.bundleVersionCode;
            try
            {
                if (!string.IsNullOrEmpty(signing.keystorePath))
                    PlayerSettings.Android.keystoreName = signing.keystorePath;
                if (string.IsNullOrEmpty(PlayerSettings.Android.keystoreName) || !File.Exists(PlayerSettings.Android.keystoreName))
                {
                    Debug.LogError($"{Tag} 키스토어 파일을 찾지 못했습니다 — 서명 JSON 의 keystorePath 에 맥의 파일 경로를 적으세요.");
                    return 2;
                }
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystorePass = signing.keystorePass;
                PlayerSettings.Android.keyaliasPass = signing.aliasPass;
                EditorUserBuildSettings.buildAppBundle = bundle;
                if (versionCode > 0)
                    PlayerSettings.Android.bundleVersionCode = versionCode;
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)) ?? ".");
                return Build(BuildTarget.Android, BuildTargetGroup.Android, output, BuildOptions.None);
            }
            finally
            {
                PlayerSettings.Android.useCustomKeystore = prevCustom;
                PlayerSettings.Android.keystoreName = prevKeystore;
                PlayerSettings.Android.keystorePass = prevKeystorePass;
                PlayerSettings.Android.keyaliasPass = prevAliasPass;
                EditorUserBuildSettings.buildAppBundle = prevBundle;
                PlayerSettings.Android.bundleVersionCode = prevVersionCode;
            }
        }

        private static int Build(BuildTarget target, BuildTargetGroup group, string output, BuildOptions options)
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0)
            {
                Debug.LogError($"{Tag} Build Settings 에 켜 둔 장면이 없습니다.");
                return 1;
            }
            Debug.Log($"{Tag} 시작 target={target} out={output} version={PlayerSettings.bundleVersion} scenes={scenes.Length}");
            var started = DateTime.Now;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = target,
                targetGroup = group,
                options = options,
            });
            var s = report.summary;
            Debug.Log($"{Tag} 끝 result={s.result} errors={s.totalErrors} size={s.totalSize} wall={DateTime.Now - started}");
            return s.result == BuildResult.Succeeded ? 0 : 1;
        }

        private static bool TryReadSigning(string path, out Signing signing)
        {
            signing = null;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                Debug.LogError($"{Tag} 서명 파일이 없습니다({path}). 맥에 만들어 두세요.");
                return false;
            }
            try
            {
                // ReadAllText 는 BOM 을 걷어 낸다.
                signing = JsonUtility.FromJson<Signing>(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                Debug.LogError($"{Tag} 서명 파일을 읽지 못했습니다: {e.GetType().Name}");
                return false;
            }
            if (signing != null && !string.IsNullOrEmpty(signing.keystorePass) && !string.IsNullOrEmpty(signing.aliasPass))
                return true;
            Debug.LogError($"{Tag} 서명 파일에 keystorePass·aliasPass 가 없습니다.");
            return false;
        }

        private static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
