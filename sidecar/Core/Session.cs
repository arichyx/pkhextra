using System.Diagnostics;
using PKHeX.Core;

namespace PKHeXtra.Core;

/// <summary>A position: party slot Index, or slot Index of box number Box.</summary>
public readonly record struct SlotRef(bool IsParty, int Box, int Index)
{
    public static SlotRef Party(int index) => new(true, -1, index);
    public static SlotRef InBox(int box, int index) => new(false, box, index);
}

/// <summary>An open save.</summary>
public sealed class Session
{
    public SaveFile Sav { get; private set; }
    public string FilePath { get; private set; }
    public bool Dirty { get; private set; }

    /// <summary>Reads/writes names with the Platinum fan-translation character table.</summary>
    public bool UseChineseTable { get; set; }

    /// <summary>A fan-translated game with no character table (e.g. the SoulSilver translation); Chinese names can only show as garbage.</summary>
    public bool HasUnknownHackEncoding { get; private set; }

    /// <summary>Fan translations of Gen 5 and later (text is Unicode); default names for new or evolved Pokémon are written directly in Chinese.</summary>
    public bool UsesChineseUnicodeNames { get; private set; }

    public PlayerBag Bag { get; private set; }

    /// <summary>Gen 3 Chinese ROM hack: species, moves and names are handled with data from the ROM.</summary>
    public Gen3Hack? Hack { get; private set; }

    /// <summary>Looks like a Gen 3 hack game, but there is no matching ROM yet (Pokémon can't be edited then).</summary>
    public bool NeedsRom { get; private set; }

    public void AttachRom(Gen3Rom? rom)
    {
        Hack = rom is not null && Sav is SAV3 s3 ? new Gen3Hack(rom, s3) : null;
        NeedsRom = Hack is null && Sav is SAV3 && LooksLikeGen3Hack();
    }

    /// <summary>Has species IDs vanilla doesn't (Emerald 252–276 are empty slots), or names in a Chinese encoding.</summary>
    private bool LooksLikeGen3Hack()
    {
        int chinese = 0;
        foreach (var pk in RawAll())
        {
            if (pk is not PK3 p)
                continue;
            if (p.SpeciesInternal is >= 252 and <= 276 or > 411)
                return true;
            if (p.NicknameTrash[0] is >= 0x01 and <= 0x1E && ++chinese >= 2)
                return true;
        }
        return false;
    }

    private IEnumerable<PKM> RawAll()
    {
        foreach (var pk in Sav.PartyData)
            yield return pk;
        for (int b = 0; b < Sav.BoxCount; b++)
        {
            foreach (var pk in Sav.GetBoxData(b))
            {
                if (HasMon(pk))
                    yield return pk;
            }
        }
    }

    /// <summary>Whether this slot holds a Pokémon. Gen 3 checks the internal ID (PKHeX can't convert species added by hacks to national dex numbers).</summary>
    public bool HasMon(PKM pk) => pk is PK3 p ? p.SpeciesInternal != 0 : pk.Species != 0;

    public string SpeciesName(PKM pk) => Hack?.SpeciesName(pk) ?? (pk.IsEgg ? Names.Egg : Names.Species(pk.Species));

    public string ItemName(int item) => Hack?.Labels.Item(item) ?? (Sav.Generation == 3 ? Names.Item3(item) : Names.Item(item));

    /// <summary>After switching UI language, the dropdown data sources must be rebuilt in the new language.</summary>
    public void RefreshSources() => GameInfo.FilteredSources = new FilteredGameDataSource(Sav, GameInfo.Sources);

    /// <summary>
    /// When PKHeX writes the party, species that convert to 0 (species added by hacks) are treated as empty slots and the party count is lowered. After writing a hack save, set it back.
    /// </summary>
    private void ForcePartyCount(int count)
    {
        var prop = typeof(SaveFile).GetProperty(nameof(SaveFile.PartyCount))!;
        prop.GetSetMethod(nonPublic: true)!.Invoke(Sav, [count]);
    }

    private void ResetPartyStats(PKM pk)
    {
        if (Hack is { } h)
            h.ResetPartyStats(pk);
        else
            pk.ResetPartyStats();
    }

    public event Action? DirtyChanged;

