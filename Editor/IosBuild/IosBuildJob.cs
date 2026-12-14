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

namespace TrueBase.Editor.IosBuild
{
    /// <summary>
    /// iOS 빌드 한 번: Xcode 만들기 → 맥 잠금 → 맥으로 보내기 → 맥에서 빌드(·업로드) → 잠금 풀기.
    /// 에디터를 막지 않도록 비동기로 돌고, 도는 동안 스크립트 다시 불러오기를 잠근다 —
    /// 풀리면 이 상태가 사라져 띄운 ssh 가 주인 없이 남는다.
    /// </summary>
    internal sealed class IosBuildJob
    {
        // 맥 작업 폴더 아래에서 지우고 바꿔 끼우는 폴더라, 맥의 다른 폴더(빌드 명령·결과)와 겹치지 않게 끝을 못박는다.
        private static readonly Regex SafeName = new Regex(@"^[A-Za-z0-9][A-Za-z0-9._-]*_xcode$");
        private const int MaxLines = 2000;
        private const string LockDir = "$root/.iosbuild.lock";

        public static IosBuildJob Current { get; private set; }

        private readonly object _gate = new object();
        private readonly List<string> _lines = new List<string>();
        private readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        private readonly string _lockToken = Guid.NewGuid().ToString("N");
        private readonly bool _upload;
        private readonly int? _buildNumber;
        private StreamWriter _log;
        private int _progressId = -1;
        private string _stage = "";
        private float _fraction = -1f;

        public bool Upload => _upload;
        public bool Running { get; private set; }
        public bool Succeeded { get; private set; }
        public bool Canceled { get; private set; }
        public string Error { get; private set; }
        public string LogPath { get; private set; }
        public DateTime StartedAt { get; }
        public int Version { get; private set; }

        private IosBuildJob(bool upload, int? buildNumber)
        {
            _upload = upload;
            _buildNumber = buildNumber;
            StartedAt = DateTime.Now;
        }

        public string Stage
        {
            get { lock (_gate) return _stage; }
        }

        public float Fraction
        {
            get { lock (_gate) return _fraction; }
        }

        public string[] Lines
        {
            get { lock (_gate) return _lines.ToArray(); }
        }

        public static bool Start(bool upload, int? buildNumber)
        {
            if (Current != null && Current.Running)
                return false;

            Current = new IosBuildJob(upload, buildNumber) { Running = true };
            Current.Run();
            return true;
        }

        public void Cancel() => _cancel.Cancel();

        private async void Run()
        {
            var reloadLocked = false;
            var macLocked = false;
            try
            {
                OpenLog();
                EditorApplication.LockReloadAssemblies();
                reloadLocked = true;
                _progressId = Progress.Start("iOS 빌드");
                Progress.RegisterCancelCallback(_progressId, () =>
                {
                    Cancel();
                    return true;
                });
                EditorApplication.update += Pump;

                var token = _cancel.Token;

                SetStage("Xcode 프로젝트 만들기", -1f);
                var folder = await BuildXcodeAsync(token);
                token.ThrowIfCancellationRequested();

                RequireMac();
                SetStage("맥 차례 기다리기", -1f);
                await AcquireMacLockAsync(token);
                macLocked = true;

                SetStage("맥으로 보내기", 0f);
                var name = Path.GetFileName(folder);
                await SendAsync(folder, name, token);

                SetStage(_upload ? "맥에서 빌드·업로드" : "맥에서 빌드", -1f);
                await RemoteBuildAsync(name, token);

                Succeeded = true;
                Log(_upload ? "끝났습니다. 업로드까지 마쳤습니다." : "끝났습니다. 맥에 ipa 를 만들었습니다.");
            }
            catch (OperationCanceledException)
            {
                Canceled = true;
                Error = "취소했습니다.";
                Log(Error);
            }
            catch (IosBuildException e)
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
                if (macLocked)
                    await ReleaseMacLockAsync();

                Running = false;
                EditorApplication.update -= Pump;
                if (reloadLocked)
                    EditorApplication.UnlockReloadAssemblies();
                if (_progressId >= 0 && Progress.Exists(_progressId))
                    Progress.Finish(_progressId, Succeeded ? Progress.Status.Succeeded : Canceled ? Progress.Status.Canceled : Progress.Status.Failed);
                CloseLog();
                Bump();

                if (Succeeded)
                    Debug.Log("[iOS 빌드] 끝났습니다. 로그: " + LogPath);
                else
                    Debug.LogWarning("[iOS 빌드] " + Error + " 로그: " + LogPath);
            }
        }

