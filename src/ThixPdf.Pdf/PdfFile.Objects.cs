using ThixPdf.Pdf.Internal;
using ThixPdf.Pdf.Native;

namespace ThixPdf.Pdf;

/// <summary>Creation of page objects (text, images, paths) placed in display space.</summary>
public sealed unsafe partial class PdfFile
{
    private const double MinFontSize = 1;
    private const double MaxFontSize = 1000;

    /// <summary>Lays out a text block (word wrap) inside <paramref name="rect"/> and creates one text object per line.</summary>
    private List<nint> CreateTextBlockObjects(Matrix2D displayToUser, PdfRect rect, string text, double fontSize, PdfColor color, double padding)
    {
        var font = _fonts.GetFont(_document, text);
        var prepared = font.Prepare(text);
        var maxWidth = Math.Max(1, rect.Width - 2 * padding);
        var lines = TextLayout.Wrap(prepared, line => font.MeasureEm(line) * fontSize, maxWidth);
        var objects = new List<nint>();
        var baseline = rect.Y + padding + font.Ascent * fontSize;
        foreach (var line in lines)
        {
            if (line.Trim().Length > 0)
            {
                var textToDisplay = new Matrix2D(1, 0, 0, -1, rect.X + padding, baseline);
                objects.Add(CreateTextObject(font, line, fontSize, color, textToDisplay.Then(displayToUser)));
            }

            baseline += font.LineHeight * fontSize;
        }

        return objects;
    }

    /// <summary>Height a text block needs (same layout as text boxes and AddText).</summary>
    private double MeasureTextBlock(string text, double fontSize, double width, double padding)
    {
        var font = _fonts.GetFont(_document, text);
        var prepared = font.Prepare(text);
        var lines = TextLayout.Wrap(prepared, line => font.MeasureEm(line) * fontSize, Math.Max(1, width - 2 * padding));
        return 2 * padding + (Math.Max(1, lines.Count) - 1) * font.LineHeight * fontSize + (font.Ascent + font.Descent) * fontSize;
    }

    private nint CreateTextObject(TextFont font, string text, double fontSize, PdfColor color, Matrix2D textToUser)
    {
        var textObject = PdfiumNative.FPDFPageObj_CreateTextObj(_document, font.Handle, (float)fontSize);
        if (textObject == 0)
        {
            throw new PdfException(T("Der Text konnte nicht erstellt werden.", "The text couldn’t be created."));
        }

        PdfiumNative.FPDFText_SetText(textObject, text);
        PdfiumNative.FPDFPageObj_SetFillColor(textObject, color.R, color.G, color.B, color.A);
        PdfiumNative.FPDFPageObj_Transform(textObject, textToUser.A, textToUser.B, textToUser.C, textToUser.D, textToUser.E, textToUser.F);
        return textObject;
    }

    /// <summary>Creates an image object that fills <paramref name="rect"/> (display space).</summary>
    private nint CreateImageObject(Matrix2D displayToUser, PdfRect rect, PdfImage image)
    {
        var unitToDisplay = new Matrix2D(rect.Width, 0, 0, -rect.Height, rect.X, rect.Y + rect.Height);
        return CreateImageObject(image, unitToDisplay.Then(displayToUser));
    }

    private nint CreateImageObject(PdfImage image, Matrix2D unitToUser)
    {
        var imageObject = PdfiumNative.FPDFPageObj_NewImageObj(_document);
        if (imageObject == 0)
        {
            throw new PdfException(T("Das Bild konnte nicht eingefügt werden.", "The image couldn’t be inserted."));
        }

        var loaded = image.CanPassThroughJpeg && NativeIo.LoadJpegInline(imageObject, image.EncodedData!);
        if (!loaded && !SetImageBitmap(imageObject, image.Decode()))
        {
            PdfiumNative.FPDFPageObj_Destroy(imageObject);
            throw new PdfException(T("Das Bild konnte nicht eingefügt werden.", "The image couldn’t be inserted."));
        }

        PdfiumNative.FPDFImageObj_SetMatrix(imageObject, unitToUser.A, unitToUser.B, unitToUser.C, unitToUser.D, unitToUser.E, unitToUser.F);
        return imageObject;
    }

