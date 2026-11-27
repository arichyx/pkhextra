using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Text;
using PKHeX.Core;

namespace PKHeXtra.Core;

/// <summary>
/// Text encoding used by Chinese GBA ROM hacks (the style of the 口袋群星 fan translation).
/// Chinese characters are numbered in GB2312 order: number = first-byte index × 247 + second byte.
/// The first byte is 0x01–0x1E, skipping 0x06 and 0x1B; the 5 positions GB2312 leaves empty before the level-2 characters take no number.
/// Other single bytes (digits, letters, punctuation) are the same as the English version; 0xFF is the terminator.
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

    /// <summary>An entry in the name table looks like a name (has a terminator, most characters are known).</summary>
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

    /// <summary>Encodes into game bytes, at most maxBytes bytes (a Chinese character takes 2).</summary>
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

    /// <summary>Writes into a fixed-length name field: content + 0xFF terminator, the rest also filled with 0xFF.</summary>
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
/// Reads species, moves, abilities, items and more from a GBA Pokémon ROM (Emerald/FireRed/LeafGreen and their Chinese hacks).
/// Hacks change species, moves and abilities, so PKHeX's built-in data doesn't match; the ROM is the source of truth.
/// </summary>
public sealed class Gen3Rom
{
    private const uint RomBase = 0x08000000;
    private const int PersonalSize = 28;

    public string FilePath { get; }
    public string Title { get; }
    public GameVersion BaseGame { get; }
    /// <summary>Number of entries in the species table (including the empty slot 0).</summary>
    public int SpeciesCount { get; }
    public int MoveCount { get; }
    public int ItemCount { get; }

    private readonly string?[] _species;
    private readonly byte[] _personal;
    private readonly int _personalOffset;
    private readonly string[] _moves;
    private readonly byte[] _moveType;
    private readonly byte[] _movePP;
    private readonly byte[] _moveEffect;

    /// <summary>Effect ID of vanilla Emerald moves 1–354 (battle_moves.h in pret/pokeemerald).</summary>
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
    private readonly ushort[][]? _learnsets; // Each entry: level << 9 | move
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

    /// <summary>Reads a ROM. Returns null if it isn't a GBA Pokémon ROM or isn't in a Chinese encoding.</summary>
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
        // Species 1 must be Bulbasaur (45/49/49/45/65/65), with a Chinese name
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

        // Species: read the name table until it stops looking like names or the data stops looking like species data
        var species = new List<string?> { null };
        for (int i = 1; i < 0x1000; i++)
        {
            var e = Slice(rom, speciesNames + i * 11, 11);
            var pd = Slice(rom, personal + i * PersonalSize, PersonalSize);
            if (e.IsEmpty || pd.Length < PersonalSize || !Gen3ChineseText.LooksLikeName(e))
                break;
            // Type 0–17, growth rate 0–5
            if (pd[6] > 17 || pd[7] > 17 || pd[19] > 5)
                break;
            species.Add(Gen3ChineseText.Decode(e));
        }
        SpeciesCount = species.Count;
        _personalOffset = personal;
        _personal = Slice(rom, personal, SpeciesCount * PersonalSize).ToArray();
        if (_personal.Length < SpeciesCount * PersonalSize)
            throw new InvalidDataException(L.T("种类数据表不完整", "The species data table is incomplete"));
        // Empty slots such as "?" (all base stats 0) don't count
        for (int i = 1; i < SpeciesCount; i++)
        {
            if (Personal(i)[0] == 0 || species[i]!.All(c => c is '?' or Gen3ChineseText.Unknown or ' '))
                species[i] = null;
        }
        _species = [.. species];

        // Moves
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

        // Abilities: the vanilla table + the hack's extended table (continuing from the last vanilla ID)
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

        // Items: same count as vanilla (hacks usually change item effects, not add items)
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
    /// The hack's extended ability name table. The hack rewrites the code that fetches ability names: IDs below the vanilla count use the old table, otherwise the new one,
    /// so the new table's address sits in the code right next to the old table's address. Search near each reference to the old table's address.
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

    /// <summary>National dex number of each species (only used to find sprites). Vanilla ones convert directly; species added by hacks are recognized by base stats and types.</summary>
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

    // ───────────── Queries ─────────────

    public ReadOnlySpan<byte> Personal(int species) =>
        (uint)species < (uint)SpeciesCount ? _personal.AsSpan(species * PersonalSize, PersonalSize) : new byte[PersonalSize];

    public bool IsValidSpecies(int species) => (uint)species < (uint)SpeciesCount && _species[species] is not null;

    public string SpeciesName(int species) =>
        (uint)species < (uint)SpeciesCount ? _species[species] ?? $"#{species}" : $"#{species}";

    public IEnumerable<(int Id, string Name)> AllSpecies() =>
        Enumerable.Range(1, SpeciesCount - 1).Where(i => _species[i] is not null).Select(i => (i, _species[i]!));

    /// <summary>Gen 3 type number (9 is "???"), converted to the current numbering; "???" returns -1.</summary>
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

    /// <summary>Display order HP Atk Def SpA SpD Spe.</summary>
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
    /// A Gen 3 save only records "which ability slot"; the actual ability is written in the ROM's species data.
    /// This edits the .gba file directly: change this species' second ability to ability. Before the first edit, back up the original ROM to backupFolder.
    /// Returns the backup file path.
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
    /// The backup of the original ROM (copied before the first ROM edit), kept in "ROM 原版" inside the backup folder and never cleaned up automatically.
    /// </summary>
    public string OriginalBackupPath(string backupRoot) =>
        Path.Combine(backupRoot, "ROM 原版", Path.GetFileName(FilePath));

    /// <summary>An ability changed in the ROM: species, which ability slot (1/2), the original, the current.</summary>
    public sealed record AbilityEdit(int Species, int Slot, int From, int To);

    /// <summary>Lists the changed abilities compared with the original backup. No backup (or the backup isn't this ROM) means nothing was changed.</summary>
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

    /// <summary>Changes one ability back to the value in the original backup.</summary>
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
    /// This ID is still the vanilla move: effect and type both match vanilla.
    /// Hacks replace vanilla IDs with other moves (Twister → Leaf Storm; Torment → Nasty Plot, same type but different effect); then this is false.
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

    /// <summary>The last 4 moves known when reaching this level.</summary>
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