        private async Task<string> BuildXcodeAsync(CancellationToken token)
        {
            var builder = CreateBuilder();
            Log($"Xcode 만들기 단계: {builder.GetType().FullName}");

            var context = new IosXcodeBuildContext(SuggestedOutputFolder(), token, (message, progress) =>
            {
                if (progress >= 0f)
                    SetFraction(progress);
                if (!string.IsNullOrEmpty(message))
                    Log(message);
            });

            var folder = await builder.BuildAsync(context);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                throw new IosBuildException($"Xcode 프로젝트 폴더가 없습니다: {folder}");

            folder = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!SafeName.IsMatch(Path.GetFileName(folder)))
                throw new IosBuildException($"Xcode 프로젝트 폴더 이름은 영문·숫자·._- 로 쓰고 _xcode 로 끝나야 합니다: {Path.GetFileName(folder)}");

            Log("Xcode 프로젝트: " + folder);
            return folder;
        }

        internal static string SuggestedOutputFolder()
        {
            var projectRoot = Directory.GetParent(Application.dataPath)!.FullName;
            var safeProjectName = Regex.Replace(new DirectoryInfo(projectRoot).Name, @"[^A-Za-z0-9._-]", "_").TrimStart('.', '-', '_');
            if (safeProjectName.Length == 0)
                safeProjectName = "Game";
            return Path.Combine(projectRoot, "Builds", "iOS", safeProjectName + "_xcode");
        }

        /// <summary>프로젝트가 둔 Xcode 만들기 단계의 타입. 없으면 null(기본 단계).</summary>
        internal static Type FindBuilderType()
        {
            var types = TypeCache.GetTypesDerivedFrom<IIosXcodeBuilder>()
                .Where(t => !t.IsAbstract && !t.IsInterface && t != typeof(DefaultXcodeBuilder))
                .ToList();
            if (types.Count > 1)
                throw new IosBuildException("Xcode 만들기 단계가 여러 개입니다: " + string.Join(", ", types.Select(t => t.FullName)));
            return types.Count == 0 ? null : types[0];
        }

        private static IIosXcodeBuilder CreateBuilder()
        {
            var type = FindBuilderType();
            if (type == null)
                return new DefaultXcodeBuilder();
            try
            {
                return (IIosXcodeBuilder)Activator.CreateInstance(type);
            }
            catch (Exception e)
            {
                throw new IosBuildException($"{type.FullName} 를 만들지 못했습니다. 매개변수 없는 public 생성자가 필요합니다. {e.GetBaseException().Message}");
            }
        }

        // 맥 하나를 여러 PC 가 같이 쓴다. 맥 빌드 명령의 결과 폴더가 하나라 동시에 돌면 서로 덮어쓴다.
        // 4시간 넘은 잠금은 비정상 종료로 남은 것으로 보고 가져온다.
        private async Task AcquireMacLockAsync(CancellationToken token)
        {
            var who = Regex.Replace(Environment.MachineName + "_" + new DirectoryInfo(Directory.GetParent(Application.dataPath)!.FullName).Name, @"[^A-Za-z0-9._-]", "_");
            var command = $"root={IosBuildShell.RemotePath(IosBuildSettings.RemoteRoot)}; l=\"{LockDir}\"; mkdir -p \"$root\"; " +
                          "if mkdir \"$l\" 2>/dev/null; then :; " +
                          "elif [ -n \"$(find \"$l\" -maxdepth 0 -mmin +240 2>/dev/null)\" ]; then rm -rf \"$l\"; mkdir \"$l\"; " +
                          "else echo \"busy:$(cat \"$l/who\" 2>/dev/null)\"; exit 3; fi; " +
                          $"echo {_lockToken} > \"$l/owner\"; echo {who} > \"$l/who\"; echo locked";

            var busy = "";
            var code = await IosBuildShell.RunAsync(IosBuildShell.Ssh, IosBuildShell.SshArguments(command), line =>
            {
                if (line.StartsWith("busy:", StringComparison.Ordinal))
                    busy = line.Substring(5);
                else
                    Log("맥: " + line);
            }, token);

            if (code == 3)
                throw new IosBuildException($"다른 곳({busy})에서 맥으로 빌드하고 있습니다. 끝난 뒤 다시 누르세요.");
            ThrowIfSshFailed(code, "맥 차례를 잡지 못했습니다");
        }

        private async Task ReleaseMacLockAsync()
        {
            try
            {
                var command = $"root={IosBuildShell.RemotePath(IosBuildSettings.RemoteRoot)}; l=\"{LockDir}\"; " +
                              $"if [ \"$(cat \"$l/owner\" 2>/dev/null)\" = {_lockToken} ]; then rm -rf \"$l\"; fi";
                var code = await IosBuildShell.RunAsync(IosBuildShell.Ssh, IosBuildShell.SshArguments(command), line => Log("맥: " + line), CancellationToken.None);
                if (code != 0)
                    Log($"맥 차례를 풀지 못했습니다(끝 코드 {code}). 4시간 뒤 저절로 풀립니다.");
            }
            catch (Exception e)
            {
                Log("맥 차례를 풀지 못했습니다. 4시간 뒤 저절로 풀립니다. " + e.Message);
            }
        }

        private async Task SendAsync(string folder, string name, CancellationToken token)
        {
            var total = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
            Log($"보낼 크기 {total / (1024 * 1024)}MB");

            var root = IosBuildShell.RemotePath(IosBuildSettings.RemoteRoot);
            // 1) 받기만 한다. 맥 tar 는 중간에 끊긴 입력도 성공으로 끝낼 수 있어, 바꿔 끼우기는 이쪽에서 끝까지 보낸 것을 확인한 뒤에 한다.
            var receive = $"set -e; root={root}; mkdir -p \"$root/.incoming\"; rm -rf \"$root/.incoming/{name}\"; tar -xf - -C \"$root/.incoming\"";

            var parent = Path.GetDirectoryName(folder)!;
            var sentAll = false;
            int tarCode, sshCode;
            using (var tar = IosBuildShell.StartProcess(IosBuildShell.Tar, IosBuildShell.Join(new[] { "-cf", "-", "-C", parent, name }), redirectOutputAsText: false))
            {
                tar.ErrorDataReceived += (_, e) => { if (e.Data != null) Log("tar: " + e.Data); };
                tar.BeginErrorReadLine();
                tar.StandardInput.Close();

                System.Diagnostics.Process ssh;
                try
                {
                    ssh = IosBuildShell.StartProcess(IosBuildShell.Ssh, IosBuildShell.SshArguments(receive));
                }
                catch
                {
                    IosBuildShell.Kill(tar);
                    throw;
                }

                using (ssh)
                {
                    ssh.OutputDataReceived += (_, e) => { if (e.Data != null) Log("맥: " + e.Data); };
                    ssh.ErrorDataReceived += (_, e) => { if (e.Data != null) Log("맥: " + e.Data); };
                    ssh.BeginOutputReadLine();
                    ssh.BeginErrorReadLine();

                    try
                    {
                        using (token.Register(() =>
                               {
                                   IosBuildShell.Kill(tar);
                                   IosBuildShell.Kill(ssh);
                               }))
                        {
                            sentAll = await Task.Run(async () =>
                            {
                                var buffer = new byte[1 << 20];
                                var source = tar.StandardOutput.BaseStream;
                                var target = ssh.StandardInput.BaseStream;
                                long sent = 0;
                                var done = false;
                                try
                                {
                                    int read;
                                    while ((read = await source.ReadAsync(buffer, 0, buffer.Length)) > 0)
                                    {
                                        await target.WriteAsync(buffer, 0, read);
                                        sent += read;
                                        if (total > 0)
                                            SetFraction(Math.Min(1f, (float)sent / total));
                                    }
                                    await target.FlushAsync();
                                    done = true;
                                }
                                catch (IOException)
                                {
                                    // 맥 쪽이 먼저 끊었거나 취소했다 — 아래 끝 코드로 알린다.
                                    IosBuildShell.Kill(tar);
                                }
                                finally
                                {
                                    try { ssh.StandardInput.Close(); } catch (Exception) { /* 이미 닫힘 */ }
                                }

                                tar.WaitForExit();
                                ssh.WaitForExit();
                                return done;
                            });
                        }
                    }
                    finally
                    {
                        // 위에서 예상 밖 예외가 나도 둘을 남기지 않는다.
                        IosBuildShell.Kill(tar);
                        IosBuildShell.Kill(ssh);
                    }

                    tarCode = tar.HasExited ? tar.ExitCode : -1;
                    sshCode = ssh.HasExited ? ssh.ExitCode : -1;
                }
            }

            token.ThrowIfCancellationRequested();
            ThrowIfSshFailed(sshCode, "맥에 받지 못했습니다");
            if (tarCode != 0)
                throw new IosBuildException($"Xcode 프로젝트를 묶지 못했습니다(끝 코드 {tarCode}). 로그의 tar 줄을 보세요.");
            if (!sentAll)
                throw new IosBuildException("맥으로 보내다 끊겼습니다.");

            // 2) 다 받았으니 바꿔 끼운다. 윈도우 tar 는 실행 권한을 못 실어, 맥 실행 파일·스크립트에 다시 붙인다.
            var place = $"set -e; root={root}; d=\"$root/{name}\"; test -d \"$root/.incoming/{name}\"; rm -rf \"$d\"; mv \"$root/.incoming/{name}\" \"$d\"; " +
                        "find \"$d\" -type f \\( -name '*.sh' -o ! -name '*.*' \\) -exec file {} + | awk -F': ' '/executable|script text/ {print $1}' | " +
                        "while IFS= read -r f; do chmod +x \"$f\"; done";
            var code = await IosBuildShell.RunAsync(IosBuildShell.Ssh, IosBuildShell.SshArguments(place), line => Log("맥: " + line), token);
            ThrowIfSshFailed(code, "맥에서 받은 폴더를 옮기지 못했습니다");
            Log("맥에 받았습니다.");
        }

        private async Task RemoteBuildAsync(string name, CancellationToken token)
        {
            // tty 없이 돌린다. 맥 도구가 입력을 기다리면 멈추지 않고 실패로 끝나게.
            // 대신 연결을 끊어도 맥 쪽은 계속 돌므로, 프로세스 묶음 번호를 남겨 취소할 때 따로 끈다.
            var command = $"root={IosBuildShell.RemotePath(IosBuildSettings.RemoteRoot)}; echo $$ > \"{LockDir}/pid\"; " +
                          $"exec zsh -l {IosBuildShell.RemotePath(IosBuildSettings.RemoteScript)} \"$root/{name}\"";
            if (_upload)
                command += " --upload";
            if (_buildNumber.HasValue)
                command += " --build " + _buildNumber.Value;
            Log("맥 명령: " + command);

            int code;
            try
            {
                code = await IosBuildShell.RunAsync(IosBuildShell.Ssh, IosBuildShell.SshArguments(command), line => Log("맥: " + line), token);
            }
            catch (OperationCanceledException)
            {
                await StopRemoteAsync();
                throw;
            }

            ThrowIfSshFailed(code, "맥 빌드가 실패했습니다");
        }

        private async Task StopRemoteAsync()
        {
            try
            {
                var command = $"root={IosBuildShell.RemotePath(IosBuildSettings.RemoteRoot)}; p=$(cat \"{LockDir}/pid\" 2>/dev/null); " +
                              "if [ -n \"$p\" ]; then kill -TERM -- -$p 2>/dev/null; sleep 3; kill -KILL -- -$p 2>/dev/null; fi; true";
                await IosBuildShell.RunAsync(IosBuildShell.Ssh, IosBuildShell.SshArguments(command), line => Log("맥: " + line), CancellationToken.None);
                Log("맥 빌드를 멈췄습니다.");
            }
            catch (Exception e)
            {
                Log("맥 빌드를 멈추지 못했습니다. " + e.Message);
            }
        }

        private static void ThrowIfSshFailed(int code, string what)
        {
            if (code == IosBuildShell.SshConnectFailed)
                throw new IosBuildException("맥에 접속하지 못했습니다. 「맥 연결」에서 접속 확인을 눌러 보세요.");
            if (code != 0)
                throw new IosBuildException($"{what}(끝 코드 {code}). 로그를 보세요.");
        }

        private static void RequireMac()
        {
            if (!IosBuildSettings.IsConfigured)
                throw new IosBuildException("「맥 연결」에 맥 주소와 계정을 넣으세요.");
        }

        private void SetStage(string stage, float fraction)
        {
            lock (_gate)
            {
                _stage = stage;
                _fraction = fraction;
            }
            Log("── " + stage);
        }

        private void SetFraction(float fraction)
        {
            lock (_gate)
                _fraction = fraction;
            Bump();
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
            Progress.Report(_progressId, Mathf.Max(0f, Fraction), Stage);
        }

        private void OpenLog()
        {
            var projectRoot = Directory.GetParent(Application.dataPath)!.FullName;
            var folder = Path.Combine(projectRoot, "Logs", "IosBuild");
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
