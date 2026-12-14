using UnityEditor;

namespace TrueBase.Editor.IosBuild
{
    /// <summary>맥 접속 값. PC 마다 다르므로 EditorPrefs(이 PC 전체, 프로젝트 공통)에 둔다.</summary>
    internal static class IosBuildSettings
    {
        private const string Prefix = "TrueBase.IosBuild.";

        public const string DefaultRemoteRoot = "~/Project";
        public const string DefaultRemoteScript = "~/Project/BuildOut/bin/ios_build.sh";

        public static string Host
        {
            get => EditorPrefs.GetString(Prefix + "Host", "");
            set => EditorPrefs.SetString(Prefix + "Host", (value ?? "").Trim());
        }

        public static string User
        {
            get => EditorPrefs.GetString(Prefix + "User", "");
            set => EditorPrefs.SetString(Prefix + "User", (value ?? "").Trim());
        }

        /// <summary>비우면 ssh 기본 키(~/.ssh/id_ed25519 등)를 쓴다.</summary>
        public static string KeyFile
        {
            get => EditorPrefs.GetString(Prefix + "KeyFile", "");
            set => EditorPrefs.SetString(Prefix + "KeyFile", (value ?? "").Trim());
        }

        public static string RemoteRoot
        {
            get => EditorPrefs.GetString(Prefix + "RemoteRoot", DefaultRemoteRoot);
            set => EditorPrefs.SetString(Prefix + "RemoteRoot", string.IsNullOrWhiteSpace(value) ? DefaultRemoteRoot : value.Trim());
        }

        public static string RemoteScript
        {
            get => EditorPrefs.GetString(Prefix + "RemoteScript", DefaultRemoteScript);
            set => EditorPrefs.SetString(Prefix + "RemoteScript", string.IsNullOrWhiteSpace(value) ? DefaultRemoteScript : value.Trim());
        }

        public static bool Upload
        {
            get => EditorPrefs.GetBool(Prefix + "Upload", true);
            set => EditorPrefs.SetBool(Prefix + "Upload", value);
        }

        public static bool IsConfigured => Host.Length > 0 && User.Length > 0;

        public static string Target => User + "@" + Host;
    }
}
