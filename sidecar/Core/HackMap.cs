using System.Text.Json.Nodes;

namespace PKHeXtra.Core;

/// <summary>
/// ROM-hack ID → official name tables (sidecar/Resources/hacks/*.json, each entry checked against data; see tools/hackmap).
/// An entry is used only when the ROM's name at the same ID matches the table; otherwise returns null and the caller falls back to guessing by name.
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
                // A broken table is treated as missing; fall back to guessing by name
            }
        }
        return maps;
    });

    /// <summary>The table whose names match the ROM's move names the most (at least 80% must match to count as this hack).</summary>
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

    /// <summary>The official name. null: the table has no entry, or the ROM's name at this ID differs from the table; empty string: hack-original.</summary>
    public string? Move(int id, string romName) => Get(_moves, id, romName);

    /// <inheritdoc cref="Move"/>
    public string? Ability(int id, string romName) => Get(_abilities, id, romName);

    /// <inheritdoc cref="Move"/>
    public string? Item(int id, string romName) => Get(_items, id, romName);

    private static string? Get(Dictionary<int, (string Hack, string Official)> d, int id, string romName) =>
        d.TryGetValue(id, out var e) && e.Hack == romName ? e.Official : null;
}
