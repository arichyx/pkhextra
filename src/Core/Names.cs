using PKHeX.Core;

namespace PKHeXMac.Core;

/// <summary>下拉框里的一项（显示文字 + 数值）。</summary>
public sealed class Option(string text, int value)
{
    public string Text { get; } = text;
    public int Value { get; } = value;
    public override string ToString() => Text;
}

/// <summary>
/// 游戏文本（种类、招式、特性、道具……）来自 PKHeX.Core 自带的资源：
/// 中文界面用简体中文（以神奇宝贝百科为准），英文界面用官方英文。
/// </summary>
public static class Names
{
    private static GameStrings _zh = null!, _en = null!;

    /// <summary>简体中文（改版名字对官方名字时总是用它，和界面语言无关）。</summary>
    public static GameStrings Zh => _zh;

    /// <summary>官方英文。</summary>
    public static GameStrings En => _en;

    /// <summary>当前界面语言的游戏文本。</summary>
    public static GameStrings S => GameInfo.Strings;

    /// <summary>PKHeX 的语言代码（合法性报告等）。</summary>
    public static string Lang => L.En ? "en" : "zh-Hans";

    public static void Init(string? language = null)
    {
        _en = GameInfo.GetStrings("en");
        _zh = GameInfo.GetStrings("zh-Hans");
        FixItems(_zh.itemlist, _en.itemlist);
        SetLanguage(language);
    }

    /// <summary>切换界面语言（"en" 是英文，其余都当中文）。打开着的存档要重新建 FilteredSources，见 Session.RefreshSources。</summary>
    public static void SetLanguage(string? language)
    {
        L.En = language == "en";
        GameInfo.CurrentLanguage = Lang;
        GameInfo.Strings = L.En ? _en : _zh; // 同时会重建 GameInfo.Sources
    }

    /// <summary>
    /// 以神奇宝贝百科（52poke，简体）为准。种类、招式、特性全部核对过和 PKHeX 自带的一致；
    /// 道具有几个不一样，按英文名改过来。
    /// </summary>
    private static readonly Dictionary<string, string> ItemFixes = new()
    {
        ["Pass"] = "定期月票", ["Snowball"] = "雪丸", ["Ilima’s Normalium Z"] = "伊利马的一般Ｚ", ["Exercise Ball"] = "瑜珈球",
        ["Spell Tag"] = "咒术之符", ["Red Orb"] = "朱红色宝珠", ["Blue Orb"] = "靛蓝色宝珠", ["Root Fossil"] = "根状化石",
        ["Powder Jar"] = "粉末瓶",
    };

    private static string[] FixItems(string[] zh, IReadOnlyList<string> en)
    {
        for (int i = 0; i < zh.Length && i < en.Count; i++)
            if (ItemFixes.TryGetValue(en[i], out var name))
                zh[i] = name;
        return zh;
    }

    public static List<Option> ToOptions(IEnumerable<ComboItem> items) =>
        items.Select(i => new Option(i.Text, i.Value)).ToList();

    public static string Species(int species) =>
        (uint)species < S.Species.Count ? S.Species[species] : $"#{species}";

    public static string Item(int item) =>
        (uint)item < S.Item.Count ? S.Item[item] : L.T($"道具#{item}", $"Item #{item}");

    public static string Move(int move) =>
        (uint)move < S.Move.Count ? S.Move[move] : L.T($"招式#{move}", $"Move #{move}");

    public static string Ability(int ability) =>
        (uint)ability < S.Ability.Count ? S.Ability[ability] : L.T($"特性#{ability}", $"Ability #{ability}");

    public static string Egg => L.T("蛋", "Egg");

    private static string[]? _items3Zh, _items3En;

    /// <summary>三代的道具表（三代的道具编号和后来的不一样）。</summary>
    public static string[] Items3(bool en) => en
        ? _items3En ??= _en.GetItemStrings(EntityContext.Gen3, GameVersion.E).ToArray()
        : _items3Zh ??= FixItems(_zh.GetItemStrings(EntityContext.Gen3, GameVersion.E).ToArray(), Items3(true));

    /// <summary>三代的道具名（当前界面语言）。</summary>
    public static string Item3(int item)
    {
        var list = Items3(L.En);
        return (uint)item < (uint)list.Length && !string.IsNullOrWhiteSpace(list[item]) ? list[item] : L.T($"道具#{item}", $"Item #{item}");
    }

    private static Dictionary<string, int>? _moveIds, _abilityIds, _itemIds;

    /// <summary>官方中文译名对应的招式编号（名字不是官方译名就是 0）。</summary>
    public static int MoveId(string zhName) => (_moveIds ??= IndexOf(_zh.movelist)).GetValueOrDefault(zhName);

