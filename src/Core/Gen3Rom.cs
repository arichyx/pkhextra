using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Text;
using PKHeX.Core;

namespace PKHeXMac.Core;

/// <summary>
/// 中文 GBA 改版（口袋群星式汉化）用的文字编码。
/// 汉字按 GB2312 的顺序编号：编号 = 首字节序号 × 247 + 次字节。
/// 首字节是 0x01~0x1E，但跳过 0x06 和 0x1B；二级汉字前 GB2312 空着的 5 个位置不占编号。
/// 其他单字节（数字、字母、标点）和英文版一样，0xFF 是结束符。
/// </summary>
public static class Gen3ChineseText
{
    public const char Unknown = '□';
    private const int PerLead = 247;
    private const int Level1Count = 3755;

    private static readonly byte[] Leads = [.. Enumerable.Range(1, 0x1E).Where(b => b is not (0x06 or 0x1B)).Select(b => (byte)b)];
    private static readonly int[] LeadOrdinal = BuildLeadOrdinal();
    private static readonly char[] Hanzi = BuildHanzi();
    private static readonly Dictionary<char, int> HanziIndex = BuildHanziIndex();
    private static readonly Dictionary<byte, char> Single = BuildSingle();
    private static readonly Dictionary<char, byte> SingleRev = Single.GroupBy(kv => kv.Value).ToDictionary(g => g.Key, g => g.First().Key);

    private static int[] BuildLeadOrdinal()
    {
        var a = Enumerable.Repeat(-1, 256).ToArray();
        for (int i = 0; i < Leads.Length; i++)
            a[Leads[i]] = i;
        return a;
    }

    private static char[] BuildHanzi()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var gb = Encoding.GetEncoding(936);
        var table = new char[Leads.Length * PerLead];
        Span<byte> two = stackalloc byte[2];
        for (int idx = 0; idx < table.Length; idx++)
        {
            int lin = idx < Level1Count ? idx : idx + 5;
            int row = lin / 94;
            if (row >= 72)
                break;
            two[0] = (byte)(0xB0 + row);
            two[1] = (byte)(0xA1 + lin % 94);
            var s = gb.GetString(two);
            if (s.Length == 1 && s[0] is >= '一' and <= '鿿')
                table[idx] = s[0];
        }
        return table;
    }

    private static Dictionary<char, int> BuildHanziIndex()
    {
        var d = new Dictionary<char, int>();
        for (int i = 0; i < Hanzi.Length; i++)
        {
            if (Hanzi[i] != '\0')
                d.TryAdd(Hanzi[i], i);
        }
        return d;
    }

    private static Dictionary<byte, char> BuildSingle()
    {
        var d = new Dictionary<byte, char>
        {
            [0x00] = ' ', [0xAB] = '!', [0xAC] = '?', [0xAD] = '.', [0xAE] = '-', [0xAF] = '·',
            [0xB0] = '…', [0xB1] = '“', [0xB2] = '”', [0xB3] = '‘', [0xB4] = '’', [0xB5] = '♂', [0xB6] = '♀',
            [0xB8] = ',', [0xB9] = '×', [0xBA] = '/', [0xF0] = ':',
        };
        for (int i = 0; i < 10; i++)
            d[(byte)(0xA1 + i)] = (char)('0' + i);
        for (int i = 0; i < 26; i++)
        {
            d[(byte)(0xBB + i)] = (char)('A' + i);
            d[(byte)(0xD5 + i)] = (char)('a' + i);
        }
        return d;
    }

    public static string Decode(ReadOnlySpan<byte> data) => Decode(data, out _);

    public static string Decode(ReadOnlySpan<byte> data, out int unknown)
    {
        var sb = new StringBuilder();
        unknown = 0;
        for (int i = 0; i < data.Length && data[i] != 0xFF;)
        {
            byte b = data[i];
            int ord = LeadOrdinal[b];
            if (ord >= 0 && i + 1 < data.Length && data[i + 1] != 0xFF)
            {
                int t = data[i + 1];
                char c = t < PerLead ? Hanzi[ord * PerLead + t] : '\0';
                if (c == '\0')
                {
                    c = Unknown;
                    unknown++;
                }
                sb.Append(c);
                i += 2;
                continue;
            }
            if (Single.TryGetValue(b, out var ch))
            {
                sb.Append(ch);
            }
            else
            {
                sb.Append(Unknown);
                unknown++;
            }
            i++;
        }
        return sb.ToString();
    }

    /// <summary>名字表里的一项看起来像个名字（有结束符，大部分字认识）。</summary>
    public static bool LooksLikeName(ReadOnlySpan<byte> entry)
    {
        int end = entry.IndexOf((byte)0xFF);
        if (end < 1)
            return false;
        var s = Decode(entry[..end], out int unknown);
        return s.Length > 0 && unknown * 2 <= s.Length && !string.IsNullOrWhiteSpace(s);
    }

    private static char Narrow(char c) => c switch
    {
        >= '！' and <= '～' => (char)(c - 0xFEE0),
        '　' => ' ',
        '。' => '.',
        '、' => ',',
        _ => c,
    };

    /// <summary>编码成游戏里的字节，最多 maxBytes 个字节（汉字占 2 个）。</summary>
    public static bool TryEncode(string text, int maxBytes, out byte[] bytes, out string error)
    {
        var buf = new List<byte>();
        bytes = [];
        error = "";
        foreach (var rune in text.EnumerateRunes())
        {
            if (!rune.IsBmp)
            {
                error = L.T($"“{rune}”游戏里没有这个字", $"The game has no character “{rune}”");
                return false;
            }
            char c = (char)rune.Value;
            if (SingleRev.TryGetValue(Narrow(c), out var single))
            {
                buf.Add(single);
            }
            else if (HanziIndex.TryGetValue(c, out var idx))
            {
                buf.Add(Leads[idx / PerLead]);
                buf.Add((byte)(idx % PerLead));
            }
            else
            {
                error = L.T($"“{c}”游戏里没有这个字", $"The game has no character “{c}”");
                return false;
            }
        }
        if (buf.Count > maxBytes)
        {
            error = L.T($"太长了（最多 {maxBytes / 2} 个汉字，或者 {maxBytes} 个字母）", $"Too long (max {maxBytes / 2} Chinese characters or {maxBytes} letters)");
            return false;
        }
        bytes = [.. buf];
        return true;
    }

    /// <summary>写进固定长度的名字字段：内容 + 0xFF 结束符，剩下的也填 0xFF。</summary>
    public static void Write(Span<byte> dest, ReadOnlySpan<byte> encoded)
    {
        dest.Fill(0xFF);
        encoded.CopyTo(dest);
    }

    public static bool TryWrite(Span<byte> dest, string text, out string error)
    {
        if (!TryEncode(text, dest.Length, out var bytes, out error))
            return false;
        Write(dest, bytes);
        return true;
    }
}

