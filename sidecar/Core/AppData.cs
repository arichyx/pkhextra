namespace PKHeXtra.Core;

/// <summary>The app's own data folder ~/Library/Application Support/PKHeXtra (settings, save backups, ROM backups).</summary>
public static class AppData
{
    public const string Name = "PKHeXtra";

    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", Name);
}
