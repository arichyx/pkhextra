using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using PKHeX.Core;
using PKHeXtra.Core;

namespace PKHeXtra.Sidecar;

/// <summary>An error shown to the user (the message is already in the UI language, see L).</summary>
public sealed class ApiError(string message) : Exception(message);

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
    };
}

public sealed class Api
{
    private Session? _s;
    private SaveFile? _pristine; // How the save looked when last opened/saved, for "revert changes"
    private PKM? _clipboard;
    private readonly Settings _settings = Settings.Load();
    private SpriteLocator _sprites;

    public Api()
    {
        // With no language chosen by the user, follow the system (not stored in settings, so a system language change is picked up)
        Names.SetLanguage(_settings.Language ?? L.SystemLanguage());
        _sprites = new SpriteLocator(SpriteLocator.ResolveDefault() ?? SpriteLocator.Resolve(_settings.SpriteRoot));
        Session.KeepBackups = _settings.KeepBackups;
        try { Session.PruneBackups(); }
        catch (IOException) { }
    }

    public bool Dirty => _s?.Dirty ?? false;

    /// <summary>Slow operations that don't touch the save; run concurrently.</summary>
    public static bool IsConcurrent(string method) => method is "ping" or "emulatorStatus" or "listSaves";

    public object? Dispatch(string method, JsonObject p) => method switch
    {
        "ping" => new { ok = true, core = typeof(SaveFile).Assembly.GetName().Version?.ToString() },
        "listSaves" => ListSaves(),
        "settings" => SettingsDto(),
        "devStatus" => DevStatus(),
        "setSpriteRoot" => SetSpriteRoot(StrOrNull(p, "path")),
        "setRom" => SetRom(Str(p, "path")),
        "patchRomAbility" => PatchRomAbility(Slot(p["slot"]), Int(p, "ability")),
        "romEdits" => RomEdits(),
        "revertRomEdit" => RevertRomEdit(Int(p, "species"), Int(p, "slot")),
        "setKeepBackups" => SetKeepBackups(Int(p, "count")),
        "setLanguage" => SetLanguage(Str(p, "language")),
        "open" => Open(Str(p, "path")),
        "reload" => Open(Need().FilePath),
        "info" => Info(),
        "lists" => Lists(),
        "storage" => Storage(Int(p, "box")),
        "pokemon" => Detail(Slot(p["slot"])),
        "edit" => Edit(Slot(p["slot"]), Str(p, "field"), p["value"], IntOr(p, "index", -1)),
        "legality" => Legality(Slot(p["slot"]), Bool(p, "verbose")),
        "create" => Create(Slot(p["slot"]), Int(p, "species"), Int(p, "level")),
        "delete" => Delete(Slot(p["slot"])),
        "revert" => Revert(Slot(p["slot"])),
        "move" => Move(Slot(p["from"]), Slot(p["to"])),
        "copy" => Copy(Slot(p["slot"])),
        "paste" => Paste(Slot(p["slot"])),
        "export" => Export(Slot(p["slot"]), Str(p, "path")),
        "import" => Import(Slot(p["slot"]), Str(p, "path")),
        "bag" => Bag(),
        "setPouch" => SetPouch(Int(p, "type"), p["items"] as JsonArray ?? []),
        "pouchAction" => PouchAction(Int(p, "type"), Str(p, "action"), IntOr(p, "count", -1)),
        "trainer" => Trainer(),
        "setTrainer" => SetTrainer(Str(p, "field"), p["value"]),
        "save" => Save(StrOrNull(p, "path"), Bool(p, "force")),
        "emulatorStatus" => EmulatorStatusDto(),
        _ => throw new ApiError(L.T($"未知的请求：{method}", $"Unknown request: {method}")),
    };

    // ───────────── Parameter parsing ─────────────

    private Session Need() => _s ?? throw new ApiError(L.T("还没有打开存档", "No save file is open"));

    private static string Str(JsonObject p, string key) =>
        StrOrNull(p, key) ?? throw new ApiError(L.T($"缺少参数 {key}", $"Missing parameter {key}"));

