using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace PKHeXtra.Core;

/// <param name="Running">Whether the emulator process is running</param>
/// <param name="HoldsThisSave">The emulator has this save file open (DeSmuME doesn't release it after unloading the ROM, so this alone isn't enough)</param>
/// <param name="Busy">The emulator is running a game (high live CPU usage)</param>
/// <param name="FilesKnown">Whether its open files can be queried</param>
/// <param name="Name">DeSmuME or mGBA</param>
public sealed record EmulatorStatus(bool Running, bool HoldsThisSave, bool Busy, bool FilesKnown, string Name = "DeSmuME")
{
    public static readonly EmulatorStatus None = new(false, false, false, true);

    /// <summary>A game is running with this save; saving now would be overwritten by the emulator.</summary>
    public bool IsPlayingThisSave => Running && (IsMGBA
        ? HoldsThisSave || (!FilesKnown && Busy)   // mGBA releases the save file once the game is closed
        : Busy && (HoldsThisSave || !FilesKnown));

    private bool IsMGBA => Name == "mGBA";
}

/// <summary>Decides whether an emulator (DeSmuME / mGBA) is running a game with a given save.</summary>
public static class DeSmuMEMonitor
{
    /// <summary>More than 10% of one core counts as "running a game". DS emulation uses far more; when paused or unloaded it is near 0.</summary>
    private const double BusyThreshold = 0.10;

    public static EmulatorStatus Check(string? savePath, int sampleMs = 500)
    {
        List<(string Name, Process P)> procs;
        try
        {
            procs = Process.GetProcesses()
                .Select(p => (Name: EmulatorName(p), P: p))
                .Where(x => x.Name is not null)
                .Select(x => (x.Name!, x.P))
                .ToList();
        }
        catch
        {
            return EmulatorStatus.None;
        }
        if (procs.Count == 0)
            return EmulatorStatus.None;

        // With several emulators open, prefer the one holding this save; if none holds it, guess by extension
        var groups = procs.GroupBy(x => x.Name).ToList();
        var openByName = groups.ToDictionary(g => g.Key, g => GetOpenFiles(g.Select(x => x.P.Id)));
        bool Holds(string name) => savePath is not null && openByName[name] is { } open && open.Any(f => SamePath(f, savePath));
        string preferred = savePath is not null && savePath.EndsWith(".sav", StringComparison.OrdinalIgnoreCase) ? "mGBA" : "DeSmuME";
        var chosen = groups.FirstOrDefault(g => Holds(g.Key))
            ?? groups.FirstOrDefault(g => g.Key == preferred)
            ?? groups[0];

        bool busy = IsBusy(chosen.Select(x => x.P).ToList(), sampleMs);
        var files = openByName[chosen.Key];
        return new EmulatorStatus(true, Holds(chosen.Key), busy, files is not null, chosen.Key);
    }

    private static string? EmulatorName(Process p)
    {
        try
        {
            var n = p.ProcessName;
            if (n.Contains("DeSmuME", StringComparison.OrdinalIgnoreCase))
                return "DeSmuME";
            if (n.Equals("mGBA", StringComparison.OrdinalIgnoreCase))
                return "mGBA";
            return null;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsBusy(List<Process> procs, int sampleMs)
    {
        try
        {
            var before = procs.Sum(p => p.TotalProcessorTime.TotalMilliseconds);
            var sw = Stopwatch.StartNew();
            Thread.Sleep(sampleMs);
            foreach (var p in procs)
                p.Refresh();
            var after = procs.Sum(p => p.TotalProcessorTime.TotalMilliseconds);
            return (after - before) / sw.Elapsed.TotalMilliseconds >= BusyThreshold;
        }
        catch
        {
            return true; // If it can't be measured, assume it is running; better to warn once too often
        }
    }

    /// <summary>Uses lsof to list the files a process has open. Returns null on failure.</summary>
    private static List<string>? GetOpenFiles(IEnumerable<int> pids)
    {
        try
        {
            var psi = new ProcessStartInfo("/usr/sbin/lsof", $"-Fn -p {string.Join(",", pids)}")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                StandardOutputEncoding = Encoding.UTF8,
            };
            // Without UTF-8, lsof escapes Chinese file names to \xe5\x8f… when launched from Finder
            psi.Environment["LC_ALL"] = "en_US.UTF-8";
            using var lsof = Process.Start(psi);
            if (lsof is null)
                return null;
            var output = lsof.StandardOutput.ReadToEnd();
            if (!lsof.WaitForExit(5000))
            {
                try { lsof.Kill(); } catch { /* ignore */ }
                return null;
            }
            return output.Split('\n')
                .Where(l => l.StartsWith('n'))
                .Select(l => Unescape(l[1..]))
                .ToList();
        }
        catch
        {
            return null;
        }
    }

    private static string Unescape(string s)
    {
        if (!s.Contains("\\x"))
            return s;
        // In case it was escaped anyway, restore from the UTF-8 bytes
        var bytes = new List<byte>();
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '\\' && i + 3 < s.Length && s[i + 1] == 'x'
                && byte.TryParse(s.AsSpan(i + 2, 2), System.Globalization.NumberStyles.HexNumber, null, out var b))
            {
                bytes.Add(b);
                i += 3;
            }
            else
            {
                bytes.AddRange(Encoding.UTF8.GetBytes(s[i].ToString()));
            }
        }
        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    private static string Normalize(string path)
    {
        var full = Path.GetFullPath(path).Normalize(NormalizationForm.FormC);
        return Regex.Replace(full, "^/private(?=/(tmp|var)/)", "");
    }

    private static bool SamePath(string a, string b)
    {
        try { return string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }
}
