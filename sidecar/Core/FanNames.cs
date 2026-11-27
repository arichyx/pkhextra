using PKHeX.Core;

namespace PKHeXtra.Core;

/// <summary>
/// Translated names of abilities and moves from early fan translations (口袋群星 etc., common in GBA Chinese hacks) → official IDs.
/// Only those that differ from the official translation are included, so searching the official name also finds them (search "唱反调" to find "性情乖僻").
/// Matched by English name. Moves were checked one by one against the ROM's effect/power/type/accuracy/PP and the vanilla (pret/pokeemerald)
/// and official (pokeemerald-expansion) data; abilities were checked against the species that have them.
/// Entries that match no official move (created by the hack author, e.g. 暗影之刃 and 激涛驱动) are not included.
/// </summary>
public static class FanNames
{
    private static readonly Dictionary<string, string> AbilitiesEn = new()
    {
        ["天气锁"] = "Air Lock", ["技师"] = "Technician", ["全力攻击"] = "Sheer Force", ["湿润身躯"] = "Hydration",
        ["无防御"] = "No Guard", ["魔法反射"] = "Magic Bounce", ["电引擎"] = "Motor Drive", ["贪吃"] = "Gluttony",
        ["技能连锁"] = "Skill Link", ["寒冰身躯"] = "Ice Body", ["挖沙"] = "Sand Rush", ["滑雪"] = "Slush Rush",
        ["性情乖僻"] = "Contrary", ["沙之力量"] = "Sand Force", ["干燥肌肤"] = "Dry Skin", ["太阳力量"] = "Solar Power",
        ["过滤器"] = "Filter", ["坚岩"] = "Solid Rock", ["绿叶守护"] = "Leaf Guard", ["引爆"] = "Aftermath",
        ["早足"] = "Quick Feet", ["千鸟足"] = "Tangled Feet", ["强运"] = "Super Luck", ["怒冲经穴"] = "Anger Point",
        ["气魄"] = "Scrappy", ["普通皮肤"] = "Normalize", ["天然"] = "Unaware", ["洞察"] = "Frisk",
        ["花之礼物"] = "Flower Gift", ["轻身"] = "Unburden", ["魔法守护"] = "Magic Guard", ["铁棘"] = "Iron Barbs",
        ["诅咒身躯"] = "Cursed Body", ["涡轮火花"] = "Turboblaze", ["垓级电压"] = "Teravolt", ["毒暴走"] = "Toxic Boost",
        ["热暴走"] = "Flare Boost", ["自信过剩"] = "Moxie", ["颤抖"] = "Rattled", ["替代物"] = "Imposter",
        ["心意不定"] = "Moody", ["偷盗恶习"] = "Pickpocket",
    };

