using TrueBase.Core.Auth;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TrueBase.Core.Common;
using TrueBase.Core.Data;
using TrueBase.Core.Http;
using TrueBase.Core.Models;
using TrueBase.Unity;
using UnityEngine;

[Serializable] public class MixStage { public int hp; public string tag; public MixStage() { } public MixStage(int h, string t) { hp = h; tag = t; } }
public sealed class MixSave : StaticUserSave<MixSave.Row>
{
    public static readonly MixSave Instance = new MixSave();
    [Serializable, JsonObject(MemberSerialization.Fields)]
    public sealed class Row
    {
        [DataColumn("level")] internal int level;
        [DataColumn("nick")] internal string nick;
        [DataColumn("items"), AutoDefault(0)] internal AutoList<int> items = new AutoList<int>();
        [DataColumn("bag"), AutoDefault(0)] internal AutoDict<string, int> bag = new AutoDict<string, int>();
        [DataColumn("stages"), AutoDefault] internal AutoList<MixStage> stages = new AutoList<MixStage>();
        [DataColumn("grid"), AutoDefault(0)] internal AutoList2D<int> grid = new AutoList2D<int>();
        [DataColumn("deep"), AutoDefault(0)] internal AutoDict2D<string, string, int> deep = new AutoDict2D<string, string, int>();
        [DataColumn("plain")] internal List<int> plain = new List<int>();
        [DataColumn("info")] internal MixStage info;
        [DataColumn("slots"), AutoDefault(-1, "빈칸")] internal AutoList<MixStage> slots = new AutoList<MixStage>();
        [DataColumn("cells"), AutoDefault(-1, "빈칸")] internal AutoList2D<MixStage> cells = new AutoList2D<MixStage>();
        [DataColumn("updated_at")] internal string updated_at;
    }
    public Row R => Current;
}
public sealed class MixHttp : ISupabaseHttpClient
{
    public string Acc; public readonly Dictionary<string, JObject> Rows = new Dictionary<string, JObject>();
    public static JObject Blank() => JObject.Parse("{\"level\":0,\"nick\":null,\"items\":null,\"bag\":null,\"stages\":null,\"grid\":null,\"deep\":null,\"plain\":null,\"info\":null,\"slots\":null,\"cells\":null,\"updated_at\":\"2026-12-16T00:00:00+00:00\"}");
    public async Task<SupabaseHttpResponse> SendAsync(string method, string url, string body, Dictionary<string, string> h)
    {
        await Task.Yield();
        if (url.Contains("ts_user_data_reset_pending")) return SupabaseHttpResponse.Success(200, "null");
        if (url.Contains("ts_ensure_my_row")) { if (!Rows.ContainsKey(Acc)) Rows[Acc] = Blank(); return SupabaseHttpResponse.Success(204, ""); }
        if (url.Contains("/rpc/")) return SupabaseHttpResponse.Success(204, "");
        if (method == "GET") return SupabaseHttpResponse.Success(200, Rows.TryGetValue(Acc, out var r) ? "[" + r.ToString(Formatting.None) + "]" : "[]");
        if (method == "PATCH")
        {
            if (!Rows.ContainsKey(Acc)) Rows[Acc] = Blank();
            foreach (var p in JObject.Parse(body)) Rows[Acc][p.Key] = p.Value;
            return SupabaseHttpResponse.Success(200, "[" + Rows[Acc].ToString(Formatting.None) + "]");
        }
        return new SupabaseHttpResponse(false, 500, "?", "?");
    }
}
public static class SaveMixTest
{
    const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
    static readonly Assembly Asm = typeof(Supabase).Assembly;
    static readonly Type Sdk = Asm.GetType("TrueBase.Unity.SupabaseSDK");
    static int _fail; static MixHttp H; static INanooSaveSyncable N => MixSave.Instance; static MixSave.Row R => MixSave.Instance.R;
    static void Check(bool ok, string what) { if (!ok) _fail++; Debug.Log($"[섞임시험] {(ok ? "통과" : "실패")} {what}"); }
    static void ResetAll() { var m = Asm.GetType("TrueBase.Unity.UserSaveStaticSyncRegistry").GetMethods(F).First(x => x.Name == "ResetAll"); m.Invoke(null, m.GetParameters().Select(_ => (object)null).ToArray()); }
    static void Out() { ResetAll(); Sdk.GetField("_currentSession", F).SetValue(null, null); }
    static void In(string acc) { H.Acc = acc; Sdk.GetField("_currentSession", F).SetValue(null, JsonConvert.DeserializeObject<SupabaseSession>("{\"access_token\":\"t\",\"refresh_token\":\"r\",\"expires_at\":4000000000,\"user\":{\"id\":\"" + acc + "\"}}")); PlayerPrefs.SetString((string)Sdk.GetField("SessionTokenPlayerPrefsKeyPrefix", F).GetValue(null) + acc, "tok"); }
    static void Restart()
    {
        Out(); var t = typeof(StaticUserSave<MixSave.Row>);
        foreach (var n in new[] { "_loadFallback", "_syncBaseline", "_nanooLastLoaded", "_newUserCarriedForAccount" }) t.GetField(n, F)?.SetValue(MixSave.Instance, null);
        t.GetField("_fallbackCaptured", F).SetValue(MixSave.Instance, false);
        H.Rows.Clear(); H.Rows["A"] = JObject.Parse("{\"level\":9,\"nick\":\"에이\",\"items\":[5,6,7],\"bag\":{\"gold\":100},\"stages\":[{\"hp\":1,\"tag\":\"a\"},{\"hp\":2,\"tag\":\"a\"}],\"grid\":[[1,2],[3]],\"deep\":{\"x\":{\"y\":4}},\"plain\":[8,8],\"info\":{\"hp\":3,\"tag\":\"a\"},\"slots\":[{\"hp\":4,\"tag\":\"a\"}],\"updated_at\":\"2026-12-16T00:00:00+00:00\"}");
    }
    // 로그인 직후 동기화 — 행이 있으면 서버 쪽 적용, 없으면 새 게임(플레이나누도 비어 있음)
    static async Task Sync() { var s = await N.NanooLoadWithStateAsync(); if (s.hasRow) N.NanooApplyLastLoaded(); else await N.TryLoadAsync(); }
    static async Task<SupabaseLoadResult> Load() { var r = await Supabase.LoadUserSaveAsync(); if (!r.IsSuccess) Check(false, "대조: 로드 " + H.Acc + " " + r.ErrorCode); return r; }
    static string J(object o) => JsonConvert.SerializeObject(o);
    static string All() => J(R);
    static bool Clean(string acc) { var mine = J(new { R.level, R.nick, R.items, R.bag, R.stages, R.grid, R.deep, R.plain, R.info, R.slots }); var srv = H.Rows[acc]; var cols = new[] { "nick", "items", "bag", "stages", "grid", "deep", "plain", "info", "slots" }; var dirty = cols.Where(c => srv[c].Type != JTokenType.Null && srv[c].HasValues || srv[c].Type == JTokenType.String).ToArray(); Debug.Log($"[섞임시험]   {acc} 화면 {mine} 서버에 값 든 칸 [{string.Join(",", dirty)}]"); return R.nick == null && R.items.Count == 0 && R.bag.Count == 0 && R.stages.Count == 0 && R.grid.Count == 0 && R.deep.Count == 0 && (R.plain == null || R.plain.Count == 0) && R.info == null && R.slots.Count == 0 && dirty.Length == 0; }

