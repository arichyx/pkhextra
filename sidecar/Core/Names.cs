using PKHeX.Core;

namespace PKHeXtra.Core;

/// <summary>
/// Game text (species, moves, abilities, items…) comes from resources bundled with PKHeX.Core:
/// the Chinese UI uses Simplified Chinese (following 52poke), the English UI uses the official English.
/// </summary>
public static class Names
{
    private static GameStrings _zh = null!, _en = null!;

    /// <summary>Simplified Chinese (always used when matching hack names to official names, regardless of UI language).</summary>
    public static GameStrings Zh => _zh;

    /// <summary>Official English.</summary>
    public static GameStrings En => _en;

    /// <summary>Game text in the current UI language.</summary>
    public static GameStrings S => GameInfo.Strings;

    /// <summary>PKHeX language code (legality reports etc.).</summary>
    public static string Lang => L.En ? "en" : "zh-Hans";

    public static void Init(string? language = null)
    {
        _en = GameInfo.GetStrings("en");
        _zh = GameInfo.GetStrings("zh-Hans");
        FixItems(_zh.itemlist, _en.itemlist);
        SetLanguage(language);
    }

    /// <summary>Switch UI language ("en" is English, anything else counts as Chinese). An open save must rebuild FilteredSources, see Session.RefreshSources.</summary>
    public static void SetLanguage(string? language)
    {
        L.En = language == "en";
        GameInfo.CurrentLanguage = Lang;
        GameInfo.Strings = L.En ? _en : _zh; // also rebuilds GameInfo.Sources
    }

    /// <summary>
    /// Follows 52poke (Simplified). Species, moves and abilities were all checked to match PKHeX's own;
    /// a few items differ and are corrected by English name.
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

    /// <summary>Gen 3 item table (Gen 3 item IDs differ from later ones).</summary>
    public static string[] Items3(bool en) => en
        ? _items3En ??= _en.GetItemStrings(EntityContext.Gen3, GameVersion.E).ToArray()
        : _items3Zh ??= FixItems(_zh.GetItemStrings(EntityContext.Gen3, GameVersion.E).ToArray(), Items3(true));

    /// <summary>Gen 3 item names (in the current UI language).</summary>
    public static string Item3(int item)
    {
        var list = Items3(L.En);
        return (uint)item < (uint)list.Length && !string.IsNullOrWhiteSpace(list[item]) ? list[item] : L.T($"道具#{item}", $"Item #{item}");
    }

    private static Dictionary<string, int>? _moveIds, _abilityIds, _itemIds;

    /// <summary>Move IDs for official Chinese names (0 if the name isn't an official translation).</summary>
    public static int MoveId(string zhName) => (_moveIds ??= IndexOf(_zh.movelist)).GetValueOrDefault(zhName);

    /// <summary>Ability IDs for official Chinese names (0 if the name isn't an official translation).</summary>
    public static int AbilityId(string zhName) => (_abilityIds ??= IndexOf(_zh.abilitylist)).GetValueOrDefault(zhName);

    /// <summary>Item IDs for official Chinese names (modern IDs; 0 if not an official translation).</summary>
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
}
