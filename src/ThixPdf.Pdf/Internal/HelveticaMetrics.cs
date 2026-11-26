namespace ThixPdf.Pdf.Internal;

/// <summary>Advance widths of the standard Helvetica font (AFM, 1/1000 em) and the WinAnsi character set.</summary>
internal static class HelveticaMetrics
{
    public const double Ascent = 0.77;
    public const double Descent = 0.23;
    public const double LineHeight = 1.2;

    private static readonly short[] AsciiWidths =
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278, // 32-47
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556, // 48-63
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, // 64-79
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556, // 80-95
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556, // 96-111
        556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584,      // 112-126
    ];

    private static readonly short[] Latin1Widths =
    [
        278, 333, 556, 556, 556, 556, 260, 556, 333, 737, 370, 556, 584, 333, 737, 333, // 160-175
        400, 584, 333, 333, 333, 556, 537, 278, 333, 333, 365, 556, 834, 834, 834, 611, // 176-191
        667, 667, 667, 667, 667, 667, 1000, 722, 667, 667, 667, 667, 278, 278, 278, 278, // 192-207
        722, 722, 778, 778, 778, 778, 778, 584, 778, 722, 722, 722, 722, 667, 667, 611, // 208-223
        556, 556, 556, 556, 556, 556, 889, 500, 556, 556, 556, 556, 278, 278, 278, 278, // 224-239
        556, 556, 556, 556, 556, 556, 556, 584, 611, 556, 556, 556, 556, 500, 556, 500, // 240-255
    ];

    /// <summary>The characters of the Windows-1252 range 0x80-0x9F that WinAnsiEncoding defines, with their widths.</summary>
    private static readonly Dictionary<char, short> Windows1252Extras = new()
    {
        ['€'] = 556, ['‚'] = 222, ['ƒ'] = 556, ['„'] = 333, ['…'] = 1000, ['†'] = 556, ['‡'] = 556, ['ˆ'] = 333,
        ['‰'] = 1000, ['Š'] = 667, ['‹'] = 333, ['Œ'] = 1000, ['Ž'] = 611, ['‘'] = 222, ['’'] = 222, ['“'] = 333,
        ['”'] = 333, ['•'] = 350, ['–'] = 556, ['—'] = 1000, ['˜'] = 333, ['™'] = 1000, ['š'] = 500, ['›'] = 333,
        ['œ'] = 944, ['ž'] = 500, ['Ÿ'] = 667,
    };

    private static readonly Dictionary<char, byte> Windows1252Codes = new()
    {
        ['€'] = 0x80, ['‚'] = 0x82, ['ƒ'] = 0x83, ['„'] = 0x84, ['…'] = 0x85, ['†'] = 0x86, ['‡'] = 0x87, ['ˆ'] = 0x88,
        ['‰'] = 0x89, ['Š'] = 0x8A, ['‹'] = 0x8B, ['Œ'] = 0x8C, ['Ž'] = 0x8E, ['‘'] = 0x91, ['’'] = 0x92, ['“'] = 0x93,
        ['”'] = 0x94, ['•'] = 0x95, ['–'] = 0x96, ['—'] = 0x97, ['˜'] = 0x98, ['™'] = 0x99, ['š'] = 0x9A, ['›'] = 0x9B,
        ['œ'] = 0x9C, ['ž'] = 0x9E, ['Ÿ'] = 0x9F,
    };

    /// <summary>The WinAnsiEncoding byte of a character ('?' if it has none).</summary>
    public static byte ToWinAnsi(char c)
    {
        if (c is >= (char)32 and <= (char)126 or >= (char)160 and <= (char)255)
        {
            return (byte)c;
        }

        return Windows1252Codes.TryGetValue(c, out var code) ? code : (byte)'?';
    }

    /// <summary>True if the character exists in WinAnsiEncoding (and therefore in the standard Helvetica font).</summary>
    public static bool CanEncode(char c)
    {
        return c is >= (char)32 and <= (char)126 or >= (char)160 and <= (char)255 || Windows1252Extras.ContainsKey(c);
    }

    public static bool CanEncode(string text)
    {
        foreach (var c in text)
        {
            if (c is '\r' or '\n' or '\t')
            {
                continue;
            }

            if (!CanEncode(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Width of a character in 1/1000 em.</summary>
    public static int Width(char c)
    {
        if (c is >= (char)32 and <= (char)126)
        {
            return AsciiWidths[c - 32];
        }

        if (c is >= (char)160 and <= (char)255)
        {
            return Latin1Widths[c - 160];
        }

        return Windows1252Extras.TryGetValue(c, out var width) ? width : 556;
    }

    /// <summary>Width of a string in em.</summary>
    public static double MeasureEm(string text)
    {
        var total = 0;
        foreach (var c in text)
        {
            total += Width(c);
        }

        return total / 1000.0;
    }

    /// <summary>Replaces characters the standard font cannot show by '?'.</summary>
    public static string Sanitize(string text)
    {
        return string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                var c = source[i];
                span[i] = c is '\r' or '\n' || CanEncode(c) ? c : c == '\t' ? ' ' : '?';
            }
        });
    }
}
