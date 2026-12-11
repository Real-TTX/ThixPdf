using System.Runtime.InteropServices;
using ThixPdf.Pdf.Internal;
using ThixPdf.Pdf.Native;

namespace ThixPdf.Pdf;

/// <summary>Editing the page content itself (not annotations).</summary>
public sealed unsafe partial class PdfFile
{
    /// <summary>Default distance of page numbers from the page edge (10 mm).</summary>
    public const double DefaultPageNumberMargin = 28.35;

    /// <summary>
    /// Writes text into the page content ("Text hinzufügen"), word-wrapped to the width of <paramref name="rect"/>
    /// (lines that do not fit the height are still written). Font choice: see README (Helvetica or a system TrueType font).
    /// </summary>
    public void AddText(int pageIndex, PdfRect rect, string text, double fontSize, PdfColor color)
    {
        ArgumentNullException.ThrowIfNull(text);
        CheckFontSize(fontSize);
        using var scope = Enter();
        var page = GetPage(pageIndex);
        var geometry = GetGeometry(pageIndex);
        foreach (var textObject in CreateTextBlockObjects(geometry.DisplayToUser, rect.Normalize(), text, fontSize, color, 0))
        {
            PdfiumNative.FPDFPage_InsertObject(page, textObject);
        }

        GeneratePageContent(page);
    }

    /// <summary>The height <see cref="AddText"/> / <see cref="AddTextBox"/> need for a text at a given width (without box padding).</summary>
    public double MeasureTextHeight(string text, double fontSize, double width)
    {
        ArgumentNullException.ThrowIfNull(text);
        CheckFontSize(fontSize);
        using var scope = Enter();
        return MeasureTextBlock(text, fontSize, width, 0);
    }

    /// <summary>
    /// Places an image into the page content, stretched to <paramref name="rect"/>, as an element (<see cref="GetElements"/>: movable, resizable,
    /// removable). <paramref name="name"/> is its file name or a short text. Returns the id of the new element.
    /// </summary>
    public string AddImage(int pageIndex, PdfRect rect, PdfImage image, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        rect = ValidateImageRect(rect);
        image.PrepareForEmbedding();
        using var scope = Enter();
        var page = GetPage(pageIndex);
        var geometry = GetGeometry(pageIndex);
        var data = new ElementData { Box = UserBox(geometry.RectToUser(rect)), Turns = geometry.QuarterTurns, Name = string.IsNullOrWhiteSpace(name) ? null : name };
        var json = data.ToJson();
        var imageObject = CreateImageObject(image, ImageMatrix(data.Box, data.Turns));
        var id = NewElementId();
        AddElementObjects(page, [imageObject], id, PdfElementKind.Image, json, null, Placement.Front, 0);
        GeneratePageContent(page);
        return id;
    }

    /// <summary>
    /// Writes a watermark text centred on each page (in front of the content). The colour's alpha is the opacity,
    /// <paramref name="rotationDegrees"/> turns the text counter-clockwise as seen by the reader.
    /// Several lines are allowed ("\n"). The text is marked as /Artifact /Watermark (no element: <see cref="SetWatermark"/> writes an editable one),
    /// so <see cref="RemoveWatermark"/> removes it like other programs' watermarks.
    /// </summary>
    public void AddWatermark(IReadOnlyList<int> pageIndices, string text, double fontSize, PdfColor color, double rotationDegrees)
    {
        ArgumentNullException.ThrowIfNull(pageIndices);
        ArgumentNullException.ThrowIfNull(text);
        CheckFontSize(fontSize);
        using var scope = Enter();
        foreach (var pageIndex in pageIndices.Distinct())
        {
            var page = GetPage(pageIndex);
            var geometry = GetGeometry(pageIndex);
            var font = _fonts.GetFont(_document, text);
            var lines = font.Prepare(text).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
            var lineHeight = font.LineHeight * fontSize;
            var blockHeight = (lines.Length - 1) * lineHeight + (font.Ascent + font.Descent) * fontSize;
            var toDisplay = Matrix2D.Rotation(rotationDegrees * Math.PI / 180)
                .Then(new Matrix2D(1, 0, 0, -1, geometry.DisplayWidth / 2, geometry.DisplayHeight / 2))
                .Then(geometry.DisplayToUser);
            nint artifact = 0;
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i].Trim().Length == 0)
                {
                    continue;
                }

                var width = font.MeasureEm(lines[i]) * fontSize;
                var baseline = blockHeight / 2 - font.Ascent * fontSize - i * lineHeight;
                var textToUser = Matrix2D.Translation(-width / 2, baseline).Then(toDisplay);
                var textObject = CreateTextObject(font, lines[i], fontSize, color, textToUser);
                if (artifact == 0)
                {
                    artifact = ContentMarks.Add(_document, textObject, ContentMarks.ArtifactTag, ("Type", "Pagination"), (ContentMarks.SubtypeKey, WatermarkSubtype));
                }
                else
                {
                    ContentMarks.Share(textObject, artifact);
                }