    public static string BackupFolder { get; } = Path.Combine(AppData.Folder, "Backups");

    /// <summary>How many recent backups to keep per save.</summary>
    public static int KeepBackups { get; set; } = 3;

    private static readonly System.Text.RegularExpressions.Regex BackupName =
        new(@"^(?<name>.+) (?<ts>\d{8}-\d{6})(?<ext>\.[^.]+)$");

    /// <summary>
    /// Grouped by save (same file name = one save); only the newest KeepBackups of each group are kept.
    /// Only touches backups generated on save, named "<name> <date>-<time>.<extension>"; the original ROM is in a subfolder and is never touched.
    /// </summary>
    public static void PruneBackups()
    {
        if (KeepBackups <= 0 || !Directory.Exists(BackupFolder))
            return;
        var groups = Directory.EnumerateFiles(BackupFolder)
            .Select(f => (File: f, M: BackupName.Match(Path.GetFileName(f))))
            .Where(x => x.M.Success)
            .GroupBy(x => x.M.Groups["name"].Value + x.M.Groups["ext"].Value);
        foreach (var g in groups)
        {
            foreach (var old in g.OrderByDescending(x => x.M.Groups["ts"].Value).Skip(KeepBackups))
            {
                try { File.Delete(old.File); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    /// <summary>All positions that hold a Pokémon (including species vanilla doesn't recognize in a hack).</summary>
    public IEnumerable<(SlotRef Slot, PKM Pk)> AllWithSlots()
    {
        for (int i = 0; i < Sav.PartyCount; i++)
            yield return (SlotRef.Party(i), Sav.GetPartySlotAtIndex(i));
        for (int b = 0; b < Sav.BoxCount; b++)
        {
            for (int i = 0; i < Sav.BoxSlotCount; i++)
            {
                var pk = Sav.GetBoxSlotAtIndex(b, i);
                if (HasMon(pk))
                    yield return (SlotRef.InBox(b, i), pk);
            }
        }
    }

    private Session(SaveFile sav, string path)
    {
        Sav = sav;
        FilePath = path;
        Bag = sav.Inventory;
        GameInfo.FilteredSources = new FilteredGameDataSource(sav, GameInfo.Sources);
        DetectTextEncoding();
    }

    public static Session? TryLoad(string path, out string error)
    {
        error = "";
        if (!File.Exists(path))
        {
            error = L.T("文件不存在", "File not found");
            return null;
        }
        if (!SaveUtil.TryGetSaveFile(path, out var sav))
        {
            error = L.T("无法识别这个存档（不是 PKHeX 支持的格式，或者文件损坏）", "Unrecognized save file (not a format PKHeX supports, or the file is damaged)");
            return null;
        }
        return new Session(sav, path);
    }

    public void MarkDirty()
    {
        if (Dirty)
            return;
        Dirty = true;
        DirtyChanged?.Invoke();
    }

    private static bool HasCjk(string s) => s.Any(c => c is >= '一' and <= '鿿');

    private void DetectTextEncoding()
    {
        if (Sav.Generation >= 5 && Sav.Language is not ((int)LanguageID.ChineseS or (int)LanguageID.ChineseT))
        {
            UsesChineseUnicodeNames = EnumerateAll().Take(60).Count(pk => HasCjk(pk.Nickname)) >= 2;
            return;
        }
        if (Sav is not SAV4 || Sav.Language == (int)LanguageID.Korean)
            return;
        int hits = 0;
        foreach (var pk in EnumerateAll())
        {
            if (Gen4ChineseCodec.UsesHackCodes(pk.NicknameTrash) || Gen4ChineseCodec.UsesHackCodes(pk.OriginalTrainerTrash))
                hits++;
            if (hits >= 2)
                break;
        }
        if (hits == 0)
            return;
        if (Sav is SAV4Pt)
            UseChineseTable = true;
        else
            HasUnknownHackEncoding = true; // Diamond/Pearl/HeartGold/SoulSilver fan translations each use a different table
    }

    public IEnumerable<PKM> EnumerateAll()
    {
        foreach (var pk in Sav.PartyData)
            yield return pk;
        for (int b = 0; b < Sav.BoxCount; b++)
        {
            foreach (var pk in Sav.GetBoxData(b))
            {
                if (pk.Species != 0)
                    yield return pk;
            }
        }
    }

    // ───────────── Slot read/write ─────────────

    public PKM Get(SlotRef slot) => slot.IsParty
        ? Sav.GetPartySlotAtIndex(slot.Index)
        : Sav.GetBoxSlotAtIndex(slot.Box, slot.Index);

    public bool IsEmpty(SlotRef slot) => slot.IsParty
        ? slot.Index >= Sav.PartyCount
        : !HasMon(Get(slot));

    /// <summary>Writes a Pokémon. The party can't have gaps; returns the position actually written.</summary>
    public SlotRef Set(SlotRef slot, PKM pk)
    {
        if (slot.IsParty)
        {
            int index = Math.Min(slot.Index, Sav.PartyCount);
            int count = Sav.PartyCount;
            ResetPartyStats(pk);
            Sav.SetPartySlotAtIndex(pk, index);
            if (Hack is not null)
                ForcePartyCount(Math.Max(count, index + 1));
            slot = SlotRef.Party(index);
        }
        else
        {
            Sav.SetBoxSlotAtIndex(pk, slot.Box, slot.Index);
        }
        MarkDirty();
        return slot;
    }

    public bool CanDelete(SlotRef slot) => !slot.IsParty || Sav.PartyCount > 1;

    private List<PKM> PartyList() =>
        Enumerable.Range(0, Sav.PartyCount).Select(Sav.GetPartySlotAtIndex).ToList();

    private void WriteParty(List<PKM> list)
    {
        for (int i = 0; i < 6; i++)
        {
            if (i < list.Count)
            {
                var pk = list[i];
                if (Hack is null)
                    pk.ForcePartyData();
                else if (!pk.PartyStatsPresent)
                    ResetPartyStats(pk);
                Sav.SetPartySlotAtIndex(pk, i, EntityImportSettings.None);
            }
            else
            {
                Sav.SetPartySlotAtIndex(Sav.BlankPKM, i, EntityImportSettings.None);
            }
        }
        if (Hack is not null)
            ForcePartyCount(list.Count);
    }

    /// <summary>
    /// Moves the Pokémon at from to to (swaps if to has one). The party never has gaps; returns where the Pokémon ended up.
    /// </summary>
    public SlotRef Move(SlotRef from, SlotRef to)
    {
        if (from == to)
            return to;
        if (IsEmpty(from))
            throw new InvalidOperationException(L.T("这个位置是空的", "This slot is empty"));
        var none = EntityImportSettings.None;
        var a = Get(from);
        bool toEmpty = IsEmpty(to);
        var b = toEmpty ? null : Get(to);

        SlotRef result;
        if (from.IsParty && to.IsParty)
        {
            var list = PartyList();
            if (toEmpty)
            {
                list.RemoveAt(from.Index);
                list.Add(a);
                result = SlotRef.Party(list.Count - 1);
            }
            else
            {
                (list[from.Index], list[to.Index]) = (list[to.Index], list[from.Index]);
                result = to;
            }
            WriteParty(list);
        }
        else if (!from.IsParty && !to.IsParty)
        {
            Sav.SetBoxSlotAtIndex(a, to.Box, to.Index, none);
            Sav.SetBoxSlotAtIndex(b ?? Sav.BlankPKM, from.Box, from.Index, none);
            result = to;
        }
        else if (to.IsParty) // Box → party
        {
            var list = PartyList();
            if (toEmpty)
            {
                if (list.Count >= 6)
                    throw new InvalidOperationException(L.T("队伍已经满 6 只了", "The party is already full (6 Pokémon)"));
                list.Add(a);
                result = SlotRef.Party(list.Count - 1);
                Sav.SetBoxSlotAtIndex(Sav.BlankPKM, from.Box, from.Index, none);
            }
            else
            {
                list[to.Index] = a;
                result = to;
                Sav.SetBoxSlotAtIndex(b!, from.Box, from.Index, none);
            }
            WriteParty(list);
        }
        else // Party → box
        {
            var list = PartyList();
            if (toEmpty)
            {
                if (list.Count <= 1)
                    throw new InvalidOperationException(L.T("队伍里至少要留一只宝可梦", "The party must keep at least one Pokémon"));
                list.RemoveAt(from.Index);
            }
            else
            {
                list[from.Index] = b!;
            }
            Sav.SetBoxSlotAtIndex(a, to.Box, to.Index, none);
            WriteParty(list);
            result = to;
        }
        MarkDirty();
        return result;
    }

    public void Delete(SlotRef slot)
    {
        if (slot.IsParty && Hack is not null)
        {
            var list = PartyList();
            list.RemoveAt(slot.Index);
            WriteParty(list);
        }
        else if (slot.IsParty)
            Sav.DeletePartySlot(slot.Index);
        else
            Sav.SetBoxSlotAtIndex(Sav.BlankPKM, slot.Box, slot.Index, EntityImportSettings.None);
        MarkDirty();
    }

    // ───────────── Names (handling the fan-translation encoding) ─────────────

    public string GetNickname(PKM pk) =>
        Hack is { } h ? h.Nickname(pk) :
        UseChineseTable && pk is PK4 ? Gen4ChineseCodec.GetString(pk.NicknameTrash) : pk.Nickname;

    public string GetOT(PKM pk) =>
        Hack is { } h ? h.OT(pk) :
        UseChineseTable && pk is PK4 ? Gen4ChineseCodec.GetString(pk.OriginalTrainerTrash) : pk.OriginalTrainerName;

    public string TrainerName => Hack is { } h ? h.TrainerName : UseChineseTable && Sav is SAV4 s4
        ? Gen4ChineseCodec.GetString(s4.OriginalTrainerTrash)
        : Sav.OT;

    public bool TrySetNickname(PKM pk, string value, out string error)
    {
        error = "";
        if (Hack is { } h)
            return h.TrySetNickname(pk, value, out error);
        if (UseChineseTable && pk is PK4)
        {
            if (!Gen4ChineseCodec.TrySetString(pk.NicknameTrash, value, pk.MaxStringLengthNickname, pk.Language, out error))
                return false;
        }
        else
        {
            if (value.Length > pk.MaxStringLengthNickname)
            {
                error = L.T($"太长了（最多 {pk.MaxStringLengthNickname} 个字）", $"Too long (max {pk.MaxStringLengthNickname} characters)");
                return false;
            }
            pk.Nickname = value;
        }
        pk.IsNicknamed = true;
        return true;
    }

    public bool TrySetOT(PKM pk, string value, out string error)
    {
        error = "";
        if (Hack is { } h)
            return h.TrySetOT(pk, value, out error);
        if (UseChineseTable && pk is PK4)
            return Gen4ChineseCodec.TrySetString(pk.OriginalTrainerTrash, value, pk.MaxStringLengthTrainer, pk.Language, out error);
        if (value.Length > pk.MaxStringLengthTrainer)
        {
            error = L.T($"太长了（最多 {pk.MaxStringLengthTrainer} 个字）", $"Too long (max {pk.MaxStringLengthTrainer} characters)");
            return false;
        }
        pk.OriginalTrainerName = value;
        return true;
    }

    /// <summary>Reset to "no nickname", name = species name. The Platinum fan translation writes the Chinese name.</summary>
    public void ResetNickname(PKM pk)
    {
        if (Hack is { } h)
        {
            h.ResetNickname(pk);
            return;
        }
        if (UseChineseTable && pk is PK4)
        {
            var name = Names.Species(pk.Species);
            if (Gen4ChineseCodec.CanEncode(name)
                && Gen4ChineseCodec.TrySetString(pk.NicknameTrash, name, pk.MaxStringLengthNickname, pk.Language, out _))
            {
                pk.IsNicknamed = false;
                return;
            }
        }
        if (UsesChineseUnicodeNames)
        {
            var name = Names.Species(pk.Species);
            if (name.Length <= pk.MaxStringLengthNickname)
            {
                pk.Nickname = name;
                pk.IsNicknamed = false;
                return;
            }
        }
        if (HasUnknownHackEncoding)
        {
            // This fan translation's Chinese encoding isn't known; use the English name (letters display correctly)
            pk.Nickname = PKHeX.Core.SpeciesName.GetSpeciesNameGeneration(pk.Species, (int)LanguageID.English, pk.Format);
            pk.IsNicknamed = false;
            return;
        }
        pk.ClearNickname();
    }

    /// <summary>Set the trainer to the save's owner (name bytes are copied as is, so fan-translated names don't break).</summary>
    public void SetOwnerToSave(PKM pk)
    {
        if (Hack is { } h)
        {
            h.SetOwnerToSave(pk);
            return;
        }
        switch (Sav)
        {
            case SAV4 s4 when pk is PK4:
                pk.OriginalTrainerTrash.Clear();
                s4.OriginalTrainerTrash[..Math.Min(s4.OriginalTrainerTrash.Length, pk.OriginalTrainerTrash.Length)]
                    .CopyTo(pk.OriginalTrainerTrash);
                break;
            default:
                pk.OriginalTrainerName = Sav.OT;
                break;
        }
        pk.ID32 = Sav.ID32;
        pk.OriginalTrainerGender = Sav.Gender;
    }

    public string BoxName(int box)
    {
        string name;
        try
        {
            name = Sav is IBoxDetailName n ? n.GetBoxName(box) : "";
        }
        catch
        {
            name = "";
        }
        if (string.IsNullOrWhiteSpace(name) || HasUnknownHackEncoding || UseChineseTable || Hack is not null || NeedsRom)
            return L.T($"盒子 {box + 1}", $"Box {box + 1}");
        return $"{box + 1}. {name}";
    }

    // ───────────── Create ─────────────

    public PKM CreatePokemon(ushort species, byte level)
    {
        if (Hack is { } h)
            return h.Create(species, level, Sav.PartyCount > 0 ? Sav.GetPartySlotAtIndex(0) : null);
        var pk = Sav.BlankPKM;
        EntityTemplates.TemplateFields(pk, Sav);
        pk.Species = species;
        pk.Form = 0;
        pk.CurrentLevel = level;
        pk.MetLevel = level;
        pk.Gender = pk.GetSaneGender();
        pk.CurrentFriendship = pk.PersonalInfo.BaseFriendship;
        pk.SetRandomIVs();
        if (pk.Format >= 3)
        {
            var nature = (Nature)Util.Rand.Next(25);
            PkmEdit.ApplyPidTraits(pk, nature, pk.Gender, abilityIndex: 0, shiny: false);
        }

        var meta = EncounterSuggestion.GetSuggestedMetInfo(pk);
        if (meta is not null)
            pk.MetLocation = meta.Location;

        SetOwnerToSave(pk);
        ResetNickname(pk);
        PkmEdit.SetSuggestedMoves(pk);
        pk.RefreshChecksum();
        return pk;
    }

    // ───────────── Bag ─────────────

    /// <summary>Writes the edited item list back to the pocket (compacts gaps, limits quantities by rule) and into the save.</summary>
    public string? SetPouch(InventoryPouch pouch, IReadOnlyList<(int Item, int Count)> items)
    {
        bool hasNew = pouch.Items.Length > 0 && pouch.Items[0] is IItemNewFlag;
        int ctr = 0;
        int dropped = 0;
        foreach (var (item, countIn) in items)
        {
            int count = countIn;
            if (item <= 0)
                continue;
            if (!Bag.IsQuantitySane(pouch.Type, item, ref count, hasNew))
                continue;
            if (ctr >= pouch.Items.Length)
            {
                dropped++;
                continue;
            }
            pouch.Items[ctr++] = pouch.GetEmpty(item, count);
        }
        for (int i = ctr; i < pouch.Items.Length; i++)
            pouch.Items[i] = pouch.GetEmpty();
        Bag.CopyTo(Sav);
        MarkDirty();
        return dropped > 0 ? L.T($"口袋满了，有 {dropped} 种道具没放进去", $"The pocket is full; {dropped} kinds of items did not fit") : null;
    }

    public void CommitBag()
    {
        Bag.CopyTo(Sav);
        MarkDirty();
    }

    // ───────────── Save ─────────────

    /// <summary>Saves (backing up the original file first). Returns the backup path.</summary>
    public string? Save(string? targetPath = null)
    {
        targetPath ??= FilePath;
        string? backup = null;
        if (File.Exists(targetPath))
        {
            Directory.CreateDirectory(BackupFolder);
            var name = Path.GetFileNameWithoutExtension(targetPath);
            var ext = Path.GetExtension(targetPath);
            backup = Path.Combine(BackupFolder, $"{name} {DateTime.Now:yyyyMMdd-HHmmss}{ext}");
            File.Copy(targetPath, backup, overwrite: true);
            PruneBackups();
        }

        var data = Sav.Write();
        var tmp = targetPath + ".pkhextra-tmp";
        File.WriteAllBytes(tmp, data.ToArray());
        File.Move(tmp, targetPath, overwrite: true);

        FilePath = targetPath;
        Dirty = false;
        DirtyChanged?.Invoke();
        return backup;
    }

    public string Summary
    {
        get
        {
            var game = Names.GameName(Sav.Version);
            return L.T($"{game} · 训练家 {TrainerName} · ID {Sav.DisplayTID:D5}", $"{game} · Trainer {TrainerName} · ID {Sav.DisplayTID:D5}");
        }
    }

    // ───────────── DeSmuME save locations ─────────────

    /// <summary>
    /// Saves for the games mGBA played recently (the [mru] of ~/.config/mgba/qt.ini):
    /// by default next to the ROM with the same name and a .sav extension; if a save folder is set (savegamePath in config.ini), they are there.
    /// </summary>
    public static List<string> FindMGBASaves()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var result = new List<string>();
        foreach (var dir in new[] { Path.Combine(home, ".config", "mgba"), Path.Combine(home, "Library", "Application Support", "mGBA") })
        {
            var qt = Path.Combine(dir, "qt.ini");
            if (!File.Exists(qt))
                continue;
            try
            {
                var cfg = Path.Combine(dir, "config.ini");
                var saveDir = File.Exists(cfg)
                    ? File.ReadLines(cfg).Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("savegamePath=", StringComparison.Ordinal))?["savegamePath=".Length..]
                    : null;
                bool inMru = false;
                foreach (var raw in File.ReadLines(qt))
                {
                    var line = raw.Trim();
                    if (line.StartsWith('['))
                    {
                        inMru = line == "[mru]";
                        continue;
                    }
                    int eq = line.IndexOf('=');
                    if (!inMru || eq < 0)
                        continue;
                    var rom = DecodeQtIni(line[(eq + 1)..]);
                    var name = Path.GetFileNameWithoutExtension(rom) + ".sav";
                    var sav = string.IsNullOrWhiteSpace(saveDir)
                        ? Path.Combine(Path.GetDirectoryName(rom) ?? "", name)
                        : Path.Combine(saveDir, name);
                    if (File.Exists(sav))
                        result.Add(sav);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return result.Distinct().ToList();
    }

    /// <summary>Qt's ini writes non-ASCII characters as \xHHHH (one UTF-16 unit) and quotes values containing spaces etc.</summary>
    private static string DecodeQtIni(string value)
    {
        var v = value.Trim();
        if (v.Length >= 2 && v[0] == '"' && v[^1] == '"')
            v = v[1..^1];
        var sb = new System.Text.StringBuilder(v.Length);
        for (int i = 0; i < v.Length; i++)
        {
            if (v[i] != '\\' || i + 1 >= v.Length)
            {
                sb.Append(v[i]);
                continue;
            }
            char n = v[++i];
            if (n == 'x')
            {
                int code = 0, digits = 0;
                while (i + 1 < v.Length && digits < 4 && Uri.IsHexDigit(v[i + 1]))
                {
                    code = code * 16 + Convert.ToInt32(v[++i].ToString(), 16);
                    digits++;
                }
                sb.Append((char)code);
            }
            else
            {
                sb.Append(n switch { 'n' => '\n', 't' => '\t', 'r' => '\r', _ => n });
            }
        }
        return sb.ToString();
    }

    public static List<string> FindDeSmuMESaves()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Library", "Application Support", "DeSmuME");
        if (!Directory.Exists(root))
            return [];
        try
        {
            return Directory.EnumerateFiles(root, "*.dsv", SearchOption.AllDirectories)
                .OrderByDescending(File.GetLastWriteTime)
                .ToList();
        }
        catch
        {
            return [];
        }
    }
}