    private static readonly Dictionary<string, string> MovesEn = new()
    {
        ["破壳而出"] = "Shell Smash", ["蝶之舞"] = "Quiver Dance", ["亿万冲击"] = "Giga Impact", ["吸收拳"] = "Drain Punch",
        ["气合弹"] = "Focus Blast", ["勇鸟"] = "Brave Bird", ["毒尘喷射"] = "Gunk Shot", ["双刃头槌"] = "Head Smash",
        ["岩石巨炮"] = "Rock Wrecker", ["岩石之刃"] = "Stone Edge", ["岩切"] = "Rock Polish", ["阴影爪"] = "Shadow Claw",
        ["影击"] = "Shadow Sneak", ["铁头槌"] = "Iron Head", ["光栅加农"] = "Flash Cannon", ["炼狱"] = "Inferno",
        ["妖风"] = "Ominous Wind", ["青色火焰"] = "Blue Flare", ["沸水"] = "Scald", ["强力鞭挞"] = "Power Whip",
        ["木叶锤"] = "Wood Hammer", ["精神切割"] = "Psycho Cut", ["冰柱坠落"] = "Icicle Crash", ["时之咆哮"] = "Roar of Time",
        ["亚空切断"] = "Spacial Rend", ["试刀"] = "Night Slash", ["黑洞"] = "Dark Void", ["草绳结"] = "Grass Knot",
        ["火之牙"] = "Fire Fang", ["冰之牙"] = "Ice Fang", ["雷之牙"] = "Thunder Fang", ["鼓舞士气"] = "Work Up",
        ["重臂锤"] = "Hammer Arm", ["硝化冲锋"] = "Flame Charge", ["火焰之舞"] = "Fiery Dance", ["闪耀种子"] = "Seed Flare",
        ["暗夜爆破"] = "Night Daze", ["冰冷核融"] = "Ice Burn", ["冰结电击"] = "Freeze Shock", ["精神破坏"] = "Psystrike",
        ["创造胜利"] = "V-create", ["蜻蜓返"] = "U-turn", ["交替闪电"] = "Volt Switch", ["烦恼之种"] = "Worry Seed",
        ["潮水"] = "Brine", ["不意打"] = "Sucker Punch", ["清醒拍打"] = "Wake-Up Slap", ["力量交换"] = "Power Swap",
        ["防御交换"] = "Guard Swap", ["心灵交换"] = "Heart Swap", ["液体圈"] = "Aqua Ring", ["欺骗空间"] = "Trick Room",
        ["螺旋球"] = "Gyro Ball", ["隐蔽石砾"] = "Stealth Rock", ["虫蛀"] = "Bug Bite", ["冰结吐息"] = "Frost Breath",
        ["杂耍"] = "Acrobatics", ["援助力量"] = "Stored Power", ["龙之尾"] = "Dragon Tail", ["压路"] = "Bulldoze",
        ["火焰车"] = "Flame Wheel", ["冰冻风"] = "Icy Wind", ["头槌"] = "Headbutt", ["扫荡拍打"] = "Tail Slap",
        ["酸性炸弹"] = "Acid Spray", ["榨取"] = "Wring Out", ["诈骗"] = "Foul Play",
        // The hack replaced some vanilla IDs with Gen 4 moves (Twister → Leaf Storm etc.), or renamed vanilla moves
        ["绿叶风暴"] = "Leaf Storm", ["思念头槌"] = "Zen Headbutt", ["种子爆弹"] = "Seed Bomb", ["烈焰驱动"] = "Flare Blitz",
        ["碎冰飞击"] = "Ice Shard", ["大地力量"] = "Earth Power", ["毒突"] = "Poison Jab", ["吸收"] = "Absorb",
        ["百万吨吸收"] = "Mega Drain", ["花之舞"] = "Petal Dance", ["龙激鳞"] = "Outrage", ["亿万吨吸收"] = "Giga Drain",
        ["能量储存"] = "Stockpile", ["暴走"] = "Thrash",
        ["空气切割"] = "Air Slash", ["龙星群"] = "Draco Meteor", ["阴谋"] = "Nasty Plot", ["寻衅"] = "Torment",
        ["液态尾巴"] = "Aqua Tail", ["狂野迅雷"] = "Wild Charge", ["攀瀑术"] = "Waterfall", ["针刺臂膀"] = "Needle Arm",
        ["高压电击"] = "Volt Tackle", ["忍耐"] = "Endure",
        // Fan and official translations cross over: the hack's "复仇" is the official "报复" (Revenge), and the hack's "报复" is the official "以牙还牙" (Payback)
        ["复仇"] = "Revenge", ["报复"] = "Payback",
    };

    private static readonly Lazy<(Dictionary<string, int> Abilities, Dictionary<string, int> Moves)> Ids = new(() =>
    {
        var en = GameInfo.GetStrings("en");
        return (Resolve(AbilitiesEn, en.abilitylist), Resolve(MovesEn, en.movelist));
    });

    private static Dictionary<string, int> Resolve(Dictionary<string, string> map, string[] english)
    {
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < english.Length; i++)
            index.TryAdd(english[i], i);
        return map.Where(kv => index.ContainsKey(kv.Value)).ToDictionary(kv => kv.Key, kv => index[kv.Value]);
    }

    /// <summary>Official ability ID for a fan translation, 0 if none.</summary>
    public static int Ability(string fanName) => Ids.Value.Abilities.GetValueOrDefault(fanName);

    /// <summary>Official move ID for a fan translation, 0 if none.</summary>
    public static int Move(string fanName) => Ids.Value.Moves.GetValueOrDefault(fanName);

    /// <summary>Entries with no English name found (for testing).</summary>
    public static IEnumerable<string> Unresolved() =>
        AbilitiesEn.Keys.Where(k => Ability(k) == 0).Concat(MovesEn.Keys.Where(k => Move(k) == 0));
}
