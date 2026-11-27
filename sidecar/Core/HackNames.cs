using PKHeX.Core;

namespace PKHeXtra.Core;

/// <summary>
/// The official names (Chinese and English) of every species, move, ability and item in a Gen 3 hack ROM.
/// The Chinese UI shows the ROM's own names (the official translations act as aliases, so search finds them too);
/// the English UI shows the official English names, and only hack-original entries with no official counterpart show the ROM's Chinese name (the Chinese name acts as an alias).
/// </summary>
public sealed class HackNames
{
    /// <summary>Rom: the name in the ROM; Zh/En: the official names, null if there is no official counterpart.</summary>
    public readonly record struct Entry(string Rom, string? Zh, string? En);

    private readonly Gen3Rom _rom;
    private readonly Dictionary<int, Entry> _species = [], _moves = [], _abilities = [], _items = [];

    public HackNames(Gen3Rom rom)
    {
        _rom = rom;
        // First check this hack's table (Resources/hacks, hard-coded by ID and checked against data); only if the table has no entry or the name doesn't match, guess by the rules below
        var map = HackMap.For(rom);

        // Species: the official species recognized by base stats and types. When it is another form (e.g. White Kyurem), the English name includes the form to avoid clashing with the base form
        foreach (var (id, name) in rom.AllSpecies())
        {
            var (n, form) = rom.National(id);
            _species[id] = n > 0 ? new(name, Names.Zh.specieslist[n], WithForm(Names.En, n, form)) : new(name, null, null);
        }

        // Moves:
        // 1. The table takes priority (an empty string means hack-original)
        // 2. The fan-translation table (types must match). Some fan names are exactly another move's official name, e.g. the hack's "报复" is Payback
        // 3. A name that is already an official translation refers to that move
        // 4. A vanilla ID borrows the vanilla name only when both its effect and type are still vanilla (the hack replaced some IDs with other moves)
        foreach (var (id, name, type) in rom.AllMoves())
        {
            var mapped = map?.Move(id, name);
            int official = mapped is not null ? Names.MoveId(mapped)
                : FanNames.Move(name) is var m and > 0 && MoveInfo.GetType((ushort)m, EntityContext.Gen5) == type ? m
                : Names.MoveId(name) is var same and > 0 ? same
                : rom.IsVanillaMove(id) ? id
                : 0;
            _moves[id] = official > 0 ? new(name, Names.Zh.movelist[official], Names.En.movelist[official])
                : new(name, string.IsNullOrEmpty(mapped) ? null : mapped, null);
        }

        foreach (var (id, name) in rom.AllAbilities())
        {
            var mapped = map?.Ability(id, name);
            int official = mapped is not null ? Names.AbilityId(mapped)
                : Names.AbilityId(name) is var same and > 0 ? same
                : FanNames.Ability(name) is var n and > 0 ? n
                : id <= 75 ? id
                : 0;
            _abilities[id] = official > 0 ? new(name, Names.Zh.abilitylist[official], Names.En.abilitylist[official])
                : new(name, string.IsNullOrEmpty(mapped) ? null : mapped, null);
        }

        // Items: vanilla IDs left unchanged are Gen 3 items (Gen 3's own IDs); Gen 4/5 items added by the hack use modern official names in the table
        var zh3 = Names.Items3(false);
        var en3 = Names.Items3(true);
        foreach (var (id, name) in rom.AllItems())
        {
            var zh = map?.Item(id, name) ?? (id < zh3.Length ? zh3[id] : null);
            string? en = null;
            if (!string.IsNullOrEmpty(zh))
            {
                if (id < zh3.Length && zh == zh3[id])
                    en = en3[id];
                else if (Names.ItemId(zh) is var modern and > 0)
                    en = Names.En.itemlist[modern];
            }
            _items[id] = new(name, string.IsNullOrEmpty(zh) ? null : zh, en);
        }
    }

    public string Species(int id) => Display(_species, id, _rom.SpeciesName(id));
    public string Move(int id) => Display(_moves, id, _rom.MoveName(id));
    public string Ability(int id) => id == 0 ? "—" : Display(_abilities, id, _rom.AbilityName(id));
    public string Item(int id) => id == 0 ? "" : Display(_items, id, _rom.ItemName(id));

    public string? SpeciesAlias(int id) => Alias(_species, id);
    public string? MoveAlias(int id) => Alias(_moves, id);
    public string? AbilityAlias(int id) => Alias(_abilities, id);
    public string? ItemAlias(int id) => Alias(_items, id);

    /// <summary>Display names of all items (by ID, for sorting).</summary>
    public string[] ItemArray() => [.. Enumerable.Range(0, _rom.ItemCount).Select(Item)];

    private static string WithForm(GameStrings strings, ushort species, byte form)
    {
        var name = strings.specieslist[species];
        if (form == 0)
            return name;
        var forms = FormConverter.GetFormList(species, strings.Types, strings.forms, GameInfo.GenderSymbolASCII, EntityContext.Gen9);
        return form < forms.Length && !string.IsNullOrWhiteSpace(forms[form]) ? $"{name} ({forms[form]})" : name;
    }

    private static bool Usable(string? name) =>
        !string.IsNullOrWhiteSpace(name) && !name.Contains('#') && !name.Trim().All(c => c is '?' or '？' or '-');

    private static string Display(Dictionary<int, Entry> d, int id, string fallback) =>
        !d.TryGetValue(id, out var e) ? fallback
        : L.En && Usable(e.En) ? e.En!
        : e.Rom;

    /// <summary>The alternate name for search: the official name in the Chinese UI, the ROM's Chinese name in the English UI. None if it equals the displayed name.</summary>
    private static string? Alias(Dictionary<int, Entry> d, int id)
    {
        if (!d.TryGetValue(id, out var e))
            return null;
        var other = L.En ? e.Rom : e.Zh;
        return Usable(other) && other != Display(d, id, e.Rom) ? other : null;
    }
}