                PdfiumNative.FPDFPage_InsertObject(page, textObject);
            }

            GeneratePageContent(page);
        }
    }

    /// <summary>
    /// Writes page numbers. <paramref name="format"/> may contain {page} (1-based number of the page in the document)
    /// and {pages} (page count), e.g. "Seite {page} von {pages}".
    /// </summary>
    public void AddPageNumbers(IReadOnlyList<int> pageIndices, string format, PdfPagePosition position, double fontSize, PdfColor color, double margin = DefaultPageNumberMargin)
    {
        ArgumentNullException.ThrowIfNull(pageIndices);
        ArgumentNullException.ThrowIfNull(format);
        CheckFontSize(fontSize);
        using var scope = Enter();
        var pageCount = PdfiumNative.FPDF_GetPageCount(_document);
        foreach (var pageIndex in pageIndices.Distinct())
        {
            var page = GetPage(pageIndex);
            var geometry = GetGeometry(pageIndex);
            var text = format
                .Replace("{page}", (pageIndex + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
                .Replace("{pages}", pageCount.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
            var font = _fonts.GetFont(_document, text);
            text = font.Prepare(text);
            var width = font.MeasureEm(text) * fontSize;
            var x = position switch
            {
                PdfPagePosition.TopLeft or PdfPagePosition.BottomLeft => margin,
                PdfPagePosition.TopRight or PdfPagePosition.BottomRight => geometry.DisplayWidth - margin - width,
                _ => (geometry.DisplayWidth - width) / 2,
            };
            var isTop = position is PdfPagePosition.TopLeft or PdfPagePosition.TopCenter or PdfPagePosition.TopRight;
            var baseline = isTop ? margin + font.Ascent * fontSize : geometry.DisplayHeight - margin - font.Descent * fontSize;
            var textToUser = new Matrix2D(1, 0, 0, -1, x, baseline).Then(geometry.DisplayToUser);
            PdfiumNative.FPDFPage_InsertObject(page, CreateTextObject(font, text, fontSize, color, textToUser));
            GeneratePageContent(page);
        }
    }

    /// <summary>
    /// Redacts an area: really removes the content below it and draws an opaque black box.
    /// <list type="bullet">
    /// <item>Text: every text object that has at least one character whose box centre lies inside the area is
    /// removed completely (objects are not split, so neighbouring words of the same object disappear too; a text
    /// object that only grazes the area is kept).</item>
    /// <item>Images: the covered pixels are overwritten with black (the image is re-encoded losslessly); an image
    /// that lies completely inside the area is removed.</item>
    /// <item>Paths and shadings intersecting the area are removed, except simple rectangles that enclose the whole
    /// area (backgrounds, table cells).</item>
    /// <item>Content inside form XObjects is handled the same way (a form XObject shared by several pages is
    /// changed on all of them).</item>
    /// <item>Annotations (except form fields) intersecting the area are removed.</item>
    /// <item>Elements (text frames, pictures, watermark, header/footer) the area touches become plain content: their stored settings (a text
    /// frame keeps its whole text there) are dropped, so nothing of the removed text stays in the file.</item>
    /// </list>
    /// Returns the number of removed or changed objects.
    /// </summary>
    public int Redact(int pageIndex, PdfRect area)
    {
        area = area.Normalize();
        if (area.IsEmpty)
        {
            throw new ArgumentException("The area must not be empty.", nameof(area));
        }

        using var scope = Enter();
        _decorationState = null;
        var page = GetPage(pageIndex);
        var geometry = GetGeometry(pageIndex);
        var userArea = geometry.RectToUser(area);
        var region = new UserRect(userArea.Left, userArea.Bottom, userArea.Right, userArea.Top);
        ReleaseElementsInArea(page, region);
        var textTargets = FindTextObjectsInArea(page, region);

        var changed = RedactObjects(page, 0, Matrix2D.Identity, region, textTargets);
        changed += RemoveAnnotationsInArea(page, region);

        var box = CreateRectObject(userArea, PdfColor.Black, null, 0);
        PdfiumNative.FPDFPage_InsertObject(page, box);
        GeneratePageContent(page);
        return changed;
    }

    private readonly record struct UserRect(double Left, double Bottom, double Right, double Top)
    {
        public bool Intersects(UserRect other) => other.Left < Right && other.Right > Left && other.Bottom < Top && other.Top > Bottom;

        public bool Contains(double x, double y) => x >= Left && x <= Right && y >= Bottom && y <= Top;

        public bool Contains(UserRect other) => other.Left >= Left && other.Right <= Right && other.Bottom >= Bottom && other.Top <= Top;

        public static UserRect Transform(Matrix2D matrix, double left, double bottom, double right, double top)
        {
            var corners = new[] { matrix.Transform(left, bottom), matrix.Transform(right, bottom), matrix.Transform(left, top), matrix.Transform(right, top) };
            return new UserRect(corners.Min(c => c.X), corners.Min(c => c.Y), corners.Max(c => c.X), corners.Max(c => c.Y));
        }
    }

    private static HashSet<nint> FindTextObjectsInArea(nint page, UserRect region)
    {
        var targets = new HashSet<nint>();
        var textPage = PdfiumNative.FPDFText_LoadPage(page);
        if (textPage == 0)
        {
            return targets;
        }

        try
        {
            var count = PdfiumNative.FPDFText_CountChars(textPage);
            for (var i = 0; i < count; i++)
            {
                if (PdfiumNative.FPDFText_IsGenerated(textPage, i) == 1)
                {
                    continue;
                }

                double left, right, bottom, top;
                if (PdfiumNative.FPDFText_GetCharBox(textPage, i, &left, &right, &bottom, &top) == 0)
                {
                    continue;
                }

                if (!region.Contains((left + right) / 2, (bottom + top) / 2))
                {
                    continue;
                }

                var textObject = PdfiumNative.FPDFText_GetTextObject(textPage, i);
                if (textObject != 0)
                {
                    targets.Add(textObject);
                }
            }
        }
        finally
        {
            PdfiumNative.FPDFText_ClosePage(textPage);
        }

        return targets;
    }

    /// <summary>Redacts the objects of the page (formObject == 0) or of a form XObject.</summary>
    private int RedactObjects(nint page, nint formObject, Matrix2D toPage, UserRect region, HashSet<nint> textTargets)
    {
        var changed = 0;
        var count = formObject == 0 ? PdfiumNative.FPDFPage_CountObjects(page) : PdfiumNative.FPDFFormObj_CountObjects(formObject);
        for (var i = count - 1; i >= 0; i--)
        {
            var pageObject = formObject == 0 ? PdfiumNative.FPDFPage_GetObject(page, i) : PdfiumNative.FPDFFormObj_GetObject(formObject, new CULong((uint)i));
            if (pageObject == 0)
            {
                continue;
            }

            float left, bottom, right, top;
            if (PdfiumNative.FPDFPageObj_GetBounds(pageObject, &left, &bottom, &right, &top) == 0)
            {
                continue;
            }

            var bounds = UserRect.Transform(toPage, left, bottom, right, top);
            var type = PdfiumNative.FPDFPageObj_GetType(pageObject);
            var remove = false;
            switch (type)
            {
                case PdfiumNative.PageObjectText:
                    remove = textTargets.Contains(pageObject) || (region.Intersects(bounds) && region.Contains(bounds));
                    break;
                case PdfiumNative.PageObjectPath:
                    remove = region.Intersects(bounds) && !IsEnclosingRectangle(pageObject, bounds, region);
                    break;
                case PdfiumNative.PageObjectShading:
                    remove = region.Intersects(bounds);
                    break;
                case PdfiumNative.PageObjectImage:
                    if (!region.Intersects(bounds))
                    {
                        break;
                    }

                    if (region.Contains(bounds) || !BlackenImageArea(page, pageObject, toPage, region))
                    {
                        remove = true;
                    }
                    else
                    {
                        changed++;
                    }

                    break;
                case PdfiumNative.PageObjectForm:
                    if (!region.Intersects(bounds))
                    {
                        break;
                    }

                    FsMatrix formMatrix;
                    var inner = PdfiumNative.FPDFPageObj_GetMatrix(pageObject, &formMatrix) != 0
                        ? new Matrix2D(formMatrix.A, formMatrix.B, formMatrix.C, formMatrix.D, formMatrix.E, formMatrix.F).Then(toPage)
                        : toPage;
                    changed += RedactObjects(page, pageObject, inner, region, textTargets);
                    remove = PdfiumNative.FPDFFormObj_CountObjects(pageObject) == 0;
                    break;
            }

            if (!remove)
            {
                continue;
            }

            var removed = formObject == 0
                ? PdfiumNative.FPDFPage_RemoveObject(page, pageObject) != 0
                : PdfiumNative.FPDFFormObj_RemoveObject(formObject, pageObject) != 0;
            if (removed)
            {
                PdfiumNative.FPDFPageObj_Destroy(pageObject);
                changed++;
            }
        }

        return changed;
    }

    /// <summary>True for a plain rectangle path that encloses the whole area (kept: page backgrounds, table cells).</summary>
    private static bool IsEnclosingRectangle(nint path, UserRect bounds, UserRect region)
    {
        if (!bounds.Contains(region))
        {
            return false;
        }

        var segments = PdfiumNative.FPDFPath_CountSegments(path);
        if (segments is < 4 or > 6)
        {
            return false;
        }

        for (var i = 0; i < segments; i++)
        {
            var segment = PdfiumNative.FPDFPath_GetPathSegment(path, i);
            if (PdfiumNative.FPDFPathSegment_GetType(segment) == PdfiumNative.SegmentBezierTo)
            {
                return false;
            }

            if (i > 0 && PdfiumNative.FPDFPathSegment_GetType(segment) == PdfiumNative.SegmentMoveTo)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Overwrites the pixels of an image that lie under the area with black.</summary>
    private static bool BlackenImageArea(nint page, nint imageObject, Matrix2D toPage, UserRect region)
    {
        FsMatrix matrix;
        if (PdfiumNative.FPDFPageObj_GetMatrix(imageObject, &matrix) == 0)
        {
            return false;
        }

        var unitToPage = new Matrix2D(matrix.A, matrix.B, matrix.C, matrix.D, matrix.E, matrix.F).Then(toPage);
        var pageToUnit = unitToPage.Invert();
        var corners = new[]
        {
            pageToUnit.Transform(region.Left, region.Bottom),
            pageToUnit.Transform(region.Right, region.Bottom),
            pageToUnit.Transform(region.Left, region.Top),
            pageToUnit.Transform(region.Right, region.Top),
        };

        var bitmap = PdfiumNative.FPDFImageObj_GetBitmap(imageObject);
        if (bitmap == 0)
        {
            return false;
        }

        try
        {
            var width = PdfiumNative.FPDFBitmap_GetWidth(bitmap);
            var height = PdfiumNative.FPDFBitmap_GetHeight(bitmap);
            var stride = PdfiumNative.FPDFBitmap_GetStride(bitmap);
            var format = PdfiumNative.FPDFBitmap_GetFormat(bitmap);
            var bytesPerPixel = format switch
            {
                PdfiumNative.BitmapFormatGray => 1,
                PdfiumNative.BitmapFormatBgr => 3,
                PdfiumNative.BitmapFormatBgrx or PdfiumNative.BitmapFormatBgra => 4,
                _ => 0,
            };
            var buffer = (byte*)PdfiumNative.FPDFBitmap_GetBuffer(bitmap);
            if (bytesPerPixel == 0 || buffer == null || width <= 0 || height <= 0)
            {
                return false;
            }

            // Unit square: u to the right, v up; pixel row 0 is at v = 1.
            var x0 = (int)Math.Floor(Math.Clamp(corners.Min(c => c.X), 0, 1) * width);
            var x1 = (int)Math.Ceiling(Math.Clamp(corners.Max(c => c.X), 0, 1) * width);
            var y0 = (int)Math.Floor((1 - Math.Clamp(corners.Max(c => c.Y), 0, 1)) * height);
            var y1 = (int)Math.Ceiling((1 - Math.Clamp(corners.Min(c => c.Y), 0, 1)) * height);
            if (x1 <= x0 || y1 <= y0)
            {
                return true;
            }

            for (var y = y0; y < y1; y++)
            {
                var row = buffer + (long)y * stride;
                for (var x = x0; x < x1; x++)
                {
                    var pixel = row + x * bytesPerPixel;
                    for (var b = 0; b < bytesPerPixel; b++)
                    {
                        pixel[b] = 0;
                    }

                    if (format == PdfiumNative.BitmapFormatBgra)
                    {
                        pixel[3] = 255;
                    }
                }
            }

            var pages = page;
            return PdfiumNative.FPDFImageObj_SetBitmap(&pages, 1, imageObject, bitmap) != 0;
        }
        finally
        {
            PdfiumNative.FPDFBitmap_Destroy(bitmap);
        }
    }

    private static int RemoveAnnotationsInArea(nint page, UserRect region)
    {
        var removed = 0;
        for (var i = PdfiumNative.FPDFPage_GetAnnotCount(page) - 1; i >= 0; i--)
        {
            var annotation = PdfiumNative.FPDFPage_GetAnnot(page, i);
            if (annotation == 0)
            {
                continue;
            }

            bool remove;
            try
            {
                FsRectF rect;
                remove = PdfiumNative.FPDFAnnot_GetSubtype(annotation) != PdfiumNative.AnnotWidget
                    && PdfiumNative.FPDFAnnot_GetRect(annotation, &rect) != 0
                    && region.Intersects(new UserRect(Math.Min(rect.Left, rect.Right), Math.Min(rect.Bottom, rect.Top), Math.Max(rect.Left, rect.Right), Math.Max(rect.Bottom, rect.Top)));
            }
            finally
            {
                PdfiumNative.FPDFPage_CloseAnnot(annotation);
            }

            if (remove && PdfiumNative.FPDFPage_RemoveAnnot(page, i) != 0)
            {
                removed++;
            }
        }

        return removed;
    }
}
