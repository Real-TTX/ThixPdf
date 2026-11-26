using System.Globalization;
using System.Text;

namespace ThixPdf.Pdf.Internal;

/// <summary>
/// Appearance stream content for new form fields, drawn in a box of w × h (origin bottom-left). Text uses the
/// /Helv font (Helvetica, WinAnsiEncoding) and check marks the /ZaDb font (ZapfDingbats) of the form's /DR.
/// </summary>
internal static class FieldAppearances
{
    private const string BorderColor = "0.4 G";

    public static double AutoFontSize(double height, bool multiline)
    {
        return multiline ? 10 : Math.Clamp((height - 4) * 0.72, 4, 12);
    }

    public static string Border(double w, double h) => $"q {BorderColor} 1 w 0.5 0.5 {F(w - 1)} {F(h - 1)} re S Q\n";

    public static string TextField(double w, double h, string text, double fontSize, bool multiline)
    {
        var builder = new StringBuilder(Border(w, h));
        builder.Append("/Tx BMC\nq\n");
        builder.Append(CultureInfo.InvariantCulture, $"1 1 {F(w - 2)} {F(h - 2)} re W n\n");
        if (text.Length > 0)
        {
            builder.Append(CultureInfo.InvariantCulture, $"BT\n/Helv {F(fontSize)} Tf\n0 g\n");
            if (multiline)
            {
                var lines = TextLayout.Wrap(HelveticaMetrics.Sanitize(text), line => HelveticaMetrics.MeasureEm(line) * fontSize, Math.Max(1, w - 4));
                var y = h - 2 - fontSize * 0.9;
                foreach (var line in lines)
                {
                    builder.Append(CultureInfo.InvariantCulture, $"1 0 0 1 2 {F(y)} Tm\n{Literal(line)} Tj\n");
                    y -= fontSize * 1.15;
                }
            }
            else
            {
                var y = (h - fontSize * 0.7) / 2;
                builder.Append(CultureInfo.InvariantCulture, $"2 {F(y)} Td\n{Literal(text.Replace('\n', ' ').Replace('\r', ' '))} Tj\n");
            }

            builder.Append("ET\n");
        }

        builder.Append("Q\nEMC\n");
        return builder.ToString();
    }

    public static string ListBox(double w, double h, IReadOnlyList<string> options, int selectedIndex, double fontSize)
    {
        var builder = new StringBuilder(Border(w, h));
        builder.Append("/Tx BMC\nq\n");
        builder.Append(CultureInfo.InvariantCulture, $"1 1 {F(w - 2)} {F(h - 2)} re W n\n");
        var lineHeight = fontSize * 1.15;
        var top = h - 1;
        for (var i = 0; i < options.Count; i++)
        {
            var lineTop = top - i * lineHeight;
            if (lineTop - lineHeight < -lineHeight)
            {
                break;
            }

            if (i == selectedIndex)
            {
                builder.Append(CultureInfo.InvariantCulture, $"0.6 0.75 0.95 rg 1 {F(lineTop - lineHeight)} {F(w - 2)} {F(lineHeight)} re f\n");
            }

            builder.Append(CultureInfo.InvariantCulture, $"BT /Helv {F(fontSize)} Tf 0 g 2 {F(lineTop - fontSize * 0.95)} Td {Literal(options[i])} Tj ET\n");
        }

        builder.Append("Q\nEMC\n");
        return builder.ToString();
    }

    public static string CheckBox(double w, double h, bool on)
    {
        var builder = new StringBuilder(Border(w, h));
        if (on)
        {
            var size = Math.Min(w, h) * 0.8;
            var x = (w - size * 0.846) / 2;
            var y = (h - size * 0.7) / 2;
            builder.Append(CultureInfo.InvariantCulture, $"q BT 0 g /ZaDb {F(size)} Tf {F(x)} {F(y)} Td (4) Tj ET Q\n");
        }

        return builder.ToString();
    }

    public static string RadioButton(double w, double h, bool on)
    {
        var builder = new StringBuilder();
        var radius = Math.Min(w, h) / 2 - 0.5;
        builder.Append(CultureInfo.InvariantCulture, $"q {BorderColor} 1 w {Circle(w / 2, h / 2, radius)} S Q\n");
        if (on)
        {
            builder.Append(CultureInfo.InvariantCulture, $"q 0 g {Circle(w / 2, h / 2, radius * 0.5)} f Q\n");
        }

        return builder.ToString();
    }

    public static string PushButton(double w, double h, string caption, double fontSize)
    {
        var builder = new StringBuilder();
        builder.Append(CultureInfo.InvariantCulture, $"q 0.85 g 0 0 {F(w)} {F(h)} re f Q\n");
        builder.Append(Border(w, h));
        if (caption.Length > 0)
        {
            var width = HelveticaMetrics.MeasureEm(HelveticaMetrics.Sanitize(caption)) * fontSize;
            var x = Math.Max(2, (w - width) / 2);
            var y = (h - fontSize * 0.7) / 2;
            builder.Append(CultureInfo.InvariantCulture, $"q BT /Helv {F(fontSize)} Tf 0 g {F(x)} {F(y)} Td {Literal(caption)} Tj ET Q\n");
        }

        return builder.ToString();
    }

    /// <summary>A PDF literal string in WinAnsiEncoding (non-ASCII bytes as octal escapes, so the stream stays ASCII).</summary>
    public static string Literal(string text)
    {
        var builder = new StringBuilder("(");
        foreach (var c in text)
        {
            var code = HelveticaMetrics.ToWinAnsi(c);
            switch (code)
            {
                case (byte)'(' or (byte)')' or (byte)'\\':
                    builder.Append('\\').Append((char)code);
                    break;
                case < 32 or > 126:
                    builder.Append('\\').Append(Convert.ToString(code, 8).PadLeft(3, '0'));
                    break;
                default:
                    builder.Append((char)code);
                    break;
            }
        }

        return builder.Append(')').ToString();
    }

    public static string F(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Circle(double cx, double cy, double r)
    {
        const double K = 0.5523;
        var k = r * K;
        return string.Create(CultureInfo.InvariantCulture,
            $"{F(cx + r)} {F(cy)} m {F(cx + r)} {F(cy + k)} {F(cx + k)} {F(cy + r)} {F(cx)} {F(cy + r)} c " +
            $"{F(cx - k)} {F(cy + r)} {F(cx - r)} {F(cy + k)} {F(cx - r)} {F(cy)} c " +
            $"{F(cx - r)} {F(cy - k)} {F(cx - k)} {F(cy - r)} {F(cx)} {F(cy - r)} c " +
            $"{F(cx + k)} {F(cy - r)} {F(cx + r)} {F(cy - k)} {F(cx + r)} {F(cy)} c");
    }
}
