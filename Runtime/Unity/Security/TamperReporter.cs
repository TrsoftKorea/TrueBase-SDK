using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TrueBase.Core.Data;
using UnityEngine;

namespace TrueBase.Unity.Security
{
    /// <summary>
    /// 보호 값(<c>SafeInt</c> 등)이 메모리에서 바뀐 것을 모아 서버에 알린다. 게임은 그대로 돈다 — 막지도 값을 되돌리지도 않는다.
    /// </summary>
    internal static class TamperReporter
    {
        private const string UnknownField = "unknown";
        // 바뀐 값은 다시 쓸 때까지 읽을 때마다 걸린다. 같은 필드를 되풀이해 보내지 않는다.
        private const float RepeatSeconds = 600f;

        private static int _seen;
        private static string _accountId;
        private static readonly Dictionary<string, float> _sentAt = new();

        /// <summary>저장 주기마다 부른다. 그사이 어긋난 값을 읽은 적이 없으면 아무 일도 하지 않는다.</summary>
        /// <param name="findBroken">지금 어긋나 있는 데이터 필드를 찾는다. 이미 다른 값으로 덮였으면 비어 있다.</param>
        public static void Check(Func<List<string>> findBroken)
        {
            // 저장 경로에서 불린다. 알리는 일이 실패해도 저장은 그대로 가야 한다.
            try { CheckCore(findBroken); }
            catch (Exception e) { Debug.Log($"[Supabase.Tamper] 검사를 건너뜁니다: {e.Message}"); }
        }

        private static void CheckCore(Func<List<string>> findBroken)
        {
            var count = SafeGuard.BrokenReads;
            if (count == _seen) return;

            var accountId = SupabaseSDK.CurrentAccountId;
            if (string.IsNullOrEmpty(accountId)) { _seen = count; return; }
            if (accountId != _accountId)
            {
                _accountId = accountId;
                _sentAt.Clear();
            }

            var fields = findBroken();
            // 찾으며 읽은 것까지 이번 몫으로 친다.
            _seen = SafeGuard.BrokenReads;
            if (fields.Count == 0) fields.Add(UnknownField);

            var now = Time.realtimeSinceStartup;
            fields.RemoveAll(f => _sentAt.TryGetValue(f, out var at) && now - at < RepeatSeconds);
            if (fields.Count == 0) return;
            foreach (var f in fields) _sentAt[f] = now;
            _ = SendAsync(fields);
        }

        private static async Task SendAsync(List<string> fields)
        {
            try { await SupabaseSDK.TryReportTamperedFieldsAsync(fields); }
            catch (Exception e) { Debug.Log($"[Supabase.Tamper] 알리지 못했습니다: {e.Message}"); }
        }
    }
}
