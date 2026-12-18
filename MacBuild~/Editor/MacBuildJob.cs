using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace TrueBase.Editor.MacBuild
{
    /// <summary>맥 빌드 한 번에 고른 것.</summary>
    internal sealed class MacBuildOptions
    {
        public MacBuildPlatform Platform;
        public MacBuildStore Store;
        public MacBuildFormat Format;
        public bool Upload;
        public int? BuildNumber;
    }

    /// <summary>
    /// 맥 빌드 한 번: 깃허브에 올린 커밋인지 확인 → 맥 빌드 명령에 커밋 번호를 넘겨 빌드(·업로드).
    /// 에디터를 막지 않도록 비동기로 돌고, 도는 동안 스크립트 다시 불러오기를 잠근다 —
    /// 풀리면 이 상태가 사라져 띄운 ssh 가 주인 없이 남는다.
    /// </summary>
    internal sealed class MacBuildJob
    {
        private const int MaxLines = 2000;
        private const int ExitBadInput = 2;
        private const int ExitCanceled = 130;

        public static MacBuildJob Current { get; private set; }

        private readonly object _gate = new object();
        private readonly List<string> _lines = new List<string>();
        private readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        private readonly string _token = Guid.NewGuid().ToString("N");
        private StreamWriter _log;
        private int _progressId = -1;
        private string _stage = "";
        private string _result;
        private int _uncommitted;

        public MacBuildOptions Options { get; }
        public bool Running { get; private set; }
        public bool Succeeded { get; private set; }
        public bool Canceled { get; private set; }
        public string Error { get; private set; }
        public string LogPath { get; private set; }
        public DateTime StartedAt { get; }
        public int Version { get; private set; }

        private MacBuildJob(MacBuildOptions options)
        {
            Options = options;
            StartedAt = DateTime.Now;
        }

        public string Stage
        {
            get { lock (_gate) return _stage; }
        }

        /// <summary>맥 빌드 명령이 알린 결과 파일 줄(「IPA: …」·「파일: …」).</summary>
        public string Result
        {
            get { lock (_gate) return _result; }
        }

        /// <summary>빌드에 안 들어간 커밋 안 한 변경 수.</summary>
        public int Uncommitted
        {
            get { lock (_gate) return _uncommitted; }
        }

        public string[] Lines
        {
            get { lock (_gate) return _lines.ToArray(); }
        }

        public static bool Start(MacBuildOptions options)
        {
            if (Current != null && Current.Running)
                return false;

            Current = new MacBuildJob(options) { Running = true };
            Current.Run();
            return true;
        }

        public void Cancel() => _cancel.Cancel();

        private async void Run()
        {
            var reloadLocked = false;
            try
            {
                OpenLog();
                EditorApplication.LockReloadAssemblies();
                reloadLocked = true;
                _progressId = Progress.Start("맥에서 빌드", null, Progress.Options.Indefinite);
                Progress.RegisterCancelCallback(_progressId, () =>
                {
                    Cancel();
                    return true;
                });
                EditorApplication.update += Pump;

                var token = _cancel.Token;
                if (!MacBuildSettings.IsConfigured)
                    throw new MacBuildException("맥 연결 값을 아직 받지 못했습니다.");

                SetStage("커밋 확인");
                var (commit, repo) = await CheckCommitAsync(token);

                SetStage("맥 빌드 명령 확인");
                var (scripts, scriptsMessage) = await MacBuildScripts.EnsureAsync();
                if (scriptsMessage != null)
                    Log((scripts == MacScriptsState.Failed ? "주의: " : "") + scriptsMessage);
                token.ThrowIfCancellationRequested();

                SetStage("맥에 요청");
                await RemoteBuildAsync(commit, repo, token);

                Succeeded = true;
                Log("끝났습니다.");
            }
            catch (OperationCanceledException)
            {
                Canceled = true;
                Error = "취소했습니다.";
                Log(Error);
            }
            catch (MacBuildException e)
            {
                Error = e.Message;
                Log("실패: " + e.Message);
            }
            catch (Exception e)
            {
                Error = e.Message;
                Log("실패: " + e);
            }
            finally
            {
                Running = false;
                EditorApplication.update -= Pump;
                if (reloadLocked)
                    EditorApplication.UnlockReloadAssemblies();
                if (_progressId >= 0 && Progress.Exists(_progressId))
                    Progress.Finish(_progressId, Succeeded ? Progress.Status.Succeeded : Canceled ? Progress.Status.Canceled : Progress.Status.Failed);
                CloseLog();
                Bump();

                if (Succeeded)
                    Debug.Log("[맥에서 빌드] 끝났습니다. " + Result + " 로그: " + LogPath);
                else
                    Debug.LogWarning("[맥에서 빌드] " + Error + " 로그: " + LogPath);
            }
        }

        // 맥은 깃허브(origin)에 있는 커밋만 가져와 빌드한다. 올리지 않은 커밋이면 막는다.
        // 추적하지 않는 새 파일은 보지 않는다 — 깃이 모르는 파일이라 어차피 빌드에 안 들어간다.
        private async Task<(string Commit, string Repo)> CheckCommitAsync(CancellationToken token)
        {
            var root = Directory.GetParent(Application.dataPath)!.FullName;

            var (code, lines) = await GitAsync(root, "status --porcelain --untracked-files=no", token);
            if (code != 0)
                throw new MacBuildException("이 프로젝트에서 깃을 읽지 못했습니다. " + string.Join(" ", lines.Take(3)));
            // 여러 세션이 한 폴더를 같이 쓰면 커밋 안 한 변경이 늘 있다. 막지 않고 빠진다는 것만 알린다.
            if (lines.Count > 0)
            {
                Log($"커밋하지 않은 변경 {lines.Count}개는 이번 빌드에 들어가지 않습니다.");
                foreach (var line in lines.Take(10))
                    Log("  " + line.Trim());
                if (lines.Count > 10)
                    Log($"  외 {lines.Count - 10}개");
                lock (_gate)
                    _uncommitted = lines.Count;
            }

            (code, lines) = await GitAsync(root, "fetch --quiet origin", token);
            if (code != 0)
                throw new MacBuildException("깃허브에서 최신 상태를 받지 못했습니다. " + string.Join(" ", lines.Take(3)));

            (code, lines) = await GitAsync(root, "rev-parse HEAD", token);
            var commit = lines.FirstOrDefault()?.Trim() ?? "";
            if (code != 0 || commit.Length != 40)
                throw new MacBuildException("지금 커밋을 읽지 못했습니다.");

            (code, lines) = await GitAsync(root, "branch -r --contains HEAD", token);
            if (code != 0 || lines.All(l => string.IsNullOrWhiteSpace(l)))
                throw new MacBuildException("깃허브에 올리지 않은 커밋이 있습니다. 올린 뒤 누르세요.");

            (_, lines) = await GitAsync(root, "log -1 --format=%h%x20%s", token);
            Log("커밋: " + (lines.FirstOrDefault() ?? commit));

            (code, lines) = await GitAsync(root, "remote get-url origin", token);
            var repo = RepoForMac(lines.FirstOrDefault());
            if (code != 0 || repo == null)
                throw new MacBuildException("이 프로젝트의 깃허브 주소(origin)를 읽지 못했습니다.");
            Log("저장소: " + repo);
            return (commit, repo);
        }

        // 맥은 자기 깃허브 로그인으로 받는다. 주소에 박힌 계정·토큰은 맥 명령과 로그에 남지 않게 뗀다.
        // 맥 셸에 작은따옴표로 넘기므로 주소에 쓰는 글자만 받는다.
        private static string RepoForMac(string url)
        {
            url = url?.Trim();
            if (string.IsNullOrEmpty(url))
                return null;
            var scheme = url.IndexOf("://", StringComparison.Ordinal);
            if (scheme > 0)
            {
                var at = url.IndexOf('@', scheme + 3);
                var slash = url.IndexOf('/', scheme + 3);
                if (at > 0 && (slash < 0 || at < slash))
                    url = url.Substring(0, scheme + 3) + url.Substring(at + 1);
            }
            return Regex.IsMatch(url, @"^[A-Za-z0-9@:/._~+-]+$") ? url : null;
        }

        private async Task<(int Code, List<string> Lines)> GitAsync(string root, string arguments, CancellationToken token)
        {
            var lines = new List<string>();
            var code = await MacBuildShell.RunAsync(MacBuildShell.Git, arguments, line =>
            {
                lock (lines)
                    lines.Add(line);
            }, token, root);
            return (code, lines);
        }

        private string PidFile => $"\"$HOME/.truebase-build-{_token}.pid\"";

        private async Task RemoteBuildAsync(string commit, string repo, CancellationToken token)
        {
            var options = Options;
            var args = new StringBuilder();
            args.Append(" --platform ").Append(options.Platform == MacBuildPlatform.Ios ? "ios" : "android");
            args.Append(" --commit ").Append(commit);
            args.Append(" --repo '").Append(repo).Append('\'');
            if (options.Platform == MacBuildPlatform.Android)
            {
                args.Append(" --store ").Append(options.Store == MacBuildStore.Google ? "google" : "onestore");
                args.Append(" --format ").Append(options.Format == MacBuildFormat.Aab ? "aab" : "apk");
            }
            if (options.Upload)
                args.Append(" --upload");
            if (options.BuildNumber.HasValue)
                args.Append(" --build ").Append(options.BuildNumber.Value);

            // tty 없이 돌린다. 맥 도구가 입력을 기다리면 멈추지 않고 실패로 끝나게.
            // 대신 연결을 끊어도 맥 쪽은 계속 돌므로, 프로세스 묶음 번호를 남겨 취소할 때 따로 끈다.
            var command = $"p={PidFile}; echo $$ > \"$p\"; zsh -l {MacBuildShell.RemotePath(MacBuildSettings.RemoteCommand)}{args}; c=$?; rm -f \"$p\"; exit $c";
            Log("맥 명령: " + command);

            // 취소해도 이 연결은 먼저 끊지 않는다. 끊으면 맥 빌드 명령이 「취소됨」을 찍다가 SIGPIPE 로 죽어 정리(잠금 풀기)를 못 한다.
            // 맥에 멈추라고 따로 보내고, 맥 명령이 정리를 끝내 연결이 닫히기를 기다린다.
            var stop = Task.CompletedTask;
            int code;
            token.ThrowIfCancellationRequested();
            using (token.Register(() => stop = StopRemoteAsync()))
                code = await MacBuildShell.RunAsync(MacBuildShell.Ssh, MacBuildShell.SshArguments(command), OnRemoteLine, CancellationToken.None);

            if (token.IsCancellationRequested)
            {
                await stop;
                throw new OperationCanceledException(token);
            }

            if (code == ExitCanceled)
                throw new MacBuildException("맥에서 빌드가 취소됐습니다.");
            if (code == ExitBadInput)
                throw new MacBuildException("맥 빌드 명령이 시작하지 못했습니다(끝 코드 2). 인자나 맥의 키·서명 파일을 로그에서 확인하세요.");
            if (code == MacBuildShell.SshConnectFailed)
                throw new MacBuildException("맥에 접속하지 못했습니다. 「맥 연결」에서 접속 확인을 눌러 보세요.");
            if (code != 0)
                throw new MacBuildException($"맥 빌드가 실패했습니다(끝 코드 {code}). 로그를 보세요.");
        }

        // 맥 빌드 명령은 단계마다 「== 」로 시작하는 줄을 찍는다. 그 줄을 진행 표시로, 결과 파일 줄은 결과로 쓴다.
        private void OnRemoteLine(string line)
        {
            Log("맥: " + line);
            if (!line.StartsWith("== ", StringComparison.Ordinal))
                return;

            var text = line.Substring(3).Trim();
            lock (_gate)
            {
                if (text.StartsWith("IPA:", StringComparison.Ordinal) || text.StartsWith("파일:", StringComparison.Ordinal))
                    _result = text;
                _stage = text;
            }
            Bump();
        }

        // 맥 빌드 명령은 TERM 을 받으면 유니티·xcodebuild 를 끄고 잠금을 푼다. 그 정리가 끝나도록 기다린 뒤 남은 것만 강제로 끈다.
        private async Task StopRemoteAsync()
        {
            try
            {
                SetStage("맥 빌드 멈추는 중");
                // 접속하자마자 취소하면 번호 파일이 아직 없다. 그냥 지나가면 맥 빌드가 끝까지 돌아 올라가므로 잠깐 기다린다.
                var command = $"f={PidFile}; i=0; while [ ! -s \"$f\" ] && [ $i -lt 15 ]; do sleep 1; i=$((i+1)); done; p=$(cat \"$f\" 2>/dev/null); rm -f \"$f\"; " +
                              "if [ -n \"$p\" ]; then kill -TERM -- -$p 2>/dev/null; " +
                              "i=0; while pgrep -g $p >/dev/null 2>&1 && [ $i -lt 60 ]; do sleep 1; i=$((i+1)); done; " +
                              "kill -KILL -- -$p 2>/dev/null; fi; true";
                await MacBuildShell.RunAsync(MacBuildShell.Ssh, MacBuildShell.SshArguments(command), line => Log("맥: " + line), CancellationToken.None);
                Log("맥 빌드를 멈췄습니다.");
            }
            catch (Exception e)
            {
                Log("맥 빌드를 멈추지 못했습니다. " + e.Message);
            }
        }

        private void SetStage(string stage)
        {
            lock (_gate)
                _stage = stage;
            Log("── " + stage);
        }

        private void Log(string line)
        {
            lock (_gate)
            {
                _lines.Add(line);
                if (_lines.Count > MaxLines)
                    _lines.RemoveRange(0, _lines.Count - MaxLines);
                try
                {
                    _log?.WriteLine($"{DateTime.Now:HH:mm:ss} {line}");
                }
                catch (Exception)
                {
                    // 로그 파일을 못 써도 빌드는 잇는다.
                }
            }
            Bump();
        }

        private void Bump()
        {
            lock (_gate)
                Version++;
        }

        // Progress 는 메인 스레드에서만.
        private void Pump()
        {
            if (_progressId < 0 || !Progress.Exists(_progressId))
                return;
            Progress.SetDescription(_progressId, Stage);
        }

        private void OpenLog()
        {
            var projectRoot = Directory.GetParent(Application.dataPath)!.FullName;
            var folder = Path.Combine(projectRoot, "Logs", "MacBuild");
            Directory.CreateDirectory(folder);
            LogPath = Path.Combine(folder, $"{StartedAt:yyyyMMdd-HHmmss}.log");
            _log = new StreamWriter(LogPath, append: false, new UTF8Encoding(false)) { AutoFlush = true };
        }

        private void CloseLog()
        {
            lock (_gate)
            {
                _log?.Dispose();
                _log = null;
            }
        }
    }
}
