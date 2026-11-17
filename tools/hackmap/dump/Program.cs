using System.Text.Json;
using PKHeX.Core;
using PKHeXtra.Core;

// 用法：dotnet run --project tools/hackmap/dump -- <改版.gba> <输出.json>
if (args.Length != 2)
{
    Console.Error.WriteLine("用法：dump <改版.gba> <输出.json>");
    return 2;
}
Names.Init();
var rom = Gen3Rom.TryLoad(args[0], out var error) ?? throw new InvalidOperationException(error);
var en = GameInfo.GetStrings("en");
var s = GameInfo.Strings;

// 每个种类在各世代可能有的特性（并集），用来核对改版特性
var tables = new IPersonalTable[] { PersonalTable.B2W2, PersonalTable.USUM, PersonalTable.SWSH, PersonalTable.SV };
var speciesAbilities = new Dictionary<int, int[]>();
for (int sp = 1; sp < s.specieslist.Length; sp++)
{
    var set = new HashSet<int>();
    foreach (var t in tables)
    {
        if (sp > t.MaxSpeciesID)
            continue;
        if (t[sp] is IPersonalAbility12H h)
            set.UnionWith([h.Ability1, h.Ability2, h.AbilityH]);
        else if (t[sp] is IPersonalAbility12 a)
            set.UnionWith([a.Ability1, a.Ability2]);
    }
    set.Remove(0);
    speciesAbilities[sp] = [.. set];
}

var doc = new
{
    official = new
    {
        moves = s.movelist,
        movesEn = en.movelist,
        // 五代的属性（还没有妖精属性，和这类改版一致）
        moveTypes = Enumerable.Range(0, s.movelist.Length)
            .Select(i => (int)MoveInfo.GetType((ushort)i, i <= 559 ? EntityContext.Gen5 : EntityContext.Gen9)).ToArray(),
        abilities = s.abilitylist,
        items = s.itemlist,
        itemsEn = en.itemlist,
        items3 = Enumerable.Range(0, 377).Select(Names.Item3).ToArray(),
        species = s.specieslist,
        speciesAbilities,
    },
    rom = new
    {
        title = rom.Title,
        moves = rom.AllMoves().ToDictionary(x => x.Id.ToString(), x => x.Name),
        abilities = rom.AllAbilities().ToDictionary(x => x.Id.ToString(), x => x.Name),
        items = rom.AllItems().ToDictionary(x => x.Id.ToString(), x => x.Name),
        national = Enumerable.Range(1, rom.SpeciesCount - 1).ToDictionary(i => i.ToString(), i => (int)rom.National(i).Species),
    },
};
File.WriteAllText(args[1], JsonSerializer.Serialize(doc));
return 0;
