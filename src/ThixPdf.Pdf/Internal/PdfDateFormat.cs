using System.Globalization;

namespace ThixPdf.Pdf.Internal;

/// <summary>PDF date strings: D:YYYYMMDDHHmmSSOHH'mm'.</summary>
internal static class PdfDateFormat
{
    public static string Format(DateTimeOffset value)
    {
        var offset = value.Offset;
        var sign = offset < TimeSpan.Zero ? '-' : '+';
        var absolute = offset.Duration();
        return string.Create(CultureInfo.InvariantCulture, $"D:{value:yyyyMMddHHmmss}{sign}{absolute.Hours:00}'{absolute.Minutes:00}'");
    }

    public static DateTimeOffset? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var s = text.Trim();
        if (s.StartsWith("D:", StringComparison.Ordinal))
        {
            s = s[2..];
        }

        var digits = 0;
        while (digits < s.Length && digits < 14 && char.IsAsciiDigit(s[digits]))
        {
            digits++;
        }

        if (digits < 4)
        {
            return null;
        }

        int Part(int start, int length, int fallback)
        {
            return start + length <= digits ? int.Parse(s.AsSpan(start, length), CultureInfo.InvariantCulture) : fallback;
        }

        var year = Part(0, 4, 1);
        var month = Math.Clamp(Part(4, 2, 1), 1, 12);
        var day = Math.Clamp(Part(6, 2, 1), 1, DateTime.DaysInMonth(Math.Clamp(year, 1, 9999), month));
        var hour = Math.Clamp(Part(8, 2, 0), 0, 23);
        var minute = Math.Clamp(Part(10, 2, 0), 0, 59);
        var second = Math.Clamp(Part(12, 2, 0), 0, 59);

        var offset = TimeSpan.Zero;
        var rest = s[digits..];
        if (rest.Length > 0 && (rest[0] == '+' || rest[0] == '-'))
        {
            var offsetDigits = new string(rest.Where(char.IsAsciiDigit).ToArray());
            var hours = offsetDigits.Length >= 2 ? int.Parse(offsetDigits[..2], CultureInfo.InvariantCulture) : 0;
            var minutes = offsetDigits.Length >= 4 ? int.Parse(offsetDigits.Substring(2, 2), CultureInfo.InvariantCulture) : 0;
            offset = new TimeSpan(Math.Clamp(hours, 0, 14), Math.Clamp(minutes, 0, 59), 0);
            if (rest[0] == '-')
            {
                offset = -offset;
            }
        }

        try
        {
            return new DateTimeOffset(Math.Clamp(year, 1, 9999), month, day, hour, minute, second, offset);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
