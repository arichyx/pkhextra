using System.Text.Json;
using PKHeX.Core;

namespace PKHeXtra.Sidecar;

/// <summary>
/// 自动读取应用内置的精灵图；开发版读取 vendor/PKHeX 子模块。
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

    public static string? ResolveDefault()
    {
        // 自包含后台位于 .app/Contents/MacOS，图片位于 Contents/Resources/Sprites。
        var bundled = Resolve(Path.Combine(AppContext.BaseDirectory, "..", "Resources", "Sprites"));
        if (bundled is not null)
            return Path.GetFullPath(bundled);
#if DEBUG
        // 不依赖启动时的工作目录，也兼容 dotnet build 到仓库中的其它目录。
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

/// <summary>设置，存在 ~/Library/Application Support/PKHeXtra/settings.json。</summary>
public sealed class Settings
{
    public string? SpriteRoot { get; set; }

    /// <summary>存档 → 手动选的 ROM（三代改版）。</summary>
    public Dictionary<string, string> Roms { get; set; } = [];

    /// <summary>最近打开的存档（新的在前）。</summary>
    public List<string> Recent { get; set; } = [];

    /// <summary>每个存档保留最近几份备份。</summary>
    public int KeepBackups { get; set; } = 3;

    /// <summary>界面语言："zh" 或 "en"。还没选过是 null（界面按系统语言选一个告诉后台）。</summary>
    public string? Language { get; set; }

    /// <summary>临时文件夹里的（测试用的副本、解压出来的）不是真正在玩的存档，不记。</summary>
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
            Recent.RemoveAll(p => string.Equals(p, path, StringComparison.Ordinal) || IsTemp(p)); // 顺便清掉以前混进来的临时文件
            Recent.Insert(0, path);
            if (Recent.Count > 8)
                Recent.RemoveRange(8, Recent.Count - 8);
        }
    }

    public string[] RecentSnapshot()
    {
        lock (Recent)
            return [.. Recent.Where(p => !IsTemp(p))];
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
