using System.Text.Json.Nodes;

namespace PKHeXtra.Core;

/// <summary>
/// 改版 ROM 的编号 → 官方名字对照表（sidecar/Resources/hacks/*.json，每条都用数据核对过，见 tools/hackmap）。
/// 只在 ROM 同一编号的名字和表里一致时才用这一条；对不上返回 null，调用方退回按名字猜。
/// </summary>
public sealed class HackMap
{
    private readonly Dictionary<int, (string Hack, string Official)> _moves, _abilities, _items;

    public string Title { get; }

    private HackMap(JsonObject doc)
    {
        Title = (string?)doc["title"] ?? "";
        _moves = Section(doc, "moves");
        _abilities = Section(doc, "abilities");
        _items = Section(doc, "items");
    }

    private static Dictionary<int, (string, string)> Section(JsonObject doc, string name)
    {
        var d = new Dictionary<int, (string, string)>();
        if (doc[name] is JsonObject o)
        {
            foreach (var (k, v) in o)
            {
                if (int.TryParse(k, out int id) && v is JsonArray { Count: 2 } a)
                    d[id] = ((string?)a[0] ?? "", (string?)a[1] ?? "");
            }
        }
        return d;
    }

    private static readonly Lazy<List<HackMap>> All = new(() =>
    {
        var asm = typeof(HackMap).Assembly;
        var maps = new List<HackMap>();
        foreach (var res in asm.GetManifestResourceNames().Where(r => r.StartsWith("PKHeXtra.hacks.", StringComparison.Ordinal)))
        {
            try
            {
                using var s = asm.GetManifestResourceStream(res);
                if (s is not null && JsonNode.Parse(s) is JsonObject doc)
                    maps.Add(new HackMap(doc));
            }
            catch
            {
                // 表坏了就当没有，退回按名字猜
            }
        }
        return maps;
    });

    /// <summary>招式名字对得上最多的那份对照表（至少八成对得上才算是这个改版）。</summary>
    public static HackMap? For(Gen3Rom rom)
    {
        var names = rom.AllMoves().ToDictionary(x => x.Id, x => x.Name);
        HackMap? best = null;
        double bestRatio = 0;
        foreach (var m in All.Value)
        {
            int hit = m._moves.Count(e => names.TryGetValue(e.Key, out var n) && n == e.Value.Hack);
            double ratio = (double)hit / Math.Max(1, m._moves.Count);
            if (ratio > bestRatio)
                (best, bestRatio) = (m, ratio);
        }
        return bestRatio >= 0.8 ? best : null;
    }

    /// <summary>官方名字。null：表里没有这一条，或者 ROM 里这个编号的名字和表里不一样；空字符串：改版自创。</summary>
    public string? Move(int id, string romName) => Get(_moves, id, romName);

    /// <inheritdoc cref="Move"/>
    public string? Ability(int id, string romName) => Get(_abilities, id, romName);

    /// <inheritdoc cref="Move"/>
    public string? Item(int id, string romName) => Get(_items, id, romName);

    private static string? Get(Dictionary<int, (string Hack, string Official)> d, int id, string romName) =>
        d.TryGetValue(id, out var e) && e.Hack == romName ? e.Official : null;
}
