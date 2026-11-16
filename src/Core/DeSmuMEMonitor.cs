using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace PKHeXMac.Core;

/// <param name="Running">DeSmuME 进程在不在</param>
/// <param name="HoldsThisSave">DeSmuME 打开着这个存档文件（注意：卸载 ROM 后它也不释放，所以单看这个不够）</param>
/// <param name="Busy">模拟器正在跑游戏（实时 CPU 占用高）</param>
/// <param name="FilesKnown">能不能查到它打开的文件</param>
public sealed record EmulatorStatus(bool Running, bool HoldsThisSave, bool Busy, bool FilesKnown)
{
    public static readonly EmulatorStatus None = new(false, false, false, true);

    /// <summary>游戏正在用这个存档运行，这时保存会被模拟器覆盖。</summary>
    public bool IsPlayingThisSave => Running && Busy && (HoldsThisSave || !FilesKnown);

    /// <summary>模拟器还拿着这个存档，但没在跑（卸载了 ROM 或暂停了）。</summary>
    public bool HoldsButIdle => Running && HoldsThisSave && !Busy;
}

/// <summary>判断 DeSmuME 是不是正在用某个存档跑游戏。</summary>
public static class DeSmuMEMonitor
{
    /// <summary>超过一个核心的 10% 就算“在跑游戏”。DS 模拟实际要高得多，暂停/卸载时接近 0。</summary>
    private const double BusyThreshold = 0.10;

    public static EmulatorStatus Check(string? savePath, int sampleMs = 500)
    {
        List<Process> procs;
        try
        {
            procs = Process.GetProcesses().Where(IsDeSmuME).ToList();
        }
        catch
        {
            return EmulatorStatus.None;
        }
        if (procs.Count == 0)
            return EmulatorStatus.None;

        bool busy = IsBusy(procs, sampleMs);
        var open = GetOpenFiles(procs.Select(p => p.Id));
        bool holds = savePath is not null && open is not null && open.Any(f => SamePath(f, savePath));
        return new EmulatorStatus(true, holds, busy, open is not null);
    }

    private static bool IsDeSmuME(Process p)
    {
        try { return p.ProcessName.Contains("DeSmuME", StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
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
            return true; // 测不出来就当它在跑，宁可多提醒一次
        }
    }

    /// <summary>用 lsof 查进程打开的文件。失败返回 null。</summary>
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
            // 不设 UTF-8 的话，从 Finder 启动时 lsof 会把中文文件名转义成 \xe5\x8f…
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
        // 万一还是被转义了，按 UTF-8 字节还原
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
