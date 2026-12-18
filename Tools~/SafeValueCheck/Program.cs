using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using TrueBase.Core.Data;
using TrueBase.Editor;

// 같은 데이터를 보통 타입 줄(Plain)과 보호 타입 줄(Safe)에 넣고 결과가 같은지 본다.
internal enum Crop { None, Carrot, Potato }

internal sealed class Hero { public SafeInt Level; public string Name; }
internal sealed class PlainHero { public int Level; public string Name; }

[JsonObject(MemberSerialization.Fields)]
internal sealed class Safe
{
    [DataColumn("gold")] internal SafeInt gold = 5;
    [DataColumn("gem")] internal SafeLong gem;
    [DataColumn("exp")] internal SafeDouble exp;
    [DataColumn("rate")] internal SafeFloat rate;
    [DataColumn("ads")] internal SafeBool ads;
    [DataColumn("items")] [AutoDefault(-1)] internal AutoList<SafeInt> items = new AutoList<SafeInt>();
    [DataColumn("grid")] internal AutoList2D<SafeInt> grid = new AutoList2D<SafeInt>();
    [DataColumn("crops")] [AutoDefault(0)] internal AutoDict<Crop, SafeInt> crops = new AutoDict<Crop, SafeInt>();
    [DataColumn("deep")] internal AutoDict2D<string, int, SafeBool> deep = new AutoDict2D<string, int, SafeBool>();
    [DataColumn("heroes")] internal AutoDict<string, Hero> heroes = new AutoDict<string, Hero>();
    [DataColumn("times")] [AutoDefault(0d)] internal AutoList<SafeDouble> times = new AutoList<SafeDouble>();
}

[JsonObject(MemberSerialization.Fields)]
internal sealed class Plain
{
    [DataColumn("gold")] internal int gold = 5;
    [DataColumn("gem")] internal long gem;
    [DataColumn("exp")] internal double exp;
    [DataColumn("rate")] internal float rate;
    [DataColumn("ads")] internal bool ads;
    [DataColumn("items")] [AutoDefault(-1)] internal AutoList<int> items = new AutoList<int>();
    [DataColumn("grid")] internal AutoList2D<int> grid = new AutoList2D<int>();
    [DataColumn("crops")] [AutoDefault(0)] internal AutoDict<Crop, int> crops = new AutoDict<Crop, int>();
    [DataColumn("deep")] internal AutoDict2D<string, int, bool> deep = new AutoDict2D<string, int, bool>();
    [DataColumn("heroes")] internal AutoDict<string, PlainHero> heroes = new AutoDict<string, PlainHero>();
    [DataColumn("times")] [AutoDefault(0d)] internal AutoList<double> times = new AutoList<double>();
}

internal static class Program
{
    private static int _failed;

    private static void Same(string name, object safe, object plain)
    {
        var a = safe as string ?? JsonConvert.SerializeObject(safe);
        var b = plain as string ?? JsonConvert.SerializeObject(plain);
        var ok = a == b;
        if (!ok) _failed++;
        Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {name}{(ok ? "" : $"\n      보호: {a}\n      보통: {b}")}");
    }

    private static string Try(Func<object> f)
    {
        try { return JsonConvert.SerializeObject(f()); }
        catch (Exception e) { return "예외:" + (e is JsonException ? "Json" : e.GetType().Name); }
    }

    private const string Data = "{\"gold\":7,\"gem\":9007199254740993,\"exp\":1.5,\"rate\":0.1,\"ads\":true,\"items\":[1,2,3],\"grid\":[[1,2],[3]],"
        + "\"crops\":{\"Carrot\":4},\"deep\":{\"a\":{\"1\":true}},\"heroes\":{\"Rui\":{\"Level\":3,\"Name\":\"루이\"}},\"times\":[0.0,1e30]}";

