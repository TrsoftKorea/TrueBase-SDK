using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace TrueBase.Editor.MacBuild
{
    /// <summary>맥 접속 확인과 이 PC 의 접속 키 등록.</summary>
    internal static class MacBuildConnection
    {
        public static async Task<(bool Ok, string Message)> CheckAsync()
        {
            if (!MacBuildSettings.IsConfigured)
                return (false, "맥 연결 값을 아직 받지 못했습니다.");

            var output = new StringBuilder();
            int code;
            try
            {
                var script = MacBuildShell.RemotePath(MacBuildSettings.RemoteCommand);
                code = await MacBuildShell.RunAsync(MacBuildShell.Ssh,
                    MacBuildShell.SshArguments($"test -f {script} && echo script-ok || echo script-missing"),
                    line => { lock (output) output.AppendLine(line); }, CancellationToken.None);
            }
            catch (Exception e)
            {
                return (false, e.Message);
            }

            var text = output.ToString();
            if (code == 0 && (text.Contains("script-ok") || text.Contains("script-missing")))
            {
                // 접속되면 맥 빌드 명령을 이 패키지 판으로 맞춘다 — 새 맥도 여기서 명령이 깔린다.
                var (state, message) = await MacBuildScripts.EnsureAsync();
                if (message != null)
                {
                    if (state == MacScriptsState.Failed)
                        UnityEngine.Debug.LogWarning("[맥에서 빌드] " + message);
                    else
                        UnityEngine.Debug.Log("[맥에서 빌드] " + message);
                }
                if (text.Contains("script-ok") || state == MacScriptsState.Installed)
                    return (true, "연결됨");
                return (false, state == MacScriptsState.Failed
                    ? message
                    : $"접속은 되지만 맥에 빌드 명령이 없습니다: {MacBuildSettings.RemoteCommand}");
            }
            if (text.Contains("Permission denied"))
                return (false, "이 PC 가 맥에 등록되지 않았습니다. 「이 PC 등록」을 누르세요.");
            return (false, "맥에 접속하지 못했습니다. 맥이 켜져 있는지, 원격 로그인이 켜져 있는지, 운영 콘솔의 맥 주소가 맞는지 확인하세요.\n" + text.Trim());
        }

        /// <summary>
        /// 접속 키가 없으면 만들고, 맥 비밀번호를 한 번 묻는 창을 띄워 공개 키를 맥에 넣는다.
        /// 비밀번호는 그 창의 ssh 가 직접 묻는다 — 에디터는 받지 않는다.
        /// </summary>
        public static void RegisterThisPc()
        {
            if (!MacBuildSettings.IsConfigured)
            {
                EditorUtility.DisplayDialog("맥에서 빌드", "맥 연결 값을 아직 받지 못했습니다.", "확인");
                return;
            }

            string publicKey;
            try
            {
                publicKey = EnsureKey();
            }
            catch (MacBuildException e)
            {
                EditorUtility.DisplayDialog("맥에서 빌드", e.Message, "확인");
                return;
            }

            // 이미 있는 키는 다시 넣지 않는다. 파일 끝에 줄바꿈이 없을 때 키가 앞 줄에 붙지 않게 빈 줄을 먼저 넣는다(빈 줄은 무시된다).
            // cmd 가 따옴표 짝으로 && 를 가르므로 이 명령에는 큰따옴표를 쓰지 않는다.
            const string remote = "mkdir -p ~/.ssh && chmod 700 ~/.ssh && touch ~/.ssh/authorized_keys && cat > ~/.ssh/.truebase_key && " +
                                  "{ grep -qxFf ~/.ssh/.truebase_key ~/.ssh/authorized_keys || { echo >> ~/.ssh/authorized_keys; cat ~/.ssh/.truebase_key >> ~/.ssh/authorized_keys; }; } && " +
                                  "rm -f ~/.ssh/.truebase_key && chmod 600 ~/.ssh/authorized_keys && echo REGISTERED";
            var sshArgs = MacBuildShell.Join(new[] { "-o", "StrictHostKeyChecking=accept-new", MacBuildSettings.Target, remote });

            if (Application.platform == RuntimePlatform.WindowsEditor)
            {
                if (!EditorUtility.DisplayDialog("이 PC 등록",
                        $"새 창이 열리면 맥({MacBuildSettings.Target})의 로그인 비밀번호를 넣으세요.\nREGISTERED 가 보이면 창을 닫고 「다시 확인」을 누르세요.",
                        "창 열기", "취소"))
                    return;

                var line = $"type {MacBuildShell.Quote(publicKey)} | {MacBuildShell.Quote(MacBuildShell.Ssh)} {sshArgs}";
                Process.Start(new ProcessStartInfo("cmd.exe", "/k \"" + line + "\"") { UseShellExecute = true });
                return;
            }

            var command = $"cat '{publicKey}' | ssh -o StrictHostKeyChecking=accept-new {MacBuildSettings.Target} '{remote}'";
            EditorGUIUtility.systemCopyBuffer = command;
            EditorUtility.DisplayDialog("이 PC 등록", "터미널에 붙여 넣고 맥 비밀번호를 넣으세요. 명령을 복사해 두었습니다.\n\n" + command, "확인");
        }

        /// <summary>쓸 공개 키 경로. 설정한 키 → 기본 키 → 새로 만든 ed25519 순.</summary>
        private static string EnsureKey()
        {
            var configured = MacBuildSettings.KeyFile;
            if (configured.Length > 0)
            {
                var pub = configured + ".pub";
                if (!File.Exists(pub))
                    throw new MacBuildException($"공개 키 파일이 없습니다: {pub}");
                return pub;
            }

            var sshFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
            foreach (var name in new[] { "id_ed25519", "id_ecdsa", "id_rsa" })
            {
                var pub = Path.Combine(sshFolder, name + ".pub");
                if (File.Exists(pub) && File.Exists(Path.Combine(sshFolder, name)))
                    return pub;
            }

            Directory.CreateDirectory(sshFolder);
            var key = Path.Combine(sshFolder, "id_ed25519");
            using var process = MacBuildShell.StartProcess(MacBuildShell.SshKeygen, MacBuildShell.Join(new[] { "-t", "ed25519", "-N", "", "-q", "-f", key }));
            process.StandardInput.Close();
            var error = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0 || !File.Exists(key + ".pub"))
                throw new MacBuildException("접속 키를 만들지 못했습니다. " + error.Trim());
            return key + ".pub";
        }
    }
}
