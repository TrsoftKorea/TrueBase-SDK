using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
using PackageSource = UnityEditor.PackageManager.PackageSource;

namespace TrueBase.Editor.MacBuild
{
    internal enum MacScriptsState
    {
        /// <summary>콘솔에 적힌 빌드 명령이 패키지 명령(<c>build.sh</c>)이 아니라 손대지 않았다.</summary>
        NotManaged,
        Current,
        Installed,
        /// <summary>다른 빌드가 도는 중이라 미뤘다.</summary>
        Busy,
        Failed,
    }

    /// <summary>
    /// 맥 빌드 명령(<c>Editor/Mac~</c>)을 맥에 올려 둔다. 맥의 <c>VERSION</c> 이 이 패키지 것보다 낮거나 없으면
    /// 빌드 명령 폴더에 새로 쓴다 — 맥을 만지지 않고 새 맥을 준비하고 고친 명령을 퍼뜨리기 위해.
    /// 다른 빌드가 도는 중이면 그 빌드가 옛 명령과 새 명령을 섞어 쓰지 않게 다음으로 미룬다.
    /// 낮은 판 패키지가 높은 판을 덮지 않는다 — 명령은 옛 창이 넘기는 인자도 받게 유지한다.
    /// </summary>
    internal static class MacBuildScripts
    {
        private const string FolderInPackage = "Editor/Mac~";
        private const string BuildScript = "build.sh";

        /// <summary>맥 빌드 명령 폴더. 콘솔에 적힌 빌드 명령이 <c>build.sh</c> 가 아니면 패키지가 관리하지 않는 명령이라 null.</summary>
        public static string RemoteFolder
        {
            get
            {
                var command = MacBuildSettings.RemoteCommand;
                return command.EndsWith("/" + BuildScript, StringComparison.Ordinal)
                    ? command.Substring(0, command.Length - BuildScript.Length - 1)
                    : null;
            }
        }

