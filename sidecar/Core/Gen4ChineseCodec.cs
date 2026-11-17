using System.Buffers.Binary;
using System.Reflection;
using PKHeX.Core;

namespace PKHeXtra.Core;

/// <summary>
/// 《口袋妖怪白金 简体中文版》汉化码表。
/// 四代汉化版把汉字塞进了原本韩文字符的编码区，PKHeX 按官方码表解码会显示成韩文乱码。
/// 码表取自你电脑上的中文修改器（pokesavplat 的 data.dat，表名 “Pl”）。
/// </summary>
public static class Gen4ChineseCodec
{
    private const ushort Terminator = 0xFFFF;
    private const ushort HackRangeStart = 0x0400; // 官方码表里这一段是韩文
    private static readonly Dictionary<ushort, string> CodeToText = [];
    private static readonly Dictionary<char, ushort> CharToCode = [];
    private static readonly ushort HackRangeEnd;

    static Gen4ChineseCodec()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PKHeXtra.pt_zh_table.txt")
            ?? throw new InvalidOperationException("缺少汉化码表资源");
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            var tab = line.IndexOf('\t');
            if (tab <= 0)
                continue;
            var text = line[(tab + 1)..];
            if (text.Length == 0)
                continue;
            var code = Convert.ToUInt16(line[..tab], 16);
            CodeToText[code] = text;
            if (text.Length == 1)
                CharToCode.TryAdd(text[0], code);
            if (code > HackRangeEnd)
                HackRangeEnd = code;
        }
    }

    /// <summary>这段文字是否用了汉化编码（含有码表里的汉字区编码）。</summary>
    public static bool UsesHackCodes(ReadOnlySpan<byte> data)
    {
        for (int i = 0; i + 1 < data.Length; i += 2)
        {
            var c = BinaryPrimitives.ReadUInt16LittleEndian(data[i..]);
            if (c == Terminator)
                return false;
            if (c >= HackRangeStart && c <= HackRangeEnd && CodeToText.ContainsKey(c))
                return true;
        }
        return false;
    }

    public static string GetString(ReadOnlySpan<byte> data)
    {
        var sb = new System.Text.StringBuilder();
        Span<byte> one = stackalloc byte[4];
        for (int i = 0; i + 1 < data.Length; i += 2)
        {
            var c = BinaryPrimitives.ReadUInt16LittleEndian(data[i..]);
            if (c is Terminator or 0)
                break;
            if (CodeToText.TryGetValue(c, out var s))
            {
                sb.Append(s);
                continue;
            }
            // 码表里没有的字符，退回官方码表
            BinaryPrimitives.WriteUInt16LittleEndian(one, c);
            BinaryPrimitives.WriteUInt16LittleEndian(one[2..], Terminator);
            sb.Append(StringConverter4.GetString(one));
        }
        return sb.ToString();
    }

    /// <summary>把文字按汉化码表写进 data。不认识的字返回 false 并给出原因。</summary>
    public static bool TrySetString(Span<byte> data, string value, int maxLength, int language, out string error)
    {
        var codes = new List<ushort>();
        Span<byte> tmp = stackalloc byte[8];
        foreach (var rune in value.EnumerateRunes())
        {
            if (!rune.IsBmp)
            {
                error = $"“{rune}” 不在白金汉化版的字库里";
                return false;
            }
            var ch = (char)rune.Value;
            if (TryEncodeChar(ch, out var code))
            {
                codes.Add(code);
                continue;
            }
            // 官方码表里有的（假名、字母、符号）
            tmp.Fill(0xFF);
            StringConverter4.SetString(tmp, ch.ToString(), 1, language, StringConverterOption.None);
            var std = BinaryPrimitives.ReadUInt16LittleEndian(tmp);
            if (std != Terminator && std != 0 && StringConverter4.GetString(tmp) == ch.ToString())
            {
                codes.Add(std);
                continue;
            }
            error = $"“{ch}” 不在白金汉化版的字库里";
            return false;
        }
        if (codes.Count > maxLength)
        {
            error = $"太长了（最多 {maxLength} 个字）";
            return false;
        }
        if ((codes.Count + 1) * 2 > data.Length)
        {
            error = "太长了";
            return false;
        }
        for (int i = 0; i < codes.Count; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(data[(i * 2)..], codes[i]);
        BinaryPrimitives.WriteUInt16LittleEndian(data[(codes.Count * 2)..], Terminator);
        error = "";
        return true;
    }

    public static bool CanEncode(string value) =>
        value.All(ch => TryEncodeChar(ch, out _));

    private static bool TryEncodeChar(char ch, out ushort code)
    {
        if (CharToCode.TryGetValue(ch, out code))
            return true;
        // 半角 ↔ 全角 都试一下
        if (ch is >= '!' and <= '~' && CharToCode.TryGetValue((char)(ch + 0xFEE0), out code))
            return true;
        if (ch is >= '！' and <= '～' && CharToCode.TryGetValue((char)(ch - 0xFEE0), out code))
            return true;
        if (ch == ' ' && CharToCode.TryGetValue('　', out code))
            return true;
        return false;
    }
}