/// <summary>
/// 从 GBA 宝可梦 ROM（绿宝石/火红/叶绿及其中文改版）里读出种类、招式、特性、道具等数据。
/// 改版游戏把种类、招式、特性都改过，PKHeX 自带的数据对不上，只能以 ROM 为准。
/// </summary>
public sealed class Gen3Rom
{
    private const uint RomBase = 0x08000000;
    private const int PersonalSize = 28;

    public string FilePath { get; }
    public string Title { get; }
    public GameVersion BaseGame { get; }
    /// <summary>种类表的条目数（含 0 号空位）。</summary>
    public int SpeciesCount { get; }
    public int MoveCount { get; }
    public int ItemCount { get; }
    public bool HasLearnsets => _learnsets is not null;

    private readonly string?[] _species;
    private readonly byte[] _personal;
    private readonly int _personalOffset;
    private readonly string[] _moves;
    private readonly byte[] _moveType;
    private readonly byte[] _movePP;
    private readonly byte[] _moveEffect;

    /// <summary>原版绿宝石 1–354 号招式的效果编号（pret/pokeemerald 的 battle_moves.h）。</summary>
    private static readonly byte[] VanillaMoveEffects = Convert.FromHexString(
        "00002B1D1D002204050600002627320095001C9B2A0000962C002D1F171F001D2600062A301BC613024D1D131F121C01" +
        "3182564504042E00000005054C464450000030C45957000303540D2B974243011B14292A060643980093269B214C4801" +
        "0A3467519957523B10200B6C17310B9C332319412F1A530907000602021F04002A11911D4636179D2D4308421D03014B" +
        "39464C01175855332B071D2C251F1F0A1E24282B4F305F68696A5E6B7D5C6D635D2B3C6364056F673C11318E02494970" +
        "06716272466F1D5E1B7303743A7565769D06778A6A786166797A7B7C5B7D7E4C00067F5A808118458B4E848586872B92" +
        "888948908F678C4894452A9A9E9FA0A1A204A4A5A6A7A8A9AAABACADAEAFB0B1B2B3B4B5B6B7B8B9BABBBCBDBEBFC0C1" +
        "C2C3C59B1DD53548473AC7C8C975962000CA4550508B96CB663E2BCC71468C3E01CDCEBE4C1196CF2A26491D111D336A" +
        "0A0050D09B46D169C611D2D32BD41D114C94CC");
    private readonly Dictionary<int, string> _abilities;
    private readonly string?[] _items;
    private readonly ushort[][]? _learnsets; // 每项：等级 << 9 | 招式
    private readonly (ushort Species, byte Form)[] _national;

