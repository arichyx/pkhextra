using System.Text.Json;
using PKHeX.Core;

namespace PKHeXMac.Sidecar;

/// <summary>
/// 从用户自己提供的 PKHeX 仓库里找精灵图（程序本身不带任何图片）。
/// 认这几种目录：仓库根目录 / PKHeX.Drawing.PokeSprite / Resources/img。
/// 文件命名跟 PKHeX 一样：b_{种类}[-{形态}][f].png，闪光图在 “Big Shiny Sprites” 里多一个 s。
/// </summary>
public sealed class SpriteLocator(string? root)
{
    private const string Pokemon = "Big Pokemon Sprites";
    private const string Shiny = "Big Shiny Sprites";
    private const string Items = "Big Items";
    private const string Balls = "ball";

    private readonly Dictionary<string, bool> _exists = [];

    public string? Root { get; } = root;

    public static string? Resolve(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;
        string[] candidates =
        [
            path,
            Path.Combine(path, "Resources", "img"),
            Path.Combine(path, "PKHeX.Drawing.PokeSprite", "Resources", "img"),
            Path.Combine(path, "img"),
        ];
        return candidates.FirstOrDefault(c => Directory.Exists(Path.Combine(c, Pokemon)));
    }

    private string? Find(string folder, string file)
    {
        if (Root is null)
            return null;
        var full = Path.Combine(Root, folder, file);
        if (!_exists.TryGetValue(full, out var ok))
            _exists[full] = ok = File.Exists(full);
        return ok ? full : null;
    }

    public string? For(PKM pk)
    {
        if (Root is null || pk.Species == 0)
            return null;
        if (pk.IsEgg)
            return Find(Pokemon, "b_egg.png");
        var sp = pk.Species;
        var form = pk.Form;
        var female = pk.Gender == 1 ? "f" : "";
        var names = new List<string>();
        if (form != 0)
        {
            names.Add($"b_{sp}-{form}{female}");
            names.Add($"b_{sp}-{form}");
        }
        names.Add($"b_{sp}{female}");
        names.Add($"b_{sp}");

        if (pk.IsShiny)
        {
            foreach (var n in names)
            {
                if (Find(Shiny, n + "s.png") is { } s)
                    return s;
            }
        }
        foreach (var n in names)
        {
            if (Find(Pokemon, n + ".png") is { } s)
                return s;
        }
        return null;
    }

    public string? Item(int item) => item > 0 ? Find(Items, $"bitem_{item}.png") : null;

    public string? Ball(int ball) => ball > 0 ? Find(Balls, $"_ball{ball}.png") : null;
}

/// <summary>设置，存在 ~/Library/Application Support/PKHeXMac/settings.json。</summary>
public sealed class Settings
{
    public string? SpriteRoot { get; set; }

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Library", "Application Support", "PKHeXMac", "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json.Options) ?? new Settings();
        }
        catch
        {
            // 设置坏了就当没有
        }
        return new Settings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json.Options));
    }
}
