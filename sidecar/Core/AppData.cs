namespace PKHeXtra.Core;

/// <summary>程序自己的数据文件夹 ~/Library/Application Support/PKHeXtra（设置、存档备份、ROM 备份）。</summary>
public static class AppData
{
    public const string Name = "PKHeXtra";

    /// <summary>改名前（PKHeX Mac）用的文件夹名。</summary>
    private const string OldName = "PKHeXMac";

    public static string Folder { get; } = Init();

    private static string Init()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support");
        var dir = Path.Combine(root, Name);
        var old = Path.Combine(root, OldName);
        try
        {
            // 第一次用新名字启动：把旧文件夹整个搬过来。新的已经有了就不动旧的
            if (!Directory.Exists(dir) && Directory.Exists(old))
                Directory.Move(old, dir);
        }
        catch
        {
            // 搬不动就用新的空文件夹，旧的原样留着
        }
        return dir;
    }
}
