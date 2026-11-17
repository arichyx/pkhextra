using PKHeX.Core;

namespace PKHeXMac.Core;

/// <summary>
/// 三代改版 ROM 里每个种类、招式、特性、道具对应的官方名字（中文和英文）。
/// 中文界面显示 ROM 里的名字（官方译名作为别名，搜索也能搜到）；
/// 英文界面显示官方英文名，改版自创、没有官方对应的才显示 ROM 里的中文名（中文名作为别名）。
/// </summary>
public sealed class HackNames
{
    /// <summary>Rom：ROM 里的名字；Zh/En：官方名字，没有官方对应就是 null。</summary>
    public readonly record struct Entry(string Rom, string? Zh, string? En);

    private readonly Gen3Rom _rom;
    private readonly Dictionary<int, Entry> _species = [], _moves = [], _abilities = [], _items = [];

    public HackNames(Gen3Rom rom)
    {
        _rom = rom;
        // 先查这个改版的对照表（src/Resources/hacks，按编号写死、用数据核对过）；表里没有或名字对不上的才按下面的规则猜
        var map = HackMap.For(rom);

        // 种类：按种族值和属性认出来的官方种类。认出的是其他形态（例如 白色酋雷姆）时，英文名带上形态，免得和原形态重名
        foreach (var (id, name) in rom.AllSpecies())
        {
            var (n, form) = rom.National(id);
            _species[id] = n > 0 ? new(name, Names.Zh.specieslist[n], WithForm(Names.En, n, form)) : new(name, null, null);
        }

        // 招式：
        // 1. 对照表优先（空字符串是改版自创）
        // 2. 民间译名表（属性要对得上）。有的民间译名正好是另一个招式的官方译名，比如改版的“报复”是以牙还牙
        // 3. 名字本来就是官方译名的，就是那个招式
        // 4. 原版编号只有效果和属性都还是原版的时候才借原版的名字（改版把有些编号换成了别的招式）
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

        // 道具：原版编号没改过的是三代的道具（三代自己的编号）；改版加的四、五代道具，对照表里是现代的官方译名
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

    /// <summary>所有道具的显示名（按编号，排序用）。</summary>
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

    /// <summary>搜索用的另一个名字：中文界面是官方译名，英文界面是 ROM 里的中文名。和显示的名字一样就没有。</summary>
    private static string? Alias(Dictionary<int, Entry> d, int id)
    {
        if (!d.TryGetValue(id, out var e))
            return null;
        var other = L.En ? e.Rom : e.Zh;
        return Usable(other) && other != Display(d, id, e.Rom) ? other : null;
    }
}
