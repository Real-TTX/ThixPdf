using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ThixPdf.Pdf.Internal;

/// <summary>
/// The settings of an element as stored in its marked content (parameter "Data" of the "ThixPdf" mark): JSON, ASCII only (other characters as
/// \uXXXX escapes), so the bytes survive every PDF string encoding. Rectangles are in PDF user space of the page: [left, bottom, right, top].
/// </summary>
internal sealed class ElementData
{
    public const int CurrentVersion = 1;

    [JsonPropertyName("v")]
    public int Version { get; set; } = CurrentVersion;

    /// <summary>Text frames and pictures: the rectangle the element was placed or resized to (text frames: its height is the least height).</summary>
    [JsonPropertyName("box")]
    public double[]? Box { get; set; }

    /// <summary>Text frames: the rectangle the frame covers (the box, grown downwards with the text).</summary>
    [JsonPropertyName("bounds")]
    public double[]? Bounds { get; set; }

    /// <summary>The page's /Rotate in quarter turns when the element was placed: its text reads upright for that reader.</summary>
    [JsonPropertyName("turns")]
    public int Turns { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("frame")]
    public FrameData? Frame { get; set; }

    [JsonPropertyName("watermark")]
    public WatermarkData? Watermark { get; set; }

    [JsonPropertyName("headerFooter")]
    public HeaderFooterData? HeaderFooter { get; set; }

    /// <summary>Header/footer: the "{page}" number written on this page.</summary>
    [JsonPropertyName("page")]
    public int PageNumber { get; set; }

    /// <summary>Header/footer: the "{pages}" count written on this page.</summary>
    [JsonPropertyName("pages")]
    public int PageCount { get; set; }

    /// <summary>Watermark and header/footer: quarter turns, display width and height of the page when they were written.</summary>
    [JsonPropertyName("page_geometry")]
    public double[]? PageGeometry { get; set; }

    public string ToJson() => Ascii(JsonSerializer.Serialize(this, ElementJsonContext.Default.ElementData));