    private static int Main()
    {
        Safe S(string j = Data) => JsonConvert.DeserializeObject<Safe>(j);
        Plain P(string j = Data) => JsonConvert.DeserializeObject<Plain>(j);

        Same("읽고 쓰기", S(), P());
        Same("새 줄", new Safe(), new Plain());

        foreach (var (name, json) in new[]
        {
            ("글자로 온 숫자", "{\"gold\":\"12\",\"exp\":\"2.5\",\"ads\":\"true\"}"),
            ("long 을 넘는 정수", "{\"exp\":1" + new string('0', 40) + ",\"times\":[1" + new string('0', 102) + "]}"),
            ("long 을 넘는 정수(정수 칸)", "{\"gem\":1" + new string('0', 40) + "}"),
            ("정수 칸에 글자", "{\"gold\":\"abc\"}"),
            ("정수 칸에 null", "{\"gold\":null}"),
            ("범위를 넘는 int", "{\"gold\":3000000000}"),
            ("참거짓 칸에 1", "{\"ads\":1}"),
            ("정수로 온 실수", "{\"exp\":3,\"rate\":3}"),
            ("비어 있는 리스트", "{\"items\":[],\"crops\":{},\"heroes\":null}"),
        })
            Same(name, Try(() => S(json)), Try(() => P(json)));

        // 우편 지급 — 서버가 준 것을 게임 안 값에 더한다
        foreach (var key in new[] { "gold", "gem", "exp", "rate", "items[1]", "items[9]", "crops.Potato", "crops.Carrot", "crops.없음", "ads", "times[0]", "heroes.Rui" })
        {
            var s = S(); var p = P();
            Same($"우편 {key}", DataSchema.TryAddServerGrant(s, key, 10) + JsonConvert.SerializeObject(s), DataSchema.TryAddServerGrant(p, key, 10) + JsonConvert.SerializeObject(p));
        }
        Same("우편 원소 표", DataSchema.GetElementGrantSpec<Safe>(), DataSchema.GetElementGrantSpec<Plain>());

        // 기본값·비교·보낼 것
        {
            var s = S(); var p = P();
            DataSchema.ApplyAutoDefaults(s); DataSchema.ApplyAutoDefaults(p);
            Same("범위 밖 기본값", (int)s.items[50], p.items[50]);
            s.items[5] = 1; p.items[5] = 1;
            Same("늘어난 자리", s, p);
            var sc = DataSchema.CloneRow(s); var pc = DataSchema.CloneRow(p);
            Same("안 바꿈", DataSchema.HasChanges(sc, s), DataSchema.HasChanges(pc, p));
            s.gold += 1; p.gold += 1; s.items[0]++; p.items[0]++; s.times[1] = 2; p.times[1] = 2; s.crops[Crop.Potato] = 9; p.crops[Crop.Potato] = 9;
            s.heroes["Rui"].Level += 1; p.heroes["Rui"].Level += 1; s.grid[1][4] = 8; p.grid[1][4] = 8;
            Same("바뀐 것만 보내기", DataSchema.BuildPatch(sc, s), DataSchema.BuildPatch(pc, p));
        }

        // 서버 값 + 로드 전 초기값
        {
            const string server = "{\"items\":[5,-1],\"crops\":{\"Carrot\":0}}";
            var sf = new Safe(); var pf = new Plain();
            DataSchema.ApplyAutoDefaults(sf); DataSchema.ApplyAutoDefaults(pf);
            foreach (var i in new[] { 0, 1, 2, 3 }) { sf.items[i] = 70 + i; pf.items[i] = 70 + i; }
            sf.crops[Crop.Carrot] = 3; pf.crops[Crop.Carrot] = 3;
            var sd = new Safe(); var pd = new Plain();
            DataSchema.MergeServerOverFallback(sd, S(server), sf);
            DataSchema.MergeServerOverFallback(pd, P(server), pf);
            Same("초기값 합치기", sd, pd);
        }

        // 사전에서 채우기(플레이나누)
        {
            var raw = new Dictionary<string, object> { ["gold"] = 8L, ["exp"] = 3L, ["ads"] = true, ["gem"] = "15", ["rate"] = 0.25 };
            var s = new Safe(); var p = new Plain();
            DataSchema.FillRow(s, raw); DataSchema.FillRow(p, raw);
            Same("사전에서 채우기", s, p);
        }

        // 바뀐 값 찾기 — 안쪽 값을 직접 바꿔 메모리 조작을 흉내 낸다
        {
            var s = S();
            Same("멀쩡하면 없음", DataSchema.FindBrokenColumns(s), new string[0]);
            var before = SafeGuard.BrokenReads;
            s.gold = Tamper(s.gold); s.items[2] = s.items[2]; s.items[1] = Tamper(s.items[1]);
            s.crops[Crop.Carrot] = Tamper(s.crops[Crop.Carrot]); s.heroes["Rui"].Level = Tamper(s.heroes["Rui"].Level); s.ads = Tamper(s.ads);
            Same("바뀐 칸 이름", DataSchema.FindBrokenColumns(s).OrderBy(x => x), new[] { "ads", "crops", "gold", "heroes", "items" });
            Same("찾기만으로는 안 세기", SafeGuard.BrokenReads - before, 0);
            _ = DataSchema.HasChanges(S(), s);
            Same("비교하며 읽으면 세기", SafeGuard.BrokenReads > before, true);
            Same("처음 상태는 0", ((int)default(SafeInt), (bool)default(SafeBool), (double)default(SafeDouble)), (0, false, 0d));
        }

        // 클래스 생성기의 타입 이름
        foreach (var (plain, safe) in new[]
        {
            ("int", "SafeInt"), ("bool", "SafeBool"), ("string", "string"), ("short", "short"), ("DateTime", "DateTime"),
            ("AutoList<int>", "AutoList<SafeInt>"), ("AutoList2D<bool>", "AutoList2D<SafeBool>"), ("AutoList<string>", "AutoList<string>"),
            ("AutoDict<int, int>", "AutoDict<int, SafeInt>"), ("AutoDict<int, string>", "AutoDict<int, string>"),
            ("AutoDict2D<string, long, double>", "AutoDict2D<string, long, SafeDouble>"), ("AutoDict<string, Game.Hero>", "AutoDict<string, Game.Hero>"),
        })
        {
            Same($"타입 {plain}", GeneratorTypeCatalog.ToSafeType(plain), safe);
            Same($"되돌리기 {safe}", GeneratorTypeCatalog.FromSafeType(safe), plain);
        }

        Console.WriteLine(_failed == 0 ? "\n모두 통과" : $"\n{_failed}건 실패");
        return _failed == 0 ? 0 : 1;
    }

    private static T Tamper<T>(T value) where T : struct
    {
        object boxed = value;
        var f = typeof(T).GetField("_hidden", BindingFlags.Instance | BindingFlags.NonPublic);
        f.SetValue(boxed, (uint)f.GetValue(boxed) ^ 1u);
        return (T)boxed;
    }
}
