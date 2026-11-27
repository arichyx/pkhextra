using PKHeX.Core;

namespace PKHeXtra.Core;

/// <summary>
/// Common operations for editing a Pokémon.
/// In Gen 3–5, nature/gender/ability/shininess are all determined by the PID; changing one means recomputing the PID while keeping the rest,
/// and PKHeX's own SetPIDNature loses shininess, so this does its own calculation.
/// </summary>
public static class PkmEdit
{
    public static bool PidDrivesTraits(PKM pk) => pk.Format is >= 3 and <= 5;

    public static int GetAbilityIndex(PKM pk) => pk.AbilityNumber switch
    {
        4 => 2,
        2 => 1,
        _ => 0,
    };

    public static void SetNature(PKM pk, Nature nature)
    {
        if (pk.Format <= 2)
            return;
        if (pk.Format is 3 or 4)
        {
            ApplyPidTraits(pk, nature, pk.Gender, GetAbilityIndex(pk), pk.IsShiny);
            return;
        }
        pk.Nature = nature;
        if (pk.Format >= 8)
            pk.StatAlignment = nature;
    }

    public static void SetShiny(PKM pk, bool shiny)
    {
        if (pk.IsShiny == shiny)
            return;
        if (PidDrivesTraits(pk))
            ApplyPidTraits(pk, pk.Nature, pk.Gender, GetAbilityIndex(pk), shiny);
        else
            pk.SetIsShiny(shiny);
    }

    public static void SetGender(PKM pk, byte gender)
    {
        if (PidDrivesTraits(pk))
            ApplyPidTraits(pk, pk.Nature, gender, GetAbilityIndex(pk), pk.IsShiny);
        else
            pk.Gender = gender;
    }

    public static void SetAbilityIndex(PKM pk, int index)
    {
        if (!PidDrivesTraits(pk))
        {
            pk.SetAbilityIndex(index);
            return;
        }
        if (pk is PK5 pk5)
        {
            pk5.HiddenAbility = index == 2;
            if (index == 2)
            {
                pk.RefreshAbility(2);
                return;
            }
        }
        ApplyPidTraits(pk, pk.Nature, pk.Gender, index, pk.IsShiny, keepCustomAbility: false);
    }

    /// <summary>From Gen 4 the save stores the ability ID directly, so any ability can be set (Gen 3 stores only the ability slot, which can't be changed freely).</summary>
    public static bool CanSetAnyAbility(PKM pk) => pk.Format >= 4;

    /// <summary>Whether this ability is one the species natively has.</summary>
    public static bool IsSpeciesAbility(PKM pk, int ability) =>
        pk.PersonalInfo is IPersonalAbility12 pa && pa.GetIndexOfAbility(ability) >= 0;

    /// <summary>
    /// Sets the ability ID directly. If the species has it, set it the normal way (the PID follows);
    /// otherwise write it as is (not legal; the game reassigns by species after evolution).
    /// </summary>
    public static void SetAbilityId(PKM pk, int ability)
    {
        if (!CanSetAnyAbility(pk))
            throw new InvalidOperationException(L.T("三代的存档只记录“第几个特性”，不能改成别的特性", "Gen 3 saves only store which of the two abilities is used, so it cannot be set to another ability"));
        if (pk.PersonalInfo is IPersonalAbility12 pa)
        {
            int idx = pa.GetIndexOfAbility(ability);
            if (idx >= 0)
            {
                SetAbilityIndex(pk, idx);
                return;
            }
        }
        if (pk is PK5 pk5)
            pk5.HiddenAbility = false;
        pk.Ability = ability;
    }

