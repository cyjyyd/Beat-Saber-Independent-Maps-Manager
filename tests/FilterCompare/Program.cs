using System.Diagnostics;
using BeatSaberIndependentMapsManager;
using BeatSaberIndependentMapsManager.BeatSpiderSharp;

var cachePath = args.Length > 0
    ? args[0]
    : Path.Combine(
        AppContext.BaseDirectory,
        "..", "..", "..", "..", "..",
        "BSIMM.Avalonia", "bin", "Release", "net10.0-windows10.0.17763.0", "cache.json");
cachePath = Path.GetFullPath(cachePath);

Console.WriteLine("=== 新旧筛选一致性对比 ===");
Console.WriteLine($"缓存: {cachePath}");
if (!File.Exists(cachePath))
{
    Console.WriteLine("找不到 cache.json，无法做实证对比。");
    PrintStaticGaps();
    return 1;
}

var cache = new LocalCacheManager();
cache.SetCachePath(cachePath);
if (!cache.IsCacheAvailable)
{
    Console.WriteLine("LocalCacheManager 认为缓存不可用。");
    PrintStaticGaps();
    return 1;
}

PrintStaticGaps();

var cases = new List<(string Name, FilterPreset Preset)>
{
    ("BPM 120-180", RangePreset(FilterConditionType.BpmRange, 120, 180)),
    ("NPS 5-10", RangePreset(FilterConditionType.NpsRange, 5, 10)),
    ("时长 60-180s", RangePreset(FilterConditionType.DurationRange, 60, 180)),
    ("Ranked=是", BoolPreset(FilterConditionType.Ranked, true)),
    ("Chroma=是", BoolPreset(FilterConditionType.Chroma, true)),
    ("评分 70-100", RangePreset(FilterConditionType.ScoreRange, 70, 100)),
    ("标签 electronic", TextPreset(FilterConditionType.Tags, "electronic")),
    ("BPM+NPS+Chroma", CombinedPreset()),
};

Console.WriteLine();
Console.WriteLine("=== 实证对比 (同一 cache.json) ===");
Console.WriteLine($"{"用例",-18} {"旧引擎",8} {"BSS",8} {"交集",8} {"仅旧",8} {"仅新",8} {"一致率",8}");

foreach (var (name, preset) in cases)
{
    var swOld = Stopwatch.StartNew();
    var oldMaps = cache.ParallelFilterMaps(preset, null);
    swOld.Stop();

    var swNew = Stopwatch.StartNew();
    var newMaps = cache.FilterWithBeatSpiderSharpAsync(preset, null).GetAwaiter().GetResult();
    swNew.Stop();

    var oldIds = oldMaps.Select(IdOf).Where(s => s.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var newIds = newMaps.Select(IdOf).Where(s => s.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var both = oldIds.Intersect(newIds, StringComparer.OrdinalIgnoreCase).Count();
    var onlyOld = oldIds.Count - both;
    var onlyNew = newIds.Count - both;
    var union = oldIds.Count + newIds.Count - both;
    var rate = union == 0 ? 100 : both * 100.0 / union;

    Console.WriteLine($"{name,-18} {oldIds.Count,8} {newIds.Count,8} {both,8} {onlyOld,8} {onlyNew,8} {rate,7:0.0}%");
    Console.WriteLine($"  耗时 旧={swOld.ElapsedMilliseconds}ms  BSS={swNew.ElapsedMilliseconds}ms");

    if (onlyOld > 0 || onlyNew > 0)
    {
        var sampleOld = oldIds.Except(newIds, StringComparer.OrdinalIgnoreCase).Take(5);
        var sampleNew = newIds.Except(oldIds, StringComparer.OrdinalIgnoreCase).Take(5);
        if (onlyOld > 0) Console.WriteLine("  仅旧样例: " + string.Join(", ", sampleOld));
        if (onlyNew > 0) Console.WriteLine("  仅新样例: " + string.Join(", ", sampleNew));
    }
}

return 0;

static void PrintStaticGaps()
{
    Console.WriteLine();
    Console.WriteLine("=== 静态映射差异 (不依赖运行结果) ===");
    Console.WriteLine("1. 组间 AND: 旧引擎按 GroupOperator 组合；BSS 的 FilterConfig 列表只能 OR。Convert 把每个组都做成独立 FilterConfig → 多组 AND 会变成 OR。");
    Console.WriteLine("2. 布尔否定: Ranked/Chroma 等 Value=false 时 Convert 不写入 Exclude；旧引擎会排除。");
    Console.WriteLine("3. 评分: 旧引擎把 0-100 除以 100 再比 Stats.Score；Convert 把 70 原样交给 BSS Rating(0-1) → 几乎筛空。");
    Console.WriteLine("4. 标签: 旧引擎是子串包含任一标签；BSS 是集合精确匹配，且默认 AND。");
    Console.WriteLine("5. 上传者: 旧引擎 Name/Id 子串；BSS 是精确集合。");
    Console.WriteLine("6. Query: 旧引擎本地缓存走字段匹配；BSS SearchFilter 是标题/歌名/作者/谱师子串。");
    Console.WriteLine("7. 无法映射(会被静默丢掉): Curated / Verified / CustomMod / ExcludeCustomMod / Leaderboard。");
    Console.WriteLine("8. Plays/Downloads: Convert 已跳过(BSS 启用会抛异常)。");
    Console.WriteLine("9. 结果排序: 旧引擎 Newest/Oldest/Random；BSS 只有 Latest/Rating。");
    Console.WriteLine("10. FullSpread/AutoMapper: Convert 已强制关闭 BSS 默认值。");
}

static string IdOf(BeatSaverMap m) => m.Id ?? m.GetHash() ?? "";

static FilterPreset RangePreset(FilterConditionType type, double min, double max)
{
    var p = new FilterPreset(type.ToString());
    var g = new FilterGroup("g") { UseLocalCache = true };
    g.AddCondition(new FilterCondition(type, new RangeValue(min, max)));
    p.AddGroup(g);
    return p;
}

static FilterPreset BoolPreset(FilterConditionType type, bool value)
{
    var p = new FilterPreset(type.ToString());
    var g = new FilterGroup("g") { UseLocalCache = true };
    g.AddCondition(new FilterCondition(type, value));
    p.AddGroup(g);
    return p;
}

static FilterPreset TextPreset(FilterConditionType type, string value)
{
    var p = new FilterPreset(type.ToString());
    var g = new FilterGroup("g") { UseLocalCache = true };
    g.AddCondition(new FilterCondition(type, value));
    p.AddGroup(g);
    return p;
}

static FilterPreset CombinedPreset()
{
    var p = new FilterPreset("combo");
    var g = new FilterGroup("g") { UseLocalCache = true };
    g.AddCondition(new FilterCondition(FilterConditionType.BpmRange, new RangeValue(120, 180)));
    g.AddCondition(new FilterCondition(FilterConditionType.NpsRange, new RangeValue(5, 10)));
    g.AddCondition(new FilterCondition(FilterConditionType.Chroma, true));
    p.AddGroup(g);
    return p;
}
