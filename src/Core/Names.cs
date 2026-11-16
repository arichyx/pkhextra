using PKHeX.Core;

namespace PKHeXMac.Core;

/// <summary>下拉框里的一项（显示文字 + 数值）。</summary>
public sealed class Option(string text, int value)
{
    public string Text { get; } = text;
    public int Value { get; } = value;
    public override string ToString() => Text;
}

/// <summary>简体中文游戏文本（种类、招式、道具……）来自 PKHeX.Core 自带的中文资源。</summary>
public static class Names
{
    public const string Lang = "zh-Hans";

    public static GameStrings S => GameInfo.Strings;

    public static void Init()
    {
        var zh = GameInfo.GetStrings(Lang);
        FixItems(zh.itemlist, GameInfo.GetStrings("en").itemlist);
        GameInfo.CurrentLanguage = Lang;
        GameInfo.Strings = zh;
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
        (uint)item < S.Item.Count ? S.Item[item] : $"道具#{item}";

    public static string Move(int move) =>
        (uint)move < S.Move.Count ? S.Move[move] : $"招式#{move}";

    private static string[]? _items3;

    /// <summary>三代的道具编号和后来的不一样，名字要用三代的表。</summary>
    public static string Item3(int item)
    {
        _items3 ??= FixItems(GameInfo.Strings.GetItemStrings(EntityContext.Gen3, GameVersion.E).ToArray(),
            GameInfo.GetStrings("en").GetItemStrings(EntityContext.Gen3, GameVersion.E).ToArray());
        return (uint)item < (uint)_items3.Length && !string.IsNullOrWhiteSpace(_items3[item]) ? _items3[item] : $"道具#{item}";
    }

    private static Dictionary<string, int>? _moveIds, _abilityIds;

    /// <summary>官方译名对应的招式编号（名字不是官方译名就是 0）。</summary>
    public static int MoveId(string name) => (_moveIds ??= IndexOf(S.movelist)).GetValueOrDefault(name);

    /// <summary>官方译名对应的特性编号（名字不是官方译名就是 0）。</summary>
    public static int AbilityId(string name) => (_abilityIds ??= IndexOf(S.abilitylist)).GetValueOrDefault(name);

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

    public static string Ability(int ability) =>
        (uint)ability < S.Ability.Count ? S.Ability[ability] : $"特性#{ability}";

    public static string GameName(GameVersion version) => version switch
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

    public static string PouchName(InventoryType type) => type switch
    {
        InventoryType.Items => "道具",
        InventoryType.KeyItems => "重要物品",
        InventoryType.TMHMs => "招式机",
        InventoryType.Medicine => "药品",
        InventoryType.Berries => "树果",
        InventoryType.Balls => "精灵球",
        InventoryType.BattleItems => "对战道具",
        InventoryType.MailItems => "邮件",
        InventoryType.PCItems => "电脑",
        InventoryType.FreeSpace => "自由空间",
        InventoryType.ZCrystals => "Z 纯晶",
        InventoryType.Candy => "糖果",
        InventoryType.Treasure => "宝物",
        InventoryType.Ingredients => "食材",
        _ => type.ToString(),
    };

    // 能力值显示顺序（中文习惯）：HP 攻击 防御 特攻 特防 速度
    public static readonly string[] StatNames = ["HP", "攻击", "防御", "特攻", "特防", "速度"];

    /// <summary>性格名 + 加减的能力，例如 “固执 (+攻击 −特攻)”。</summary>
    public static string NatureLabel(int nature)
    {
        var name = (uint)nature < S.Natures.Count ? S.Natures[nature] : nature.ToString();
        int up = nature / 5, down = nature % 5;
        if (up == down)
            return $"{name} (无修正)";
        // PKHeX 的性格表顺序：攻击 防御 速度 特攻 特防
        string[] order = ["攻击", "防御", "速度", "特攻", "特防"];
        return $"{name} (+{order[up]} −{order[down]})";
    }
}
