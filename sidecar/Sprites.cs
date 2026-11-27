using System.Text.Json;
using PKHeX.Core;

namespace PKHeXtra.Sidecar;

/// <summary>
/// Finds the bundled sprites automatically; the dev build reads the vendor/PKHeX submodule.
/// Accepted folders: repo root / PKHeX.Drawing.PokeSprite / Resources/img.
/// File names follow PKHeX: b_{species}[-{form}][f].png; shiny images live in "Big Shiny Sprites" with an extra s.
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

    public static string? ResolveDefault()
    {
        // The self-contained backend sits in .app/Contents/MacOS and the sprites in Contents/Resources/Sprites.
        var bundled = Resolve(Path.Combine(AppContext.BaseDirectory, "..", "Resources", "Sprites"));
        if (bundled is not null)
            return Path.GetFullPath(bundled);
#if DEBUG
        // Independent of the working directory; also works when dotnet build outputs elsewhere in the repo.
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var source = Resolve(Path.Combine(dir.FullName, "vendor", "PKHeX"));
            if (source is not null)
                return source;
        }
#endif
        return null;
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

    public string? For(PKM pk) => For(pk.Species, pk.Form, pk.Gender == 1, pk.IsShiny, pk.IsEgg);

    public string? For(ushort sp, byte form, bool isFemale, bool shiny, bool egg)
    {
        if (Root is null || sp == 0)
            return null;
        if (egg)
            return Find(Pokemon, "b_egg.png");
        var female = isFemale ? "f" : "";
        var names = new List<string>();
        if (form != 0)
        {
            names.Add($"b_{sp}-{form}{female}");
            names.Add($"b_{sp}-{form}");
        }
        names.Add($"b_{sp}{female}");
        names.Add($"b_{sp}");

        if (shiny)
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

/// <summary>Settings, stored in ~/Library/Application Support/PKHeXtra/settings.json.</summary>
public sealed class Settings
{
    public string? SpriteRoot { get; set; }

    /// <summary>Save → the ROM picked by hand (Gen 3 hacks).</summary>
    public Dictionary<string, string> Roms { get; set; } = [];

    /// <summary>Recently opened saves, newest first.</summary>
    public List<string> Recent { get; set; } = [];

    /// <summary>How many recent backups to keep per save.</summary>
    public int KeepBackups { get; set; } = 3;

    /// <summary>UI language: "zh" or "en". Null until the user picks one (the UI then picks from the system language and tells the backend).</summary>
    public string? Language { get; set; }

    /// <summary>Files in temp folders (test copies, extracted files) aren't saves being played; don't record them.</summary>
    private static bool IsTemp(string path) =>
        path.StartsWith(Path.GetTempPath(), StringComparison.Ordinal)
        || path.StartsWith("/tmp/", StringComparison.Ordinal)
        || path.StartsWith("/private/tmp/", StringComparison.Ordinal)
        || path.StartsWith("/var/folders/", StringComparison.Ordinal)
        || path.StartsWith("/private/var/folders/", StringComparison.Ordinal);

    public void AddRecent(string path)
    {
        if (IsTemp(path))
            return;
        lock (Recent)
        {
            Recent.RemoveAll(p => string.Equals(p, path, StringComparison.Ordinal));
            Recent.Insert(0, path);
            if (Recent.Count > 8)
                Recent.RemoveRange(8, Recent.Count - 8);
        }
    }

    public string[] RecentSnapshot()
    {
        lock (Recent)
            return [.. Recent];
    }

    private static readonly string FilePath = Path.Combine(PKHeXtra.Core.AppData.Folder, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json.Options) ?? new Settings();
        }
        catch
        {
            // Broken settings are treated as missing
        }
        return new Settings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json.Options));
    }
}
