using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace TrueBase.Editor.MacBuild
{
    /// <summary>ssh·git 실행과 맥 쪽 명령 글 만들기.</summary>
    internal static class MacBuildShell
    {
        public const int SshConnectFailed = 255;

        public static string Ssh => FindSsh("ssh");
        public static string SshKeygen => FindSsh("ssh-keygen");
        public static string Git => Application.platform == RuntimePlatform.WindowsEditor ? "git.exe" : "git";

        private static string FindSsh(string name)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
                return name;

            // 64비트 에디터에서 System32 는 진짜 System32 다. PATH 에 다른 ssh(깃 배시 등)가 먼저 있어도 윈도우 기본 것을 쓴다.
            var candidate = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "OpenSSH", name + ".exe");
            return File.Exists(candidate) ? candidate : name + ".exe";
        }

        public static string SshArguments(string remoteCommand)
        {
            var args = new List<string>
            {
                "-o", "BatchMode=yes",
                "-o", "ConnectTimeout=10",
                "-o", "ServerAliveInterval=30",
                "-o", "ServerAliveCountMax=4",
                "-o", "StrictHostKeyChecking=accept-new",
            };
            var key = MacBuildSettings.KeyFile;
            if (key.Length > 0)
                args.AddRange(new[] { "-i", key });
            args.Add(MacBuildSettings.Target);
            args.Add(remoteCommand);
            return Join(args);
        }

        /// <summary>맥 경로를 셸 큰따옴표 글로. <c>~/</c> 는 <c>$HOME/</c> 으로 바꾼다(따옴표 안에서는 ~ 가 안 펴진다).</summary>
        public static string RemotePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.IndexOfAny(new[] { '"', '`', '\\', '$', '\n', '\r' }) >= 0)
                throw new MacBuildException($"맥 경로에 쓸 수 없는 글자가 있습니다: {path}");
            if (path == "~")
                return "\"$HOME\"";
            if (path.StartsWith("~/", StringComparison.Ordinal))
                return "\"$HOME/" + path.Substring(2) + "\"";
            return "\"" + path + "\"";
        }

        public static string Join(IEnumerable<string> args) => string.Join(" ", args.Select(Quote));

        /// <summary>윈도우 명령줄 규칙(MSVCRT)대로 인자 하나를 감싼다.</summary>
        public static string Quote(string arg)
        {
            if (arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '\t', '"' }) < 0)
                return arg;

            var sb = new StringBuilder("\"");
            var slashes = 0;
            foreach (var c in arg)
            {
                if (c == '\\')
                {
                    slashes++;
                    continue;
                }
                if (c == '"')
                {
                    sb.Append('\\', slashes * 2 + 1);
                    sb.Append('"');
                }
                else
                {
                    sb.Append('\\', slashes);
                    sb.Append(c);
                }
                slashes = 0;
            }
            sb.Append('\\', slashes * 2);
            sb.Append('"');
            return sb.ToString();
        }

        public static Process StartProcess(string file, string arguments, string workingDirectory = null)
        {
            var info = new ProcessStartInfo(file, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            if (workingDirectory != null)
                info.WorkingDirectory = workingDirectory;
            // 깃이 로그인을 물으면 창 없는 프로세스라 영영 기다린다. 묻지 말고 실패하게.
            info.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";

            try
            {
                return Process.Start(info) ?? throw new MacBuildException($"{Path.GetFileName(file)} 를 실행하지 못했습니다.");
            }
            catch (System.ComponentModel.Win32Exception e)
            {
                var name = Path.GetFileNameWithoutExtension(file);
                var fix = name.StartsWith("ssh", StringComparison.Ordinal)
                    ? "윈도우 설정 › 선택적 기능에서 OpenSSH 클라이언트를 켜세요."
                    : $"{name} 를 설치하세요.";
                throw new MacBuildException($"{name} 를 찾지 못했습니다({e.Message}). {fix}");
            }
        }

        /// <summary>
        /// 프로세스를 띄워 출력 줄을 넘겨받고 끝 코드를 돌려준다. 취소하면 프로세스를 끄고 <see cref="OperationCanceledException"/>.
        /// </summary>
        public static async Task<int> RunAsync(string file, string arguments, Action<string> onLine, CancellationToken cancel, string workingDirectory = null)
        {
            using var process = StartProcess(file, arguments, workingDirectory);
            process.OutputDataReceived += (_, e) => { if (e.Data != null) onLine(e.Data.TrimEnd('\r')); };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) onLine(e.Data.TrimEnd('\r')); };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            process.StandardInput.Close();

            using (cancel.Register(() => Kill(process)))
                await Task.Run(() => process.WaitForExit()).ConfigureAwait(false);

            cancel.ThrowIfCancellationRequested();
            return process.ExitCode;
        }

        /// <summary>
        /// zsh 스크립트를 맥에 보내 돌리고 출력 줄과 끝 코드를 돌려준다. 스크립트는 명령줄이 아니라 표준 입력으로 가서
        /// 맥의 임시 파일(본인만 읽음)에 쓰인 뒤 실행되고 지워진다 — 안에 든 비밀번호가 프로세스 목록에 보이지 않고,
        /// 스크립트 속 명령이 표준 입력을 읽어도 스크립트를 먹지 않는다.
        /// </summary>
        public static async Task<(int Code, List<string> Lines)> RunRemoteScriptAsync(string script, int timeoutMs = 120_000)
        {
            const string command = "t=$(mktemp) && cat > \"$t\" && /bin/zsh \"$t\" </dev/null; c=$?; rm -f \"$t\"; exit $c";
            var lines = new List<string>();
            using var process = StartProcess(Ssh, SshArguments(command));
            process.OutputDataReceived += (_, e) => { if (e.Data != null) lock (lines) lines.Add(e.Data.TrimEnd('\r')); };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (lines) lines.Add(e.Data.TrimEnd('\r')); };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            var data = new UTF8Encoding(false).GetBytes(script.Replace("\r\n", "\n"));
            await process.StandardInput.BaseStream.WriteAsync(data, 0, data.Length).ConfigureAwait(false);
            process.StandardInput.Close();
            if (!await Task.Run(() => process.WaitForExit(timeoutMs)).ConfigureAwait(false))
            {
                Kill(process);
                throw new MacBuildException($"맥이 {timeoutMs / 1000}초 안에 끝내지 않았습니다.");
            }
            process.WaitForExit(); // 남은 출력 이벤트까지 받는다.
            lock (lines)
                return (process.ExitCode, new List<string>(lines));
        }

        /// <summary>맥 스크립트에 파일 내용을 넣는 줄. base64 라 내용에 어떤 글자가 있어도 스크립트가 깨지지 않는다.</summary>
        public static string RemoteFile(string remotePathExpression, byte[] data)
        {
            var b64 = Convert.ToBase64String(data, Base64FormattingOptions.InsertLineBreaks).Replace("\r\n", "\n");
            return $"base64 -D > {remotePathExpression} <<'TB_B64_END'\n{b64}\nTB_B64_END\n";
        }

        public static void Kill(Process process)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill();
            }
            catch (Exception)
            {
                // 이미 끝났다.
            }
        }
    }

    /// <summary>빌드 창에 메시지만 보이면 되는 실패.</summary>
    internal sealed class MacBuildException : Exception
    {
        public MacBuildException(string message) : base(message)
        {
        }
    }
}