    /// <summary>
    /// Rerolls the PID to satisfy the given nature, gender, ability slot and shininess.
    /// If genderRatio is omitted, PKHeX's species data is used (pass the ROM's value for hack games).
    /// keepCustomAbility: keep the original ability if it was customized (not the species').
    /// </summary>
    public static void ApplyPidTraits(PKM pk, Nature nature, byte gender, int abilityIndex, bool shiny,
        byte? genderRatio = null, bool keepCustomAbility = true)
    {
        int customAbility = keepCustomAbility && CanSetAnyAbility(pk) && !IsSpeciesAbility(pk, pk.Ability) ? pk.Ability : -1;
        if (!PidDrivesTraits(pk))
        {
            pk.Nature = nature;
            pk.Gender = gender;
            pk.SetAbilityIndex(abilityIndex);
            pk.SetIsShiny(shiny);
            return;
        }

        var ratio = genderRatio ?? pk.PersonalInfo.Gender;
        gender = ratio switch
        {
            PersonalInfo.RatioMagicGenderless => 2,
            PersonalInfo.RatioMagicFemale => 1,
            PersonalInfo.RatioMagicMale => 0,
            _ => gender > 1 ? (byte)0 : gender,
        };

        int abilityBit = abilityIndex == 1 ? 1 : 0;
        bool natureFromPid = pk.Format is 3 or 4;
        uint tsv = (uint)(pk.TID16 ^ pk.SID16);
        var rnd = Util.Rand;

        uint pid = pk.PID;
        for (int attempt = 0; attempt < 5_000_000; attempt++)
        {
            uint low = (uint)rnd.Next(0x10000);
            uint high = shiny
                ? (low ^ tsv ^ (uint)rnd.Next(8)) & 0xFFFF
                : (uint)rnd.Next(0x10000);
            uint candidate = (high << 16) | low;

            if (!shiny && ((high ^ low ^ tsv) & 0xFFFF) < 8)
                continue;
            if (GenderFromPid(candidate, ratio) != gender)
                continue;
            if (natureFromPid && candidate % 25 != (uint)nature)
                continue;
            // Gen 3/4: the lowest PID bit decides the ability slot; Gen 5: bit 16
            uint bit = pk.Format == 5 ? (candidate >> 16) & 1 : candidate & 1;
            if (abilityIndex != 2 && bit != abilityBit)
                continue;
            pid = candidate;
            break;
        }

        pk.PID = pid;
        if (!natureFromPid)
            pk.Nature = nature;
        pk.Gender = gender;
        if (pk is PK5 pk5)
            pk5.HiddenAbility = abilityIndex == 2;
        else if (abilityIndex > 1)
            abilityIndex = 0;
        pk.RefreshAbility(abilityIndex);
        if (customAbility > 0)
            pk.Ability = customAbility;
    }

    private static byte GenderFromPid(uint pid, byte ratio) => ratio switch
    {
        PersonalInfo.RatioMagicGenderless => 2,
        PersonalInfo.RatioMagicFemale => 1,
        PersonalInfo.RatioMagicMale => 0,
        _ => (pid & 0xFF) < ratio ? (byte)1 : (byte)0,
    };

    public static bool IsDualGender(PKM pk) => pk.PersonalInfo.Gender is not
        (PersonalInfo.RatioMagicGenderless or PersonalInfo.RatioMagicFemale or PersonalInfo.RatioMagicMale);

    /// <summary>Change species: keep the level, fix gender/ability/form, and rename if there is no nickname.</summary>
    public static void ChangeSpecies(PKM pk, ushort species, Session session)
    {
        var level = pk.CurrentLevel;
        var abilityIndex = GetAbilityIndex(pk);
        bool wasNicknamed = pk.IsNicknamed;
        pk.Species = species;
        pk.Form = 0;
        pk.CurrentLevel = level;
        var gender = pk.GetSaneGender();
        if (IsDualGender(pk) && pk.Gender <= 1)
            gender = pk.Gender;
        if (PidDrivesTraits(pk))
            ApplyPidTraits(pk, pk.Nature, gender, Math.Min(abilityIndex, pk.PersonalInfo.AbilityCount - 1), pk.IsShiny, keepCustomAbility: false);
        else
        {
            pk.Gender = gender;
            pk.RefreshAbility(Math.Min(abilityIndex, pk.PersonalInfo.AbilityCount - 1));
        }
        if (!wasNicknamed)
            session.ResetNickname(pk);
    }

    public static void SetSuggestedMoves(PKM pk)
    {
        Span<ushort> moves = stackalloc ushort[4];
        var la = new LegalityAnalysis(pk);
        la.GetSuggestedCurrentMoves(moves);
        if (moves[0] == 0)
            return;
        pk.SetMoves(moves);
        pk.HealPP();
    }

    public static void MaxIVs(PKM pk)
    {
        pk.IV_HP = pk.IV_ATK = pk.IV_DEF = pk.IV_SPA = pk.IV_SPD = pk.IV_SPE = pk.MaxIV;
    }

