using PKHeX.Core;

namespace PKHeXtra.Core;

/// <summary>
/// 用 ROM 里的数据处理三代存档里的宝可梦（中文改版）。
/// 这类游戏的种类编号是游戏内部编号（改版会把空位换成新宝可梦），等级、能力值、性别、PP 都要按 ROM 的数据算，
/// 不能用 PKHeX 自带的原版数据。
/// </summary>
public sealed class Gen3Hack(Gen3Rom rom, SAV3 sav)
{
    public Gen3Rom Rom { get; } = rom;

    public const int NicknameBytes = 10;
    public const int TrainerBytes = 7;

    public static ushort SpeciesOf(PKM pk) => pk is PK3 p ? p.SpeciesInternal : (ushort)0;

    public bool HasMon(PKM pk) => pk is PK3 p && p.SpeciesInternal != 0;

    private HackNames? _labels;

    /// <summary>界面上显示的名字（按界面语言；英文界面用官方英文名）。</summary>
    public HackNames Labels => _labels ??= new HackNames(Rom);

    public string SpeciesName(PKM pk) => pk.IsEgg ? Names.Egg : Labels.Species(SpeciesOf(pk));

    // ───────────── 等级 / 能力值 ─────────────

    public byte Level(PKM pk) => Experience.GetLevel(pk.EXP, Rom.Growth(SpeciesOf(pk)));

    public uint ExpFor(PKM pk, int level) => Experience.GetEXP((byte)Math.Clamp(level, 1, 100), Rom.Growth(SpeciesOf(pk)));

    public void SetLevel(PKM pk, int level) => pk.EXP = ExpFor(pk, level);

    public byte Gender(PKM pk) => GenderFromPid(pk.PID, Rom.GenderRatio(SpeciesOf(pk)));

    public static byte GenderFromPid(uint pid, byte ratio) => ratio switch
    {
        255 => 2,
        254 => 1,
        0 => 0,
        _ => (pid & 0xFF) < ratio ? (byte)1 : (byte)0,
    };

    public bool IsDualGender(PKM pk) => Rom.GenderRatio(SpeciesOf(pk)) is not (0 or 254 or 255);

    public int AbilityIndex(PKM pk) => pk is PK3 { AbilityBit: true } && Rom.HasSecondAbility(SpeciesOf(pk)) ? 1 : 0;

    public int AbilityId(PKM pk) => Rom.Ability(SpeciesOf(pk), AbilityIndex(pk) == 1);

    /// <summary>能力值，显示顺序 HP 攻击 防御 特攻 特防 速度。</summary>
    public int[] Stats(PKM pk)
    {
        var s = CalcStats(pk, Level(pk));
        return [s[0], s[1], s[2], s[4], s[5], s[3]];
    }

