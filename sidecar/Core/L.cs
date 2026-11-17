using System.Diagnostics;
using System.Globalization;

namespace PKHeXtra.Core;

/// <summary>界面语言。给用户看的文字都写成 L.T("中文", "English")，两种写在一起，不会漏翻。</summary>
public static class L
{
    /// <summary>现在是不是英文界面（默认中文）。</summary>
    public static bool En { get; set; }

    public static string Code => En ? "en" : "zh";

    public static string T(string zh, string en) => En ? en : zh;

    /// <summary>
    /// 系统首选语言是中文就是 "zh"，否则 "en"。
    /// 读 macOS 的 AppleLanguages：网页里的 navigator.language 不可靠（没有中文本地化的程序里总是英文），
    /// 从访达启动时也没有 LANG 环境变量。
    /// </summary>
    public static string SystemLanguage()
    {
        string? first = null;
        try
        {
            using var p = Process.Start(new ProcessStartInfo("/usr/bin/defaults", ["read", "-g", "AppleLanguages"])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (p is not null)
            {
                // 输出形如 ( "zh-Hans-CN", "en-CN" )
                var output = p.StandardOutput.ReadToEnd();
                p.WaitForExit(2000);
                first = output.Split(['(', ')', ',', '\n'], StringSplitOptions.TrimEntries)
                    .Select(x => x.Trim('"'))
                    .FirstOrDefault(x => x.Length > 0);
            }
        }
        catch
        {
            // 读不到就看 .NET 自己认的语言
        }
        first ??= CultureInfo.CurrentUICulture.Name;
        return first.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh" : "en";
    }
}