    /// <summary>官方中文译名对应的特性编号（名字不是官方译名就是 0）。</summary>
    public static int AbilityId(string zhName) => (_abilityIds ??= IndexOf(_zh.abilitylist)).GetValueOrDefault(zhName);

    /// <summary>官方中文译名对应的道具编号（现代编号；不是官方译名就是 0）。</summary>
    public static int ItemId(string zhName) => (_itemIds ??= IndexOf(_zh.itemlist)).GetValueOrDefault(zhName);

    private static Dictionary<string, int> IndexOf(string[] names)
    {
        var d = new Dictionary<string, int>();
        for (int i = 1; i < names.Length; i++)
        {
            if (!string.IsNullOrWhiteSpace(names[i]))
                d.TryAdd(names[i], i);
        }
        return d;
    }

    public static string GameName(GameVersion version) => L.En ? GameNameEn(version) : version switch
    {
        GameVersion.D => "钻石",
        GameVersion.P => "珍珠",
        GameVersion.Pt => "白金",
        GameVersion.HG => "心金",
        GameVersion.SS => "魂银",
        GameVersion.HGSS => "心金/魂银",
        GameVersion.DP => "钻石/珍珠",
        GameVersion.B => "黑",
        GameVersion.W => "白",
        GameVersion.B2 => "黑2",
        GameVersion.W2 => "白2",
        GameVersion.BW => "黑/白",
        GameVersion.B2W2 => "黑2/白2",
        GameVersion.R => "红宝石",
        GameVersion.S => "蓝宝石",
        GameVersion.E => "绿宝石",
        GameVersion.FR => "火红",
        GameVersion.LG => "叶绿",
        _ => GameInfo.GetVersionName(version),
    };

    private static string GameNameEn(GameVersion version) => version switch
    {
        GameVersion.D => "Diamond",
        GameVersion.P => "Pearl",
        GameVersion.Pt => "Platinum",
        GameVersion.HG => "HeartGold",
        GameVersion.SS => "SoulSilver",
        GameVersion.HGSS => "HeartGold/SoulSilver",
        GameVersion.DP => "Diamond/Pearl",
        GameVersion.B => "Black",
        GameVersion.W => "White",
        GameVersion.B2 => "Black 2",
        GameVersion.W2 => "White 2",
        GameVersion.BW => "Black/White",
        GameVersion.B2W2 => "Black 2/White 2",
        GameVersion.R => "Ruby",
        GameVersion.S => "Sapphire",
        GameVersion.E => "Emerald",
        GameVersion.FR => "FireRed",
        GameVersion.LG => "LeafGreen",
        _ => GameInfo.GetVersionName(version),
    };

    public static string PouchName(InventoryType type) => type switch
    {
        InventoryType.Items => L.T("道具", "Items"),
        InventoryType.KeyItems => L.T("重要物品", "Key Items"),
        InventoryType.TMHMs => L.T("招式机", "TMs & HMs"),
        InventoryType.Medicine => L.T("药品", "Medicine"),
        InventoryType.Berries => L.T("树果", "Berries"),
        InventoryType.Balls => L.T("精灵球", "Poké Balls"),
        InventoryType.BattleItems => L.T("对战道具", "Battle Items"),
        InventoryType.MailItems => L.T("邮件", "Mail"),
        InventoryType.PCItems => L.T("电脑", "PC"),
        InventoryType.FreeSpace => L.T("自由空间", "Free Space"),
        InventoryType.ZCrystals => L.T("Z 纯晶", "Z-Crystals"),
        InventoryType.Candy => L.T("糖果", "Candy"),
        InventoryType.Treasure => L.T("宝物", "Treasures"),
        InventoryType.Ingredients => L.T("食材", "Ingredients"),
        _ => type.ToString(),
    };

    /// <summary>能力值显示顺序：HP 攻击 防御 特攻 特防 速度（旧版界面在用）。</summary>
    public static string[] StatNames => L.En
        ? ["HP", "Attack", "Defense", "Sp. Atk", "Sp. Def", "Speed"]
        : ["HP", "攻击", "防御", "特攻", "特防", "速度"];

    /// <summary>性格名 + 加减的能力，例如 “固执 (+攻击 −特攻)”。</summary>
    public static string NatureLabel(int nature)
    {
        var name = (uint)nature < S.Natures.Count ? S.Natures[nature] : nature.ToString();
        int up = nature / 5, down = nature % 5;
        if (up == down)
            return L.T($"{name} (无修正)", $"{name} (neutral)");
        // PKHeX 的性格表顺序：攻击 防御 速度 特攻 特防
        string[] order = L.En ? ["Atk", "Def", "Spe", "SpA", "SpD"] : ["攻击", "防御", "速度", "特攻", "特防"];
        return $"{name} (+{order[up]} −{order[down]})";
    }
}