        /// <summary>
        /// 맥 명령을 이 패키지 판으로 맞춘다. 돌려주는 글은 창·로그에 보일 한 줄(바꾼 것이 없으면 null).
        /// 실패도 예외가 아니라 상태로 돌려준다 — 맥에 이미 있는 명령으로 빌드는 이어 갈 수 있다.
        /// 개발 중인 패키지(로컬 경로·Assets)는 맥을 바꾸지 않는다 — 고치던 명령이 모든 게임이 쓰는 맥에 깔리고
        /// 그 판 번호로 굳으면 나중에 게시한 같은 번호가 「같음」으로 건너뛰어진다. 시험할 때만 <see cref="InstallFromDevPackage"/>.
        /// </summary>
        public static async Task<(MacScriptsState State, string Message)> EnsureAsync(bool allowDevPackage = false)
        {
            try
            {
                var folder = RemoteFolder;
                if (folder == null)
                    return (MacScriptsState.NotManaged, null);

                var (local, published) = LocalFolder();
                // 첫 줄이 판 번호, 둘째 줄은 내용 해시(검사 도구 R24 가 맞춰 둔다).
                var versionLines = File.ReadAllLines(Path.Combine(local, "VERSION"));
                var version = versionLines.FirstOrDefault()?.Trim() ?? "";
                var hash = versionLines.Length > 1 ? versionLines[1].Trim() : "";
                if (!int.TryParse(version, out _) || !hash.StartsWith("sha256:", StringComparison.Ordinal) || hash.Any(char.IsWhiteSpace))
                    return (MacScriptsState.Failed, $"패키지의 맥 빌드 명령 판을 읽지 못했습니다: {version}");
                var mayInstall = published || allowDevPackage;

                var files = Directory.GetFiles(local).Select(Path.GetFileName).Where(n => n != "VERSION").OrderBy(n => n).ToArray();
                var script = new StringBuilder();
                script.Append("B=").Append(MacBuildShell.RemotePath(folder)).Append('\n');
                script.Append($"V={version}; H='{hash}'\n");
                // 맥 판이 더 높으면 그대로 둔다. 같은 번호면 해시까지 같아야 같은 명령이다.
                script.Append("read_cur() { local l; l=( \"${(@f)$(cat \"$B/VERSION\" 2>/dev/null || true)}\" ); cur=${l[1]//[^0-9]/}; cur=${cur:-0}; curhash=${l[2]:-}; }\n");
                script.Append("is_same() { if (( cur > V )); then return 0; fi; if (( cur == V )) && [[ $curhash == $H ]]; then return 0; fi; return 1; }\n");
                script.Append("read_cur; if is_same; then echo \"TB_SCRIPTS same $cur\"; exit 0; fi\n");
                if (!mayInstall)
                    script.Append("echo \"TB_SCRIPTS dev $cur\"; exit 0\n");
                script.Append("set -e; mkdir -p \"$B\"\n");
                // 지난 실패가 남긴 임시 폴더. 다른 PC 가 지금 쓰는 것을 지우지 않게 한 시간 지난 것만.
                script.Append("rm -rf \"$B\"/.new.*(N/mh+1)\n");
                script.Append("T=$(mktemp -d \"$B/.new.XXXXXX\"); trap 'rm -rf \"$T\"' EXIT\n");
                foreach (var name in files)
                {
                    // 깃이 윈도우에서 줄 끝을 CRLF 로 바꿔 받았을 수 있다. 맥 셸은 CR 이 붙은 줄을 못 읽는다.
                    var text = File.ReadAllText(Path.Combine(local, name)).Replace("\r\n", "\n");
                    script.Append(MacBuildShell.RemoteFile($"\"$T/{name}\"", new UTF8Encoding(false).GetBytes(text)));
                }
                script.Append("printf '%s\\n%s\\n' \"$V\" \"$H\" > \"$T/VERSION\"\n");
                script.Append("for f in \"$T\"/*.sh; do zsh -n \"$f\" || { echo \"TB_SCRIPTS bad ${f:t}\"; exit 1; }; done\n");
                script.Append("chmod +x \"$T\"/*.sh\n");
                // 빌드와 같은 잠금을 잡는다 — 빌드가 옛 명령과 새 명령을 섞어 쓰거나 두 PC 가 엇갈려 설치하지 않게.
                // 잠금 경로는 새 lock.sh 에서 읽고, 주인이 죽은 잠금은 빌드 잠금과 같은 규칙으로 치운다.
                script.Append("source \"$T/lock.sh\"; mkdir -p \"${BUILD_LOCK:h}\"\n");
                script.Append("if ! mkdir \"$BUILD_LOCK\" 2>/dev/null; then\n");
                script.Append("  o=$(cat \"$BUILD_LOCK/info\" 2>/dev/null || true); p=${o%% *}\n");
                script.Append("  if [[ -z \"$p\" ]] || kill -0 \"$p\" 2>/dev/null; then echo \"TB_SCRIPTS busy $cur\"; exit 0; fi\n");
                script.Append("  rm -rf \"$BUILD_LOCK\"; mkdir \"$BUILD_LOCK\" 2>/dev/null || { echo \"TB_SCRIPTS busy $cur\"; exit 0; }\n");
                script.Append("fi\n");
                script.Append("trap 'rm -rf \"$T\" \"$BUILD_LOCK\"' EXIT\n");
                script.Append("print -r -- \"$$ 빌드 명령 설치 $(date '+%H:%M') 시작\" > \"$BUILD_LOCK/info\"\n");
                // 잠금을 기다리는 사이 다른 PC 가 먼저 설치했을 수 있다.
                script.Append("read_cur; if is_same; then echo \"TB_SCRIPTS same $cur\"; exit 0; fi\n");
                // 고치기 전 것은 판 번호와 시각을 붙여 남기고 최근 세 벌만 둔다. VERSION 을 마지막에 옮겨, 중간에 끊겨도 다음에 다시 올린다.
                script.Append("K=\"$B/.backup-$cur-$(date +%Y%m%d%H%M%S)\"\n");
                script.Append("for f in \"$T\"/*(N); do n=${f:t}; [[ -f \"$B/$n\" ]] && { mkdir -p \"$K\"; cp -p \"$B/$n\" \"$K/\"; }; [[ $n == VERSION ]] || mv -f \"$f\" \"$B/$n\"; done\n");
                script.Append("mv -f \"$T/VERSION\" \"$B/VERSION\"\n");
                script.Append("rm -rf \"$B\"/.backup-*(N/om[4,-1])\n");
                script.Append("echo \"TB_SCRIPTS installed $cur $V\"\n");

                var (code, lines) = await MacBuildShell.RunRemoteScriptAsync(script.ToString(), 60_000);
                var result = lines.LastOrDefault(l => l.StartsWith("TB_SCRIPTS ", StringComparison.Ordinal))?.Split(' ');
                if (code == 0 && result != null)
                {
                    switch (result[1])
                    {
                        case "same":
                            return (MacScriptsState.Current, null);
                        case "dev":
                            return (MacScriptsState.Current, $"개발 중인 패키지라 맥 빌드 명령은 바꾸지 않습니다(맥 판 {result[2]}, 패키지 판 {version}).");
                        case "busy":
                            return (MacScriptsState.Busy, "다른 빌드가 도는 중이라 맥 빌드 명령은 다음에 새 판으로 바꿉니다.");
                        case "installed":
                            return (MacScriptsState.Installed, result[2] == "0"
                                ? $"맥에 빌드 명령을 설치했습니다(판 {result[3]})."
                                : $"맥 빌드 명령을 새 판으로 바꿨습니다(판 {result[2]} → {result[3]}).");
                    }
                }
                return (MacScriptsState.Failed, "맥 빌드 명령을 바꾸지 못했습니다. " + string.Join(" ", lines.Skip(Math.Max(0, lines.Count - 5))));
            }
            catch (Exception e) when (e is MacBuildException || e is IOException || e is InvalidOperationException)
            {
                return (MacScriptsState.Failed, "맥 빌드 명령을 바꾸지 못했습니다. " + e.Message);
            }
        }

