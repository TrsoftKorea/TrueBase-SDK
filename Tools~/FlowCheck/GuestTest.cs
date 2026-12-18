using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using TrueBase.Core.Auth;
using TrueBase.Core.Common;
using TrueBase.Core.Data;
using TrueBase.Core.Http;
using TrueBase.Core.Models;
using TrueBase.Unity;
using UnityEngine;

public sealed class GHttp : ISupabaseHttpClient
{
    public readonly Dictionary<string, bool> Anon = new Dictionary<string, bool>(); // 계정 → 게스트인지
    public readonly Dictionary<string, string> Tokens = new Dictionary<string, string>(); // refresh → 계정
    public string Note, NoteAcc; public bool NoteGetFail, NoteGetBusy, NoteGetBroken, RefreshFail; public readonly HashSet<string> Banned = new HashSet<string>(), Leaving = new HashSet<string>(); public int Guests, Seq; public bool AccessDead; public TaskCompletionSource<bool> HoldRefresh, HoldRowDelete, HoldLink; public readonly Dictionary<string, string> Rows = new Dictionary<string, string>(); public readonly List<string> Log = new List<string>();
    string Session(string acc) { var rt = "rt" + ++Seq; Tokens[rt] = acc; return "{\"access_token\":\"at-" + acc + "\",\"refresh_token\":\"" + rt + "\",\"expires_in\":3600,\"expires_at\":4000000000,\"token_type\":\"bearer\",\"user\":{\"id\":\"" + acc + "\",\"is_anonymous\":" + (Anon[acc] ? "true" : "false") + "}}"; }
    static SupabaseHttpResponse Ok(string b) => SupabaseHttpResponse.Success(200, b);
    public async Task<SupabaseHttpResponse> SendAsync(string m, string url, string body, Dictionary<string, string> h)
    {
        Log.Add(m + " " + url); await Task.Yield();
        var j = string.IsNullOrEmpty(body) || body[0] != '{' ? new JObject() : JObject.Parse(body);
        // 실제 서버의 요청 앞 검사처럼, 실려 온 기기 표시가 지금 기기와 다르면 거절한다.
        if (url.Contains("/rest/v1/") && !url.Contains("/user_sessions") && !url.Contains("/rpc/ts_session_heartbeat") && !url.Contains("/rpc/ts_mark_purchase_granted") && h != null && h.TryGetValue("x-session-token", out var dev) && Rows.TryGetValue(h["Authorization"].Replace("Bearer at-", ""), out var now) && now != dev) return SupabaseHttpResponse.Fail(409, "{\"code\":\"duplicate_login_detected\",\"message\":\"duplicate_login_detected\"}", "409");
        if (url.EndsWith("/auth/v1/signup")) { var a = "guest" + (char)('A' + Guests++); Anon[a] = true; return Ok(Session(a)); }
        if (url.Contains("grant_type=refresh_token"))
        {
            if (RefreshFail) return SupabaseHttpResponse.Fail(0, "", "Cannot connect");
            var rt = (string)j["refresh_token"]; if (!Tokens.TryGetValue(rt, out var a)) return new SupabaseHttpResponse(false, 400, "{\"error_code\":\"refresh_token_not_found\",\"msg\":\"Invalid Refresh Token: Refresh Token Not Found\"}", "Invalid Refresh Token: Refresh Token Not Found");
            if (Banned.Contains(a)) return new SupabaseHttpResponse(false, 403, "{\"error_code\":\"user_banned\",\"msg\":\"User is banned\"}", "user_banned"); Tokens.Remove(rt); var s = Session(a); if (HoldRefresh != null) await HoldRefresh.Task; AccessDead = false; return Ok(s);
        }
        if (m == "GET" && url.EndsWith("/auth/v1/user")) return Ok("{\"identities\":[{\"provider\":\"google\",\"identity_id\":\"ig\"},{\"provider\":\"apple\",\"identity_id\":\"ia\"}]}");
        if (m == "DELETE" && url.Contains("/auth/v1/user/identities/")) return Ok("{}");
        if (url.Contains("grant_type=id_token"))
        {
            var p = (string)j["provider"];
            if (j["link_identity"] != null && (bool)j["link_identity"]) { if (AccessDead) return SupabaseHttpResponse.Fail(401, "{\"msg\":\"JWT expired\"}", "401"); var a = h["Authorization"].Replace("Bearer at-", ""); Anon[a] = false; if (NoteAcc == a) Note = NoteAcc = null; var linked = Session(a); if (HoldLink != null) await HoldLink.Task; return Ok(linked); }
            Anon[p] = false; return Ok(Session(p));
        }
        if (url.EndsWith("ts_anon_recovery_get_refresh_token")) return NoteGetBroken ? SupabaseHttpResponse.Fail(404, "{\"message\":\"function not found\"}", "404") : NoteGetBusy ? SupabaseHttpResponse.Fail(500, "{\"code\":\"57014\",\"message\":\"canceling statement due to statement timeout\"}", "500") : NoteGetFail ? SupabaseHttpResponse.Fail(0, "", "Cannot connect") : Ok(Note == null ? "[]" : "[{\"refresh_token\":\"" + Note + "\"}]");
        if (url.EndsWith("ts_anon_recovery_upsert_refresh_token")) { Note = (string)j["p_refresh_token"]; NoteAcc = (string)j["p_account_id"]; return SupabaseHttpResponse.Success(204, ""); }
        if (url.EndsWith("ts_anon_recovery_delete_by_fingerprint")) { Note = NoteAcc = null; return SupabaseHttpResponse.Success(204, ""); }
        if (url.EndsWith("ts_request_withdrawal")) { Leaving.Add(h["Authorization"].Replace("Bearer at-", "")); return Ok("[{\"scheduled_at\":\"2099-01-01T00:00:00+00:00\"}]"); }
        if (url.Contains("ts_my_withdrawal_status") && Leaving.Contains(h["Authorization"].Replace("Bearer at-", ""))) return Ok("[{\"display_name\":\"\",\"withdrawn_at\":\"2099-01-01T00:00:00+00:00\",\"server_now\":\"2026-12-16T00:00:00+00:00\",\"is_scheduled\":true,\"seconds_remaining\":99999}]");
        if (url.Contains("ts_my_withdrawal_status")) return Ok("[{\"display_name\":\"\",\"withdrawn_at\":null,\"server_now\":\"2026-12-16T00:00:00+00:00\",\"is_scheduled\":false,\"seconds_remaining\":0}]");
        if (url.EndsWith("/functions/v1/withdrawal-cancel-issue")) return Ok("{\"ok\":true,\"cancel_token\":\"c\",\"expires_at\":\"2099-01-01T00:00:00Z\"}");
        if (url.Contains("/rpc/")) return Ok("{}");
        if (url.Contains("/rest/v1/user_sessions"))
        {
            var acc = h["Authorization"].Replace("Bearer at-", "");
            if (m == "POST") { Rows[acc] = (string)JArray.Parse(body)[0]["session_token"]; return SupabaseHttpResponse.Success(201, ""); }
            if (m == "DELETE") { if (HoldRowDelete != null) await HoldRowDelete.Task; if (!url.Contains("session_token=eq.") || url.Contains("session_token=eq." + (Rows.TryGetValue(acc, out var cur) ? cur : "?"))) Rows.Remove(acc); return SupabaseHttpResponse.Success(204, ""); }
            return Ok(Rows.TryGetValue(acc, out var tok) ? "[{\"session_token\":\"" + tok + "\"}]" : "[]");
        }
        return Ok("[]");
    }
}
public static class GuestTest
{
    const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
    static readonly Assembly Asm = typeof(Supabase).Assembly;
    static readonly Type Sdk = Asm.GetType("TrueBase.Unity.SupabaseSDK");
    static int _fail; static GHttp H;
    static void Check(bool ok, string what) { if (!ok) _fail++; Debug.Log($"[게스트시험] {(ok ? "통과" : "실패")} {what}"); }
    static void Set(string n, object v) => Sdk.GetField(n, F).SetValue(null, v);
    static void Fresh()
    {
        Set("_currentSession", null); foreach (var k in new[] { "LastSignInMethodKey", "AccountIdPlayerPrefsKey", "GuestAccountIdPlayerPrefsKey", "KeepAnonymousRecoveryNoteKey", "RefreshTokenKey", "LastAccessTokenKey", "AutoLoginBlockedKey" }) if (Sdk.GetField(k, F) is FieldInfo key) PlayerPrefs.DeleteKey((string)key.GetValue(null));
        H = new GHttp(); var net = Activator.CreateInstance(Asm.GetType("TrueBase.Unity.SessionTokenHttpClient"), H, "user_sessions", "1.0", null); var bt = Asm.GetType("TrueBase.Unity.Config.SupabaseUnityBootstrap"); var boot = Activator.CreateInstance(bt, true);
        var json = Activator.CreateInstance(Asm.GetTypes().First(t => t.Name == "UnitySupabaseJsonSerializer"), true);
        bt.GetProperty("AuthService").SetValue(boot, Activator.CreateInstance(typeof(SupabaseAuthService), "http://x", "k", net, json));
        bt.GetProperty("AnonymousRecoveryService").SetValue(boot, Activator.CreateInstance(typeof(SupabaseAnonymousRecoveryService), "http://x", "k", net, json));
        bt.GetProperty("PublicProfileService").SetValue(boot, new SupabasePublicProfileService("http://x", "k", (ISupabaseHttpClient)net, (TrueBase.ISupabaseJsonSerializer)json, "user_profiles", defaultServerCode: "GLOBAL"));
        bt.GetProperty("UserSessionService").SetValue(boot, new SupabaseUserSessionService("http://x", "k", (ISupabaseHttpClient)net, (TrueBase.ISupabaseJsonSerializer)json));
        bt.GetProperty("EdgeFunctionsService").SetValue(boot, new SupabaseEdgeFunctionsService("http://x", "k", (ISupabaseHttpClient)net, (TrueBase.ISupabaseJsonSerializer)json));
        Set("_bootstrap", boot); Sdk.GetMethod("ClearStoredWithdrawalCancelToken", F).Invoke(null, null); Sdk.GetMethod("ClearStoredWithdrawalGateStatus", F).Invoke(null, null);
    }
    static async Task<string> Guest() { var r = await Supabase.SignInAnonymouslyAsync(); _last = r.Reason; if (!r.IsSuccess) Debug.Log("[게스트시험]   게스트 로그인 실패 " + r.ErrorCode); return string.IsNullOrEmpty(Supabase.UserId) ? "실패:" + r.ErrorCode : Supabase.UserId; }
    static async Task Social(string p) { var r = p == "google" ? await Supabase.SignInWithGoogleIdTokenAsync("g.g.g") : await Supabase.SignInWithAppleIdTokenAsync("a.a.a", "n"); if (!r.IsSuccess) Debug.Log("[게스트시험]   " + p + " 실패 " + r.ErrorCode); Check(Supabase.UserId == p, "대조: " + p + " 로그인 " + Supabase.UserId); }
    static async Task<bool> SupabaseSDKRequestWithdrawal() { var r = await (Task<SupabaseResult<bool>>)Sdk.GetMethod("RequestWithdrawalAsync", F).Invoke(null, null); if (!r.IsSuccess) Debug.Log("[게스트시험]   탈퇴 신청 실패 " + r.ErrorCode); return r.IsSuccess; }
    static SupabaseSession Supabase_Session() => (SupabaseSession)Sdk.GetField("_currentSession", F).GetValue(null);
    static Delegate MakeFlush(Type type, Func<Task<SupabaseResult>> send) { var arg = System.Linq.Expressions.Expression.Parameter(type.GetGenericArguments()[0]); return System.Linq.Expressions.Expression.Lambda(type, System.Linq.Expressions.Expression.Invoke(System.Linq.Expressions.Expression.Constant(send)), arg).Compile(); }
    static void Unregister(string key) { var e = (System.Collections.IDictionary)Asm.GetType("TrueBase.Unity.UserSaveStaticSyncRegistry").GetField("Entries", F).GetValue(null); e.Remove(key); }
    static async Task WaitUntil(Func<bool> ok, string what) { for (var i = 0; i < 200 && !ok(); i++) await Task.Delay(10); Check(ok(), "대조: " + what); }
    static SupabaseReason _last; static bool Failed(string got, SupabaseReason why) => !Supabase.IsLoggedIn && got.StartsWith("실패:") && _last == why;
    // 앱을 껐다 켠 것 — 기기에 저장된 값은 그대로, 메모리의 로그인만 사라진다
    static void CloseApp() { Asm.GetType("TrueBase.Unity.SupabaseDuplicateSessionCoordinator").GetMethod("StopPolling", F).Invoke(null, null); Set("_currentSession", null); }
    static async Task Out() { await Supabase.SignOutFullyAsync(); Check(!Supabase.IsLoggedIn, "대조: 로그아웃"); }
    public static async void Run() { _fail = 0; try { await All(); } catch (Exception e) { _fail++; Debug.LogException(e); } Fresh(); Debug.Log($"[게스트시험] 끝 — 실패 {_fail}"); }
    static async Task All()
    {
        foreach (var p in new[] { "google", "apple" })
        {
            Fresh(); var a = await Guest(); await Out(); Check(H.NoteAcc == a, p + " 앞: 복구 정보가 A");
            await Social(p); await Out(); Check(H.NoteAcc == a, p + " 뒤에도 복구 정보는 A " + H.NoteAcc);
            var g = await Guest(); Check(g == a && H.Guests == 1, $"1 게스트 → {p} → 게스트: {a} → {g}, 만든 게스트 {H.Guests}"); Check(H.NoteAcc == a, "1 복구 정보 주인 " + H.NoteAcc);
            await Out(); g = await Guest(); Check(g == a && H.Guests == 1, "1 한 번 더 나갔다 와도 " + g);

            // 소셜 로그인이 기기에 저장된 채로(점검 등으로 세션만 끊김) 게스트를 누름
            Fresh(); a = await Guest(); await Out(); await Social(p); Set("_currentSession", null);
            g = await Guest(); Check(g == a && H.Guests == 1, $"2 {p} 저장된 채 게스트: {g}, 만든 게스트 {H.Guests}");

            // 게스트에 소셜을 연동하면 그 게스트는 소셜 계정이 됐다 — 게스트 버튼은 새 게스트
            Fresh(); a = await Guest(); var l = p == "google" ? await Supabase.LinkGoogleToGuestWithIdTokenAsync("g.g.g") : await Supabase.LinkAppleToGuestWithIdTokenAsync("a.a.a", "n"); Check(l.IsSuccess && Supabase.UserId == a && !H.Anon[a], $"대조: {p} 연동 {l.ErrorCode}");
            await Out(); g = await Guest(); Check(g != a && H.Guests == 2, $"3 {p} 연동한 뒤 게스트는 새 계정 {g}");

            // 복구 정보가 지워지지 않고 남은 연동 계정 — 그 계정으로 들어가면 안 된다
            Fresh(); a = await Guest(); await Out(); H.Anon[a] = false; await Social(p); await Out(); g = await Guest(); Check(g != a && H.Guests == 2 && H.NoteAcc == g, $"4 {p} 연동된 계정이 복구 정보에 남아도 새 게스트 {g}");

            // 통신 실패로 복구를 못 했으면 A 의 복구 정보를 지킨다
            Fresh(); a = await Guest(); await Out(); await Social(p); await Out(); H.NoteGetFail = true; g = await Guest(); H.NoteGetFail = false; Check(Failed(g, SupabaseReason.NetworkError) && H.Guests == 1 && H.NoteAcc == a, $"5 {p} 통신이 끊겨 복구를 못 물었으면 새 계정을 만들지 않고 실패 {g}, 만든 게스트 {H.Guests}");
            g = await Guest(); Check(g == a, $"5 {p} 다시 누르면 A 로 {g}");
            await Out(); await Social(p); await Out(); H.NoteGetBusy = true; g = await Guest(); H.NoteGetBusy = false; Check(Failed(g, SupabaseReason.NetworkError) && H.Guests == 1 && H.NoteAcc == a, $"5 {p} 서버가 바빠 복구를 못 물었어도(500) 새 계정 없이 실패 {g}"); g = await Guest(); Check(g == a, $"5 {p} 서버가 풀린 뒤 A 로 {g}");

            // 다른 게스트의 복구 정보를 지키는 중에 연동하면 — 그 정보는 앞 게스트 것이라 남긴다
            Fresh(); a = await Guest(); await Out(); H.NoteGetBroken = true; g = await Guest(); H.NoteGetBroken = false; Check(g != a && H.NoteAcc == a, "대조: 조회가 고장 나면 임시 게스트 " + g);
            l = p == "google" ? await Supabase.LinkGoogleToGuestWithIdTokenAsync("g.g.g") : await Supabase.LinkAppleToGuestWithIdTokenAsync("a.a.a", "n"); await Out(); Check(l.IsSuccess && H.NoteAcc == a, $"14 {p} 임시 게스트를 연동해도 앞 게스트의 복구 정보는 남음 {H.NoteAcc}"); g = await Guest(); Check(g == a, "14 그 뒤 게스트 " + g);

            // 앱을 오래 내려 뒀다 돌아와 바로 연동 — 끝난 토큰은 먼저 갱신한다
            Fresh(); a = await Guest(); Supabase_Session().expires_at = 1; H.AccessDead = true; l = p == "google" ? await Supabase.LinkGoogleToGuestWithIdTokenAsync("g.g.g") : await Supabase.LinkAppleToGuestWithIdTokenAsync("a.a.a", "n"); Check(l.IsSuccess && Supabase.UserId == a, $"15 {p} 토큰이 끝난 채 연동 {l.ErrorCode}");

            // 연동 응답을 기다리는 사이 세션이 끊김(중복 로그인·점검) — 늦은 응답이 로그인을 되살리지 않는다
            Fresh(); a = await Guest(); H.Log.Clear(); H.HoldLink = new TaskCompletionSource<bool>(); var late = p == "google" ? Supabase.LinkGoogleToGuestWithIdTokenAsync("g.g.g") : Supabase.LinkAppleToGuestWithIdTokenAsync("a.a.a", "n"); await WaitUntil(() => H.Log.Any(x => x.Contains("grant_type=id_token")), p + " 연동 요청이 나감"); Sdk.GetMethod("ClearSession", F).Invoke(null, new object[] { true, true, null }); H.HoldLink.SetResult(true); H.HoldLink = null; l = await late; Check(!l.IsSuccess && !Supabase.IsLoggedIn, $"20 {p} 늦은 연동 응답이 끊긴 로그인을 되살리지 않음 {l.ErrorCode}");

            // 저장 안 된 진행은 계정을 떠나기 전에 보낸다
            foreach (var how in new[] { "탈퇴 신청", "다른 계정으로 바로 로그인" })
            {
                Fresh(); var other = p == "google" ? "apple" : "google"; await Social(other); string sentAs = null; var dirty = true;
                Action<string, Func<bool>, Func<Task<SupabaseResult>>> reg = (k, has, send) => { var m = Asm.GetType("TrueBase.Unity.UserSaveStaticSyncRegistry").GetMethod("Register", F); var cause = m.GetParameters()[2].ParameterType; m.Invoke(null, new object[] { k, has, MakeFlush(cause, send), (Action)(() => dirty = false), null, null }); };
                reg("flowtest", () => dirty, async () => { await Task.Yield(); if (dirty) sentAs = Supabase.UserId; dirty = false; return SupabaseResult.Ok; });
                if (how == "탈퇴 신청") await SupabaseSDKRequestWithdrawal(); else await Social(p);
                Check(sentAs == other, $"16 {how} 전에 {other} 진행을 저장 {sentAs}"); Unregister("flowtest");
            }

            Fresh(); await Social(p); await Out(); g = await Guest(); Check(g == "guestA" && H.Guests == 1, $"6 {p} 만 쓰던 기기의 첫 게스트 {g}");

            // 소셜 계정의 탈퇴 신청이 게스트의 복구 정보를 덮지 않는다
            Fresh(); a = await Guest(); await Out(); await Social(p); var w = await SupabaseSDKRequestWithdrawal(); Check(w && H.Leaving.Contains(p), "대조: " + p + " 탈퇴 신청"); Check(H.NoteAcc == a, "7 " + p + " 탈퇴 신청 뒤 복구 정보 주인 " + H.NoteAcc); g = await Guest(); Check(g == a && H.Guests == 1, "7 그 뒤 게스트 " + g);

            // 옛 버전이 소셜 계정으로 덮어 둔 복구 정보(탈퇴 대기 중) — 막히지 않고 새 게스트
            Fresh(); await Social(p); H.Leaving.Add(p); H.Note = "old"; H.NoteAcc = p; H.Tokens["old"] = p; await Out(); g = await Guest(); Check(g == "guestA" && H.NoteAcc == g, $"8 {p} 로 덮인 옛 복구 정보 → 새 게스트 {g}, 주인 {H.NoteAcc}");

            // 탈퇴 예약·차단된 게스트는 새 계정으로 빠져나가지 않는다
            Fresh(); a = await Guest(); await Out(); H.Leaving.Add(a); await Social(p); await Out(); g = await Guest(); Check(H.Guests == 1 && Failed(g, SupabaseReason.WithdrawalGateBlocked), "9 탈퇴 대기 게스트 " + g);
            H.Leaving.Clear(); g = await Guest(); Check(g == a && H.Guests == 1, "9 취소 뒤 " + g);
            Fresh(); a = await Guest(); await Out(); H.Banned.Add(a); await Social(p); await Out(); H.Log.Clear(); g = await Guest(); Check(H.Guests == 1 && Failed(g, SupabaseReason.UserBanned), "10 차단 게스트 " + g);

            // 마지막 로그인 기록은 게스트인데 저장된 로그인이 소셜(다른 기기에서 연동 등)
            Fresh(); a = await Guest(); await Out(); await Social(p); Set("_currentSession", null); PlayerPrefs.SetInt((string)Sdk.GetField("LastSignInMethodKey", F).GetValue(null), 1); g = await Guest(); Check(g == a && H.Guests == 1, "11 저장된 로그인이 소셜 " + g);
        }

        // 게스트만 쓰는 기본 흐름
        Fresh(); var x = await Guest(); Set("_currentSession", null); var y = await Guest(); Check(x == y && H.Guests == 1, "12 앱 재시작 뒤 게스트 " + y);
        Set("_currentSession", null); PlayerPrefs.DeleteKey((string)Sdk.GetField("RefreshTokenKey", F).GetValue(null)); y = await Guest(); Check(x == y && H.Guests == 1, "12 재설치 뒤 게스트 " + y);
        H.Note = "dead"; Set("_currentSession", null); PlayerPrefs.DeleteKey((string)Sdk.GetField("RefreshTokenKey", F).GetValue(null)); y = await Guest(); Check(y == "guestB" && H.NoteAcc == y, "12 못 쓰는 복구 정보면 새 게스트 " + y);

        // 저장된 로그인의 갱신이 통신 실패로 안 됐다 — 새 게스트를 만들면 저장된 로그인이 덮여 앞 게스트를 잃는다
        Fresh(); x = await Guest(); Set("_currentSession", null); H.RefreshFail = true; y = await Guest(); H.RefreshFail = false; Check(Failed(y, SupabaseReason.NetworkError) && H.Guests == 1, $"17 갱신 통신 실패면 새 계정 없이 실패 {y}, 만든 게스트 {H.Guests}"); y = await Guest(); Check(x == y, "17 다시 누르면 " + y);
        Fresh(); x = await Guest(); H.Note = null; Set("_currentSession", null); H.RefreshFail = true; y = await Guest(); H.RefreshFail = false; Set("_currentSession", null); y = await Guest(); Check(x == y, "17 복구 정보가 없는 기기도 다시 누르면 " + y);

        // 로그아웃이 기다리다 포기한 갱신이 늦게 끝남 — 새 토큰을 복구 정보에 적어야 다음에 돌아온다
        Fresh(); x = await Guest(); Supabase_Session().expires_at = 1; H.HoldRefresh = new TaskCompletionSource<bool>(); H.Log.Clear(); _ = (Task<string>)Sdk.GetMethod("RefreshIfNearExpiryAsync", F).Invoke(null, null); await WaitUntil(() => H.Log.Any(l => l.Contains("grant_type=refresh_token")), "18 갱신 요청이 나감"); Sdk.GetMethod("ClearSession", F).Invoke(null, new object[] { true, true, null }); H.HoldRefresh.SetResult(true); H.HoldRefresh = null; await Task.Delay(200); y = await Guest(); Check(x == y, "18 로그아웃 뒤 늦게 끝난 갱신 → 게스트 " + y);

        // 로그아웃의 기기 표시 지우기가 다시 로그인한 뒤에 도착
        Fresh(); await Social("google"); await WaitUntil(() => H.Rows.ContainsKey("google"), "19 기기 표시가 등록됨"); H.Log.Clear(); H.HoldRowDelete = new TaskCompletionSource<bool>(); await Out(); await WaitUntil(() => H.Log.Any(l => l.StartsWith("DELETE") && l.Contains("user_sessions")), "19 로그아웃 정리 요청이 나감"); await Social("google"); await Task.Delay(300); H.HoldRowDelete.SetResult(true); H.HoldRowDelete = null; await Task.Delay(200); Check(H.Rows.ContainsKey("google"), "19 늦은 로그아웃 정리가 새 로그인의 기기 표시를 지우지 않음");
        await Out(); await Task.Delay(200); Check(!H.Rows.ContainsKey("google"), "19 로그아웃하면 기기 표시가 지워짐");

        // 나중에 들어온 기기가 이긴다 — 이 기기를 꺼 둔 사이 다른 기기가 들어왔어도, 이 기기를 다시 켜 들어오면 다른 기기가 밀려난다
        var kicked = 0; Action onKick = () => kicked++; Supabase.OnDuplicateLoginDetected += onKick;
        try
        {
            Fresh(); await Social("google"); await WaitUntil(() => H.Rows.ContainsKey("google"), "20 기기 표시가 등록됨"); await Task.Delay(100); CloseApp(); H.Rows["google"] = "other"; kicked = 0;
            var auto = await Supabase.TriggerAutoLoginAsync(); await Task.Delay(500); Check(auto.IsSuccess && Supabase.UserId == "google" && kicked == 0 && H.Rows["google"] != "other", "20 다른 기기가 쓰던 계정에 자동 로그인 → 이 기기가 들어옴 " + auto.ErrorCode + " 밀림 " + kicked);
            await Task.Delay(300); CloseApp(); auto = await Supabase.TriggerAutoLoginAsync(); await Task.Delay(500); Check(auto.IsSuccess && kicked == 0 && Supabase.IsLoggedIn, "20 그 뒤 껐다 켜도 그대로 들어옴 " + auto.ErrorCode);

            Fresh(); x = await Guest(); await WaitUntil(() => H.Rows.ContainsKey(x), "21 기기 표시가 등록됨"); await Task.Delay(100); CloseApp(); H.Rows[x] = "other"; kicked = 0;
            y = await Guest(); await Task.Delay(500); Check(x == y && kicked == 0 && Supabase.IsLoggedIn && H.Rows[x] != "other", "21 게스트로 다시 들어와도 같음 " + y + " 밀림 " + kicked);

            // 켜 둔 채로 다른 기기가 들어오면 이 기기가 밀려난다 — 토큰 갱신은 새로 들어온 것이 아니다
            Fresh(); await Social("google"); await WaitUntil(() => H.Rows.ContainsKey("google"), "22 기기 표시가 등록됨"); await Task.Delay(100); H.Rows["google"] = "other"; kicked = 0; Supabase_Session().expires_at = 1;
            await (Task<string>)Sdk.GetMethod("RefreshIfNearExpiryAsync", F).Invoke(null, null); await Task.Delay(500); Check(kicked == 1 && !Supabase.IsLoggedIn && H.Rows["google"] == "other", "22 쓰는 중에 다른 기기가 들어오면 밀려남 " + kicked);
            auto = await Supabase.TriggerAutoLoginAsync(); Check(auto.Reason == SupabaseReason.AutoLoginNoToken, "22 밀려난 기기는 자동 로그인으로 되밀지 않음 " + auto.ErrorCode);

            // 연동 해제를 기다리는 사이 밀려났으면 늦은 응답이 로그인을 되살려 상대를 되밀지 않는다
            foreach (var pushed in new[] { false, true })
            {
                Fresh(); await Social("google"); await WaitUntil(() => H.Rows.ContainsKey("google"), $"23 기기 표시가 등록됨 {pushed}"); await Task.Delay(100); H.Log.Clear(); H.HoldRefresh = new TaskCompletionSource<bool>();
                var un = (Task<SupabaseResult<bool>>)Sdk.GetMethod("UnlinkProviderAsync", F).Invoke(null, new object[] { "apple" }); await WaitUntil(() => H.Log.Any(q => q.Contains("grant_type=refresh_token")), $"23 해제 뒤 갱신 요청이 나감 {pushed}");
                if (pushed) { H.Rows["google"] = "other"; Sdk.GetMethod("RaiseDuplicateLoginDetected", F).Invoke(null, null); }
                H.HoldRefresh.SetResult(true); H.HoldRefresh = null; var ur = await un; await Task.Delay(500);
                Check(ur.IsSuccess && Supabase.IsLoggedIn == !pushed && (H.Rows["google"] == "other") == pushed, pushed ? "23 해제하는 사이 밀려난 기기가 되살아나지 않음" : "23 대조: 해제 뒤 로그인이 이어짐");
            }
        }
        finally { Supabase.OnDuplicateLoginDetected -= onKick; }
        
    }
}