    public static ElementData? FromJson(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(json, ElementJsonContext.Default.ElementData);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Escapes every non-ASCII character (the default encoder already does; this is the guarantee).</summary>
    private static string Ascii(string json)
    {
        if (json.All(c => c < 128))
        {
            return json;
        }

        var builder = new StringBuilder(json.Length + 16);
        foreach (var c in json)
        {
            if (c < 128)
            {
                builder.Append(c);
            }
            else
            {
                builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }
}

internal sealed class FrameData
{
    [JsonPropertyName("styles")]
    public List<StyleData> Styles { get; set; } = [];

    [JsonPropertyName("paragraphs")]
    public List<ParagraphData> Paragraphs { get; set; } = [];

    [JsonPropertyName("padding")]
    public double Padding { get; set; }

    [JsonPropertyName("fill")]
    public string? Fill { get; set; }

    [JsonPropertyName("border")]
    public string? Border { get; set; }

    [JsonPropertyName("borderWidth")]
    public double BorderWidth { get; set; }

    public static FrameData From(PdfTextFrame frame)
    {
        var data = new FrameData
        {
            Padding = frame.Padding,
            Fill = frame.Fill?.ToHex(),
            Border = frame.Border?.ToHex(),
            BorderWidth = frame.BorderWidth,
        };
        var styles = new Dictionary<PdfTextStyle, int>();
        int StyleIndex(PdfTextStyle? style)
        {
            style ??= PdfTextStyle.Default;
            if (!styles.TryGetValue(style, out var index))
            {
                index = data.Styles.Count;
                styles[style] = index;
                data.Styles.Add(StyleData.From(style));
            }

            return index;
        }

        foreach (var paragraph in frame.Paragraphs)
        {
            data.Paragraphs.Add(new ParagraphData
            {
                Runs = (paragraph.Runs ?? []).Where(run => run is not null).Select(run => new RunData { Text = run.Text ?? string.Empty, Style = StyleIndex(run.Style) }).ToList(),
                Style = StyleIndex(paragraph.Style),
                Align = paragraph.Align,
                LineSpacing = paragraph.LineSpacing,
                SpaceBefore = paragraph.SpaceBefore,
                SpaceAfter = paragraph.SpaceAfter,
                List = paragraph.List,
                Indent = paragraph.Indent,
            });
        }

        return data;
    }

    /// <summary>The frame (data written by other programs or damaged: missing parts are left out, never an exception).</summary>
    public PdfTextFrame ToFrame()
    {
        var styles = (Styles ?? []).Select(style => style?.ToStyle() ?? PdfTextStyle.Default).ToList();
        PdfTextStyle Style(int index) => index >= 0 && index < styles.Count ? styles[index] : PdfTextStyle.Default;
        var paragraphs = (Paragraphs ?? []).OfType<ParagraphData>().Select(paragraph => new PdfParagraph
        {
            Runs = (paragraph.Runs ?? []).OfType<RunData>().Select(run => new PdfTextRun(run.Text ?? string.Empty, Style(run.Style))).ToList(),
            Style = Style(paragraph.Style),
            Align = paragraph.Align,
            LineSpacing = paragraph.LineSpacing,
            SpaceBefore = paragraph.SpaceBefore,
            SpaceAfter = paragraph.SpaceAfter,
            List = paragraph.List,
            Indent = paragraph.Indent,
        }).ToList();
        return new PdfTextFrame
        {
            Paragraphs = paragraphs.Count == 0 ? [new PdfParagraph()] : paragraphs,
            Padding = Padding,
            Fill = PdfColor.TryParseHex(Fill),
            Border = PdfColor.TryParseHex(Border),
            BorderWidth = BorderWidth,
        };
    }
}

internal sealed class StyleData
{
    [JsonPropertyName("family")]
    public PdfFontFamily Family { get; set; }

    [JsonPropertyName("size")]
    public double Size { get; set; } = 11;

    [JsonPropertyName("bold")]
    public bool Bold { get; set; }

    [JsonPropertyName("italic")]
    public bool Italic { get; set; }

    [JsonPropertyName("underline")]
    public bool Underline { get; set; }

    [JsonPropertyName("color")]
    public string Color { get; set; } = "#000000FF";

    public static StyleData From(PdfTextStyle style) => new()
    {
        Family = style.Family,
        Size = style.Size,
        Bold = style.Bold,
        Italic = style.Italic,
        Underline = style.Underline,
        Color = style.Color.ToHex(),
    };

    public PdfTextStyle ToStyle() => new()
    {
        Family = Family,
        Size = Size,
        Bold = Bold,
        Italic = Italic,
        Underline = Underline,
        Color = PdfColor.TryParseHex(Color) ?? PdfColor.Black,
    };
}

internal sealed class ParagraphData
{
    [JsonPropertyName("runs")]
    public List<RunData>? Runs { get; set; }

    [JsonPropertyName("style")]
    public int Style { get; set; }

    [JsonPropertyName("align")]
    public PdfTextAlign Align { get; set; }

    [JsonPropertyName("lineSpacing")]
    public double LineSpacing { get; set; } = 1.15;

    [JsonPropertyName("spaceBefore")]
    public double SpaceBefore { get; set; }

    [JsonPropertyName("spaceAfter")]
    public double SpaceAfter { get; set; }

    [JsonPropertyName("list")]
    public PdfListStyle List { get; set; }

    [JsonPropertyName("indent")]
    public double Indent { get; set; }
}

internal sealed class RunData
{
    [JsonPropertyName("text")]
    public string? Text { get; set; }

    [JsonPropertyName("style")]
    public int Style { get; set; }
}

internal sealed class WatermarkData
{
    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;

    [JsonPropertyName("family")]
    public PdfFontFamily Family { get; set; }

    [JsonPropertyName("bold")]
    public bool Bold { get; set; }

    [JsonPropertyName("fontSize")]
    public double FontSize { get; set; }

    [JsonPropertyName("color")]
    public string Color { get; set; } = "#80808040";

    [JsonPropertyName("rotation")]
    public double Rotation { get; set; }

    [JsonPropertyName("behind")]
    public bool BehindContent { get; set; }

    [JsonPropertyName("onPages")]
    public List<int>? Pages { get; set; }

    public static WatermarkData From(PdfWatermark watermark) => new()
    {
        Text = watermark.Text,
        Family = watermark.Family,
        Bold = watermark.Bold,
        FontSize = watermark.FontSize,
        Color = watermark.Color.ToHex(),
        Rotation = watermark.Rotation,
        BehindContent = watermark.BehindContent,
        Pages = watermark.Pages?.ToList(),
    };

    public PdfWatermark ToWatermark() => new()
    {
        Text = Text ?? string.Empty,
        Family = Family,
        Bold = Bold,
        FontSize = FontSize,
        Color = PdfColor.TryParseHex(Color) ?? new PdfColor(128, 128, 128, 77),
        Rotation = Rotation,
        BehindContent = BehindContent,
        Pages = Pages,
    };
}

internal sealed class HeaderFooterData
{
    [JsonPropertyName("headerLeft")]
    public string? HeaderLeft { get; set; }

    [JsonPropertyName("headerCenter")]
    public string? HeaderCenter { get; set; }

    [JsonPropertyName("headerRight")]
    public string? HeaderRight { get; set; }

    [JsonPropertyName("footerLeft")]
    public string? FooterLeft { get; set; }

    [JsonPropertyName("footerCenter")]
    public string? FooterCenter { get; set; }

    [JsonPropertyName("footerRight")]
    public string? FooterRight { get; set; }

    [JsonPropertyName("family")]
    public PdfFontFamily Family { get; set; }

    [JsonPropertyName("fontSize")]
    public double FontSize { get; set; }

    [JsonPropertyName("color")]
    public string Color { get; set; } = "#000000FF";

    [JsonPropertyName("margin")]
    public double Margin { get; set; }

    [JsonPropertyName("firstNumber")]
    public int FirstNumber { get; set; } = 1;

    [JsonPropertyName("onPages")]
    public List<int>? Pages { get; set; }

    public static HeaderFooterData From(PdfHeaderFooter headerFooter) => new()
    {
        HeaderLeft = headerFooter.HeaderLeft,
        HeaderCenter = headerFooter.HeaderCenter,
        HeaderRight = headerFooter.HeaderRight,
        FooterLeft = headerFooter.FooterLeft,
        FooterCenter = headerFooter.FooterCenter,
        FooterRight = headerFooter.FooterRight,
        Family = headerFooter.Family,
        FontSize = headerFooter.FontSize,
        Color = headerFooter.Color.ToHex(),
        Margin = headerFooter.Margin,
        FirstNumber = headerFooter.FirstNumber,
        Pages = headerFooter.Pages?.ToList(),
    };

    public PdfHeaderFooter ToHeaderFooter() => new()
    {
        HeaderLeft = HeaderLeft ?? string.Empty,
        HeaderCenter = HeaderCenter ?? string.Empty,
        HeaderRight = HeaderRight ?? string.Empty,
        FooterLeft = FooterLeft ?? string.Empty,
        FooterCenter = FooterCenter ?? string.Empty,
        FooterRight = FooterRight ?? string.Empty,
        Family = Family,
        FontSize = FontSize,
        Color = PdfColor.TryParseHex(Color) ?? PdfColor.Black,
        Margin = Margin,
        FirstNumber = FirstNumber,
        Pages = Pages,
    };
}

/// <summary>Source-generated serialization (the published app is trimmed; reflection-based serialization is off there).</summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, UseStringEnumConverter = true)]
[JsonSerializable(typeof(ElementData))]
internal sealed partial class ElementJsonContext : JsonSerializerContext;
