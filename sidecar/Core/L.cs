using System.Diagnostics;
using System.Globalization;

namespace PKHeXtra.Core;

/// <summary>界面语言。给用户看的文字都写成 L.T("中文", "English")，两种写在一起，不会漏翻。</summary>
public static class L
{
    /// <summary>Whether the UI is English (Chinese by default).</summary>
    public static bool En { get; set; }

    public static string Code => En ? "en" : "zh";

    public static string T(string zh, string en) => En ? en : zh;

    /// <summary>
    /// "zh" if the system's preferred language is Chinese, otherwise "en".
    /// Reads macOS AppleLanguages: navigator.language in the WebView is unreliable (always English in a program with no Chinese localization),
    /// and there is no LANG environment variable when launched from Finder.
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
                // Output looks like ( "zh-Hans-CN", "en-CN" )
                var output = p.StandardOutput.ReadToEnd();
                p.WaitForExit(2000);
                first = output.Split(['(', ')', ',', '\n'], StringSplitOptions.TrimEntries)
                    .Select(x => x.Trim('"'))
                    .FirstOrDefault(x => x.Length > 0);
            }
        }
        catch
        {
            // If it can't be read, use the language .NET itself reports
        }
        first ??= CultureInfo.CurrentUICulture.Name;
        return first.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh" : "en";
    }
}