    private static readonly ConcurrentDictionary<(string, DateTime), Gen3Rom?> Cache = new();

    public static string? FindSibling(string savePath)
    {
        try
        {
            var dir = Path.GetDirectoryName(savePath);
            if (dir is null || !Directory.Exists(dir))
                return null;
            var same = Path.Combine(dir, Path.GetFileNameWithoutExtension(savePath) + ".gba");
            if (File.Exists(same))
                return same;
            var all = Directory.GetFiles(dir, "*.gba");
            return all.Length == 1 ? all[0] : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>读 ROM。不是 GBA 宝可梦、或者不是中文编码的，返回 null。</summary>
    public static Gen3Rom? TryLoad(string path, out string error)
    {
        error = "";
        try
        {
            var key = (Path.GetFullPath(path), File.GetLastWriteTimeUtc(path));
            if (Cache.TryGetValue(key, out var cached))
            {
                if (cached is null)
                    error = L.T("这个 ROM 不是中文的绿宝石/火红/叶绿（或其改版），读不出数据", "This ROM is not a Chinese Emerald/FireRed/LeafGreen (or a hack of one), so its data cannot be read");
                return cached;
            }
            var rom = File.ReadAllBytes(path);
            var result = Parse(path, rom, out error);
            Cache[key] = result;
            return result;
        }
        catch (Exception ex)
        {
            error = L.T("读取 ROM 失败：", "Could not read the ROM: ") + ex.Message;
            return null;
        }
    }

    private static Gen3Rom? Parse(string path, byte[] rom, out string error)
    {
        error = L.T("这个 ROM 不是中文的绿宝石/火红/叶绿（或其改版），读不出数据", "This ROM is not a Chinese Emerald/FireRed/LeafGreen (or a hack of one), so its data cannot be read");
        if (rom.Length < 0x400000)
            return null;
        var code = Encoding.ASCII.GetString(rom, 0xAC, 4);
        GameVersion game = code switch
        {
            "BPEE" => GameVersion.E,
            "BPRE" => GameVersion.FR,
            "BPGE" => GameVersion.LG,
            _ => GameVersion.Any,
        };
        if (game == GameVersion.Any)
            return null;
        var r = new Gen3Rom(path, rom, game);
        // 1 号必须是妙蛙种子（45/49/49/45/65/65），名字是中文
        var p1 = r.Personal(1);
        if (p1[0] != 45 || p1[1] != 49 || p1[5] != 65 || !(r._species[1]?.Any(c => c is >= '一' and <= '鿿') ?? false))
            return null;
        error = "";
        return r;
    }

    private Gen3Rom(string path, byte[] rom, GameVersion game)
    {
        FilePath = path;
        BaseGame = game;
        Title = TitleFromPath(path);

        int Ptr(int headerOffset)
        {
            uint v = BinaryPrimitives.ReadUInt32LittleEndian(rom.AsSpan(headerOffset));
            return v >= RomBase && v < RomBase + rom.Length ? (int)(v - RomBase) : throw new InvalidDataException(L.T("ROM 头里的地址不对", "Bad address in the ROM header"));
        }

        int speciesNames = Ptr(0x144), moveNames = Ptr(0x148), personal = Ptr(0x1BC),
            abilityNames = Ptr(0x1C0), items = Ptr(0x1C8), moveData = Ptr(0x1CC);

        // 种类：名字表一直读到不像名字、或者种类数据不像种类数据为止
        var species = new List<string?> { null };
        for (int i = 1; i < 0x1000; i++)
        {
            var e = Slice(rom, speciesNames + i * 11, 11);
            var pd = Slice(rom, personal + i * PersonalSize, PersonalSize);
            if (e.IsEmpty || pd.Length < PersonalSize || !Gen3ChineseText.LooksLikeName(e))
                break;
            // 属性 0~17，成长速度 0~5
            if (pd[6] > 17 || pd[7] > 17 || pd[19] > 5)
                break;
            species.Add(Gen3ChineseText.Decode(e));
        }
        SpeciesCount = species.Count;
        _personalOffset = personal;
        _personal = Slice(rom, personal, SpeciesCount * PersonalSize).ToArray();
        if (_personal.Length < SpeciesCount * PersonalSize)
            throw new InvalidDataException(L.T("种类数据表不完整", "The species data table is incomplete"));
        // “?” 之类的空位（种族值全是 0）不算
        for (int i = 1; i < SpeciesCount; i++)
        {
            if (Personal(i)[0] == 0 || species[i]!.All(c => c is '?' or Gen3ChineseText.Unknown or ' '))
                species[i] = null;
        }
        _species = [.. species];

        // 招式
        var moves = new List<string> { "" };
        for (int i = 1; i < 0x400; i++)
        {
            var e = Slice(rom, moveNames + i * 13, 13);
            if (e.IsEmpty || !Gen3ChineseText.LooksLikeName(e))
                break;
            moves.Add(Gen3ChineseText.Decode(e));
        }
        MoveCount = moves.Count;
        _moves = [.. moves];
        _moveType = new byte[MoveCount];
        _movePP = new byte[MoveCount];
        _moveEffect = new byte[MoveCount];
        for (int i = 1; i < MoveCount; i++)
        {
            var d = Slice(rom, moveData + i * 12, 12);
            if (d.Length < 12)
                break;
            _moveEffect[i] = d[0];
            _moveType[i] = d[2];
            _movePP[i] = d[4];
        }

        // 特性：原版表 + 改版扩充的表（从原版最后一个编号往后接）
        _abilities = [];
        int vanilla = 0;
        for (; vanilla < 0x100; vanilla++)
        {
            var e = Slice(rom, abilityNames + vanilla * 13, 13);
            if (e.IsEmpty || (vanilla > 0 && !Gen3ChineseText.LooksLikeName(e)))
                break;
            if (vanilla > 0)
                _abilities[vanilla] = Gen3ChineseText.Decode(e);
        }
        int maxUsed = 0;
        for (int i = 1; i < SpeciesCount; i++)
            maxUsed = Math.Max(maxUsed, Math.Max(Personal(i)[22], Personal(i)[23]));
        if (maxUsed >= vanilla)
        {
            int ext = FindExtraAbilityTable(rom, maxUsed - vanilla + 1, abilityNames);
            if (ext >= 0)
            {
                for (int k = 0; ; k++)
                {
                    var e = Slice(rom, ext + k * 13, 13);
                    if (e.IsEmpty || !Gen3ChineseText.LooksLikeName(e))
                        break;
                    _abilities[vanilla + k] = Gen3ChineseText.Decode(e);
                }
            }
        }

        // 道具：数量和原版一样（改版一般只改道具效果，不加新道具）
        ItemCount = game == GameVersion.E ? 377 : 375;
        _items = new string?[ItemCount];
        for (int i = 1; i < ItemCount; i++)
        {
            var e = Slice(rom, items + i * 44, 14);
            if (!e.IsEmpty && Gen3ChineseText.LooksLikeName(e))
            {
                var name = Gen3ChineseText.Decode(e);
                if (!name.All(c => c is '?' or Gen3ChineseText.Unknown or ' '))
                    _items[i] = name;
            }
        }

        _learnsets = ReadLearnsets(rom, game, SpeciesCount);
        _national = MapNational();
    }

    public static string TitleFromPath(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path).Trim();
        foreach (var prefix in new[] { "口袋妖怪", "宝可梦", "精灵宝可梦", "Pokemon", "Pokémon" })
        {
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && name.Length > prefix.Length + 1)
            {
                name = name[prefix.Length..].Trim(' ', '_', '-', '·');
                break;
            }
        }
        return name;
    }

