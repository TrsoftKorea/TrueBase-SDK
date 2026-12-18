using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace SdkAudit
{
    /// <summary>
    /// R24 맥 명령 판. 맥 빌드 명령(<c>MacBuild~/Editor/Mac~</c>)은 창이 맥의 VERSION 과 판·해시를 비교해 맥에 올린다.
    /// 명령을 고치고 판을 안 올리면 맥은 옛 명령으로 계속 빌드하고 아무 신호도 없다. 둘째 줄의 해시가 지금 명령과
    /// 다르거나, 마지막 커밋에서 명령이 바뀌었는데 판이 그 커밋 판 + 1 이 아니면 막는다.
    /// </summary>
    public static class MacScriptRules
    {
        private const string Relative = "MacBuild~/Editor/Mac~";

        public static void Run(AuditContext ctx)
        {
            var folder = Path.Combine(ctx.Root, "MacBuild~", "Editor", "Mac~");
            var versionFile = Path.Combine(folder, "VERSION");
            if (!File.Exists(versionFile))
            {
                ctx.Report.Error($"[R24 맥 명령 판] {Relative}/VERSION 이 없습니다.");
                return;
            }

            var error = Check(File.ReadAllText(versionFile), Hash(folder), HeadVersion(ctx.Root));
            if (error != null)
                ctx.Report.Error($"[R24 맥 명령 판] {error}");
        }

        /// <summary>
        /// 판 파일(<paramref name="versionText"/>)이 지금 명령 해시와 마지막 커밋의 판 파일(없으면 null)에 맞는지. 맞으면 null.
        /// </summary>
        public static string Check(string versionText, string hash, string headVersionText)
        {
            var (version, recorded) = Parse(versionText);
            if (version == null)
                return $"{Relative}/VERSION 첫 줄이 판 번호(정수)가 아닙니다.";

            var (headVersion, headHash) = headVersionText == null ? (null, null) : Parse(headVersionText);
            var changedSinceHead = headVersion != null && headHash != hash;
            var expected = changedSinceHead ? headVersion + 1 : headVersion ?? version;

            if (recorded != hash || version != expected)
                return $"맥 빌드 명령과 판이 맞지 않습니다. 올리지 않으면 맥에 안 갑니다. " +
                       $"{Relative}/VERSION 을 두 줄로: {expected} / {hash}" +
                       (headVersion == null ? "" : changedSinceHead
                           ? $" (마지막 커밋 판 {headVersion} 에서 명령이 바뀌어 한 단계 올림)"
                           : $" (마지막 커밋 판 {headVersion} 과 명령이 같음)");
            return null;
        }

        private static (int? Version, string Hash) Parse(string text)
        {
            var lines = text.Replace("\r\n", "\n").Split('\n');
            var version = int.TryParse(lines[0].Trim(), out var v) ? v : (int?)null;
            return (version, lines.Length > 1 ? lines[1].Trim() : "");
        }

        /// <summary>마지막 커밋의 판 파일. 커밋에 없거나 깃을 못 부르면 null — 처음 만드는 판은 비교할 것이 없다.</summary>
        private static string HeadVersion(string root)
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo("git", $"show HEAD:{Relative}/VERSION")
                {
                    WorkingDirectory = root,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                })!;
                var output = p.StandardOutput.ReadToEnd();
                p.StandardError.ReadToEnd();
                p.WaitForExit();
                return p.ExitCode == 0 ? output : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>VERSION 을 뺀 파일을 이름 순으로, 줄 끝을 LF 로 맞춰 이은 sha256 — 창이 맥에 보내는 내용과 같다.</summary>
        public static string Hash(string folder)
        {
            var sb = new StringBuilder();
            foreach (var file in Directory.GetFiles(folder).Where(f => Path.GetFileName(f) != "VERSION").OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal))
                sb.Append(Path.GetFileName(file)).Append('\n').Append(File.ReadAllText(file).Replace("\r\n", "\n")).Append('\n');
            using var sha = SHA256.Create();
            return "sha256:" + Convert.ToHexString(sha.ComputeHash(new UTF8Encoding(false).GetBytes(sb.ToString()))).ToLowerInvariant();
        }
    }
}