    private static bool SetImageBitmap(nint imageObject, DecodedImage image)
    {
        fixed (byte* pixels = image.Pixels)
        {
            var format = image.HasAlpha ? PdfiumNative.BitmapFormatBgra : PdfiumNative.BitmapFormatBgrx;
            var bitmap = PdfiumNative.FPDFBitmap_CreateEx(image.Width, image.Height, format, pixels, image.Width * 4);
            if (bitmap == 0)
            {
                return false;
            }

            try
            {
                return PdfiumNative.FPDFImageObj_SetBitmap(null, 0, imageObject, bitmap) != 0;
            }
            finally
            {
                PdfiumNative.FPDFBitmap_Destroy(bitmap);
            }
        }
    }

    /// <summary>Creates a stroked polyline (round caps and joins) from user-space points.</summary>
    private static nint CreatePolylineObject(IReadOnlyList<(double X, double Y)> points, PdfColor stroke, double width)
    {
        var first = points[0];
        var path = PdfiumNative.FPDFPageObj_CreateNewPath((float)first.X, (float)first.Y);
        if (path == 0)
        {
            throw new PdfException(T("Die Linie konnte nicht erstellt werden.", "The line couldn’t be created."));
        }

        if (points.Count == 1)
        {
            PdfiumNative.FPDFPath_LineTo(path, (float)first.X + 0.01f, (float)first.Y);
        }

        for (var i = 1; i < points.Count; i++)
        {
            PdfiumNative.FPDFPath_LineTo(path, (float)points[i].X, (float)points[i].Y);
        }

        PdfiumNative.FPDFPageObj_SetStrokeColor(path, stroke.R, stroke.G, stroke.B, stroke.A);
        PdfiumNative.FPDFPageObj_SetStrokeWidth(path, (float)Math.Max(0.1, width));
        PdfiumNative.FPDFPageObj_SetLineCap(path, PdfiumNative.LineCapRound);
        PdfiumNative.FPDFPageObj_SetLineJoin(path, PdfiumNative.LineJoinRound);
        PdfiumNative.FPDFPath_SetDrawMode(path, PdfiumNative.FillModeNone, 1);
        return path;
    }

    /// <summary>Creates a rectangle (user space) that is filled and/or stroked.</summary>
    private static nint CreateRectObject(FsRectF rect, PdfColor? fill, PdfColor? stroke, double strokeWidth)
    {
        var path = PdfiumNative.FPDFPageObj_CreateNewRect(rect.Left, rect.Bottom, rect.Right - rect.Left, rect.Top - rect.Bottom);
        if (path == 0)
        {
            throw new PdfException(T("Das Rechteck konnte nicht erstellt werden.", "The rectangle couldn’t be created."));
        }

        if (fill is { } fillColor)
        {
            PdfiumNative.FPDFPageObj_SetFillColor(path, fillColor.R, fillColor.G, fillColor.B, fillColor.A);
        }

        if (stroke is { } strokeColor)
        {
            PdfiumNative.FPDFPageObj_SetStrokeColor(path, strokeColor.R, strokeColor.G, strokeColor.B, strokeColor.A);
            PdfiumNative.FPDFPageObj_SetStrokeWidth(path, (float)strokeWidth);
        }

        PdfiumNative.FPDFPath_SetDrawMode(path, fill is null ? PdfiumNative.FillModeNone : PdfiumNative.FillModeWinding, stroke is null ? 0 : 1);
        return path;
    }

    private static void GeneratePageContent(nint page)
    {
        if (PdfiumNative.FPDFPage_GenerateContent(page) == 0)
        {
            throw new PdfException(T("Der Seiteninhalt konnte nicht aktualisiert werden.", "The page content couldn’t be updated."));
        }
    }

    private static double CheckFontSize(double fontSize)
    {
        if (!(fontSize >= MinFontSize && fontSize <= MaxFontSize))
        {
            throw new ArgumentOutOfRangeException(nameof(fontSize), fontSize, "The font size must be between 1 and 1000 points.");
        }

        return fontSize;
    }
}