    public static void ClearEVs(PKM pk)
    {
        pk.EV_HP = pk.EV_ATK = pk.EV_DEF = pk.EV_SPA = pk.EV_SPD = pk.EV_SPE = 0;
    }

    // Display order: HP Atk Def SpA SpD Spe
    public static int GetIV(PKM pk, int i) => i switch
    {
        0 => pk.IV_HP, 1 => pk.IV_ATK, 2 => pk.IV_DEF, 3 => pk.IV_SPA, 4 => pk.IV_SPD, _ => pk.IV_SPE,
    };

    public static void SetIV(PKM pk, int i, int v)
    {
        switch (i)
        {
            case 0: pk.IV_HP = v; break;
            case 1: pk.IV_ATK = v; break;
            case 2: pk.IV_DEF = v; break;
            case 3: pk.IV_SPA = v; break;
            case 4: pk.IV_SPD = v; break;
            default: pk.IV_SPE = v; break;
        }
    }

    public static int GetEV(PKM pk, int i) => i switch
    {
        0 => pk.EV_HP, 1 => pk.EV_ATK, 2 => pk.EV_DEF, 3 => pk.EV_SPA, 4 => pk.EV_SPD, _ => pk.EV_SPE,
    };

    public static void SetEV(PKM pk, int i, int v)
    {
        switch (i)
        {
            case 0: pk.EV_HP = v; break;
            case 1: pk.EV_ATK = v; break;
            case 2: pk.EV_DEF = v; break;
            case 3: pk.EV_SPA = v; break;
            case 4: pk.EV_SPD = v; break;
            default: pk.EV_SPE = v; break;
        }
    }

    public static int GetBase(IBaseStat p, int i) => i switch
    {
        0 => p.HP, 1 => p.ATK, 2 => p.DEF, 3 => p.SPA, 4 => p.SPD, _ => p.SPE,
    };

    /// <summary>Computed stats (display order). PKHeX's internal order is HP Atk Def Spe SpA SpD.</summary>
    public static int[] GetStats(PKM pk)
    {
        var s = pk.GetStats(pk.PersonalInfo);
        return [s[0], s[1], s[2], s[4], s[5], s[3]];
    }

    public static int EVTotal(PKM pk) => pk.EV_HP + pk.EV_ATK + pk.EV_DEF + pk.EV_SPA + pk.EV_SPD + pk.EV_SPE;

    public static int MaxEVTotal(PKM pk) => pk.Format <= 2 ? int.MaxValue : 510;

    public static ushort GetMove(PKM pk, int i) => i switch { 0 => pk.Move1, 1 => pk.Move2, 2 => pk.Move3, _ => pk.Move4 };

    public static void SetMove(PKM pk, int i, ushort move)
    {
        switch (i)
        {
            case 0: pk.Move1 = move; break;
            case 1: pk.Move2 = move; break;
            case 2: pk.Move3 = move; break;
            default: pk.Move4 = move; break;
        }
        if (move == 0)
            SetPPUps(pk, i, 0);
        pk.HealPPIndex(i);
    }

    public static int GetPPUps(PKM pk, int i) => i switch { 0 => pk.Move1_PPUps, 1 => pk.Move2_PPUps, 2 => pk.Move3_PPUps, _ => pk.Move4_PPUps };

    public static void SetPPUps(PKM pk, int i, int v)
    {
        switch (i)
        {
            case 0: pk.Move1_PPUps = v; break;
            case 1: pk.Move2_PPUps = v; break;
            case 2: pk.Move3_PPUps = v; break;
            default: pk.Move4_PPUps = v; break;
        }
    }

    public static int GetPP(PKM pk, int i) => i switch { 0 => pk.Move1_PP, 1 => pk.Move2_PP, 2 => pk.Move3_PP, _ => pk.Move4_PP };

    public static string LegalityReport(PKM pk, bool verbose)
    {
        try
        {
            var la = new LegalityAnalysis(pk);
            return la.Report(Names.Lang, verbose);
        }
        catch (Exception ex)
        {
            return L.T("合法性检查出错：", "Legality check failed: ") + ex.Message;
        }
    }

    public static bool? IsLegal(PKM pk)
    {
        try { return new LegalityAnalysis(pk).Valid; }
        catch { return null; }
    }
}
