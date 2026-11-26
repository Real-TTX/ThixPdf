using System.Globalization;
using System.Text;

namespace ThixPdf.Pdf.Tests;

/// <summary>Builds small PDFs by hand (no binary fixtures), so tests control boxes, rotation and content exactly.</summary>
internal static class TestPdfs
{
    public const double A4Width = 595;
    public const double A4Height = 842;

    /// <summary>A page description. Content uses the font /F1 (Helvetica, WinAnsi) and may call /Fm1 Do.</summary>
    public sealed record Page(double[] MediaBox, string Content = "", double[]? CropBox = null, int Rotate = 0, string? FormContent = null, string ExtraResources = "");

    public static Page A4(string content = "", int rotate = 0) => new([0, 0, A4Width, A4Height], content, null, rotate);

    /// <summary>One A4 page with a line of text at (72, 750) in user space.</summary>
    public static byte[] SimpleText(string text = "Hello World") => Build(A4(TextAt(72, 750, 24, text)));

    public static string TextAt(double x, double y, double size, string text)
    {
        return string.Create(CultureInfo.InvariantCulture, $"BT /F1 {size} Tf {x} {y} Td {Literal(text)} Tj ET\n");
    }

    public static string FilledRect(double x, double y, double width, double height, string color = "0 0 0")
    {
        return string.Create(CultureInfo.InvariantCulture, $"{color} rg {x} {y} {width} {height} re f\n");
    }

    /// <summary>Several pages; optional outline (one bookmark per page) and links on the first page.</summary>
    public static byte[] Build(params Page[] pages) => Build(pages, withOutlineAndLinks: false);

    public static byte[] Build(IReadOnlyList<Page> pages, bool withOutlineAndLinks, string catalogExtra = "")
    {
        var objects = new List<string>();
        int Reserve()
        {
            objects.Add(string.Empty);
            return objects.Count;
        }

        var catalog = Reserve();
        var pagesNode = Reserve();
        var font = Reserve();
        objects[font - 1] = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>";
        var pageIds = new List<int>();
        foreach (var page in pages)
        {
            var pageId = Reserve();
            var contentId = Reserve();
            pageIds.Add(pageId);
            var xobject = string.Empty;
            if (page.FormContent is not null)
            {
                var formId = Reserve();
                objects[formId - 1] = Stream(
                    $"/Type /XObject /Subtype /Form /BBox {Array(page.MediaBox)} /Resources << /Font << /F1 {font} 0 R >> >>",
                    page.FormContent);
                xobject = $" /XObject << /Fm1 {formId} 0 R >>";
            }

            objects[contentId - 1] = Stream(string.Empty, page.Content);
            var crop = page.CropBox is null ? string.Empty : $" /CropBox {Array(page.CropBox)}";
            var rotate = page.Rotate == 0 ? string.Empty : $" /Rotate {page.Rotate}";
            objects[pageId - 1] = $"<< /Type /Page /Parent {pagesNode} 0 R /MediaBox {Array(page.MediaBox)}{crop}{rotate} /Resources << /Font << /F1 {font} 0 R >>{xobject} {page.ExtraResources} >> /Contents {contentId} 0 R ANNOTS{pageId}# >>";
        }

        var outline = string.Empty;
        var annots = new Dictionary<int, string>();
        if (withOutlineAndLinks)
        {
            var outlinesId = Reserve();
            var itemIds = pageIds.Select(_ => Reserve()).ToList();
            for (var i = 0; i < itemIds.Count; i++)
            {
                var previous = i > 0 ? $" /Prev {itemIds[i - 1]} 0 R" : string.Empty;
                var next = i < itemIds.Count - 1 ? $" /Next {itemIds[i + 1]} 0 R" : string.Empty;
                objects[itemIds[i] - 1] = $"<< /Title (Kapitel {i + 1}) /Parent {outlinesId} 0 R /Dest [{pageIds[i]} 0 R /XYZ 0 700 0]{previous}{next} >>";
            }

            objects[outlinesId - 1] = $"<< /Type /Outlines /First {itemIds[0]} 0 R /Last {itemIds[^1]} 0 R /Count {itemIds.Count} >>";
            outline = $" /Outlines {outlinesId} 0 R";

            var linkToPage = Reserve();
            var linkToUri = Reserve();
            var lastPage = pageIds[^1];
            objects[linkToPage - 1] = $"<< /Type /Annot /Subtype /Link /Rect [72 600 272 620] /Border [0 0 0] /Dest [{lastPage} 0 R /XYZ 0 500 0] >>";
            objects[linkToUri - 1] = "<< /Type /Annot /Subtype /Link /Rect [72 560 272 580] /Border [0 0 0] /A << /S /URI /URI (https://example.com/thix) >> >>";
            annots[pageIds[0]] = $"/Annots [{linkToPage} 0 R {linkToUri} 0 R]";
        }

        for (var i = 0; i < objects.Count; i++)
        {
            foreach (var pageId in pageIds)
            {
                objects[i] = objects[i].Replace($"ANNOTS{pageId}#", annots.GetValueOrDefault(pageId, string.Empty), StringComparison.Ordinal);
            }
        }

        objects[catalog - 1] = $"<< /Type /Catalog /Pages {pagesNode} 0 R{outline} {catalogExtra} >>";
        objects[pagesNode - 1] = $"<< /Type /Pages /Kids [{string.Join(' ', pageIds.Select(id => $"{id} 0 R"))}] /Count {pageIds.Count} >>";
        return Serialize(objects, catalog);
    }

