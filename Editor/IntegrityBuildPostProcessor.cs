#if UNITY_ANDROID
using System;
using System.IO;
using System.Linq;
using UnityEditor.Android;

namespace TrueBase.Editor
{
    /// <summary>
    /// Android 빌드에 정품 앱 확인(Play Integrity)을 넣는다. EDM(External Dependency Manager)이 있으면 의존성은
    /// IntegrityDependencies.xml 로 EDM 이 넣으므로 여기서는 지우지 말라는 규칙만 더한다.
    /// </summary>
    internal sealed class IntegrityBuildPostProcessor : IPostGenerateGradleAndroidProject
    {
        private const string Dependency = "com.google.android.play:integrity:1.4.0";

        public int callbackOrder => 3;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            // C# 이 이름 글자로만 부르므로 코드 줄이기(Minify)가 안 쓰는 것으로 보고 지우거나 이름을 바꾼다.
            // proguard-user.txt 는 게임이 「Custom Proguard File」을 켰을 때만 빌드에 쓰여 늘 쓰이는 쪽에 적는다.
            var rules = Path.Combine(path, "proguard-unity.txt");
            const string marker = "com.google.android.play.core.integrity";
            if (!File.Exists(rules) || !File.ReadAllText(rules).Contains(marker))
                File.AppendAllText(rules,
                    "\n# TrueSoft Supabase SDK - Play Integrity\n" +
                    "-keep class com.google.android.play.core.integrity.** { *; }\n" +
                    "-keep class com.google.android.gms.tasks.** { *; }\n");

            if (AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetType("GooglePlayServices.PlayServicesResolver") != null)) return;
            var gradle = Path.Combine(path, "build.gradle");
            if (!File.Exists(gradle)) return;
            var text = File.ReadAllText(gradle);
            const string block = "dependencies {";
            var at = text.IndexOf(block, StringComparison.Ordinal);
            if (at < 0 || text.Contains("com.google.android.play:integrity")) return;
            File.WriteAllText(gradle, text.Insert(at + block.Length,
                "\n    // TrueSoft Supabase SDK - Play Integrity\n    implementation '" + Dependency + "'\n"));
        }
    }
}
#elif UNITY_IOS
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace TrueBase.Editor
{
    /// <summary>iOS 빌드에 정품 앱 확인(App Attest)이 쓰는 DeviceCheck 를 링크한다. 권한 파일은 건드리지 않는다.</summary>
    internal static class IntegrityBuildPostProcessor
    {
        [PostProcessBuild(103)]
        public static void OnPostprocessBuild(BuildTarget target, string pathToBuiltProject)
        {
            if (target != BuildTarget.iOS) return;
            var path = PBXProject.GetPBXProjectPath(pathToBuiltProject);
            var project = new PBXProject();
            project.ReadFromFile(path);
            project.AddFrameworkToProject(project.GetUnityFrameworkTargetGuid(), "DeviceCheck.framework", false);
            project.WriteToFile(path);
        }
    }
}
#endif
