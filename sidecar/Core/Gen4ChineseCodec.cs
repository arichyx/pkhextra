using System.Buffers.Binary;
using System.Reflection;
using PKHeX.Core;

namespace PKHeXtra.Core;

/// <summary>
/// Character table of the Simplified Chinese fan translation of Pokémon Platinum.
/// The Gen 4 fan translation squeezed Chinese characters into the code range originally used for Korean; PKHeX decodes with the official table and shows Korean garbage.
/// The table comes from a Chinese save editor (pokesavplat's data.dat, table "Pl").
/// </summary>
public static class Gen4ChineseCodec
{
    private const ushort Terminator = 0xFFFF;
    private const ushort HackRangeStart = 0x0400; // In the official table this range is Korean
    private static readonly Dictionary<ushort, string> CodeToText = [];
    private static readonly Dictionary<char, ushort> CharToCode = [];
    private static readonly ushort HackRangeEnd;

    static Gen4ChineseCodec()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PKHeXtra.pt_zh_table.txt")
            ?? throw new InvalidOperationException("Missing fan-translation character table resource");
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

    /// <summary>Whether this text uses the fan-translation encoding (contains codes from the table's Chinese range).</summary>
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
            // Characters not in the table fall back to the official table
            BinaryPrimitives.WriteUInt16LittleEndian(one, c);
            BinaryPrimitives.WriteUInt16LittleEndian(one[2..], Terminator);
            sb.Append(StringConverter4.GetString(one));
        }
        return sb.ToString();
    }

    /// <summary>Writes the text into data using the fan-translation table. Returns false with a reason for a character it doesn't know.</summary>
    public static bool TrySetString(Span<byte> data, string value, int maxLength, int language, out string error)
    {
        var codes = new List<ushort>();
        Span<byte> tmp = stackalloc byte[8];
        foreach (var rune in value.EnumerateRunes())
        {
            if (!rune.IsBmp)
            {
                error = L.T($"“{rune}” 不在白金汉化版的字库里", $"“{rune}” is not in the Platinum fan translation's font");
                return false;
            }
            var ch = (char)rune.Value;
            if (TryEncodeChar(ch, out var code))
            {
                codes.Add(code);
                continue;
            }
            // In the official table (kana, letters, symbols)
            tmp.Fill(0xFF);
            StringConverter4.SetString(tmp, ch.ToString(), 1, language, StringConverterOption.None);
            var std = BinaryPrimitives.ReadUInt16LittleEndian(tmp);
            if (std != Terminator && std != 0 && StringConverter4.GetString(tmp) == ch.ToString())
            {
                codes.Add(std);
                continue;
            }
            error = L.T($"“{ch}” 不在白金汉化版的字库里", $"“{ch}” is not in the Platinum fan translation's font");
            return false;
        }
        if (codes.Count > maxLength)
        {
            error = L.T($"太长了（最多 {maxLength} 个字）", $"Too long (at most {maxLength} characters)");
            return false;
        }
        if ((codes.Count + 1) * 2 > data.Length)
        {
            error = L.T("太长了", "Too long");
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
        // Try both half-width and full-width forms
        if (ch is >= '!' and <= '~' && CharToCode.TryGetValue((char)(ch + 0xFEE0), out code))
            return true;
        if (ch is >= '！' and <= '～' && CharToCode.TryGetValue((char)(ch - 0xFEE0), out code))
            return true;
        if (ch == ' ' && CharToCode.TryGetValue('　', out code))
            return true;
        return false;
    }
}