    public static async void Run() { _fail = 0; try { await RunAll(); } catch (Exception e) { _fail++; Debug.LogException(e); } Debug.Log($"[섞임시험] 끝 — 실패 {_fail}"); }
    static async Task RunAll()
    {
        H = new MixHttp();
        var bt = Asm.GetType("TrueBase.Unity.Config.SupabaseUnityBootstrap"); var boot = Activator.CreateInstance(bt, true);
        var json = Activator.CreateInstance(Asm.GetTypes().First(t => t.Name == "UnitySupabaseJsonSerializer"), true);
        bt.GetProperty("UserDataService").SetValue(boot, Activator.CreateInstance(typeof(SupabaseUserDataService), "http://x", "k", H, json));
        Sdk.GetField("_bootstrap", F).SetValue(null, boot); Sdk.GetField("_userSaves", F).SetValue(null, null);

        Restart(); In("A"); await Sync(); await Load(); Check(R.items[0] == 5 && R.nick == "에이", "대조: A 값이 로드됨");
        Out(); In("B"); await Sync(); var lb = await Load(); Check(Clean("B"), "1 병행: A → 로그아웃 → 새 계정 B 가 깨끗함"); Check(lb.IsNewUser, "1 새 계정으로 알림");

        Restart(); H.Rows["B"] = MixHttp.Blank(); In("A"); await Sync(); await Load(); Out(); In("B"); await Sync(); await Load(); Check(Clean("B"), "2 병행: 빈 칸만 있는 기존 계정 B 가 깨끗함");

        Restart(); In("A"); await Sync(); await Load(); R.items[1] = 0; R.bag["gold"] = 0; var sv = await Supabase.SaveNowAsync(); Out(); In("A"); await Sync(); await Load();
        Check(R.items[1] == 0 && R.bag["gold"] == 0 && (int)H.Rows["A"]["items"][1] == 0, $"3 병행: 다 쓴 아이템이 같은 계정 재로그인에 되살아나지 않음 {R.items[1]}/{R.bag["gold"]} {sv.ErrorCode}");

        Restart(); In("A"); await Sync();
        R.items.EnsureCount(5); R.items[4] = 44; R.items[1] = 61; R.bag["start"] = 3; R.stages[2] = new MixStage(50, "init"); R.stages[0] = new MixStage(51, "init"); R.stages[1].hp = 777; R.grid[2, 1] = 9; R.deep["n", "m"] = 2; R.info = new MixStage(1, "init");
        await Load(); Check(R.items[0] == 5 && R.items[1] == 6 && R.items[4] == 44 && R.bag["gold"] == 100 && R.bag["start"] == 3 && R.stages[0].tag == "a" && R.stages[2].tag == "init", "4 병행: A 는 서버 값 유지 + 빈 곳만 초기값 " + All());
        Out(); In("B"); await Sync(); await Load(); Debug.Log("[섞임시험]   B " + All());
        Check(R.items.Count == 5 && R.items[4] == 44 && R.items[1] == 61 && R.bag["start"] == 3 && R.stages[2]?.tag == "init" && R.stages[0]?.hp == 51 && R.grid[2, 1] == 9 && R.deep["n", "m"] == 2 && R.info?.tag == "init" && (int)H.Rows["B"]["items"][4] == 44, "5 병행: 로드 전 초기값은 B 에도 적용·저장");
        Check(R.items[0] == 0 && R.items[2] == 0 && !R.bag.ContainsKey("gold") && R.stages[1] == null && R.grid[0, 0] == 0 && !R.deep.ContainsKey("x") && R.nick == null && (R.plain == null || R.plain.Count == 0), "5 그때도 A 값은 안 섞임");

        Restart(); In("A"); await Sync(); AddGrant("items[0]", 10); AddGrant("bag.gold", 10); Check(R.items[0] == 15, "6 대조: 우편 지급 반영"); await Load(); Out(); In("B"); await Sync(); await Load(); Check(Clean("B"), "6 로드 전에 받은 우편 지급분이 B 에 안 섞임");

        Restart(); R.items[2] = 33; R.bag["start"] = 3; In("B"); await Sync(); await Load(); Check(R.items[2] == 33 && R.bag["start"] == 3, "7 병행: 로그인 전에 넣은 초기값도 새 계정에 적용 " + J(R.items));
        Out(); In("C"); await Sync(); await Load(); Check(R.items[2] == 33 && R.bag["start"] == 3, "7 다음 계정에도 적용");

        Restart(); In("A"); await Sync(); R.items[0] = 500; R.bag["gold"] = 900; await Supabase.SaveNowAsync(); await Sync(); R.items[0] = 600; Out(); In("B"); await Sync(); await Load(); Check(Clean("B"), "8 병행: 로드를 안 부르고 놀다 계정 연동(재동기화)한 뒤에도 B 가 깨끗함");

        var nanooJson = "{\"level\":7,\"items\":[1,2],\"bag\":{\"gem\":4}}"; Restart(); H.Rows.Clear(); In("A"); await N.NanooLoadWithStateAsync(); await N.NanooPatchFromEmptyAsync(nanooJson); await Load(); Check(R.items[1] == 2 && R.bag["gem"] == 4, "9 대조: 나누 데이터 이관"); Out(); In("B"); await Sync(); await Load(); Check(Clean("B"), "9 이관한 A → 새 계정 B 가 깨끗함");

        Restart(); In("A"); R.items[3] = 8; await Load(); Check(R.items[3] == 8 && R.items[0] == 5, "10 나누 없는 게임: 초기값 적용"); Out(); In("B"); await Load(); Check(R.items[3] == 8 && R.items[0] == 0 && R.bag.Count == 0 && R.nick == null, "10 나누 없는 게임: B 에는 초기값만 " + All());
        Restart(); In("A"); await Load(); Out(); In("B"); await Load(); Check(Clean("B"), "11 나누 없는 게임: 새 계정 B 가 깨끗함");

        Restart(); In("A"); await Sync(); R.items[4] = 44; await Load(); await Supabase.DeleteUserSaveAsync(); Out(); In("B"); await Sync(); await Load(); Check(Clean("B"), "12 세이브를 지우면 초기값도 버려짐");
        // 일반 컬렉션은 인스턴스를 바꾸지 않고 제자리에서 고친다
        Restart(); H.Rows["A"]["plain"] = null; In("A"); await Sync(); R.plain.Add(1); R.plain.Add(2); await Load(); Check(J(R.plain) == "[1,2]", "13 병행: 로드 전에 일반 리스트에 넣은 초기값 " + J(R.plain)); Out(); In("B"); await Sync(); await Load(); Check(J(R.plain) == "[1,2]", "13 다음 계정에도 적용 " + J(R.plain));
        Restart(); In("A"); await Sync(); R.plain.Add(1); await Load(); Check(J(R.plain) == "[8,8]", "대조: 서버에 값이 있으면 서버 값 " + J(R.plain)); Out(); In("B"); await Sync(); await Load(); Check(Clean("B"), "14 A 의 서버 값이 든 일반 리스트를 로드 전에 고쳐도 B 에 안 섞임");
        Restart(); R.plain.Add(7); R.info = new MixStage(1, "init"); In("A"); await Sync(); Out(); In("B"); await Sync(); await Load(); Check(J(R.plain) == "[7]" && R.info?.tag == "init", "15 로그인 전 초기값은 로드 전에 로그아웃해도 다음 계정에 적용 " + J(R.plain)); Out(); In("C"); await Sync(); await Load(); Check(J(R.plain) == "[7]" && R.info?.tag == "init", "15 그다음 계정에도 적용 " + J(R.plain));
        Restart(); R.slots[1] = new MixStage(7, "init"); In("A"); await Sync(); R.slots[3] = new MixStage(9, "init"); await Load(); Out(); In("B"); await Sync(); await Load(); Check(R.slots[1]?.hp == 7 && R.slots[3]?.hp == 9 && R.slots[0]?.hp == -1 && R.slots[2]?.hp == -1, "16 초기값을 두 번에 나눠 넣어도 앞의 것이 남고 빈자리는 기본값 " + J(R.slots));
        foreach (var empty in new[] { "null", "[]" })
        {
            Restart(); H.Rows["A"]["cells"] = JArray.Parse("[[{\"hp\":6,\"tag\":\"a\"},{\"hp\":6,\"tag\":\"a\"}]]"); H.Rows["B"] = MixHttp.Blank(); H.Rows["B"]["slots"] = JToken.Parse(empty); H.Rows["B"]["cells"] = JToken.Parse(empty);
            In("A"); await Sync(); R.slots[3] = new MixStage(9, "init"); R.cells[0, 3] = new MixStage(9, "init"); await Load(); Out(); In("B"); await Sync(); await Load();
            Check(R.slots.Count == 4 && R.slots.All(x => x != null) && R.slots[0].hp == -1 && R.slots[3].hp == 9, "17 서버 값 " + empty + ": 앞 계정 값이 있던 자리는 null 이 아니라 기본값 " + J(R.slots));
            Check(R.cells.Row(0).Count == 4 && R.cells.Row(0).All(x => x != null) && R.cells[0, 0].hp == -1 && R.cells[0, 3].hp == 9, "17 서버 값 " + empty + ": 2차원도 같음 " + J(R.cells));
        }
        Restart(); Out();
    }
    static void AddGrant(string key, long n)
    {
        var i = Asm.GetType("TrueBase.Unity.IUserSaveOperations"); var mark = i.GetMethod("BeginServerAdd").Invoke(MixSave.Instance, null); i.GetMethod("ApplyServerAdd").Invoke(MixSave.Instance, new[] { key, n, mark });
    }
}