        /// <summary>개발 중인 패키지의 명령을 맥에 올려 시험한다. 메뉴·창에는 없고 에디터 브릿지로 부른다.</summary>
        public static void InstallFromDevPackage()
        {
            _ = Run();

            static async Task Run()
            {
                var (state, message) = await EnsureAsync(allowDevPackage: true);
                UnityEngine.Debug.Log($"[MacBuild] 맥 빌드 명령 {state}: {message}");
            }
        }

        /// <summary>맥 명령(keys.sh 등)을 부르기 전에. 명령을 이 패키지 판으로 맞추고 그 폴더를 맥 셸 경로 글로 돌려준다.</summary>
        public static async Task<string> PrepareAsync()
        {
            var folder = RemoteFolder
                         ?? throw new MacBuildException("운영 콘솔에 적힌 맥 빌드 명령이 패키지 명령(build.sh)이 아니라 맥에 등록할 수 없습니다.");
            var (state, message) = await EnsureAsync();
            if (state == MacScriptsState.Failed)
                throw new MacBuildException(message);
            return MacBuildShell.RemotePath(folder);
        }

        /// <summary>
        /// <see cref="PrepareAsync"/> 뒤 맥 스크립트를 돌려 「== 」 줄만 모아 돌려준다. 실패하면 그 줄들로 예외.
        /// </summary>
        public static async Task<string[]> RunAsync(string script, int timeoutMs = 120_000)
        {
            var (code, lines) = await MacBuildShell.RunRemoteScriptAsync(script, timeoutMs);
            var notes = lines.Where(l => l.StartsWith("== ", StringComparison.Ordinal)).Select(l => l.Substring(3)).ToArray();
            if (code != 0)
                throw new MacBuildException(notes.Length > 0
                    ? string.Join("\n", notes)
                    : $"맥 명령이 실패했습니다(코드 {code}). " + string.Join(" ", lines.Skip(Math.Max(0, lines.Count - 3))));
            return notes;
        }

        /// <summary>패키지의 명령 폴더와, 게시된 패키지(깃·레지스트리)인지. 로컬 경로·Assets 는 개발 중인 사본이다.</summary>
        private static (string Folder, bool Published) LocalFolder()
        {
            var package = PackageInfo.FindForAssembly(typeof(MacBuildScripts).Assembly);
            string root;
            var published = false;
            if (package != null)
            {
                root = package.resolvedPath;
                published = package.source == PackageSource.Git || package.source == PackageSource.Registry;
            }
            else
            {
                // 패키지가 아니라 Assets 안에 넣은 패키지. 이 파일 위치에서 거꾸로 찾는다.
                var guid = AssetDatabase.FindAssets("MacBuildScripts t:MonoScript").FirstOrDefault();
                var path = guid == null ? null : AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path))
                    throw new MacBuildException("패키지 폴더를 찾지 못해 맥 빌드 명령을 올리지 못했습니다.");
                root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, ".."));
            }

            var folder = Path.Combine(root, FolderInPackage);
            if (!File.Exists(Path.Combine(folder, "VERSION")))
                throw new MacBuildException($"패키지에 맥 빌드 명령이 없습니다: {folder}");
            return (folder, published);
        }
    }
}
