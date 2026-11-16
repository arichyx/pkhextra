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

    public Api() => _sprites = new SpriteLocator(SpriteLocator.Resolve(_settings.SpriteRoot));

    public bool Dirty => _s?.Dirty ?? false;

    /// <summary>不碰存档的慢操作，并发执行。</summary>
    public static bool IsConcurrent(string method) => method is "ping" or "emulatorStatus" or "listSaves";

    public object? Dispatch(string method, JsonObject p) => method switch
    {
        "ping" => new { ok = true, core = typeof(SaveFile).Assembly.GetName().Version?.ToString() },
        "listSaves" => ListSaves(),
        "settings" => SettingsDto(),
        "setSpriteRoot" => SetSpriteRoot(StrOrNull(p, "path")),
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

    private static object ListSaves() => Session.FindDeSmuMESaves().Select(path =>
    {
        string? game = null, trainer = null, time = null;
        try
        {
            if (SaveUtil.TryGetSaveFile(path, out var sav))
            {
                game = Names.GameName(sav.Version);
                trainer = sav is SAV4 s4 && Gen4ChineseCodec.UsesHackCodes(s4.OriginalTrainerTrash)
                    ? Gen4ChineseCodec.GetString(s4.OriginalTrainerTrash)
                    : sav.OT;
                time = $"{sav.PlayedHours}:{sav.PlayedMinutes:D2}";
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
        };
    }).ToList();

    private object SettingsDto() => new
    {
        spriteRoot = _settings.SpriteRoot,
        spriteDir = _sprites.Root,
        backupFolder = Session.BackupFolder,
    };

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
        _s = session;
        _pristine = SaveUtil.GetSaveFile(path);
        return Info();
    }

    private object Info()
    {
        var s = Need();
        var sav = s.Sav;
        return new
        {
            path = s.FilePath,
            fileName = Path.GetFileName(s.FilePath),
            game = Names.GameName(sav.Version),
            generation = sav.Generation,
            trainer = s.TrainerName,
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
        return new
        {
            species = src.Species.Where(x => x.Value > 0).Select(x => new { v = x.Value, t = x.Text }),
            moves = src.Moves.Select(x => new { v = x.Value, t = x.Text, type = x.Value == 0 ? -1 : MoveInfo.GetType((ushort)x.Value, ctx) }),
            items = src.Items.Select(x => new { v = x.Value, t = x.Text }),
            balls = src.Balls.Where(x => x.Value > 0).Select(x => new { v = x.Value, t = x.Text, sprite = _sprites.Ball(x.Value) }),
            natures = Enumerable.Range(0, 25).Select(n => new
            {
                v = n,
                t = Names.S.Natures[n],
                up = n / 5 == n % 5 ? -1 : n / 5,
                down = n / 5 == n % 5 ? -1 : n % 5,
            }),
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

    private object Summary(SlotRef slot, PKM? pk)
    {
        if (pk is null || pk.Species == 0)
            return new { slot = SlotDto(slot), empty = true };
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
            heldItemName = pk.HeldItem == 0 ? null : Names.Item(pk.HeldItem),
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
            heldItem = pk.HeldItem,
            heldItemName = pk.HeldItem == 0 ? null : Names.Item(pk.HeldItem),
            heldItemSprite = _sprites.Item(pk.HeldItem),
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

    // ───────────── 编辑 ─────────────

    private object Edit(SlotRef slot, string field, JsonNode? value, int index)
    {
        var s = Need();
        if (s.IsEmpty(slot))
            throw new ApiError("这个位置是空的");
        var pk = s.Get(slot);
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
        var pk = s.Get(slot);
        return new { legal = PkmEdit.IsLegal(pk), report = PkmEdit.LegalityReport(pk, verbose) };
    }

    private object Create(SlotRef slot, int species, int level)
    {
        var s = Need();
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
        var s = Need();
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
        var s = Need();
        var pristine = _pristine ?? throw new ApiError("没有原始存档可以对照");
        PKM? original = slot.IsParty
            ? slot.Index < pristine.PartyCount ? pristine.GetPartySlotAtIndex(slot.Index) : null
            : pristine.GetBoxSlotAtIndex(slot.Box, slot.Index);
        if (original is null || original.Species == 0)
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
        var s = Need();
        var result = s.Move(from, to);
        return new { select = SlotDto(result) };
    }

    private object Copy(SlotRef slot)
    {
        var s = Need();
        if (s.IsEmpty(slot))
            throw new ApiError("这个位置是空的");
        _clipboard = s.Get(slot).Clone();
        return new { name = Names.Species(_clipboard.Species) };
    }

    private object Paste(SlotRef slot)
    {
        var s = Need();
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
        var s = Need();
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
                    name = Names.Item(it.Index),
                    count = it.Count,
                    max = s.Bag.GetMaxCount(pouch.Type, it.Index),
                    sprite = _sprites.Item(it.Index),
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
                pouch.SortByName(Names.S.itemlist);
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
            canRename = !s.HasUnknownHackEncoding,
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
                if (s.HasUnknownHackEncoding)
                    throw new ApiError("这个汉化版的中文编码不认识，名字不能改");
                if (s.UseChineseTable && sav is SAV4 s4)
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
                message = "DeSmuME 正在用这个存档运行游戏。现在保存的话，游戏下次存档会把这次修改覆盖掉。请先在 DeSmuME 里卸载 ROM（或退出模拟器）再保存。",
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
            running = st.Running,
            holdsThisSave = st.HoldsThisSave,
            busy = st.Busy,
            playingThisSave = path is not null && st.IsPlayingThisSave,
        };
    }
}