    /// <summary>三代公式，PKHeX 顺序 HP 攻 防 速 特攻 特防。</summary>
    private int[] CalcStats(PKM pk, int level)
    {
        var p = Rom.Personal(SpeciesOf(pk));
        int[] iv = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPE, pk.IV_SPA, pk.IV_SPD];
        int[] ev = [pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPE, pk.EV_SPA, pk.EV_SPD];
        var stats = new int[6];
        stats[0] = p[0] == 1 ? 1 : (2 * p[0] + iv[0] + ev[0] / 4) * level / 100 + level + 10;
        int nature = (int)(pk.PID % 25);
        int up = nature / 5 + 1, down = nature % 5 + 1; // 攻 防 速 特攻 特防
        for (int i = 1; i < 6; i++)
        {
            int v = (2 * p[i] + iv[i] + ev[i] / 4) * level / 100 + 5;
            if (up != down)
            {
                if (i == up)
                    v = v * 110 / 100;
                else if (i == down)
                    v = v * 90 / 100;
            }
            stats[i] = v;
        }
        return stats;
    }

    /// <summary>重算队伍里的能力值（HP 回满）。</summary>
    public void ResetPartyStats(PKM pk)
    {
        int level = Level(pk);
        var s = CalcStats(pk, level);
        pk.Stat_Level = (byte)level;
        pk.Stat_HPMax = s[0];
        pk.Stat_HPCurrent = s[0];
        pk.Stat_ATK = s[1];
        pk.Stat_DEF = s[2];
        pk.Stat_SPE = s[3];
        pk.Stat_SPA = s[4];
        pk.Stat_SPD = s[5];
    }

    // ───────────── 招式 ─────────────

    public int MaxPP(PKM pk, int i) => Rom.MovePP(PkmEdit.GetMove(pk, i), PkmEdit.GetPPUps(pk, i));

    public void HealPP(PKM pk, int i)
    {
        int pp = MaxPP(pk, i);
        switch (i)
        {
            case 0: pk.Move1_PP = pp; break;
            case 1: pk.Move2_PP = pp; break;
            case 2: pk.Move3_PP = pp; break;
            default: pk.Move4_PP = pp; break;
        }
    }

    public void HealPP(PKM pk)
    {
        for (int i = 0; i < 4; i++)
            HealPP(pk, i);
    }

    public void SetMove(PKM pk, int i, ushort move)
    {
        if (move >= Rom.MoveCount)
            throw new InvalidOperationException(L.T("没有这个招式", "No such move"));
        switch (i)
        {
            case 0: pk.Move1 = move; break;
            case 1: pk.Move2 = move; break;
            case 2: pk.Move3 = move; break;
            default: pk.Move4 = move; break;
        }
        if (move == 0)
            PkmEdit.SetPPUps(pk, i, 0);
        HealPP(pk, i);
    }

    public void SetMaxPPUps(PKM pk)
    {
        for (int i = 0; i < 4; i++)
            PkmEdit.SetPPUps(pk, i, PkmEdit.GetMove(pk, i) == 0 ? 0 : 3);
        HealPP(pk);
    }

    /// <summary>换成这个等级按升级该会的招式。ROM 里找不到招式表时返回 false。</summary>
    public bool SetLevelUpMoves(PKM pk)
    {
        var moves = Rom.LevelUpMoves(SpeciesOf(pk), Level(pk));
        if (moves.Length == 0)
            return false;
        for (int i = 0; i < 4; i++)
            SetMove(pk, i, i < moves.Length ? moves[i] : (ushort)0);
        return true;
    }

    // ───────────── 名字 ─────────────

    public string Nickname(PKM pk) => Gen3ChineseText.Decode(pk.NicknameTrash);

    public string OT(PKM pk) => Gen3ChineseText.Decode(pk.OriginalTrainerTrash);

    public bool IsNicknamed(PKM pk) => !pk.IsEgg && Nickname(pk) != Rom.SpeciesName(SpeciesOf(pk));

    public string TrainerName => Gen3ChineseText.Decode(sav.Small[..(TrainerBytes + 1)]);

    public bool TrySetTrainerName(string name, out string error)
    {
        if (!Gen3ChineseText.TryEncode(name, TrainerBytes, out var bytes, out error))
            return false;
        Gen3ChineseText.Write(sav.Small[..(TrainerBytes + 1)], bytes);
        return true;
    }

    public bool TrySetNickname(PKM pk, string name, out string error) =>
        Gen3ChineseText.TryWrite(pk.NicknameTrash[..NicknameBytes], name, out error);

    public bool TrySetOT(PKM pk, string name, out string error) =>
        Gen3ChineseText.TryWrite(pk.OriginalTrainerTrash[..TrainerBytes], name, out error);

    public void ResetNickname(PKM pk)
    {
        if (Gen3ChineseText.TryEncode(Rom.SpeciesName(SpeciesOf(pk)), NicknameBytes, out var bytes, out _))
            Gen3ChineseText.Write(pk.NicknameTrash[..NicknameBytes], bytes);
    }

    /// <summary>训练家改成存档主人：名字字节原样复制。</summary>
    public void SetOwnerToSave(PKM pk)
    {
        Gen3ChineseText.Write(pk.OriginalTrainerTrash[..TrainerBytes], TrimName(sav.Small[..(TrainerBytes + 1)]));
        pk.ID32 = sav.ID32;
        pk.OriginalTrainerGender = sav.Gender;
    }

    private static byte[] TrimName(ReadOnlySpan<byte> raw)
    {
        int end = raw.IndexOf((byte)0xFF);
        return (end < 0 ? raw[..TrainerBytes] : raw[..Math.Min(end, TrainerBytes)]).ToArray();
    }

    // ───────────── 性格 / 性别 / 特性 / 闪光（都和 PID 有关） ─────────────

    private void Apply(PKM pk, Nature nature, byte gender, int abilityIndex, bool shiny)
    {
        int sp = SpeciesOf(pk);
        if (!Rom.HasSecondAbility(sp))
            abilityIndex = 0;
        PkmEdit.ApplyPidTraits(pk, nature, gender, abilityIndex, shiny, Rom.GenderRatio(sp));
        ((PK3)pk).AbilityBit = abilityIndex == 1;
    }

    public void SetNature(PKM pk, Nature nature) => Apply(pk, nature, Gender(pk), AbilityIndex(pk), pk.IsShiny);
    public void SetGender(PKM pk, byte gender) => Apply(pk, pk.Nature, gender, AbilityIndex(pk), pk.IsShiny);
    public void SetShiny(PKM pk, bool shiny) => Apply(pk, pk.Nature, Gender(pk), AbilityIndex(pk), shiny);
    public void SetAbilityIndex(PKM pk, int index) => Apply(pk, pk.Nature, Gender(pk), index, pk.IsShiny);

    // ───────────── 换种类 / 新建 ─────────────

    public void ChangeSpecies(PKM pk, ushort species)
    {
        if (!Rom.IsValidSpecies(species))
            throw new InvalidOperationException(L.T("没有这个种类", "No such species"));
        var p3 = (PK3)pk;
        int level = Level(pk);
        int abilityIndex = AbilityIndex(pk);
        byte gender = Gender(pk);
        bool nicknamed = IsNicknamed(pk);
        p3.SpeciesInternal = species;
        p3.FlagHasSpecies = true;
        SetLevel(pk, level);
        Apply(pk, pk.Nature, gender, abilityIndex, pk.IsShiny);
        if (!nicknamed)
            ResetNickname(pk);
    }

    public PK3 Create(ushort species, int level, PKM? template)
    {
        if (!Rom.IsValidSpecies(species))
            throw new InvalidOperationException(L.T("没有这个种类", "No such species"));
        var pk = new PK3
        {
            SpeciesInternal = species,
            FlagHasSpecies = true,
            Language = template?.Language is > 0 and var lang ? lang : (int)LanguageID.English,
            Version = sav.Version is GameVersion.E or GameVersion.FR or GameVersion.LG ? sav.Version : GameVersion.E,
            MetLocation = template?.MetLocation ?? 0,
            MetLevel = (byte)Math.Clamp(level, 1, 100),
            Ball = 4,
            OriginalTrainerFriendship = Rom.BaseFriendship(species),
        };
        SetOwnerToSave(pk);
        SetLevel(pk, level);
        pk.SetRandomIVs();
        var rnd = Util.Rand;
        Apply(pk, (Nature)rnd.Next(25), (byte)rnd.Next(2), rnd.Next(2), false);
        ResetNickname(pk);
        if (!SetLevelUpMoves(pk))
            SetMove(pk, 0, 33); // 撞击
        ResetPartyStats(pk);
        pk.RefreshChecksum();
        return pk;
    }
}