    private static byte[] Serialize(List<string> objects, int catalog)
    {
        var encoding = Encoding.Latin1;
        using var output = new MemoryStream();
        void Write(string text)
        {
            var bytes = encoding.GetBytes(text);
            output.Write(bytes, 0, bytes.Length);
        }

        Write("%PDF-1.7\n%âãÏÓ\n");
        var offsets = new List<long>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(output.Position);
            Write($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = output.Position;
        Write($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            Write($"{offset:D10} 00000 n \n");
        }

        Write($"trailer\n<< /Size {objects.Count + 1} /Root {catalog} 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return output.ToArray();
    }

    private static string Stream(string dictionary, string content)
    {
        var length = Encoding.Latin1.GetByteCount(content);
        return $"<< {dictionary} /Length {length} >>\nstream\n{content}\nendstream";
    }

    private static string Array(double[] values) => "[" + string.Join(' ', values.Select(v => v.ToString(CultureInfo.InvariantCulture))) + "]";

    /// <summary>A PDF literal string in WinAnsi (Latin-1 range only).</summary>
    public static string Literal(string text)
    {
        var builder = new StringBuilder("(");
        foreach (var c in text)
        {
            if (c is '(' or ')' or '\\')
            {
                builder.Append('\\').Append(c);
            }
            else if (c > 126)
            {
                builder.Append('\\').Append(Convert.ToString(c, 8).PadLeft(3, '0'));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.Append(')').ToString();
    }

    /// <summary>Encodes a small solid-colour PNG with SkiaSharp.</summary>
    public static byte[] Png(int width, int height, SkiaSharp.SKColor color)
    {
        using var bitmap = new SkiaSharp.SKBitmap(width, height);
        bitmap.Erase(color);
        using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public static byte[] Jpeg(int width, int height, SkiaSharp.SKColor color)
    {
        using var bitmap = new SkiaSharp.SKBitmap(width, height);
        bitmap.Erase(color);
        using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 90);
        return data.ToArray();
    }
}

/// <summary>Pixel inspection helpers.</summary>
internal static class Pixels
{
    public static PdfColor At(PdfBitmap bitmap, double x, double y)
    {
        return bitmap.GetPixel(Math.Clamp((int)x, 0, bitmap.Width - 1), Math.Clamp((int)y, 0, bitmap.Height - 1));
    }

    /// <summary>Number of pixels in the area (pixel coordinates) that differ clearly from white.</summary>
    public static int CountNonWhite(PdfBitmap bitmap, double x, double y, double width, double height, int tolerance = 40)
    {
        var count = 0;
        var x0 = Math.Clamp((int)Math.Floor(x), 0, bitmap.Width);
        var y0 = Math.Clamp((int)Math.Floor(y), 0, bitmap.Height);
        var x1 = Math.Clamp((int)Math.Ceiling(x + width), 0, bitmap.Width);
        var y1 = Math.Clamp((int)Math.Ceiling(y + height), 0, bitmap.Height);
        for (var py = y0; py < y1; py++)
        {
            for (var px = x0; px < x1; px++)
            {
                var c = bitmap.GetPixel(px, py);
                if (255 - c.R > tolerance || 255 - c.G > tolerance || 255 - c.B > tolerance)
                {
                    count++;
                }
            }
        }

        return count;
    }

    public static int CountNonWhite(PdfBitmap bitmap, PdfRect rect, double scale = 1, int tolerance = 40)
    {
        return CountNonWhite(bitmap, rect.X * scale, rect.Y * scale, rect.Width * scale, rect.Height * scale, tolerance);
    }

    public static bool IsDark(PdfColor color) => color.R < 100 && color.G < 100 && color.B < 100;

    public static int Difference(PdfBitmap a, PdfBitmap b)
    {
        Assert.Equal(a.Width, b.Width);
        Assert.Equal(a.Height, b.Height);
        var different = 0;
        for (var i = 0; i < a.Pixels.Length; i += 4)
        {
            if (Math.Abs(a.Pixels[i] - b.Pixels[i]) > 2 || Math.Abs(a.Pixels[i + 1] - b.Pixels[i + 1]) > 2 || Math.Abs(a.Pixels[i + 2] - b.Pixels[i + 2]) > 2)
            {
                different++;
            }
        }

        return different;
    }
}
