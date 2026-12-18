using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace TrueBase.Editor.MacBuild
{
    /// <summary>
    /// 맥에서 빌드 창의 「게임 빌드 설정」. 값은 <c>ProjectSettings/TrueBaseMacBuild.json</c> 에 두고 커밋한다 —
    /// 맥 빌드 명령이 빌드하는 커밋의 이 파일을 읽어, 빈 칸은 기본값(기본 빌드 함수·업로드 키에 등록한 Apple 팀)을 쓴다.
    /// Android 서명은 저장소에 둘 수 없어 맥에 보낸다(<c>~/.truebase/signing/&lt;저장소 이름&gt;.keystore·.json</c>).
    /// </summary>
    internal static class MacBuildProjectSection
    {
        public const string ConfigPath = "ProjectSettings/TrueBaseMacBuild.json";

        private static readonly Regex MethodPattern = new Regex(@"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)+$");
        private static readonly Regex TeamPattern = new Regex(@"^[A-Z0-9]{10}$");
        private static readonly Regex GamePattern = new Regex(@"^[A-Za-z0-9_-][A-Za-z0-9._-]*$");

        [Serializable]
        private class Config
        {
            public string iosMethod = "";
            public string androidMethod = "";
            public string appleTeam = "";
        }

        private static Config _config;
        private static bool _show;
        private static bool _showSigning;
        private static string _keystorePath = "";
        private static string _keystorePass = "";
        private static string _aliasPass = "";
        private static bool _sending;
        private static string _signingMessage;
        private static bool _signingOk;

        public static void Draw(bool locked)
        {
            _config ??= Load();
            _show = EditorGUILayout.Foldout(_show, "게임 빌드 설정", true);
            if (!_show)
                return;

            using (new EditorGUI.IndentLevelScope())
            using (new EditorGUI.DisabledScope(locked))
            {
                EditorGUI.BeginChangeCheck();
                var ios = EditorGUILayout.TextField("iOS 빌드 함수", _config.iosMethod).Trim();
                FieldHint(ios, MethodPattern, "비우면 기본 빌드 함수. 네임스페이스.클래스.함수 형식의 정적 함수 이름",
                    "네임스페이스.클래스.함수 형식이 아닙니다");
                var android = EditorGUILayout.TextField("Android 빌드 함수", _config.androidMethod).Trim();
                FieldHint(android, MethodPattern, "비우면 기본 빌드 함수. 네임스페이스.클래스.함수 형식의 정적 함수 이름",
                    "네임스페이스.클래스.함수 형식이 아닙니다");
                var team = EditorGUILayout.TextField("Apple 팀 ID", _config.appleTeam).Trim();
                FieldHint(team, TeamPattern, "비우면 업로드 키에 등록한 팀. Apple 개발자 계정 › 멤버십의 영문 대문자와 숫자 10자리",
                    "영문 대문자와 숫자 10자리가 아닙니다");

                if (EditorGUI.EndChangeCheck())
                {
                    _config.iosMethod = ios;
                    _config.androidMethod = android;
                    _config.appleTeam = team;
                    if (Valid(ios, MethodPattern) && Valid(android, MethodPattern) && Valid(team, TeamPattern))
                        Save(_config);
                }
                EditorHint.Draw("바꾼 값은 커밋해야 맥 빌드에 들어갑니다");

                EditorGUILayout.Space(6);
                DrawSigning();
                MacBuildKeysSection.Draw();
            }
        }

        private static void FieldHint(string value, Regex pattern, string hint, string error)
        {
            if (Valid(value, pattern))
                EditorHint.Draw(hint);
            else
                EditorGUILayout.HelpBox(error, MessageType.Error);
        }

        private static bool Valid(string value, Regex pattern) => value.Length == 0 || pattern.IsMatch(value);

        private static Config Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                    return JsonUtility.FromJson<Config>(File.ReadAllText(ConfigPath)) ?? new Config();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[맥에서 빌드] {ConfigPath} 를 읽지 못했습니다: {e.Message}");
            }
            return new Config();
        }

        // 빈 값뿐이면 파일을 지운다 — 기본값만 쓰는 게임에 빈 파일이 남지 않게.
        private static void Save(Config config)
        {
            if (config.iosMethod.Length == 0 && config.androidMethod.Length == 0 && config.appleTeam.Length == 0)
            {
                if (File.Exists(ConfigPath))
                    File.Delete(ConfigPath);
                return;
            }
            File.WriteAllText(ConfigPath, JsonUtility.ToJson(config, true) + "\n", new UTF8Encoding(false));
        }

        // ── Android 서명 ──

        private static void DrawSigning()
        {
            _showSigning = EditorGUILayout.Foldout(_showSigning, "Android 서명 등록", true);
            if (!_showSigning)
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    _keystorePath = EditorGUILayout.TextField("키스토어 파일", _keystorePath);
                    if (GUILayout.Button("찾기", GUILayout.Width(50)))
                    {
                        var picked = EditorUtility.OpenFilePanel("키스토어 파일", Path.GetDirectoryName(Application.dataPath), "");
                        if (!string.IsNullOrEmpty(picked))
                            _keystorePath = picked;
                        GUI.FocusControl(null);
                    }
                }
                EditorHint.Draw("출시용 키스토어 파일 경로. .keystore 또는 .jks");
                _keystorePass = EditorGUILayout.PasswordField("키스토어 비밀번호", _keystorePass);
                _aliasPass = EditorGUILayout.PasswordField("키 비밀번호", _aliasPass);
                EditorHint.Draw("Player Settings › 서명에 넣는 두 비밀번호. 이 PC 에는 저장하지 않습니다");

                var ready = File.Exists(_keystorePath) && _keystorePass.Length > 0 && _aliasPass.Length > 0 && MacBuildSettings.IsConfigured;
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    using (new EditorGUI.DisabledScope(!ready || _sending))
                        if (GUILayout.Button(_sending ? "보내는 중…" : "맥에 등록", GUILayout.Width(100)))
                            _ = SendSigningAsync();
                }
                if (!string.IsNullOrEmpty(_signingMessage))
                    EditorGUILayout.HelpBox(_signingMessage, _signingOk ? MessageType.Info : MessageType.Error);
            }
        }

        private static async Task SendSigningAsync()
        {
            _sending = true;
            _signingMessage = null;
            try
            {
                var game = await GameNameAsync();
                var keystore = File.ReadAllBytes(_keystorePath);
                var json = "{\"keystorePass\":" + JsonString(_keystorePass) + ",\"aliasPass\":" + JsonString(_aliasPass)
                         + ",\"keystorePath\":\"__KEYSTORE__\"}\n";

                // 비밀번호는 명령줄에 싣지 않고 표준 입력으로 보낸다(맥의 프로세스 목록에 보이지 않게).
                // 새 키스토어는 유니티에 든 keytool 로 열어 본 뒤에만 바꾼다 — 비밀번호 오타로 멀쩡한 서명을 잃지 않게. 옛 것은 .prev 로 남긴다.
                var script = new StringBuilder("set -e; umask 077; D=\"$HOME/.truebase/signing\"; mkdir -p \"$D\"\n");
                script.Append($"G=\"$D/{game}\"; trap 'rm -f \"$G.keystore.new\" \"$G.json.tmp\" \"$G.json.new\" \"$G.pass\"' EXIT\n");
                script.Append(MacBuildShell.RemoteFile("\"$G.keystore.new\"", keystore));
                script.Append(MacBuildShell.RemoteFile("\"$G.json.tmp\"", new UTF8Encoding(false).GetBytes(json)));
                script.Append(MacBuildShell.RemoteFile("\"$G.pass\"", new UTF8Encoding(false).GetBytes(_keystorePass)));
                script.Append("KT=( /Applications/Unity/Hub/Editor/*/PlaybackEngines/AndroidPlayer/OpenJDK/bin/keytool(N) )\n");
                script.Append("if (( ${#KT} )); then\n");
                script.Append("  TB_PASS=$(cat \"$G.pass\"); export TB_PASS\n");
                script.Append("  \"${KT[1]}\" -list -keystore \"$G.keystore.new\" -storepass:env TB_PASS >/dev/null 2>&1 || { echo \"== 키스토어 비밀번호가 맞지 않거나 키스토어 파일이 아닙니다.\"; exit 1; }\n");
                script.Append("else\n");
                script.Append("  echo \"== 맥에 유니티 Android 모듈이 없어 비밀번호를 확인하지 못했습니다.\"\n");
                script.Append("fi\n");
                script.Append("for e in keystore json; do [[ -f \"$G.$e\" ]] && cp -p \"$G.$e\" \"$G.$e.prev\"; done; true\n");
                script.Append("sed \"s|__KEYSTORE__|$G.keystore|\" \"$G.json.tmp\" > \"$G.json.new\"\n");
                script.Append("mv -f \"$G.keystore.new\" \"$G.keystore\"; mv -f \"$G.json.new\" \"$G.json\"\n");
                var notes = await MacBuildScripts.RunAsync(script.ToString(), 60_000);

                _keystorePass = "";
                _aliasPass = "";
                _signingOk = true;
                _signingMessage = $"맥에 등록했습니다({game}). 다음 Android 빌드부터 씁니다." + (notes.Length > 0 ? "\n" + string.Join("\n", notes) : "");
            }
            catch (Exception e)
            {
                _signingOk = false;
                _signingMessage = "등록하지 못했습니다. " + e.Message;
            }
            finally
            {
                _sending = false;
                InternalEditorUtility.RepaintAllViews();
            }
        }

        // 맥 빌드 명령은 저장소 주소의 마지막 이름으로 게임 폴더·서명 파일을 찾는다.
        internal static async Task<string> GameNameAsync()
        {
            var root = Directory.GetParent(Application.dataPath)!.FullName;
            var output = new StringBuilder();
            var code = await MacBuildShell.RunAsync(MacBuildShell.Git, "remote get-url origin", line => output.AppendLine(line), CancellationToken.None, root);
            var url = output.ToString().Trim().TrimEnd('/');
            if (code != 0 || url.Length == 0)
                throw new MacBuildException("이 프로젝트의 깃허브 주소(origin)를 읽지 못했습니다.");
            var game = url.Substring(url.LastIndexOfAny(new[] { '/', ':' }) + 1);
            if (game.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
                game = game.Substring(0, game.Length - 4);
            if (!GamePattern.IsMatch(game))
                throw new MacBuildException($"저장소 이름에 쓸 수 없는 글자가 있습니다: {game}");
            return game;
        }

        private static string JsonString(string value)
        {
            var sb = new StringBuilder("\"");
            foreach (var c in value)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }
}
