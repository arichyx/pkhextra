using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using PKHeX.Core;
using PKHeXMac.Core;

namespace PKHeXMac.Sidecar;

/// <summary>给用户看的错误（中文）。</summary>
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
    private SaveFile? _pristine; // 最近一次打开/保存时的样子，用于“撤销修改”
    private PKM? _clipboard;
    private readonly Settings _settings = Settings.Load();
    private SpriteLocator _sprites;

    public Api()
    {
        _sprites = new SpriteLocator(SpriteLocator.Resolve(_settings.SpriteRoot));
        Session.KeepBackups = _settings.KeepBackups;
        try { Session.PruneBackups(); }
        catch (IOException) { }
    }

    public bool Dirty => _s?.Dirty ?? false;

    /// <summary>不碰存档的慢操作，并发执行。</summary>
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
        _ => throw new ApiError($"未知的请求：{method}"),
    };

    // ───────────── 参数解析 ─────────────

    private Session Need() => _s ?? throw new ApiError("还没有打开存档");

    private static string Str(JsonObject p, string key) =>
        StrOrNull(p, key) ?? throw new ApiError($"缺少参数 {key}");

    private static string? StrOrNull(JsonObject p, string key) =>
        p[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static int Int(JsonObject p, string key) =>
        ToInt(p[key]) ?? throw new ApiError($"缺少参数 {key}");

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
            throw new ApiError("缺少位置参数");
        var index = ToInt(o["index"]) ?? throw new ApiError("缺少位置参数 index");
        return ToBool(o["party"]) ? SlotRef.Party(index) : SlotRef.InBox(ToInt(o["box"]) ?? 0, index);
    }

    private static object SlotDto(SlotRef s) => new { party = s.IsParty, box = s.Box, index = s.Index };

    // ───────────── 存档 ─────────────

    /// <summary>首页的存档列表：最近打开的在前，然后是 DeSmuME、mGBA 里的存档（按修改时间）。</summary>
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
            // 列表里显示不出详情就算了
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
    };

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
            throw new ApiError("这个文件夹里没找到精灵图。请选择 PKHeX 仓库的根目录（里面有 PKHeX.Drawing.PokeSprite 文件夹）。");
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
        try { _settings.Save(); } catch { /* 记不住最近文件也没关系 */ }
        return Info();
    }

    /// <summary>三代存档：找对应的 ROM（手动选过的 → 同名 .gba → 同目录唯一的 .gba）。</summary>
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
            throw new ApiError("只有 GBA（三代）的存档需要 ROM");
        AttachRom(s, path);
        _settings.Roms[s.FilePath] = path;
        _settings.Save();
        return Info();
    }

    private const string NeedRomMessage = "这个存档是改版游戏，要先选择对应的 ROM 文件（.gba）才能修改宝可梦";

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
            // 改版用的是老的民间译名，a 是官方译名，搜索时两个都能搜到
            // 先查这个改版的对照表（src/Resources/hacks，按编号写死、用数据核对过）；表里没有或名字对不上的才按下面的规则猜。
            var map = HackMap.For(rom);
            // 改版的招式：
            // 1. 民间译名对照表优先（属性要对得上）。有的民间译名正好是另一个招式的官方译名，比如改版的“报复”是以牙还牙
            // 2. 名字本来就是官方译名的不要别名
            // 3. 原版编号只有效果和属性都还是原版的时候才借原版的名字（改版把有些编号换成了别的招式）
            string? MoveAlias(int id, string name, int type) =>
                map?.Move(id, name) is { } official ? Alias(official, name)
                : FanNames.Move(name) is var m and > 0 && MoveInfo.GetType((ushort)m, EntityContext.Gen5) == type ? Alias(Names.Move(m), name)
                : Names.MoveId(name) > 0 ? null
                : rom.IsVanillaMove(id) ? Alias(Names.Move(id), name)
                : null;
            static string? Alias(string official, string name) =>
                string.IsNullOrWhiteSpace(official) || official == name || official.Contains('#') || official.Trim().All(c => c is '?' or '？' or '-') ? null : official;
            return new
            {
                species = rom.AllSpecies().Select(x => new
                {
                    v = x.Id,
                    t = x.Name,
                    a = rom.National(x.Id).Species is var n and > 0 ? Alias(Names.Species(n), x.Name) : null,
                }),
                moves = new[] { new { v = 0, t = "(无)", type = -1, a = (string?)null } }
                    .Concat(rom.AllMoves().Select(x => new { v = x.Id, t = x.Name, type = x.Type, a = MoveAlias(x.Id, x.Name, x.Type) })),
                items = new[] { new { v = 0, t = "(无)", a = (string?)null } }
                    .Concat(rom.AllItems().Select(x => new { v = x.Id, t = x.Name, a = Alias(map?.Item(x.Id, x.Name) ?? Names.Item3(x.Id), x.Name) })),
                balls = src.Balls.Where(x => x.Value > 0).Select(x => new { v = x.Value, t = rom.ItemName(x.Value), sprite = _sprites.Ball(x.Value) }),
                natures,
                types = Names.S.Types,
                abilities = rom.AllAbilities().Select(x => new
                {
                    v = x.Id,
                    t = x.Name,
                    a = map?.Ability(x.Id, x.Name) is { } official ? Alias(official, x.Name)
                        : Names.AbilityId(x.Name) > 0 ? null
                        : FanNames.Ability(x.Name) is var n and > 0 ? Alias(Names.Ability(n), x.Name)
                        : x.Id <= 75 ? Alias(Names.Ability(x.Id), x.Name) : null,
                }),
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

    // ───────────── 队伍 / 盒子 ─────────────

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
        if (pk.Species == 0) // 改版游戏新加的种类，还没有 ROM 认不出来
        {
            return new
            {
                slot = SlotDto(slot),
                empty = false,
                species = 0,
                form = 0,
                name = "未知",
                nickname = "未知",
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
            name = pk.IsEgg ? "蛋" : Names.Species(pk.Species),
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
            .Select(i => i < forms.Length && !string.IsNullOrWhiteSpace(forms[i]) ? forms[i] : $"形态 {i}")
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
        catch { met = $"地点 #{pk.MetLocation}"; }

        var notes = new List<string>();
        if (s.UseChineseTable && pk is PK4)
            notes.Add("名字按《白金 简体中文版》汉化码表读写");
        if (s.HasUnknownHackEncoding)
            notes.Add("这个汉化版的中文编码不认识，中文昵称会显示成乱码；不改昵称就不会动它");
        if (pk.Format is 3 or 4)
            notes.Add("三、四代的性格、性别、特性、闪光都由 PID 决定，改其中一项会重算 PID，其余几项保持不变");
        bool customAbility = PkmEdit.CanSetAnyAbility(pk) && !PkmEdit.IsSpeciesAbility(pk, pk.Ability);
        if (customAbility)
            notes.Add("特性改成了这个种类本来没有的，合法性检查不会通过；进化后游戏会按种类重新分配特性");

        return new
        {
            slot = SlotDto(slot),
            empty = false,
            summary = Summary(slot, pk),
            location = slot.IsParty ? $"队伍 {slot.Index + 1}" : $"{s.BoxName(slot.Box)} · 第 {slot.Index + 1} 格",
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

    // ───────────── 三代改版（数据来自 ROM） ─────────────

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
            heldItemName = pk.HeldItem == 0 ? null : h.Rom.ItemName(pk.HeldItem),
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

        var abilities = new List<object> { new { index = 0, name = rom.AbilityName(rom.Ability(sp, false)), hidden = false } };
        if (rom.HasSecondAbility(sp))
            abilities.Add(new { index = 1, name = rom.AbilityName(rom.Ability(sp, true)), hidden = false });

        var moves = Enumerable.Range(0, 4).Select(i =>
        {
            var m = PkmEdit.GetMove(pk, i);
            return new
            {
                id = (int)m,
                name = m == 0 ? null : rom.MoveName(m),
                type = m == 0 ? -1 : rom.MoveType(m),
                ppUps = PkmEdit.GetPPUps(pk, i),
                pp = PkmEdit.GetPP(pk, i),
                ppMax = h.MaxPP(pk, i),
            };
        }).ToList();

        string met;
        try { met = pk.GetLocationString(false); }
        catch { met = $"地点 #{pk.MetLocation}"; }

        var notes = new List<string>
        {
            $"种类、招式、特性、道具都按 ROM「{rom.Title}」里的数据显示，不做合法性检查",
            "三代的性格、性别、闪光由 PID 决定，改其中一项会重算 PID，其余几项保持不变",
            "三代的存档只记录“第几个特性”，所以只能在这个种类自己的特性里选",
        };

        return new
        {
            slot = SlotDto(slot),
            empty = false,
            summary = HackSummary(slot, pk, h),
            location = slot.IsParty ? $"队伍 {slot.Index + 1}" : $"{s.BoxName(slot.Box)} · 第 {slot.Index + 1} 格",
            format = 3,
            species = (int)sp,
            speciesName = rom.SpeciesName(sp),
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
            abilityName = rom.AbilityName(h.AbilityId(pk)),
            abilityId = h.AbilityId(pk),
            abilityFree = true,
            abilityRom = true, // 换成本种类没有的特性要改 ROM
            abilityCustom = false,
            heldItem = pk.HeldItem,
            heldItemName = pk.HeldItem == 0 ? null : rom.ItemName(pk.HeldItem),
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
        int V() => ToInt(value) ?? throw new ApiError("缺少数值");
        string T() => value is JsonValue v && v.TryGetValue<string>(out var t) ? t : "";
        void NeedIndex(int max)
        {
            if (index < 0 || index >= max)
                throw new ApiError("index 超出范围");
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
                        throw new ApiError("昵称没改成：" + nickError);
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
                        throw new ApiError("这个特性不是这个种类的，要先改 ROM 里的种类数据");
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
                        throw new ApiError("训练家名字没改成：" + otError);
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
                        throw new ApiError("这个 ROM 里没找到升级招式表");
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
                    throw new ApiError($"不支持修改 {field}");
            }
        }
        catch (InvalidOperationException ex)
        {
            throw new ApiError(ex.Message);
        }
    }

    /// <summary>开发时：dev.sh 编译了新版后台（current 链接指向了别的目录），这个进程就过期了。</summary>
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

    /// <summary>改 ROM 前：模拟器开着这个游戏就不能改。</summary>
    private static void NeedRomClosed(Session s, Gen3Hack h)
    {
        var rom = DeSmuMEMonitor.Check(h.Rom.FilePath, 300);
        var sav = DeSmuMEMonitor.Check(s.FilePath, 300);
        // mGBA 关掉游戏（Shutdown）后会放开存档，但 ROM 还映射在内存里（lsof 里是 txt），
        // 这时 CPU 接近 0。所以光“拿着 ROM”不算，要拿着 ROM 并且在跑才算
        if (sav.IsPlayingThisSave || rom.Running && rom.HoldsThisSave && rom.Busy)
            throw new ApiError($"{(sav.IsPlayingThisSave ? sav.Name : rom.Name)} 正开着这个游戏。先在模拟器里关闭游戏，再改 ROM。");
    }

    /// <summary>三代改版：ROM 里改过的特性（和原版备份比）。</summary>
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
                speciesName = rom.SpeciesName(e.Species),
                slot = e.Slot,
                fromName = e.From == 0 ? "（没有）" : rom.AbilityName(e.From),
                toName = e.To == 0 ? "（没有）" : rom.AbilityName(e.To),
                // 存档里正在用这个特性的
                inUse = mons.Count(pk => Gen3Hack.SpeciesOf(pk) == e.Species && h.AbilityIndex(pk) == e.Slot - 1),
            }),
        };
    }

    /// <summary>
    /// 撤回一个 ROM 特性修改。第二特性撤回后这个种类如果只剩一个特性，
    /// 存档里用第二特性的要改回第一特性（不然游戏里会变成没有特性），需要保存存档。
    /// </summary>
    private object RevertRomEdit(int species, int slot)
    {
        var s = NeedEditable();
        var h = s.Hack ?? throw new ApiError("只有三代改版游戏才会改 ROM");
        NeedRomClosed(s, h);
        try { h.Rom.RevertAbility(species, slot, Session.BackupFolder); }
        catch (InvalidOperationException ex) { throw new ApiError(ex.Message); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new ApiError("改 ROM 失败：" + ex.Message); }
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

    /// <summary>三代改版：把 ROM 里这个种类的第二特性改成 ability，再让这只用第二特性。</summary>
    private object PatchRomAbility(SlotRef slot, int ability)
    {
        var s = NeedEditable();
        var h = s.Hack ?? throw new ApiError("只有三代改版游戏才需要改 ROM");
        if (s.IsEmpty(slot))
            throw new ApiError("这个位置是空的");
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
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new ApiError("改 ROM 失败：" + ex.Message); }
            }
            h.SetAbilityIndex(pk, 1);
        }
        pk.RefreshChecksum();
        slot = s.Set(slot, pk);
        return new { detail = DetailOf(slot, pk), backup };
    }

    // ───────────── 编辑 ─────────────

    private object Edit(SlotRef slot, string field, JsonNode? value, int index)
    {
        var s = NeedEditable();
        if (s.IsEmpty(slot))
            throw new ApiError("这个位置是空的");
        var pk = s.Get(slot);
        if (s.Hack is { } hack)
        {
            HackEdit(hack, s, pk, field, value, index);
            pk.RefreshChecksum();
            slot = s.Set(slot, pk);
            return DetailOf(slot, pk);
        }
        int V() => ToInt(value) ?? throw new ApiError("缺少数值");
        string T() => value is JsonValue v && v.TryGetValue<string>(out var t) ? t : "";
        void NeedIndex(int max)
        {
            if (index < 0 || index >= max)
                throw new ApiError("index 超出范围");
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
                    throw new ApiError("昵称没改成：" + nickError);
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
                    throw new ApiError("没有这个特性");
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
                    throw new ApiError("训练家名字没改成：" + otError);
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
            case "perfect": // 一键：6V、满级、PP 提升全满、亲密度拉满
                PkmEdit.MaxIVs(pk);
                pk.CurrentLevel = 100;
                pk.SetMaximumPPUps();
                pk.HealPP();
                if (!pk.IsEgg)
                    pk.CurrentFriendship = 255;
                break;
            default:
                throw new ApiError($"不支持修改 {field}");
        }

        pk.RefreshChecksum();
        slot = s.Set(slot, pk);
        return DetailOf(slot, pk);
    }

    private object Legality(SlotRef slot, bool verbose)
    {
        var s = Need();
        if (s.IsEmpty(slot))
            throw new ApiError("这个位置是空的");
        if (s.Hack is not null || s.NeedsRom)
            return new { legal = (bool?)null, report = "改版游戏的种类、招式和原版不一样，不做合法性检查。" };
        var pk = s.Get(slot);
        return new { legal = PkmEdit.IsLegal(pk), report = PkmEdit.LegalityReport(pk, verbose) };
    }

    private object Create(SlotRef slot, int species, int level)
    {
        var s = NeedEditable();
        if (species <= 0)
            throw new ApiError("先选一个种类");
        if (!s.IsEmpty(slot))
            throw new ApiError("这个位置已经有宝可梦了");
        var pk = s.CreatePokemon((ushort)species, (byte)Math.Clamp(level, 1, 100));
        slot = s.Set(slot, pk);
        return DetailOf(slot, pk);
    }

    private object Delete(SlotRef slot)
    {
        var s = NeedEditable();
        if (s.IsEmpty(slot))
            throw new ApiError("这个位置已经是空的");
        if (!s.CanDelete(slot))
            throw new ApiError("队伍里至少要留一只宝可梦");
        s.Delete(slot);
        var next = slot.IsParty ? SlotRef.Party(Math.Min(slot.Index, s.Sav.PartyCount - 1)) : slot;
        return new { select = SlotDto(next) };
    }

    private object Revert(SlotRef slot)
    {
        var s = NeedEditable();
        var pristine = _pristine ?? throw new ApiError("没有原始存档可以对照");
        PKM? original = slot.IsParty
            ? slot.Index < pristine.PartyCount ? pristine.GetPartySlotAtIndex(slot.Index) : null
            : pristine.GetBoxSlotAtIndex(slot.Box, slot.Index);
        if (original is null || !s.HasMon(original))
        {
            if (s.IsEmpty(slot))
                return Detail(slot);
            if (!s.CanDelete(slot))
                throw new ApiError("这个位置原来是空的，但队伍里至少要留一只宝可梦");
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
            throw new ApiError("这个位置是空的");
        _clipboard = s.Get(slot).Clone();
        return new { name = s.SpeciesName(_clipboard) };
    }

    private object Paste(SlotRef slot)
    {
        var s = NeedEditable();
        var pk = _clipboard?.Clone() ?? throw new ApiError("还没有复制宝可梦");
        return Place(s, slot, pk);
    }

    private object Place(Session s, SlotRef slot, PKM incoming)
    {
        var pk = incoming;
        if (incoming.GetType() != s.Sav.PKMType)
        {
            pk = EntityConverter.ConvertToType(incoming, s.Sav.PKMType, out var result)
                ?? throw new ApiError($"这只宝可梦不能放进这个存档（{result}）");
        }
        slot = s.Set(slot, pk);
        return DetailOf(slot, pk);
    }

    private object Export(SlotRef slot, string path)
    {
        var s = Need();
        if (s.IsEmpty(slot))
            throw new ApiError("这个位置是空的");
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
        var pk = EntityFormat.GetFromBytes(data, s.Sav.Context) ?? throw new ApiError("这个文件不是宝可梦数据");
        return Place(s, slot, pk);
    }

    // ───────────── 背包 ─────────────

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
        Need().Bag.Pouches.FirstOrDefault(p => (int)p.Type == type) ?? throw new ApiError("没有这个口袋");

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
                pouch.SortByName(s.Hack?.Rom.ItemNameArray() ?? Names.S.itemlist);
                break;
            case "clear":
                pouch.RemoveAll();
                break;
            default:
                throw new ApiError($"不支持的操作 {action}");
        }
        s.CommitBag();
        return new { pouch = PouchDto(pouch), warning = (string?)null };
    }

    // ───────────── 训练家 ─────────────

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
        int V() => ToInt(value) ?? throw new ApiError("缺少数值");
        switch (field)
        {
            case "name":
            {
                var text = value is JsonValue v && v.TryGetValue<string>(out var t) ? t : "";
                if (s.HasUnknownHackEncoding || s.NeedsRom)
                    throw new ApiError("这个汉化版的中文编码不认识，名字不能改");
                if (s.Hack is { } h)
                {
                    if (!h.TrySetTrainerName(text, out var err))
                        throw new ApiError("名字没改成：" + err);
                }
                else if (s.UseChineseTable && sav is SAV4 s4)
                {
                    if (!Gen4ChineseCodec.TrySetString(s4.OriginalTrainerTrash, text, sav.MaxStringLengthTrainer, sav.Language, out var err))
                        throw new ApiError("名字没改成：" + err);
                }
                else
                {
                    if (text.Length > sav.MaxStringLengthTrainer)
                        throw new ApiError($"名字太长（最多 {sav.MaxStringLengthTrainer} 个字）");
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
                throw new ApiError($"不支持修改 {field}");
        }
        s.MarkDirty();
        return Trainer();
    }

    // ───────────── 保存 / 模拟器 ─────────────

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
                    ? "mGBA 正在用这个存档运行游戏。现在保存的话，游戏下次存档会把这次修改覆盖掉。请先在 mGBA 里关闭游戏（或退出 mGBA）再保存；改完重新打开游戏时，从游戏里的存档继续，不要读即时存档。"
                    : "DeSmuME 正在用这个存档运行游戏。现在保存的话，游戏下次存档会把这次修改覆盖掉。请先在 DeSmuME 里卸载 ROM（或退出模拟器）再保存。",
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
