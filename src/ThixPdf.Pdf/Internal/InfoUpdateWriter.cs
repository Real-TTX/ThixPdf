using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ThixPdf.Pdf.Internal;

/// <summary>
/// Writes a new document information dictionary as an incremental update (new object, xref section, trailer with
/// /Prev) behind an unencrypted file that PDFium saved. PDFium has no API to set metadata; appending an update keeps
/// everything else byte-identical (and existing digital signatures valid).
/// </summary>
internal static partial class InfoUpdateWriter
{
    /// <summary>Returns the updated bytes, or null if the trailer could not be understood.</summary>
    public static byte[]? Append(byte[] pdf, PdfMetadata metadata)
    {
        var tailStart = Math.Max(0, pdf.Length - 4096);
        var tail = Encoding.Latin1.GetString(pdf, tailStart, pdf.Length - tailStart);
        var startXref = tail.LastIndexOf("startxref", StringComparison.Ordinal);
        if (startXref < 0)
        {
            return null;
        }

        var previous = NumberPattern().Match(tail[(startXref + "startxref".Length)..]);
        if (!previous.Success || !long.TryParse(previous.Groups[1].Value, CultureInfo.InvariantCulture, out var previousOffset) || previousOffset >= pdf.Length)
        {
            return null;
        }

        // Classic file: "trailer << … >>" right before startxref; cross-reference stream: the dictionary of the
        // stream object at the startxref offset holds the same entries.
        var trailerStart = tail.LastIndexOf("trailer", startXref, StringComparison.Ordinal);
        var trailer = trailerStart >= 0 && tailStart + trailerStart > previousOffset
            ? tail[trailerStart..startXref]
            : Encoding.Latin1.GetString(pdf, (int)previousOffset, (int)Math.Min(4096, pdf.Length - previousOffset));
        var size = SizePattern().Match(trailer);
        var root = RootPattern().Match(trailer);
        if (!size.Success || !root.Success || trailer.Contains("/Encrypt", StringComparison.Ordinal))
        {
            return null;
        }

        var objectNumber = int.Parse(size.Groups[1].Value, CultureInfo.InvariantCulture);
        var id = IdPattern().Match(trailer);
        var builder = new StringBuilder();
        builder.Append('\n');
        var objectOffset = pdf.Length + builder.Length;
        builder.Append(CultureInfo.InvariantCulture, $"{objectNumber} 0 obj\n<<");
        AppendText(builder, "Title", metadata.Title);
        AppendText(builder, "Author", metadata.Author);
        AppendText(builder, "Subject", metadata.Subject);
        AppendText(builder, "Keywords", metadata.Keywords);
        AppendText(builder, "Creator", metadata.Creator);
        AppendText(builder, "Producer", metadata.Producer);
        AppendDate(builder, "CreationDate", metadata.CreationDate);
        AppendDate(builder, "ModDate", metadata.ModDate);
        builder.Append(" >>\nendobj\n");
        var xrefOffset = pdf.Length + builder.Length;
        builder.Append(CultureInfo.InvariantCulture, $"xref\n0 1\n0000000000 65535 f \n{objectNumber} 1\n{objectOffset:D10} 00000 n \n");
        builder.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objectNumber + 1} /Root {root.Groups[1].Value} /Info {objectNumber} 0 R");
        if (id.Success)
        {
            builder.Append(" /ID ").Append(id.Groups[1].Value);
        }

        builder.Append(CultureInfo.InvariantCulture, $" /Prev {previous.Groups[1].Value} >>\nstartxref\n{xrefOffset}\n%%EOF\n");
        var update = Encoding.ASCII.GetBytes(builder.ToString());
        var result = new byte[pdf.Length + update.Length];
        pdf.CopyTo(result, 0);
        update.CopyTo(result, pdf.Length);
        return result;
    }

    private static void AppendText(StringBuilder builder, string key, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        // UTF-16BE with byte order mark, hex encoded: valid for every character.
        builder.Append(" /").Append(key).Append(" <FEFF");
        foreach (var c in value)
        {
            builder.Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
        }

        builder.Append('>');
    }

    private static void AppendDate(StringBuilder builder, string key, DateTimeOffset? value)
    {
        if (value is { } date)
        {
            builder.Append(" /").Append(key).Append(" (").Append(PdfDateFormat.Format(date)).Append(')');
        }
    }

    [GeneratedRegex(@"/Size\s+(\d+)")]
    private static partial Regex SizePattern();

    [GeneratedRegex(@"/Root\s+(\d+\s+\d+\s+R)")]
    private static partial Regex RootPattern();

    [GeneratedRegex(@"/ID\s*(\[[^\]]*\])")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^\s*(\d+)")]
    private static partial Regex NumberPattern();
}