    private static ReadOnlySpan<byte> Slice(byte[] rom, int offset, int length) =>
        offset >= 0 && offset < rom.Length ? rom.AsSpan(offset, Math.Min(length, rom.Length - offset)) : default;

    /// <summary>
    /// 改版扩充的特性名字表。改版会改写取特性名字的代码：编号小于原版数量查原表，否则查新表，
    /// 所以新表的地址就放在代码里紧挨着原表地址的地方。从原表地址的每个引用附近找。
    /// </summary>
    private static int FindExtraAbilityTable(byte[] rom, int count, int vanillaTable)
    {
        uint vanillaPtr = RomBase + (uint)vanillaTable;
        var span = rom.AsSpan();
        for (int i = 0x200; i + 4 <= rom.Length; i += 4)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(span[i..]) != vanillaPtr)
                continue;
            for (int j = Math.Max(0, i - 32); j <= Math.Min(rom.Length - 4, i + 32); j += 4)
            {
                uint v = BinaryPrimitives.ReadUInt32LittleEndian(span[j..]);
                if (j == i || v < RomBase || v >= RomBase + rom.Length || v == vanillaPtr)
                    continue;
                int off = (int)(v - RomBase);
                bool ok = true;
                for (int k = 0; k < count && ok; k++)
                {
                    var e = Slice(rom, off + k * 13, 13);
                    ok = !e.IsEmpty && Gen3ChineseText.LooksLikeName(e);
                }
                if (ok)
                    return off;
            }
        }
        return -1;
    }

    private static ushort[][]? ReadLearnsets(byte[] rom, GameVersion game, int count)
    {
        int table = game switch
        {
            GameVersion.E => 0x32937C,
            GameVersion.FR => 0x25D7B4,
            GameVersion.LG => 0x25D794,
            _ => -1,
        };
        if (table < 0 || table + count * 4 > rom.Length)
            return null;
        var result = new ushort[count][];
        for (int i = 0; i < count; i++)
        {
            uint v = BinaryPrimitives.ReadUInt32LittleEndian(rom.AsSpan(table + i * 4));
            if (v < RomBase || v >= RomBase + rom.Length)
                return null;
            int p = (int)(v - RomBase);
            var list = new List<ushort>();
            for (int k = 0; ; k++)
            {
                if (k > 100 || p + 2 > rom.Length)
                    return null;
                ushort w = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(p));
                if (w == 0xFFFF)
                    break;
                list.Add(w);
                p += 2;
            }
            result[i] = [.. list];
        }
        return result;
    }

    /// <summary>每个种类对应的全国图鉴编号（只用来找精灵图）。原版的直接换算，改版新加的按种族值和属性去认。</summary>
    private (ushort, byte)[] MapNational()
    {
        var map = new (ushort, byte)[SpeciesCount];
        var table = PersonalTable.USUM;
        for (int i = 1; i < SpeciesCount; i++)
        {
            if (_species[i] is null)
                continue;
            var p = Personal(i);
            if (i <= 411)
            {
                var n = SpeciesConverter.GetNational3((ushort)i);
                if (n != 0)
                {
                    var e = PersonalTable.E[n];
                    if (e.HP == p[0] && e.ATK == p[1] && e.DEF == p[2] && e.SPE == p[3] && e.SPA == p[4] && e.SPD == p[5])
                    {
                        map[i] = (n, 0);
                        continue;
                    }
                }
            }
            var types = Types(i);
            for (ushort s = 1; s <= table.MaxSpeciesID && map[i].Item1 == 0; s++)
            {
                var baseEntry = table[s];
                for (byte f = 0; f < Math.Max((byte)1, baseEntry.FormCount); f++)
                {
                    var e = table.GetFormEntry(s, f);
                    if (e.HP != p[0] || e.ATK != p[1] || e.DEF != p[2] || e.SPE != p[3] || e.SPA != p[4] || e.SPD != p[5])
                        continue;
                    int[] et = e.Type1 == e.Type2 ? [e.Type1] : [e.Type1, e.Type2];
                    if (!et.Order().SequenceEqual(types.Order()))
                        continue;
                    map[i] = (s, f);
                    break;
                }
            }
        }
        return map;
    }

    // ───────────── 查询 ─────────────

    public ReadOnlySpan<byte> Personal(int species) =>
        (uint)species < (uint)SpeciesCount ? _personal.AsSpan(species * PersonalSize, PersonalSize) : new byte[PersonalSize];

    public bool IsValidSpecies(int species) => (uint)species < (uint)SpeciesCount && _species[species] is not null;

    public string SpeciesName(int species) =>
        (uint)species < (uint)SpeciesCount ? _species[species] ?? $"#{species}" : $"#{species}";

    public IEnumerable<(int Id, string Name)> AllSpecies() =>
        Enumerable.Range(1, SpeciesCount - 1).Where(i => _species[i] is not null).Select(i => (i, _species[i]!));

    /// <summary>三代的属性编号（9 号是“???”），换成现在的编号；“???”返回 -1。</summary>
    private static int ModernType(byte t) => t switch
    {
        < 9 => t,
        9 => -1,
        _ => t - 1,
    };

    public int[] Types(int species)
    {
        var p = Personal(species);
        int t1 = ModernType(p[6]), t2 = ModernType(p[7]);
        if (t1 < 0)
            t1 = t2 < 0 ? 0 : t2;
        if (t2 < 0)
            t2 = t1;
        return t1 == t2 ? [t1] : [t1, t2];
    }

    public byte Growth(int species) => Personal(species)[19];
    public byte GenderRatio(int species) => Personal(species)[16];
    public byte BaseFriendship(int species) => Personal(species)[18];

    /// <summary>显示顺序 HP 攻击 防御 特攻 特防 速度。</summary>
    public int[] BaseStats(int species)
    {
        var p = Personal(species);
        return [p[0], p[1], p[2], p[4], p[5], p[3]];
    }

    public int Ability(int species, bool second)
    {
        var p = Personal(species);
        return second && p[23] != 0 ? p[23] : p[22];
    }

    public bool HasSecondAbility(int species)
    {
        var p = Personal(species);
        return p[23] != 0 && p[23] != p[22];
    }

    public IEnumerable<(int Id, string Name)> AllAbilities() =>
        _abilities.Where(kv => kv.Key is > 0 and <= 255 && !kv.Value.All(c => c is '-' or '?' or Gen3ChineseText.Unknown or ' '))
            .OrderBy(kv => kv.Key)
            .Select(kv => (kv.Key, kv.Value));

    public bool IsValidAbility(int id) => id is > 0 and <= 255 && _abilities.ContainsKey(id);

    /// <summary>
    /// 三代存档只记“第几个特性”，具体特性写在 ROM 的种类数据里。
    /// 这里直接改 .gba 文件：把这个种类的第二特性改成 ability。第一次改之前先把原版 ROM 备份到 backupFolder。
    /// 返回备份文件的路径。
    /// </summary>
    public string? PatchSecondAbility(int species, int ability, string backupRoot)
    {
        if (!IsValidSpecies(species))
            throw new InvalidOperationException(L.T("没有这个种类", "No such species"));
        if (!IsValidAbility(ability))
            throw new InvalidOperationException(L.T("没有这个特性", "No such ability"));
        string? created = null;
        var backup = OriginalBackupPath(backupRoot);
        if (!File.Exists(backup))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
            File.Copy(FilePath, backup);
            created = backup;
        }
        WritePersonalByte(species * PersonalSize + 23, (byte)ability);
        return created;
    }

    /// <summary>
    /// 原版 ROM 的备份（第一次改 ROM 前复制的），放在备份文件夹的“ROM 原版”里，不会被自动清理。
    /// 以前的版本放在备份文件夹根目录，找到就挪过去。
    /// </summary>
    public string OriginalBackupPath(string backupRoot)
    {
        var path = Path.Combine(backupRoot, "ROM 原版", Path.GetFileName(FilePath));
        var legacy = Path.Combine(backupRoot, $"{Path.GetFileNameWithoutExtension(FilePath)}（改特性前的原版）.gba");
        if (!File.Exists(path) && File.Exists(legacy))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Move(legacy, path);
        }
        return path;
    }

    /// <summary>ROM 里改过的一个特性：种类、第几个特性（1/2）、原来的、现在的。</summary>
    public sealed record AbilityEdit(int Species, int Slot, int From, int To);

    /// <summary>和原版备份比，列出改过的特性。没有备份（或备份不是这个 ROM）就是没改过。</summary>
    public List<AbilityEdit> AbilityEdits(string backupRoot)
    {
        var edits = new List<AbilityEdit>();
        var backup = OriginalBackupPath(backupRoot);
        if (!File.Exists(backup) || new FileInfo(backup).Length != new FileInfo(FilePath).Length)
            return edits;
        var orig = ReadFile(backup, _personalOffset, _personal.Length);
        for (int sp = 1; sp < SpeciesCount; sp++)
        {
            for (int slot = 1; slot <= 2; slot++)
            {
                int i = sp * PersonalSize + 21 + slot;
                if (orig[i] != _personal[i])
                    edits.Add(new AbilityEdit(sp, slot, orig[i], _personal[i]));
            }
        }
        return edits;
    }

    /// <summary>把一个特性改回原版备份里的值。</summary>
    public void RevertAbility(int species, int slot, string backupRoot)
    {
        if (!IsValidSpecies(species) || slot is not (1 or 2))
            throw new InvalidOperationException(L.T("没有这个修改", "No such edit"));
        var backup = OriginalBackupPath(backupRoot);
        if (!File.Exists(backup))
            throw new InvalidOperationException(L.T("找不到原版 ROM 的备份", "The backup of the original ROM is missing"));
        int i = species * PersonalSize + 21 + slot;
        WritePersonalByte(i, ReadFile(backup, _personalOffset + i, 1)[0]);
    }

    private void WritePersonalByte(int index, byte value)
    {
        using (var fs = new FileStream(FilePath, FileMode.Open, FileAccess.Write, FileShare.Read))
        {
            fs.Position = _personalOffset + index;
            fs.WriteByte(value);
        }
        _personal[index] = value;
    }

    private static byte[] ReadFile(string path, long offset, int length)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        fs.Position = offset;
        var buf = new byte[length];
        fs.ReadExactly(buf);
        return buf;
    }

    public string AbilityName(int id) => id == 0 ? "—" : _abilities.TryGetValue(id, out var n) ? n : L.T($"特性#{id}", $"Ability #{id}");

    public string MoveName(int move) => (uint)move < (uint)MoveCount ? _moves[move] : L.T($"招式#{move}", $"Move #{move}");

    public int MoveType(int move) => (uint)move < (uint)MoveCount && move > 0 ? Math.Max(0, ModernType(_moveType[move])) : -1;

    public int MovePP(int move, int ppUps)
    {
        if ((uint)move >= (uint)MoveCount || move == 0)
            return 0;
        int pp = _movePP[move];
        return pp + pp * Math.Clamp(ppUps, 0, 3) / 5;
    }

    /// <summary>
    /// 这个编号还是原版的那个招式：效果和属性都和原版一样。
    /// 改版会把原版编号换成别的招式（龙卷风 → 飞叶风暴；无理取闹 → 诡计，同属性但效果不同），这时为 false。
    /// </summary>
    public bool IsVanillaMove(int move) =>
        move > 0 && move < VanillaMoveEffects.Length && move < MoveCount
        && _moveEffect[move] == VanillaMoveEffects[move]
        && MoveType(move) == MoveInfo.GetType((ushort)move, EntityContext.Gen3);

    public IEnumerable<(int Id, string Name, int Type)> AllMoves() =>
        Enumerable.Range(1, MoveCount - 1).Select(i => (i, _moves[i], MoveType(i)));

    public string ItemName(int item) =>
        item == 0 ? "" : (uint)item < (uint)ItemCount && _items[item] is { } n ? n : L.T($"道具#{item}", $"Item #{item}");

    public IEnumerable<(int Id, string Name)> AllItems() =>
        Enumerable.Range(1, ItemCount - 1).Where(i => _items[i] is not null).Select(i => (i, _items[i]!));

    /// <summary>按道具编号排的名字数组（背包“按名字排序”用）。</summary>
    public string[] ItemNameArray() => [.. Enumerable.Range(0, ItemCount).Select(i => _items[i] ?? "")];

    /// <summary>升到这个等级时会的最后 4 个招式。</summary>
    public ushort[] LevelUpMoves(int species, int level)
    {
        if (_learnsets is null || (uint)species >= (uint)_learnsets.Length)
            return [];
        var moves = new List<ushort>();
        foreach (var w in _learnsets[species])
        {
            if (w >> 9 > level)
                break;
            ushort m = (ushort)(w & 0x1FF);
            moves.Remove(m);
            moves.Add(m);
        }
        return [.. moves.TakeLast(4)];
    }

    public (ushort Species, byte Form) National(int species) =>
        (uint)species < (uint)_national.Length ? _national[species] : default;
}