    private static string? StrOrNull(JsonObject p, string key) =>
        p[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static int Int(JsonObject p, string key) =>
        ToInt(p[key]) ?? throw new ApiError(L.T($"缺少参数 {key}", $"Missing parameter {key}"));

    private static int IntOr(JsonObject p, string key, int fallback) => ToInt(p[key]) ?? fallback;

    private static bool Bool(JsonObject p, string key) => ToBool(p[key]);

    private static int? ToInt(JsonNode? n)
    {
        if (n is not JsonValue v)
            return null;
        if (v.TryGetValue<int>(out var i))
            return i;
        if (v.TryGetValue<long>(out var l))
            return (int)Math.Clamp(l, int.MinValue, int.MaxValue);
        if (v.TryGetValue<double>(out var d))
            return (int)Math.Round(d);
        if (v.TryGetValue<bool>(out var b))
            return b ? 1 : 0;
        if (v.TryGetValue<string>(out var s) && int.TryParse(s, out var si))
            return si;
        return null;
    }

    private static bool ToBool(JsonNode? n) => n is JsonValue v && (v.TryGetValue<bool>(out var b) ? b : (ToInt(n) ?? 0) != 0);

    private static SlotRef Slot(JsonNode? n)
    {
        if (n is not JsonObject o)
            throw new ApiError(L.T("缺少位置参数", "Missing slot parameter"));
        var index = ToInt(o["index"]) ?? throw new ApiError(L.T("缺少位置参数 index", "Missing slot parameter index"));
        return ToBool(o["party"]) ? SlotRef.Party(index) : SlotRef.InBox(ToInt(o["box"]) ?? 0, index);
    }

    private static object SlotDto(SlotRef s) => new { party = s.IsParty, box = s.Box, index = s.Index };

    // ───────────── Save ─────────────

    /// <summary>Save list for the home page: recently opened first, then saves from DeSmuME and mGBA (by modification time).</summary>
    private object ListSaves()
    {
        var recent = _settings.RecentSnapshot().Where(File.Exists).ToList();
        var emulator = Session.FindDeSmuMESaves().Select(p => (Path: p, Emulator: "DeSmuME"))
            .Concat(Session.FindMGBASaves().Select(p => (Path: p, Emulator: "mGBA")))
            .Where(x => !recent.Contains(x.Path))
            .DistinctBy(x => x.Path)
            .OrderByDescending(x => File.GetLastWriteTime(x.Path));
        return recent.Select(p => SaveItem(p, null, true))
            .Concat(emulator.Select(x => SaveItem(x.Path, x.Emulator, false)))
            .ToList();
    }

    private object SaveItem(string path, string? emulator, bool recent)
    {
        string? game = null, trainer = null, time = null;
        try
        {
            if (SaveUtil.TryGetSaveFile(path, out var sav))
            {
                game = Names.GameName(sav.Version);
                trainer = sav is SAV4 s4 && Gen4ChineseCodec.UsesHackCodes(s4.OriginalTrainerTrash)
                    ? Gen4ChineseCodec.GetString(s4.OriginalTrainerTrash)
                    : sav is SAV3 s3 ? Gen3ChineseText.Decode(s3.Small[..8]) : sav.OT;
                time = $"{sav.PlayedHours}:{sav.PlayedMinutes:D2}";
                if (sav is SAV3 && (_settings.Roms.GetValueOrDefault(path) ?? Gen3Rom.FindSibling(path)) is { } rom)
                    game = Gen3Rom.TitleFromPath(rom);
            }
        }
        catch
        {
            // If the details can't be shown in the list, skip it
        }
        return new
        {
            path,
            name = Path.GetFileNameWithoutExtension(path),
            modified = File.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm"),
            game,
            trainer,
            time,
            emulator,
            recent,
        };
    }

    private object SettingsDto() => new
    {
        spriteRoot = _settings.SpriteRoot,
        spriteDir = _sprites.Root,
        backupFolder = Session.BackupFolder,
        keepBackups = _settings.KeepBackups,
        language = L.Code, // The language actually in use; the UI follows it
    };

    /// <summary>Switch the UI language ("zh" or "en"). The UI then refetches all data.</summary>
    private object SetLanguage(string language)
    {
        _settings.Language = language == "en" ? "en" : "zh";
        _settings.Save();
        Names.SetLanguage(_settings.Language);
        _s?.RefreshSources();
        return SettingsDto();
    }

    private object SetKeepBackups(int count)
    {
        _settings.KeepBackups = Math.Clamp(count, 1, 99);
        _settings.Save();
        Session.KeepBackups = _settings.KeepBackups;
        Session.PruneBackups();
        return SettingsDto();
    }

    private object SetSpriteRoot(string? path)
    {
        if (path is not null && SpriteLocator.Resolve(path) is null)
            throw new ApiError(L.T("这个文件夹里没找到精灵图。请选择 PKHeX 仓库的根目录（里面有 PKHeX.Drawing.PokeSprite 文件夹）。",
                "No sprites found in this folder. Choose the root of the PKHeX repository (the one containing the PKHeX.Drawing.PokeSprite folder)."));
        _settings.SpriteRoot = path;
        _settings.Save();
        _sprites = new SpriteLocator(SpriteLocator.Resolve(path));
        return SettingsDto();
    }

    private object Open(string path)
    {
        var session = Session.TryLoad(path, out var error) ?? throw new ApiError(error);
        AttachRom(session, null);
        _s = session;
        _pristine = SaveUtil.GetSaveFile(path);
        _settings.AddRecent(path);
        try { _settings.Save(); } catch { /* Not being able to remember recent files doesn't matter */ }
        return Info();
    }

    /// <summary>Gen 3 saves: find the matching ROM (picked by hand → same-name .gba → the only .gba in the same folder).</summary>
    private void AttachRom(Session session, string? explicitPath)
    {
        if (session.Sav is not SAV3)
            return;
        var romPath = explicitPath
            ?? (_settings.Roms.TryGetValue(session.FilePath, out var saved) && File.Exists(saved) ? saved : null)
            ?? Gen3Rom.FindSibling(session.FilePath);
        Gen3Rom? rom = null;
        var error = "";
        if (romPath is not null)
            rom = Gen3Rom.TryLoad(romPath, out error);
        if (explicitPath is not null && rom is null)
            throw new ApiError(error);
        session.AttachRom(rom);
    }

    private object SetRom(string path)
    {
        var s = Need();
        if (s.Sav is not SAV3)
            throw new ApiError(L.T("只有 GBA（三代）的存档需要 ROM", "Only GBA (Gen 3) saves need a ROM"));
        AttachRom(s, path);
        _settings.Roms[s.FilePath] = path;
        _settings.Save();
        return Info();
    }

    private static string NeedRomMessage => L.T("这个存档是改版游戏，要先选择对应的 ROM 文件（.gba）才能修改宝可梦",
        "This save is from a ROM hack. Choose its ROM file (.gba) before editing Pokémon.");

    private Session NeedEditable()
    {
        var s = Need();
        if (s.NeedsRom)
            throw new ApiError(NeedRomMessage);
        return s;
    }

    private object Info()
    {
        var s = Need();
        var sav = s.Sav;
        return new
        {
            path = s.FilePath,
            fileName = Path.GetFileName(s.FilePath),
            game = s.Hack?.Rom.Title ?? Names.GameName(sav.Version),
            baseGame = Names.GameName(sav.Version),
            generation = sav.Generation,
            trainer = s.TrainerName,
            rom = s.Hack is { } h ? new { name = h.Rom.Title, path = h.Rom.FilePath } : null,
            needsRom = s.NeedsRom,
            legality = s.Hack is null && !s.NeedsRom,
            tid = sav.TID16,
            sid = sav.SID16,
            boxCount = sav.BoxCount,
            boxSlotCount = sav.BoxSlotCount,
            partyCount = sav.PartyCount,
            currentBox = Math.Clamp(sav.CurrentBox, 0, sav.BoxCount - 1),
            boxNames = Enumerable.Range(0, sav.BoxCount).Select(s.BoxName).ToList(),
            chineseTable = s.UseChineseTable,
            unknownHack = s.HasUnknownHackEncoding,
            chineseUnicode = s.UsesChineseUnicodeNames,
            sprites = _sprites.Root is not null,
            backupFolder = Session.BackupFolder,
        };
    }

    private object Lists()
    {
        Need();
        var src = GameInfo.FilteredSources;
        var ctx = _s!.Sav.Context;
        var natures = Enumerable.Range(0, 25).Select(n => new
        {
            v = n,
            t = Names.S.Natures[n],
            up = n / 5 == n % 5 ? -1 : n / 5,
            down = n / 5 == n % 5 ? -1 : n % 5,
        }).ToList();
        if (_s.Hack is { } h)
        {
            var rom = h.Rom;
            var names = h.Labels;
            // t is the displayed name, a is the other name (Chinese UI: the official translation; English UI: the ROM's Chinese name); search matches both
            return new
            {
                species = rom.AllSpecies().Select(x => new { v = x.Id, t = names.Species(x.Id), a = names.SpeciesAlias(x.Id) }),
                moves = new[] { new { v = 0, t = None, type = -1, a = (string?)null } }
                    .Concat(rom.AllMoves().Select(x => new { v = x.Id, t = names.Move(x.Id), type = x.Type, a = names.MoveAlias(x.Id) })),
                items = new[] { new { v = 0, t = None, a = (string?)null } }
                    .Concat(rom.AllItems().Select(x => new { v = x.Id, t = names.Item(x.Id), a = names.ItemAlias(x.Id) })),
                balls = src.Balls.Where(x => x.Value > 0).Select(x => new { v = x.Value, t = names.Item(x.Value), sprite = _sprites.Ball(x.Value) }),
                natures,
                types = Names.S.Types,
                abilities = rom.AllAbilities().Select(x => new { v = x.Id, t = names.Ability(x.Id), a = names.AbilityAlias(x.Id) }),
            };
        }
        var sav = _s.Sav;
        return new
        {
            abilities = sav.Generation >= 4
                ? Enumerable.Range(1, sav.MaxAbilityID).Where(a => !string.IsNullOrWhiteSpace(Names.Ability(a))).Select(a => new { v = a, t = Names.Ability(a) }).ToList()
                : [],
            species = src.Species.Where(x => x.Value > 0).Select(x => new { v = x.Value, t = x.Text }),
            moves = src.Moves.Select(x => new { v = x.Value, t = x.Text, type = x.Value == 0 ? -1 : MoveInfo.GetType((ushort)x.Value, ctx) }),
            items = src.Items.Select(x => new { v = x.Value, t = x.Text }),
            balls = src.Balls.Where(x => x.Value > 0).Select(x => new { v = x.Value, t = x.Text, sprite = _sprites.Ball(x.Value) }),
            natures,
            types = Names.S.Types,
        };
    }

    private static string None => L.T("(无)", "(none)");

    /// <summary>Description of a slot's position, e.g. "Party 1" or "Box 3 · Slot 5".</summary>
    private static string LocationText(Session s, SlotRef slot) => slot.IsParty
        ? L.T($"队伍 {slot.Index + 1}", $"Party {slot.Index + 1}")
        : L.T($"{s.BoxName(slot.Box)} · 第 {slot.Index + 1} 格", $"{s.BoxName(slot.Box)} · Slot {slot.Index + 1}");

    // ───────────── Party / Boxes ─────────────

    private object Storage(int box)
    {
        var s = Need();
        var sav = s.Sav;
        box = Math.Clamp(box, 0, sav.BoxCount - 1);
        return new
        {
            partyCount = sav.PartyCount,
            party = Enumerable.Range(0, 6).Select(i => Summary(SlotRef.Party(i), i < sav.PartyCount ? sav.GetPartySlotAtIndex(i) : null)).ToList(),
            box,
            boxName = s.BoxName(box),
            slots = Enumerable.Range(0, sav.BoxSlotCount).Select(i => Summary(SlotRef.InBox(box, i), sav.GetBoxSlotAtIndex(box, i))).ToList(),
        };
    }

    private static int[] Types(PKM pk)
    {
        var pi = pk.PersonalInfo;
        return pi.Type1 == pi.Type2 ? [pi.Type1] : [pi.Type1, pi.Type2];
    }

    private string? ItemSprite(int item) =>
        item <= 0 ? null : _sprites.Item(_s?.Sav.Generation == 3 ? ItemConverter.GetItemFuture3((ushort)item) : item);

    private object Summary(SlotRef slot, PKM? pk)
    {
        var s = _s!;
        if (pk is null || !s.HasMon(pk))
            return new { slot = SlotDto(slot), empty = true };
        if (s.Hack is { } h)
            return HackSummary(slot, pk, h);
        if (pk.Species == 0) // A species added by the hack, and there is no ROM yet to recognize it
        {
            return new
            {
                slot = SlotDto(slot),
                empty = false,
                species = 0,
                form = 0,
                name = L.T("未知", "Unknown"),
                nickname = L.T("未知", "Unknown"),
                nicknamed = false,
                level = (int)pk.Stat_Level,
                shiny = false,
                gender = 2,
                egg = false,
                heldItem = 0,
                types = new[] { 0 },
            };
        }
        return new
        {
            slot = SlotDto(slot),
            empty = false,
            species = pk.Species,
            form = pk.Form,
            name = pk.IsEgg ? Names.Egg : Names.Species(pk.Species),
            nickname = _s!.GetNickname(pk),
            nicknamed = pk.IsNicknamed,
            level = pk.CurrentLevel,
            shiny = pk.IsShiny,
            gender = pk.Gender,
            egg = pk.IsEgg,
            heldItem = pk.HeldItem,
            heldItemName = pk.HeldItem == 0 ? null : _s!.ItemName(pk.HeldItem),
            types = Types(pk),
            sprite = _sprites.For(pk),
        };
    }

    private object Detail(SlotRef slot)
    {
        var s = Need();
        if (s.IsEmpty(slot))
            return new { slot = SlotDto(slot), empty = true, boxName = slot.IsParty ? null : s.BoxName(slot.Box) };
        return DetailOf(slot, s.Get(slot));
    }

    private object DetailOf(SlotRef slot, PKM pk)
    {
        var s = Need();
        if (s.Hack is { } hack)
            return HackDetail(slot, pk, hack);
        if (pk.Species == 0)
            return new { slot = SlotDto(slot), empty = true, needsRom = true, boxName = slot.IsParty ? null : s.BoxName(slot.Box) };
        var pi = pk.PersonalInfo;
        var growth = pi.EXPGrowth;
        var level = pk.CurrentLevel;

        var forms = FormConverter.GetFormList(pk.Species, Names.S.Types, Names.S.forms, GameInfo.GenderSymbolUnicode, pk.Context);
        int formCount = Math.Max(forms.Length, pi.FormCount);
        var formNames = Enumerable.Range(0, formCount)
            .Select(i => i < forms.Length && !string.IsNullOrWhiteSpace(forms[i]) ? forms[i] : L.T($"形态 {i}", $"Form {i}"))
            .ToList();

        var abilities = new List<object>();
        if (pk.Format >= 3)
        {
            int count = pk.Format >= 5 ? pi.AbilityCount : Math.Min(2, pi.AbilityCount);
            for (int i = 0; i < count; i++)
            {
                var id = pi.GetAbilityAtIndex(i);
                abilities.Add(new { index = i, name = Names.Ability(id), hidden = i == 2 });
            }
        }

        var moves = Enumerable.Range(0, 4).Select(i =>
        {
            var m = PkmEdit.GetMove(pk, i);
            var ups = PkmEdit.GetPPUps(pk, i);
            return new
            {
                id = (int)m,
                name = m == 0 ? null : Names.Move(m),
                type = m == 0 ? -1 : MoveInfo.GetType(m, pk.Context),
                ppUps = ups,
                pp = PkmEdit.GetPP(pk, i),
                ppMax = m == 0 ? 0 : pk.GetMovePP(m, ups),
            };
        }).ToList();

        string met;
        try { met = pk.GetLocationString(false); }
        catch { met = L.T($"地点 #{pk.MetLocation}", $"Location #{pk.MetLocation}"); }

        var notes = new List<string>();
        if (s.UseChineseTable && pk is PK4)
            notes.Add(L.T("名字按《白金 简体中文版》汉化码表读写", "Names are read and written with the Chinese Platinum fan-translation character table"));
        if (s.HasUnknownHackEncoding)
            notes.Add(L.T("这个汉化版的中文编码不认识，中文昵称会显示成乱码；不改昵称就不会动它",
                "This fan translation uses an unknown Chinese encoding, so Chinese nicknames show as garbled text. They are left untouched unless you change them."));
        if (pk.Format is 3 or 4)
            notes.Add(L.T("三、四代的性格、性别、特性、闪光都由 PID 决定，改其中一项会重算 PID，其余几项保持不变",
                "In Gens 3–4, nature, gender, ability and shininess all come from the PID. Changing one recalculates the PID and keeps the others."));
        bool customAbility = PkmEdit.CanSetAnyAbility(pk) && !PkmEdit.IsSpeciesAbility(pk, pk.Ability);
        if (customAbility)
            notes.Add(L.T("特性改成了这个种类本来没有的，合法性检查不会通过；进化后游戏会按种类重新分配特性",
                "The ability is not one this species can have, so the legality check will fail. Evolving makes the game reassign the ability by species."));

        return new
        {
            slot = SlotDto(slot),
            empty = false,
            summary = Summary(slot, pk),
            location = LocationText(s, slot),
            format = pk.Format,
            species = pk.Species,
            speciesName = Names.Species(pk.Species),
            form = pk.Form,
            forms = formNames,
            nickname = s.GetNickname(pk),
            nicknamed = pk.IsNicknamed,
            level,
            exp = pk.EXP,
            expLevel = Experience.GetEXP(level, growth),
            expNext = level >= 100 ? Experience.GetEXP(100, growth) : Experience.GetEXP((byte)(level + 1), growth),
            expMax = Experience.GetEXP(100, growth),
            nature = pk.Format >= 3 ? (int)pk.Nature : -1,
            abilityIndex = pk.Format >= 3 ? PkmEdit.GetAbilityIndex(pk) : -1,
            abilities,
            abilityName = pk.Format >= 3 ? Names.Ability(pk.Ability) : null,
            abilityId = pk.Format >= 3 ? pk.Ability : 0,
            abilityFree = PkmEdit.CanSetAnyAbility(pk),
            abilityCustom = customAbility,
            heldItem = pk.HeldItem,
            heldItemName = pk.HeldItem == 0 ? null : _s!.ItemName(pk.HeldItem),
            heldItemSprite = ItemSprite(pk.HeldItem),
            gender = pk.Gender,
            dualGender = PkmEdit.IsDualGender(pk),
            shiny = pk.IsShiny,
            ball = pk.Ball,
            ballSprite = _sprites.Ball(pk.Ball),
            friendship = pk.CurrentFriendship,
            egg = pk.IsEgg,
            types = Types(pk),
            ivs = Enumerable.Range(0, 6).Select(i => PkmEdit.GetIV(pk, i)).ToArray(),
            evs = Enumerable.Range(0, 6).Select(i => PkmEdit.GetEV(pk, i)).ToArray(),
            bases = Enumerable.Range(0, 6).Select(i => PkmEdit.GetBase(pi, i)).ToArray(),
            stats = PkmEdit.GetStats(pk),
            maxIV = pk.MaxIV,
            maxEV = pk.MaxEV,
            evTotal = PkmEdit.EVTotal(pk),
            evMax = PkmEdit.MaxEVTotal(pk) == int.MaxValue ? -1 : PkmEdit.MaxEVTotal(pk),
            moves,
            ot = s.GetOT(pk),
            otGender = pk.OriginalTrainerGender,
            tid = pk.TID16,
            sid = pk.SID16,
            mine = pk.ID32 == s.Sav.ID32,
            pid = $"{pk.PID:X8}",
            met,
            metLevel = pk.MetLevel,
            legal = PkmEdit.IsLegal(pk),
            notes,
            canDelete = s.CanDelete(slot),
            sprite = _sprites.For(pk),
        };
    }

    // ───────────── Gen 3 hacks (data from the ROM) ─────────────

    private object HackSummary(SlotRef slot, PKM pk, Gen3Hack h)
    {
        var sp = Gen3Hack.SpeciesOf(pk);
        var (nat, form) = h.Rom.National(sp);
        var gender = h.Gender(pk);
        return new
        {
            slot = SlotDto(slot),
            empty = false,
            species = (int)sp,
            form = 0,
            name = h.SpeciesName(pk),
            nickname = h.Nickname(pk),
            nicknamed = h.IsNicknamed(pk),
            level = (int)h.Level(pk),
            shiny = pk.IsShiny,
            gender = (int)gender,
            egg = pk.IsEgg,
            heldItem = pk.HeldItem,
            heldItemName = pk.HeldItem == 0 ? null : h.Labels.Item(pk.HeldItem),
            types = h.Rom.Types(sp),
            sprite = _sprites.For(nat, form, gender == 1, pk.IsShiny, pk.IsEgg),
        };
    }

    private object HackDetail(SlotRef slot, PKM pk, Gen3Hack h)
    {
        var s = Need();
        var rom = h.Rom;
        var sp = Gen3Hack.SpeciesOf(pk);
        var growth = rom.Growth(sp);
        var level = h.Level(pk);
        var (nat, form) = rom.National(sp);
        var gender = h.Gender(pk);

        var names = h.Labels;
        var abilities = new List<object> { new { index = 0, name = names.Ability(rom.Ability(sp, false)), hidden = false } };
        if (rom.HasSecondAbility(sp))
            abilities.Add(new { index = 1, name = names.Ability(rom.Ability(sp, true)), hidden = false });

        var moves = Enumerable.Range(0, 4).Select(i =>
        {
            var m = PkmEdit.GetMove(pk, i);
            return new
            {
                id = (int)m,
                name = m == 0 ? null : names.Move(m),
                type = m == 0 ? -1 : rom.MoveType(m),
                ppUps = PkmEdit.GetPPUps(pk, i),
                pp = PkmEdit.GetPP(pk, i),
                ppMax = h.MaxPP(pk, i),
            };
        }).ToList();

        string met;
        try { met = pk.GetLocationString(false); }
        catch { met = L.T($"地点 #{pk.MetLocation}", $"Location #{pk.MetLocation}"); }

        var notes = new List<string>
        {
            L.T($"种类、招式、特性、道具都按 ROM「{rom.Title}」里的数据显示，不做合法性检查",
                $"Species, moves, abilities and items follow the data in the ROM “{rom.Title}”. No legality check."),
            L.T("三代的性格、性别、闪光由 PID 决定，改其中一项会重算 PID，其余几项保持不变",
                "In Gen 3, nature, gender and shininess come from the PID. Changing one recalculates the PID and keeps the others."),
            L.T("三代的存档只记录“第几个特性”，所以只能在这个种类自己的特性里选",
                "Gen 3 saves only store which of the species' abilities is used, so you can only pick from this species' own abilities."),
        };

        return new
        {
            slot = SlotDto(slot),
            empty = false,
            summary = HackSummary(slot, pk, h),
            location = LocationText(s, slot),
            format = 3,
            species = (int)sp,
            speciesName = names.Species(sp),
            form = 0,
            forms = new[] { "—" },
            nickname = h.Nickname(pk),
            nicknamed = h.IsNicknamed(pk),
            level = (int)level,
            exp = pk.EXP,
            expLevel = Experience.GetEXP(level, growth),
            expNext = level >= 100 ? Experience.GetEXP(100, growth) : Experience.GetEXP((byte)(level + 1), growth),
            expMax = Experience.GetEXP(100, growth),
            nature = (int)pk.Nature,
            abilityIndex = h.AbilityIndex(pk),
            abilities,
            abilityName = names.Ability(h.AbilityId(pk)),
            abilityId = h.AbilityId(pk),
            abilityFree = true,
            abilityRom = true, // Switching to an ability the species doesn't have means editing the ROM
            abilityCustom = false,
            heldItem = pk.HeldItem,
            heldItemName = pk.HeldItem == 0 ? null : names.Item(pk.HeldItem),
            heldItemSprite = ItemSprite(pk.HeldItem),
            gender = (int)gender,
            dualGender = h.IsDualGender(pk),
            shiny = pk.IsShiny,
            ball = pk.Ball,
            ballSprite = _sprites.Ball(pk.Ball),
            friendship = pk.CurrentFriendship,
            egg = pk.IsEgg,
            types = rom.Types(sp),
            ivs = Enumerable.Range(0, 6).Select(i => PkmEdit.GetIV(pk, i)).ToArray(),
            evs = Enumerable.Range(0, 6).Select(i => PkmEdit.GetEV(pk, i)).ToArray(),
            bases = rom.BaseStats(sp),
            stats = h.Stats(pk),
            maxIV = 31,
            maxEV = 255,
            evTotal = PkmEdit.EVTotal(pk),
            evMax = 510,
            moves,
            ot = h.OT(pk),
            otGender = pk.OriginalTrainerGender,
            tid = pk.TID16,
            sid = pk.SID16,
            mine = pk.ID32 == s.Sav.ID32,
            pid = $"{pk.PID:X8}",
            met,
            metLevel = pk.MetLevel,
            legal = (bool?)null,
            notes,
            canDelete = s.CanDelete(slot),
            sprite = _sprites.For(nat, form, gender == 1, pk.IsShiny, pk.IsEgg),
        };
    }

    private static void HackEdit(Gen3Hack h, Session s, PKM pk, string field, JsonNode? value, int index)
    {
        int V() => ToInt(value) ?? throw new ApiError(L.T("缺少数值", "Missing value"));
        string T() => value is JsonValue v && v.TryGetValue<string>(out var t) ? t : "";
        void NeedIndex(int max)
        {
            if (index < 0 || index >= max)
                throw new ApiError(L.T("index 超出范围", "index is out of range"));
        }
        try
        {
            switch (field)
            {
                case "species":
                    h.ChangeSpecies(pk, (ushort)V());
                    break;
                case "form":
                    break;
                case "nickname":
                    if (!h.TrySetNickname(pk, T(), out var nickError))
                        throw new ApiError(L.T("昵称没改成：", "Could not set the nickname: ") + nickError);
                    break;
                case "resetNickname":
                    h.ResetNickname(pk);
                    break;
                case "level":
                    h.SetLevel(pk, Math.Clamp(V(), 1, 100));
                    break;
                case "exp":
                    pk.EXP = (uint)Math.Clamp(V(), 0, (int)h.ExpFor(pk, 100));
                    break;
                case "nature":
                    h.SetNature(pk, (Nature)Math.Clamp(V(), 0, 24));
                    break;
                case "ability":
                    h.SetAbilityIndex(pk, Math.Clamp(V(), 0, 1));
                    break;
                case "abilityId":
                {
                    int id = V(), sp = Gen3Hack.SpeciesOf(pk);
                    if (id == h.Rom.Ability(sp, false))
                        h.SetAbilityIndex(pk, 0);
                    else if (h.Rom.HasSecondAbility(sp) && id == h.Rom.Ability(sp, true))
                        h.SetAbilityIndex(pk, 1);
                    else
                        throw new ApiError(L.T("这个特性不是这个种类的，要先改 ROM 里的种类数据", "This species does not have that ability. Change the species data in the ROM first."));
                    break;
                }
                case "heldItem":
                    pk.HeldItem = Math.Clamp(V(), 0, h.Rom.ItemCount - 1);
                    break;
                case "gender":
                    h.SetGender(pk, (byte)Math.Clamp(V(), 0, 1));
                    break;
                case "shiny":
                    h.SetShiny(pk, ToBool(value));
                    break;
                case "ball":
                    pk.Ball = (byte)Math.Clamp(V(), 1, 12);
                    break;
                case "friendship":
                    pk.CurrentFriendship = (byte)Math.Clamp(V(), 0, 255);
                    break;
                case "iv":
                    NeedIndex(6);
                    PkmEdit.SetIV(pk, index, Math.Clamp(V(), 0, 31));
                    break;
                case "ev":
                    NeedIndex(6);
                    PkmEdit.SetEV(pk, index, Math.Clamp(V(), 0, 255));
                    break;
                case "move":
                    NeedIndex(4);
                    h.SetMove(pk, index, (ushort)Math.Max(0, V()));
                    break;
                case "ppUps":
                    NeedIndex(4);
                    PkmEdit.SetPPUps(pk, index, Math.Clamp(V(), 0, 3));
                    h.HealPP(pk, index);
                    break;
                case "ot":
                    if (!h.TrySetOT(pk, T(), out var otError))
                        throw new ApiError(L.T("训练家名字没改成：", "Could not set the trainer name: ") + otError);
                    break;
                case "otGender":
                    pk.OriginalTrainerGender = (byte)Math.Clamp(V(), 0, 1);
                    break;
                case "tid":
                    pk.TID16 = (ushort)Math.Clamp(V(), 0, 65535);
                    break;
                case "sid":
                    pk.SID16 = (ushort)Math.Clamp(V(), 0, 65535);
                    break;
                case "makeMine":
                    h.SetOwnerToSave(pk);
                    break;
                case "maxIVs":
                    PkmEdit.MaxIVs(pk);
                    break;
                case "randomIVs":
                    pk.SetRandomIVs();
                    break;
                case "clearEVs":
                    PkmEdit.ClearEVs(pk);
                    break;
                case "suggestMoves":
                    if (!h.SetLevelUpMoves(pk))
                        throw new ApiError(L.T("这个 ROM 里没找到升级招式表", "No level-up move table was found in this ROM"));
                    break;
                case "maxPPUps":
                    h.SetMaxPPUps(pk);
                    break;
                case "healPP":
                    h.HealPP(pk);
                    break;
                case "perfect":
                    PkmEdit.MaxIVs(pk);
                    h.SetLevel(pk, 100);
                    h.SetMaxPPUps(pk);
                    if (!pk.IsEgg)
                        pk.CurrentFriendship = 255;
                    break;
                default:
                    throw new ApiError(L.T($"不支持修改 {field}", $"Cannot edit {field}"));
            }
        }
        catch (InvalidOperationException ex)
        {
            throw new ApiError(ex.Message);
        }
    }

    /// <summary>Dev only: the backend is stale once `just sidecar` builds a new one (the current link points elsewhere).</summary>
    private static object DevStatus()
    {
        var env = Environment.GetEnvironmentVariable("PKHEX_SIDECAR");
        if (string.IsNullOrEmpty(env))
            return new { outdated = false };
        var dir = Path.GetDirectoryName(Path.GetFullPath(env))!;
        var latest = Directory.ResolveLinkTarget(dir, true)?.FullName ?? dir;
        var mine = AppContext.BaseDirectory;
        return new { outdated = Path.TrimEndingDirectorySeparator(latest) != Path.TrimEndingDirectorySeparator(mine) };
    }

    /// <summary>Before editing the ROM: it can't be edited while an emulator has this game open.</summary>
    private static void NeedRomClosed(Session s, Gen3Hack h)
    {
        var rom = DeSmuMEMonitor.Check(h.Rom.FilePath, 300);
        var sav = DeSmuMEMonitor.Check(s.FilePath, 300);
        // After mGBA closes the game (Shutdown) it releases the save, but the ROM stays mapped in memory (txt in lsof),
        // and CPU is near 0. So merely holding the ROM doesn't count; it must hold the ROM and be running
        if (sav.IsPlayingThisSave || rom.Running && rom.HoldsThisSave && rom.Busy)
        {
            var emu = sav.IsPlayingThisSave ? sav.Name : rom.Name;
            throw new ApiError(L.T($"{emu} 正开着这个游戏。先在模拟器里关闭游戏，再改 ROM。", $"{emu} is running this game. Close the game in the emulator before changing the ROM."));
        }
    }

    /// <summary>Gen 3 hacks: abilities changed in the ROM (compared with the original backup).</summary>
    private object RomEdits()
    {
        var s = Need();
        if (s.Hack is not { } h)
            return new { edits = Array.Empty<object>() };
        var rom = h.Rom;
        var mons = s.AllWithSlots().Select(x => x.Pk).ToList();
        var backup = rom.OriginalBackupPath(Session.BackupFolder);
        return new
        {
            rom = rom.FilePath,
            backup = File.Exists(backup) ? backup : null,
            edits = rom.AbilityEdits(Session.BackupFolder).Select(e => new
            {
                species = e.Species,
                speciesName = h.Labels.Species(e.Species),
                slot = e.Slot,
                fromName = e.From == 0 ? L.T("（没有）", "(none)") : h.Labels.Ability(e.From),
                toName = e.To == 0 ? L.T("（没有）", "(none)") : h.Labels.Ability(e.To),
                // The ones the save is currently using
                inUse = mons.Count(pk => Gen3Hack.SpeciesOf(pk) == e.Species && h.AbilityIndex(pk) == e.Slot - 1),
            }),
        };
    }

    /// <summary>
    /// Reverts a ROM ability edit. If the species is left with only one ability after reverting the second,
    /// saves using the second ability must go back to the first (otherwise the game shows no ability); the save needs saving.
    /// </summary>
    private object RevertRomEdit(int species, int slot)
    {
        var s = NeedEditable();
        var h = s.Hack ?? throw new ApiError(L.T("只有三代改版游戏才会改 ROM", "Only Gen 3 ROM hacks have ROM edits"));
        NeedRomClosed(s, h);
        try { h.Rom.RevertAbility(species, slot, Session.BackupFolder); }
        catch (InvalidOperationException ex) { throw new ApiError(ex.Message); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new ApiError(L.T("改 ROM 失败：", "Could not change the ROM: ") + ex.Message); }
        int fixedCount = 0;
        if (slot == 2 && !h.Rom.HasSecondAbility(species))
        {
            foreach (var (at, pk) in s.AllWithSlots().ToList())
            {
                if (Gen3Hack.SpeciesOf(pk) != species || pk is not PK3 { AbilityBit: true } p3)
                    continue;
                p3.AbilityBit = false;
                p3.RefreshChecksum();
                s.Set(at, p3);
                fixedCount++;
            }
        }
        return new { fixedCount };
    }

    /// <summary>Gen 3 hacks: change this species' second ability in the ROM to ability, then make this Pokémon use the second ability.</summary>
    private object PatchRomAbility(SlotRef slot, int ability)
    {
        var s = NeedEditable();
        var h = s.Hack ?? throw new ApiError(L.T("只有三代改版游戏才需要改 ROM", "Only Gen 3 ROM hacks need ROM edits"));
        if (s.IsEmpty(slot))
            throw new ApiError(L.T("这个位置是空的", "This slot is empty"));
        NeedRomClosed(s, h);
        var pk = s.Get(slot);
        var sp = Gen3Hack.SpeciesOf(pk);
        string? backup = null;
        if (ability == h.Rom.Ability(sp, false))
        {
            h.SetAbilityIndex(pk, 0);
        }
        else
        {
            if (!(h.Rom.HasSecondAbility(sp) && ability == h.Rom.Ability(sp, true)))
            {
                try { backup = h.Rom.PatchSecondAbility(sp, ability, Session.BackupFolder); }
                catch (InvalidOperationException ex) { throw new ApiError(ex.Message); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new ApiError(L.T("改 ROM 失败：", "Could not change the ROM: ") + ex.Message); }
            }
            h.SetAbilityIndex(pk, 1);
        }
        pk.RefreshChecksum();
        slot = s.Set(slot, pk);
        return new { detail = DetailOf(slot, pk), backup };
    }

    // ───────────── Editing ─────────────

    private object Edit(SlotRef slot, string field, JsonNode? value, int index)
    {
        var s = NeedEditable();
        if (s.IsEmpty(slot))
            throw new ApiError(L.T("这个位置是空的", "This slot is empty"));
        var pk = s.Get(slot);
        if (s.Hack is { } hack)
        {
            HackEdit(hack, s, pk, field, value, index);
            pk.RefreshChecksum();
            slot = s.Set(slot, pk);
            return DetailOf(slot, pk);
        }
        int V() => ToInt(value) ?? throw new ApiError(L.T("缺少数值", "Missing value"));
        string T() => value is JsonValue v && v.TryGetValue<string>(out var t) ? t : "";
        void NeedIndex(int max)
        {
            if (index < 0 || index >= max)
                throw new ApiError(L.T("index 超出范围", "index is out of range"));
        }

        switch (field)
        {
            case "species":
                PkmEdit.ChangeSpecies(pk, (ushort)V(), s);
                break;
            case "form":
                pk.Form = (byte)Math.Max(0, V());
                break;
            case "nickname":
                if (!s.TrySetNickname(pk, T(), out var nickError))
                    throw new ApiError(L.T("昵称没改成：", "Could not set the nickname: ") + nickError);
                break;
            case "resetNickname":
                s.ResetNickname(pk);
                break;
            case "level":
                pk.CurrentLevel = (byte)Math.Clamp(V(), 1, 100);
                break;
            case "exp":
                pk.EXP = (uint)Math.Clamp(V(), 0, (int)Experience.GetEXP(100, pk.PersonalInfo.EXPGrowth));
                break;
            case "nature":
                PkmEdit.SetNature(pk, (Nature)Math.Clamp(V(), 0, 24));
                break;
            case "ability":
                PkmEdit.SetAbilityIndex(pk, Math.Clamp(V(), 0, 2));
                break;
            case "abilityId":
            {
                var id = V();
                if (id < 1 || id > s.Sav.MaxAbilityID)
                    throw new ApiError(L.T("没有这个特性", "No such ability"));
                try { PkmEdit.SetAbilityId(pk, id); }
                catch (InvalidOperationException ex) { throw new ApiError(ex.Message); }
                break;
            }
            case "heldItem":
                pk.HeldItem = Math.Max(0, V());
                break;
            case "gender":
                PkmEdit.SetGender(pk, (byte)Math.Clamp(V(), 0, 1));
                break;
            case "shiny":
                PkmEdit.SetShiny(pk, ToBool(value));
                break;
            case "ball":
                pk.Ball = (byte)Math.Max(1, V());
                break;
            case "friendship":
                pk.CurrentFriendship = (byte)Math.Clamp(V(), 0, 255);
                break;
            case "iv":
                NeedIndex(6);
                PkmEdit.SetIV(pk, index, Math.Clamp(V(), 0, pk.MaxIV));
                break;
            case "ev":
                NeedIndex(6);
                PkmEdit.SetEV(pk, index, Math.Clamp(V(), 0, pk.MaxEV));
                break;
            case "move":
                NeedIndex(4);
                PkmEdit.SetMove(pk, index, (ushort)Math.Max(0, V()));
                break;
            case "ppUps":
                NeedIndex(4);
                PkmEdit.SetPPUps(pk, index, Math.Clamp(V(), 0, 3));
                pk.HealPPIndex(index);
                break;
            case "ot":
                if (!s.TrySetOT(pk, T(), out var otError))
                    throw new ApiError(L.T("训练家名字没改成：", "Could not set the trainer name: ") + otError);
                break;
            case "otGender":
                pk.OriginalTrainerGender = (byte)Math.Clamp(V(), 0, 1);
                break;
            case "tid":
                pk.TID16 = (ushort)Math.Clamp(V(), 0, 65535);
                break;
            case "sid":
                pk.SID16 = (ushort)Math.Clamp(V(), 0, 65535);
                break;
            case "makeMine":
                s.SetOwnerToSave(pk);
                break;
            case "maxIVs":
                PkmEdit.MaxIVs(pk);
                break;
            case "randomIVs":
                pk.SetRandomIVs();
                break;
            case "clearEVs":
                PkmEdit.ClearEVs(pk);
                break;
            case "suggestMoves":
                PkmEdit.SetSuggestedMoves(pk);
                break;
            case "maxPPUps":
                pk.SetMaximumPPUps();
                break;
            case "healPP":
                pk.HealPP();
                break;
            case "perfect": // One click: perfect IVs, max level, full PP Ups, max friendship
                PkmEdit.MaxIVs(pk);
                pk.CurrentLevel = 100;
                pk.SetMaximumPPUps();
                pk.HealPP();
                if (!pk.IsEgg)
                    pk.CurrentFriendship = 255;
                break;
            default:
                throw new ApiError(L.T($"不支持修改 {field}", $"Cannot edit {field}"));
        }

        pk.RefreshChecksum();
        slot = s.Set(slot, pk);
        return DetailOf(slot, pk);
    }

    private object Legality(SlotRef slot, bool verbose)
    {
        var s = Need();
        if (s.IsEmpty(slot))
            throw new ApiError(L.T("这个位置是空的", "This slot is empty"));
        if (s.Hack is not null || s.NeedsRom)
            return new { legal = (bool?)null, report = L.T("改版游戏的种类、招式和原版不一样，不做合法性检查。", "ROM hacks change species and moves, so there is no legality check.") };
        var pk = s.Get(slot);
        return new { legal = PkmEdit.IsLegal(pk), report = PkmEdit.LegalityReport(pk, verbose) };
    }

    private object Create(SlotRef slot, int species, int level)
    {
        var s = NeedEditable();
        if (species <= 0)
            throw new ApiError(L.T("先选一个种类", "Choose a species first"));
        if (!s.IsEmpty(slot))
            throw new ApiError(L.T("这个位置已经有宝可梦了", "This slot already has a Pokémon"));
        var pk = s.CreatePokemon((ushort)species, (byte)Math.Clamp(level, 1, 100));
        slot = s.Set(slot, pk);
        return DetailOf(slot, pk);
    }

    private object Delete(SlotRef slot)
    {
        var s = NeedEditable();
        if (s.IsEmpty(slot))
            throw new ApiError(L.T("这个位置已经是空的", "This slot is already empty"));
        if (!s.CanDelete(slot))
            throw new ApiError(L.T("队伍里至少要留一只宝可梦", "The party must keep at least one Pokémon"));
        s.Delete(slot);
        var next = slot.IsParty ? SlotRef.Party(Math.Min(slot.Index, s.Sav.PartyCount - 1)) : slot;
        return new { select = SlotDto(next) };
    }

    private object Revert(SlotRef slot)
    {
        var s = NeedEditable();
        var pristine = _pristine ?? throw new ApiError(L.T("没有原始存档可以对照", "There is no original save to compare with"));
        PKM? original = slot.IsParty
            ? slot.Index < pristine.PartyCount ? pristine.GetPartySlotAtIndex(slot.Index) : null
            : pristine.GetBoxSlotAtIndex(slot.Box, slot.Index);
        if (original is null || !s.HasMon(original))
        {
            if (s.IsEmpty(slot))
                return Detail(slot);
            if (!s.CanDelete(slot))
                throw new ApiError(L.T("这个位置原来是空的，但队伍里至少要留一只宝可梦", "This slot was empty originally, but the party must keep at least one Pokémon"));
            s.Delete(slot);
            return Detail(slot.IsParty ? SlotRef.Party(Math.Min(slot.Index, s.Sav.PartyCount)) : slot);
        }
        slot = s.Set(slot, original);
        return DetailOf(slot, original);
    }

    private object Move(SlotRef from, SlotRef to)
    {
        var s = NeedEditable();
        var result = s.Move(from, to);
        return new { select = SlotDto(result) };
    }

    private object Copy(SlotRef slot)
    {
        var s = Need();
        if (s.IsEmpty(slot))
            throw new ApiError(L.T("这个位置是空的", "This slot is empty"));
        _clipboard = s.Get(slot).Clone();
        return new { name = s.SpeciesName(_clipboard) };
    }

    private object Paste(SlotRef slot)
    {
        var s = NeedEditable();
        var pk = _clipboard?.Clone() ?? throw new ApiError(L.T("还没有复制宝可梦", "No Pokémon has been copied yet"));
        return Place(s, slot, pk);
    }

    private object Place(Session s, SlotRef slot, PKM incoming)
    {
        var pk = incoming;
        if (incoming.GetType() != s.Sav.PKMType)
        {
            pk = EntityConverter.ConvertToType(incoming, s.Sav.PKMType, out var result)
                ?? throw new ApiError(L.T($"这只宝可梦不能放进这个存档（{result}）", $"This Pokémon cannot go into this save ({result})"));
        }
        slot = s.Set(slot, pk);
        return DetailOf(slot, pk);
    }

    private object Export(SlotRef slot, string path)
    {
        var s = Need();
        if (s.IsEmpty(slot))
            throw new ApiError(L.T("这个位置是空的", "This slot is empty"));
        var pk = s.Get(slot);
        var buffer = new byte[pk.SIZE_PARTY];
        pk.WriteDecryptedDataParty(buffer);
        File.WriteAllBytes(path, buffer);
        return new { path };
    }

    private object Import(SlotRef slot, string path)
    {
        var s = NeedEditable();
        var data = File.ReadAllBytes(path);
        var pk = EntityFormat.GetFromBytes(data, s.Sav.Context) ?? throw new ApiError(L.T("这个文件不是宝可梦数据", "This file is not Pokémon data"));
        return Place(s, slot, pk);
    }

    // ───────────── Bag ─────────────

    private object Bag() => Need().Bag.Pouches.Select(PouchDto).ToList();

    private object PouchDto(InventoryPouch pouch)
    {
        var s = Need();
        var allowed = pouch.GetAllItems().ToArray();
        return new
        {
            type = (int)pouch.Type,
            name = Names.PouchName(pouch.Type),
            capacity = pouch.Items.Length,
            maxCount = pouch.MaxCount,
            items = pouch.Items
                .Where(it => it.Index != 0)
                .Select(it => new
                {
                    id = it.Index,
                    name = s.ItemName(it.Index),
                    count = it.Count,
                    max = s.Bag.GetMaxCount(pouch.Type, it.Index),
                    sprite = ItemSprite(it.Index),
                })
                .ToList(),
            allowed,
        };
    }

    private InventoryPouch FindPouch(int type) =>
        Need().Bag.Pouches.FirstOrDefault(p => (int)p.Type == type) ?? throw new ApiError(L.T("没有这个口袋", "No such pocket"));

    private object SetPouch(int type, JsonArray items)
    {
        var s = Need();
        var pouch = FindPouch(type);
        var list = items.OfType<JsonObject>()
            .Select(o => (ToInt(o["id"]) ?? 0, ToInt(o["count"]) ?? 0))
            .ToList();
        var warning = s.SetPouch(pouch, list);
        return new { pouch = PouchDto(pouch), warning };
    }

    private object PouchAction(int type, string action, int count)
    {
        var s = Need();
        var pouch = FindPouch(type);
        if (count <= 0)
            count = pouch.MaxCount;
        switch (action)
        {
            case "giveAll":
                pouch.GiveAllItems(s.Bag, count);
                break;
            case "setAll":
                pouch.ModifyAllCount(s.Bag, count);
                break;
            case "sort":
                pouch.SortByName(s.Hack?.Labels.ItemArray() ?? Names.S.itemlist);
                break;
            case "clear":
                pouch.RemoveAll();
                break;
            default:
                throw new ApiError(L.T($"不支持的操作 {action}", $"Unsupported action {action}"));
        }
        s.CommitBag();
        return new { pouch = PouchDto(pouch), warning = (string?)null };
    }

    // ───────────── Trainer ─────────────

    private object Trainer()
    {
        var s = Need();
        var sav = s.Sav;
        int? coins = sav is SAV4 s4 ? (int)s4.Coin : null;
        int? bp = sav switch
        {
            SAV4 s4b => s4b.BP,
            SAV5 s5 => s5.BattleSubway.BP,
            _ => null,
        };
        return new
        {
            game = Names.GameName(sav.Version),
            name = s.TrainerName,
            canRename = !s.HasUnknownHackEncoding && !s.NeedsRom,
            maxNameLength = sav.MaxStringLengthTrainer,
            gender = sav.Gender,
            tid = sav.TID16,
            sid = sav.SID16,
            money = (long)sav.Money,
            maxMoney = sav.MaxMoney,
            coins,
            maxCoins = sav.MaxCoins,
            bp,
            maxBp = 9999,
            hours = sav.PlayedHours,
            minutes = sav.PlayedMinutes,
            seconds = sav.PlayedSeconds,
        };
    }

    private object SetTrainer(string field, JsonNode? value)
    {
        var s = Need();
        var sav = s.Sav;
        int V() => ToInt(value) ?? throw new ApiError(L.T("缺少数值", "Missing value"));
        switch (field)
        {
            case "name":
            {
                var text = value is JsonValue v && v.TryGetValue<string>(out var t) ? t : "";
                if (s.HasUnknownHackEncoding || s.NeedsRom)
                    throw new ApiError(L.T("这个汉化版的中文编码不认识，名字不能改", "This fan translation uses an unknown Chinese encoding, so the name cannot be changed"));
                if (s.Hack is { } h)
                {
                    if (!h.TrySetTrainerName(text, out var err))
                        throw new ApiError(L.T("名字没改成：", "Could not set the name: ") + err);
                }
                else if (s.UseChineseTable && sav is SAV4 s4)
                {
                    if (!Gen4ChineseCodec.TrySetString(s4.OriginalTrainerTrash, text, sav.MaxStringLengthTrainer, sav.Language, out var err))
                        throw new ApiError(L.T("名字没改成：", "Could not set the name: ") + err);
                }
                else
                {
                    if (text.Length > sav.MaxStringLengthTrainer)
                        throw new ApiError(L.T($"名字太长（最多 {sav.MaxStringLengthTrainer} 个字）", $"The name is too long (max {sav.MaxStringLengthTrainer} characters)"));
                    sav.OT = text;
                }
                break;
            }
            case "money":
                sav.Money = (uint)Math.Clamp(V(), 0, sav.MaxMoney);
                break;
            case "coins" when sav is SAV4 s4c:
                s4c.Coin = (uint)Math.Clamp(V(), 0, sav.MaxCoins);
                break;
            case "bp" when sav is SAV4 s4b:
                s4b.BP = Math.Clamp(V(), 0, 9999);
                break;
            case "bp" when sav is SAV5 s5:
                s5.BattleSubway.BP = Math.Clamp(V(), 0, 9999);
                break;
            case "hours":
                sav.PlayedHours = Math.Clamp(V(), 0, 999);
                break;
            case "minutes":
                sav.PlayedMinutes = Math.Clamp(V(), 0, 59);
                break;
            case "seconds":
                sav.PlayedSeconds = Math.Clamp(V(), 0, 59);
                break;
            default:
                throw new ApiError(L.T($"不支持修改 {field}", $"Cannot edit {field}"));
        }
        s.MarkDirty();
        return Trainer();
    }

    // ───────────── Save / Emulator ─────────────

    private object Save(string? path, bool force)
    {
        var s = Need();
        var target = path ?? s.FilePath;
        var emu = path is null ? DeSmuMEMonitor.Check(target) : EmulatorStatus.None;
        if (emu.IsPlayingThisSave && !force)
        {
            return new
            {
                status = "confirm",
                message = emu.Name == "mGBA"
                    ? L.T("mGBA 正在用这个存档运行游戏。现在保存的话，游戏下次存档会把这次修改覆盖掉。请先在 mGBA 里关闭游戏（或退出 mGBA）再保存；改完重新打开游戏时，从游戏里的存档继续，不要读即时存档。",
                        "mGBA is running a game with this save. If you save now, the game's next save will overwrite these changes. Close the game in mGBA (or quit mGBA) first. When you reopen the game, continue from the in-game save, not a save state.")
                    : L.T("DeSmuME 正在用这个存档运行游戏。现在保存的话，游戏下次存档会把这次修改覆盖掉。请先在 DeSmuME 里卸载 ROM（或退出模拟器）再保存。",
                        "DeSmuME is running a game with this save. If you save now, the game's next save will overwrite these changes. Unload the ROM in DeSmuME (or quit the emulator) first."),
            };
        }
        var backup = s.Save(target);
        _pristine = SaveUtil.GetSaveFile(target);
        return new
        {
            status = "saved",
            path = target,
            backup,
            reloadHint = emu.Running && emu.HoldsThisSave,
        };
    }

    private object EmulatorStatusDto()
    {
        var path = _s?.FilePath;
        var st = DeSmuMEMonitor.Check(path);
        return new
        {
            name = st.Name,
            running = st.Running,
            holdsThisSave = st.HoldsThisSave,
            busy = st.Busy,
            playingThisSave = path is not null && st.IsPlayingThisSave,
        };
    }
}
