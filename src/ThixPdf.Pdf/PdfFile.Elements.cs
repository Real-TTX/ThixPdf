using System.Runtime.InteropServices;
using ThixPdf.Pdf.Internal;
using ThixPdf.Pdf.Native;

namespace ThixPdf.Pdf;

/// <summary>
/// Elements: content ThixPdf writes into a page and keeps editable – text frames, pictures, the watermark, header and footer. They are real page
/// content (every reader shows, prints and searches them); ThixPdf marks their content (marked content "ThixPdf" with the element's id, kind and
/// settings) and so finds them again after saving and opening, to move, change or remove them as a whole. Elements keep their place and orientation
/// on the paper when the page is rotated later. See README "Elemente".
/// </summary>
public sealed unsafe partial class PdfFile
{
    /// <summary>The elements of a page, back to front (the stacking order of the content).</summary>
    public IReadOnlyList<PdfElementInfo> GetElements(int pageIndex)
    {
        using var scope = Enter();
        var page = GetPage(pageIndex);
        var geometry = GetGeometry(pageIndex);
        return ReadPageElements(page).Select(element => ToInfo(element, pageIndex, geometry)).ToList();
    }

    /// <summary>
    /// Writes a text frame into the page at <paramref name="rect"/> (display space; the frame is as wide as the rectangle and at least as high,
    /// higher when its text needs it). Returns the id of the new element. The text reads upright for the reader of the page's current rotation.
    /// </summary>
    public string AddTextFrame(int pageIndex, PdfRect rect, PdfTextFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ValidateFrame(frame);
        rect = ValidateFrameRect(rect);
        using var scope = Enter();
        var page = GetPage(pageIndex);
        var geometry = GetGeometry(pageIndex);
        var id = NewElementId();
        var data = new ElementData { Box = UserBox(geometry.RectToUser(rect)), Turns = geometry.QuarterTurns };
        var objects = CreateTextFrameObjects(data, frame);
        AddElementObjects(page, objects, id, PdfElementKind.TextFrame, data.ToJson(), null, Placement.Front, 0);
        GeneratePageContent(page);
        return id;
    }

    /// <summary>The text of a text frame element, as it was written.</summary>
    public PdfTextFrame GetTextFrame(int pageIndex, string id)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        using var scope = Enter();
        var element = FindElement(GetPage(pageIndex), pageIndex, id, PdfElementKind.TextFrame);
        return element.Data?.Frame?.ToFrame() ?? throw new PdfException(T("Der Textrahmen konnte nicht gelesen werden.", "The text frame couldn’t be read."));
    }

    /// <summary>A text frame element gets new text (same place, width, least height and stacking order; its height follows the text).</summary>
    public void SetTextFrame(int pageIndex, string id, PdfTextFrame frame)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(frame);
        ValidateFrame(frame);
        using var scope = Enter();
        var page = GetPage(pageIndex);
        var element = FindElement(page, pageIndex, id, PdfElementKind.TextFrame);
        var data = RequireFrameData(element);
        ReplaceTextFrame(page, element, data, frame, Placement.At);
        GeneratePageContent(page);
    }

    /// <summary>
    /// Moves or resizes an element (text frames and pictures): a picture fills the new rectangle, a text frame is laid out again in its new width
    /// (at least the new height). The stacking order and the orientation on the paper stay.
    /// </summary>
    public void SetElementRect(int pageIndex, string id, PdfRect rect)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        using var scope = Enter();
        var page = GetPage(pageIndex);
        var geometry = GetGeometry(pageIndex);
        var element = FindElement(page, pageIndex, id, null);
        switch (element.Kind)
        {
            case PdfElementKind.TextFrame:
                rect = ValidateFrameRect(rect);
                var data = RequireFrameData(element);
                data.Box = UserBox(geometry.RectToUser(rect));
                ReplaceTextFrame(page, element, data, data.Frame!.ToFrame(), Placement.At);
                break;
            case PdfElementKind.Image:
                rect = ValidateImageRect(rect);
                var imageData = ImageData(element, geometry);
                imageData.Box = UserBox(geometry.RectToUser(rect));
                var json = imageData.ToJson();
                var matrix = ImageMatrix(imageData.Box, imageData.Turns);
                foreach (var imageObject in element.Objects.Where(o => PdfiumNative.FPDFPageObj_GetType(o) == PdfiumNative.PageObjectImage))
                {
                    SetImageMatrix(imageObject, matrix);
                }

                ContentMarks.SetString(_document, element.Objects[0], element.Mark, ContentMarks.DataKey, json);
                break;
            default:
                throw new ArgumentException("Only text frames and pictures can be moved or resized.", nameof(id));
        }

        GeneratePageContent(page);
    }

    /// <summary>
    /// Removes an element (all of its content). Removing the watermark or header/footer of one page keeps them on the other pages (their page list
    /// no longer contains this page).
    /// </summary>
    public void RemoveElement(int pageIndex, string id)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        using var scope = Enter();
        var page = GetPage(pageIndex);
        var element = FindElement(page, pageIndex, id, null);
        if (element.Kind is PdfElementKind.Watermark or PdfElementKind.HeaderFooter)
        {
            RemoveDecorationFromPage(pageIndex, element.Kind);
            return;
        }

        RemoveObjects(page, element.Objects);
        GeneratePageContent(page);
    }

    /// <summary>
    /// A copy of a text frame or picture at <paramref name="rect"/> of page <paramref name="targetPageIndex"/> (upright for the reader of the target
    /// page's current rotation); returns the new id.
    /// </summary>
    public string DuplicateElement(int pageIndex, string id, int targetPageIndex, PdfRect rect)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        using var scope = Enter();
        var page = GetPage(pageIndex);
        var element = FindElement(page, pageIndex, id, null);
        var newId = NewElementId();
        switch (element.Kind)
        {
            case PdfElementKind.TextFrame:
            {
                rect = ValidateFrameRect(rect);
                var frame = RequireFrameData(element).Frame!.ToFrame();
                var target = GetPage(targetPageIndex);
                var targetGeometry = GetGeometry(targetPageIndex);
                var data = new ElementData { Box = UserBox(targetGeometry.RectToUser(rect)), Turns = targetGeometry.QuarterTurns };
                var objects = CreateTextFrameObjects(data, frame);
                AddElementObjects(target, objects, newId, PdfElementKind.TextFrame, data.ToJson(), null, Placement.Front, 0);
                GeneratePageContent(target);
                return newId;
            }

            case PdfElementKind.Image:
            {
                rect = ValidateImageRect(rect);
                var source = element.Objects.FirstOrDefault(o => PdfiumNative.FPDFPageObj_GetType(o) == PdfiumNative.PageObjectImage);
                if (source == 0)
                {
                    throw new PdfException(T("Das Bild konnte nicht gelesen werden.", "The image couldn’t be read."));
                }

                var name = ImageData(element, GetGeometry(pageIndex)).Name;
                var target = GetPage(targetPageIndex);
                var targetGeometry = GetGeometry(targetPageIndex);
                var data = new ElementData { Box = UserBox(targetGeometry.RectToUser(rect)), Turns = targetGeometry.QuarterTurns, Name = name };
                var json = data.ToJson();
                var clone = CloneImageObject(page, source);
                SetImageMatrix(clone, ImageMatrix(data.Box, data.Turns));
                AddElementObjects(target, [clone], newId, PdfElementKind.Image, json, null, Placement.Front, 0);
                GeneratePageContent(target);
                return newId;
            }

            default:
                throw new ArgumentException("Only text frames and pictures can be duplicated.", nameof(id));
        }
    }

    /// <summary>
    /// Brings an element in front of or behind the rest of its page's content. The watermark: <see cref="PdfWatermark.BehindContent"/> on all its
    /// pages. Behind content the page brought along: the new content stream is put first (the document is saved and reloaded internally); in
    /// signed or encrypted documents, where that would break the signatures or the encryption, it stays behind ThixPdf's other elements only.
    /// </summary>
    public void SetElementOrder(int pageIndex, string id, PdfElementOrder order)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        using var scope = Enter();
        var page = GetPage(pageIndex);
        var element = FindElement(page, pageIndex, id, null);
        var placement = order == PdfElementOrder.Back ? Placement.Back : Placement.Front;
        bool behindLater;
        switch (element.Kind)
        {
            case PdfElementKind.TextFrame:
                var data = RequireFrameData(element);
                behindLater = ReplaceTextFrame(page, element, data, data.Frame!.ToFrame(), placement);
                break;
            case PdfElementKind.Image:
                var source = element.Objects.FirstOrDefault(o => PdfiumNative.FPDFPageObj_GetType(o) == PdfiumNative.PageObjectImage);
                if (source == 0)
                {
                    throw new PdfException(T("Das Bild konnte nicht gelesen werden.", "The image couldn’t be read."));
                }

                var imageData = ImageData(element, GetGeometry(pageIndex));
                var imageJson = imageData.ToJson();
                var clone = CloneImageObject(page, source);
                SetImageMatrix(clone, ImageMatrix(imageData.Box!, imageData.Turns));
                behindLater = AddElementObjects(page, [clone], element.Id, PdfElementKind.Image, imageJson, null, placement, 0);
                RemoveObjects(page, element.Objects);
                break;
            case PdfElementKind.Watermark:
                var watermark = ScanDecorations().Watermark ?? element.Data?.Watermark?.ToWatermark()
                    ?? throw new PdfException(T("Das Wasserzeichen konnte nicht gelesen werden.", "The watermark couldn’t be read."));
                SetWatermarkCore(watermark with { BehindContent = order == PdfElementOrder.Back });
                return;
            default:
                throw new ArgumentException("Header and footer have no stacking order.", nameof(id));
        }

        GeneratePageContent(page);
        if (behindLater)
        {
            MoveNewContentBehind([pageIndex]);
        }
    }

    // Reading elements ----------------------------------------------------------------------

    /// <summary>An element as found on a loaded page: its objects (in content order) and its settings.</summary>
    private sealed class PageElement(string id, PdfElementKind kind, int firstIndex, nint mark)
    {
        private ElementData? _data;
        private bool _parsed;

        public string Id { get; } = id;

        public PdfElementKind Kind { get; } = kind;

        /// <summary>Index of the first object in the page's object list.</summary>
        public int FirstIndex { get; } = firstIndex;

        /// <summary>The "ThixPdf" mark of the first object (carries the parameters).</summary>
        public nint Mark { get; } = mark;

        public List<nint> Objects { get; } = [];

        public string? Json { get; set; }

        public ElementData? Data
        {
            get
            {
                if (!_parsed)
                {
                    _data = ElementData.FromJson(Json);
                    _parsed = true;
                }

                return _data;
            }
        }
    }

    private enum Placement
    {
        /// <summary>In front of everything (appended: a new content stream).</summary>
        Front,

        /// <summary>Behind everything.</summary>
        Back,

        /// <summary>Where the element's old objects are (inserted before them, then they are removed).</summary>
        At,
    }

    private static List<PageElement> ReadPageElements(nint page)
    {
        var elements = new List<PageElement>();
        var byId = new Dictionary<string, PageElement>(StringComparer.Ordinal);
        var count = PdfiumNative.FPDFPage_CountObjects(page);
        nint lastMark = 0;
        PageElement? lastElement = null;
        for (var i = 0; i < count; i++)
        {
            var pageObject = PdfiumNative.FPDFPage_GetObject(page, i);
            if (pageObject == 0)
            {
                continue;
            }

            var mark = ContentMarks.Find(pageObject, ContentMarks.ElementTag);
            if (mark == 0)
            {
                continue;
            }

            if (mark == lastMark && lastElement is not null)
            {
                lastElement.Objects.Add(pageObject);
                continue;
            }

            var id = ContentMarks.ReadString(mark, ContentMarks.IdKey);
            if (string.IsNullOrEmpty(id))
            {
                continue;
            }

            if (!byId.TryGetValue(id, out var element))
            {
                if (!Enum.TryParse<PdfElementKind>(ContentMarks.ReadString(mark, ContentMarks.KindKey), ignoreCase: false, out var kind) || !Enum.IsDefined(kind))
                {
                    continue;
                }

                element = new PageElement(id, kind, i, mark);
                byId[id] = element;
                elements.Add(element);
            }

            element.Json ??= ContentMarks.ReadString(mark, ContentMarks.DataKey);
            element.Objects.Add(pageObject);
            lastMark = mark;
            lastElement = element;
        }

        return elements;
    }

    private static PageElement FindElement(nint page, int pageIndex, string id, PdfElementKind? kind)
    {
        var element = ReadPageElements(page).FirstOrDefault(e => e.Id == id)
            ?? throw new ArgumentException($"There is no element with the id '{id}' on page {pageIndex + 1}.", nameof(id));
        if (kind is { } expected && element.Kind != expected)
        {
            throw new ArgumentException($"The element '{id}' is no {expected}.", nameof(id));
        }

        return element;
    }

    private static PdfElementInfo ToInfo(PageElement element, int pageIndex, PageGeometry geometry)
    {
        var data = element.Data;
        var box = element.Kind switch
        {
            PdfElementKind.TextFrame => data?.Bounds ?? data?.Box,
            PdfElementKind.Image => data?.Box,
            _ => null,
        };
        var rect = box is { Length: 4 } ? geometry.RectToDisplay(box[0], box[1], box[2], box[3]) : ObjectBounds(element.Objects, geometry);
        var turns = element.Kind is PdfElementKind.TextFrame or PdfElementKind.Image ? data?.Turns ?? geometry.QuarterTurns : geometry.QuarterTurns;
        return new PdfElementInfo
        {
            Id = element.Id,
            Kind = element.Kind,
            PageIndex = pageIndex,
            Rect = rect,
            Name = element.Kind switch
            {
                PdfElementKind.TextFrame => ShortText(data?.Frame?.ToFrame().PlainText),
                PdfElementKind.Watermark => ShortText(data?.Watermark?.Text),
                PdfElementKind.HeaderFooter => ShortText(data?.HeaderFooter is { } hf
                    ? new[] { hf.HeaderLeft, hf.HeaderCenter, hf.HeaderRight, hf.FooterLeft, hf.FooterCenter, hf.FooterRight }.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))
                    : null),
                _ => data?.Name,
            },
            Rotation = (((geometry.QuarterTurns - turns) % 4 + 4) % 4) * 90,
        };
    }

    private static PdfRect ObjectBounds(IEnumerable<nint> objects, PageGeometry geometry)
    {
        var bounds = PdfRect.Empty;
        foreach (var pageObject in objects)
        {
            float left, bottom, right, top;
            if (PdfiumNative.FPDFPageObj_GetBounds(pageObject, &left, &bottom, &right, &top) != 0)
            {
                bounds = bounds.Union(geometry.RectToDisplay(left, bottom, right, top));
            }
        }

        return bounds;
    }

    private static string? ShortText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var line = string.Join(' ', text.Split(['\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        return line.Length <= 60 ? line : line[..59] + "…";
    }

    private static ElementData RequireFrameData(PageElement element)
    {
        return element.Data is { Box.Length: 4, Frame: not null } data ? data : throw new PdfException(T("Der Textrahmen konnte nicht gelesen werden.", "The text frame couldn’t be read."));
    }

    /// <summary>The settings of a picture (from its objects when they are missing).</summary>
    private static ElementData ImageData(PageElement element, PageGeometry geometry)
    {
        if (element.Data is { Box.Length: 4 } data)
        {
            return data;
        }

        var bounds = geometry.RectToUser(ObjectBounds(element.Objects, geometry));
        return new ElementData { Box = UserBox(bounds), Turns = geometry.QuarterTurns };
    }

    // Writing elements ----------------------------------------------------------------------

    private static string NewElementId() => Guid.NewGuid().ToString("N")[..16];

    private static double[] UserBox(FsRectF rect) => [rect.Left, rect.Bottom, rect.Right, rect.Top];

    /// <summary>The frame's own space (x right, y down, origin at the top-left corner as its reader sees it) for a box placed at quarter turns.</summary>
    private static (Matrix2D LocalToUser, double Width, double Height) LocalSpace(double[] box, int turns)
    {
        var geometry = PageGeometry.FromBox(box[0], box[1], box[2], box[3], turns);
        return (geometry.DisplayToUser, geometry.DisplayWidth, geometry.DisplayHeight);
    }

    private static Matrix2D ImageMatrix(double[] box, int turns)
    {
        var (localToUser, width, height) = LocalSpace(box, turns);
        return new Matrix2D(width, 0, 0, -height, 0, height).Then(localToUser);
    }

    private static void SetImageMatrix(nint imageObject, Matrix2D matrix)
    {
        PdfiumNative.FPDFImageObj_SetMatrix(imageObject, matrix.A, matrix.B, matrix.C, matrix.D, matrix.E, matrix.F);
    }

    private static FsRectF LocalRectToUser(Matrix2D localToUser, double left, double top, double right, double bottom)
    {
        var a = localToUser.Transform(left, top);
        var b = localToUser.Transform(right, bottom);
        return new FsRectF((float)Math.Min(a.X, b.X), (float)Math.Max(a.Y, b.Y), (float)Math.Max(a.X, b.X), (float)Math.Min(a.Y, b.Y));
    }

    /// <summary>Lays out the frame in its box and creates its objects; sets <see cref="ElementData.Bounds"/>, frame and name of <paramref name="data"/>.</summary>
    private List<nint> CreateTextFrameObjects(ElementData data, PdfTextFrame frame)
    {
        var (localToUser, width, minHeight) = LocalSpace(data.Box!, data.Turns);
        var layout = PdfTextFrameLayout.Create(frame, width);
        var height = Math.Max(minHeight, layout.ContentHeight);
        data.Bounds = UserBox(LocalRectToUser(localToUser, 0, 0, width, height));
        data.Frame = FrameData.From(frame);
        data.Name = null;
        return CreateLayoutObjects(layout, width, height, localToUser, placeholder: true);
    }

    /// <summary>
    /// The objects of a laid-out frame: fill and border, the text (one object per segment, per word on justified lines) and the underlines. With
    /// <paramref name="placeholder"/> a frame without any of them gets an invisible rectangle, so the element keeps content to be found by.
    /// </summary>
    private List<nint> CreateLayoutObjects(PdfTextFrameLayout layout, double width, double height, Matrix2D localToUser, bool placeholder)
    {
        var frame = layout.Frame;
        var objects = new List<nint>();
        try
        {
            var borderWidth = frame.Border is null || double.IsNaN(frame.BorderWidth) ? 0 : Math.Max(0, frame.BorderWidth);
            if (frame.Fill is not null || borderWidth > 0)
            {
                var inset = borderWidth / 2;
                var rect = LocalRectToUser(localToUser, inset, inset, Math.Max(inset, width - inset), Math.Max(inset, height - inset));
                objects.Add(CreateRectObject(rect, frame.Fill, borderWidth > 0 ? frame.Border : null, borderWidth));
            }

            foreach (var line in layout.Lines)
            {
                var justified = line.Paragraph < frame.Paragraphs.Count && frame.Paragraphs[line.Paragraph]?.Align == PdfTextAlign.Justify;
                foreach (var segment in line.Segments)
                {
                    foreach (var (offset, text) in justified ? Words(segment.Text) : [(0, segment.Text)])
                    {
                        if (text.AsSpan().Trim(' ').IsEmpty)
                        {
                            continue;
                        }

                        var (font, written) = SegmentFont(segment, text);
                        var textToUser = new Matrix2D(1, 0, 0, -1, segment.CharX[offset], line.Baseline).Then(localToUser);
                        objects.Add(CreateTextObject(font, written, PdfTextFrameLayout.EffectiveSize(segment.Style), segment.Style.Color, textToUser));
                    }
                }
            }

            foreach (var underline in layout.Underlines)
            {
                var rect = underline.Rect;
                objects.Add(CreateRectObject(LocalRectToUser(localToUser, rect.Left, rect.Top, rect.Right, rect.Bottom), underline.Color, null, 0));
            }

            if (objects.Count == 0 && placeholder)
            {
                objects.Add(CreateRectObject(LocalRectToUser(localToUser, 0, 0, width, Math.Max(height, 1)), new PdfColor(255, 255, 255, 0), null, 0));
            }

            return objects;
        }
        catch
        {
            foreach (var pageObject in objects)
            {
                PdfiumNative.FPDFPageObj_Destroy(pageObject);
            }

            throw;
        }
    }

    /// <summary>The words of a text with their spaces: (offset, "word ").</summary>
    private static IEnumerable<(int Offset, string Text)> Words(string text)
    {
        var start = 0;
        var i = 0;
        while (i < text.Length)
        {
            while (i < text.Length && text[i] != ' ')
            {
                i++;
            }

            while (i < text.Length && text[i] == ' ')
            {
                i++;
            }

            yield return (start, text[start..i]);
            start = i;
        }
    }

    /// <summary>The font a segment is written with and its text for that font (the standard font with '?' if the system font is gone).</summary>
    private (TextFont Font, string Text) SegmentFont(PdfTextSegment segment, string text)
    {
        if (segment.IsEmbeddedFont)
        {
            if (segment.FontFile is { } file && _fonts.GetEmbeddedFont(_document, file) is { } embedded)
            {
                return (embedded, text);
            }

            return (_fonts.GetStandardFont(_document), HelveticaMetrics.Sanitize(text));
        }

        return (_fonts.GetStandardFont(_document, segment.FontName), text);
    }

    /// <summary>Marks the objects as one element: they share one "ThixPdf" mark; artifact groups get an /Artifact mark inside it.</summary>
    private void AttachElementMarks(IReadOnlyList<nint> objects, string id, PdfElementKind kind, string json, IReadOnlyList<(int Start, int Count, string Subtype)>? artifacts)
    {
        var mark = ContentMarks.Add(_document, objects[0], ContentMarks.ElementTag,
            (ContentMarks.IdKey, id), (ContentMarks.KindKey, kind.ToString()), (ContentMarks.DataKey, json));
        for (var i = 1; i < objects.Count; i++)
        {
            ContentMarks.Share(objects[i], mark);
        }

        foreach (var (start, count, subtype) in artifacts ?? [])
        {
            if (count <= 0)
            {
                continue;
            }

            var artifact = ContentMarks.Add(_document, objects[start], ContentMarks.ArtifactTag, ("Type", "Pagination"), (ContentMarks.SubtypeKey, subtype));
            for (var i = start + 1; i < start + count; i++)
            {
                ContentMarks.Share(objects[i], artifact);
            }
        }
    }

    /// <summary>
    /// Marks new objects as one element and inserts them into the page (the page owns them afterwards; on failure they are destroyed).
    /// <see cref="Placement.At"/>: before the object at <paramref name="index"/> (one of ThixPdf's), so they join its content stream.
    /// <see cref="Placement.Back"/>: before the page's first object if that is ThixPdf's; else appended and true is returned – the caller then puts
    /// the new stream first (<see cref="MoveNewContentBehind"/>); where that is impossible (signed or encrypted documents) they go before ThixPdf's
    /// first element (behind the other elements only). The page's own content streams are never rewritten: PDFium would write them anew, losing what
    /// it cannot write (inline images, shadings …).
    /// </summary>
    private bool AddElementObjects(nint page, IReadOnlyList<nint> objects, string id, PdfElementKind kind, string json,
        IReadOnlyList<(int Start, int Count, string Subtype)>? artifacts, Placement placement, int index)
    {
        try
        {
            AttachElementMarks(objects, id, kind, json, artifacts);
        }
        catch
        {
            foreach (var pageObject in objects)
            {
                PdfiumNative.FPDFPageObj_Destroy(pageObject);
            }

            throw;
        }

        var behindLater = false;
        if (placement == Placement.Back)
        {
            var count = PdfiumNative.FPDFPage_CountObjects(page);
            var firstElement = FirstElementObjectIndex(page);
            if (count == 0)
            {
                placement = Placement.Front;
            }
            else if (firstElement == 0)
            {
                (placement, index) = (Placement.At, 0);
            }
            else if (CanRewriteFile())
            {
                (placement, behindLater) = (Placement.Front, true);
            }
            else if (firstElement > 0)
            {
                (placement, index) = (Placement.At, firstElement);
            }
            else
            {
                placement = Placement.Front;
            }
        }

        for (var i = 0; i < objects.Count; i++)
        {
            // A failed insert has already destroyed the object (PDFium took ownership); the ones not inserted yet are destroyed here.
            var inserted = placement == Placement.At
                ? PdfiumNative.FPDFPage_InsertObjectAtIndex(page, objects[i], (nuint)(index + i)) != 0
                : PdfiumNative.FPDFPage_InsertObject(page, objects[i]) != 0;
            if (!inserted)
            {
                for (var rest = i + 1; rest < objects.Count; rest++)
                {
                    PdfiumNative.FPDFPageObj_Destroy(objects[rest]);
                }

                throw new PdfException(T("Der Inhalt konnte nicht in die Seite eingefügt werden.", "The content couldn’t be inserted into the page."));
            }
        }

        return behindLater;
    }

    /// <summary>The index of the page's first object that belongs to a ThixPdf element; -1 if there is none.</summary>
    private static int FirstElementObjectIndex(nint page)
    {
        var count = PdfiumNative.FPDFPage_CountObjects(page);
        for (var i = 0; i < count; i++)
        {
            var pageObject = PdfiumNative.FPDFPage_GetObject(page, i);
            if (pageObject != 0 && ContentMarks.Find(pageObject, ContentMarks.ElementTag) != 0)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>True when the document may be saved, changed with PDFsharp and loaded again (no digital signatures, no encryption to lose).</summary>
    private bool CanRewriteFile()
    {
        return PdfiumNative.FPDF_GetSignatureCount(_document) <= 0 && PdfiumNative.FPDF_GetSecurityHandlerRevision(_document) == -1;
    }

    /// <summary>
    /// Redaction: elements the area touches become plain content (their marks go), because their stored settings could still hold what the
    /// redaction removes.
    /// </summary>
    private static void ReleaseElementsInArea(nint page, UserRect region)
    {
        foreach (var element in ReadPageElements(page))
        {
            var touched = element.Objects.Any(pageObject =>
            {
                float left, bottom, right, top;
                return PdfiumNative.FPDFPageObj_GetBounds(pageObject, &left, &bottom, &right, &top) != 0
                    && region.Intersects(new UserRect(left, bottom, right, top));
            });
            if (!touched)
            {
                continue;
            }

            foreach (var pageObject in element.Objects)
            {
                var mark = ContentMarks.Find(pageObject, ContentMarks.ElementTag);
                if (mark != 0)
                {
                    PdfiumNative.FPDFPageObj_RemoveMark(pageObject, mark);
                }
            }
        }
    }

    private static void RemoveObjects(nint page, IEnumerable<nint> objects)
    {
        foreach (var pageObject in objects.ToList())
        {
            if (PdfiumNative.FPDFPage_RemoveObject(page, pageObject) != 0)
            {
                PdfiumNative.FPDFPageObj_Destroy(pageObject);
            }
        }
    }

    /// <summary>Writes a text frame anew (same id) and removes its old objects. Returns true if it still has to be moved behind the content.</summary>
    private bool ReplaceTextFrame(nint page, PageElement element, ElementData data, PdfTextFrame frame, Placement placement)
    {
        var objects = CreateTextFrameObjects(data, frame);
        var behindLater = AddElementObjects(page, objects, element.Id, PdfElementKind.TextFrame, data.ToJson(), null, placement, element.FirstIndex);
        RemoveObjects(page, element.Objects);
        return behindLater;
    }

    /// <summary>
    /// Puts the newest content stream of the pages first (behind everything): the document is saved, the /Contents arrays are reordered with
    /// PDFsharp and the document is loaded again (only called when <see cref="CanRewriteFile"/>). Call it before anything else appends a stream to
    /// these pages. All page handles are invalid afterwards.
    /// </summary>
    private void MoveNewContentBehind(IReadOnlyCollection<int> pageIndices)
    {
        if (pageIndices.Count == 0 || !CanRewriteFile())
        {
            return;
        }

        var reordered = PageContents.MoveLastStreamToFront(SaveCore(PdfSaveMode.Full), pageIndices);
        if (reordered is not null)
        {
            Reload(reordered);
        }
    }

    /// <summary>
    /// A new image object with the same picture: a JPEG is taken over as it is; other pictures are rendered at their pixel size with their
    /// transparency (lossless for pictures ThixPdf placed).
    /// </summary>
    private nint CloneImageObject(nint page, nint source)
    {
        if (IsPlainJpeg(source) && ReadRawImageData(source) is { } jpeg)
        {
            var copy = PdfiumNative.FPDFPageObj_NewImageObj(_document);
            if (copy != 0 && NativeIo.LoadJpegInline(copy, jpeg))
            {
                return copy;
            }

            if (copy != 0)
            {
                PdfiumNative.FPDFPageObj_Destroy(copy);
            }
        }

        uint pixelWidth, pixelHeight;
        FsMatrix original;
        if (PdfiumNative.FPDFImageObj_GetImagePixelSize(source, &pixelWidth, &pixelHeight) == 0 || pixelWidth == 0 || pixelHeight == 0
            || PdfiumNative.FPDFPageObj_GetMatrix(source, &original) == 0)
        {
            throw new PdfException(T("Das Bild konnte nicht gelesen werden.", "The image couldn’t be read."));
        }

        // Render the picture in its own pixel grid (with its soft mask), then restore its place.
        var pixelMatrix = new FsMatrix(pixelWidth, 0, 0, pixelHeight, 0, 0);
        PdfiumNative.FPDFPageObj_SetMatrix(source, &pixelMatrix);
        var bitmap = PdfiumNative.FPDFImageObj_GetRenderedBitmap(_document, page, source);
        PdfiumNative.FPDFPageObj_SetMatrix(source, &original);
        if (bitmap == 0)
        {
            throw new PdfException(T("Das Bild konnte nicht gelesen werden.", "The image couldn’t be read."));
        }

        try
        {
            var clone = PdfiumNative.FPDFPageObj_NewImageObj(_document);
            if (clone == 0 || PdfiumNative.FPDFImageObj_SetBitmap(null, 0, clone, bitmap) == 0)
            {
                if (clone != 0)
                {
                    PdfiumNative.FPDFPageObj_Destroy(clone);
                }

                throw new PdfException(T("Das Bild konnte nicht kopiert werden.", "The image couldn’t be copied."));
            }

            return clone;
        }
        finally
        {
            PdfiumNative.FPDFBitmap_Destroy(bitmap);
        }
    }

    private static bool IsPlainJpeg(nint imageObject)
    {
        if (PdfiumNative.FPDFImageObj_GetImageFilterCount(imageObject) != 1)
        {
            return false;
        }

        var buffer = stackalloc byte[32];
        var length = PdfiumNative.FPDFImageObj_GetImageFilter(imageObject, 0, buffer, new CULong(32)).Value;
        return length is > 0 and <= 32 && new ReadOnlySpan<byte>(buffer, (int)length - 1).SequenceEqual("DCTDecode"u8);
    }

    private static byte[]? ReadRawImageData(nint imageObject)
    {
        var length = PdfiumNative.FPDFImageObj_GetImageDataRaw(imageObject, null, new CULong(0)).Value;
        if (length == 0 || length > int.MaxValue)
        {
            return null;
        }

        var data = new byte[length];
        fixed (byte* pointer = data)
        {
            PdfiumNative.FPDFImageObj_GetImageDataRaw(imageObject, pointer, new CULong((uint)length));
        }

        return data;
    }

    // Checks -------------------------------------------------------------------------------

    private static void ValidateFrame(PdfTextFrame frame)
    {
        if (frame.Paragraphs is null)
        {
            throw new ArgumentException("The frame needs paragraphs.", nameof(frame));
        }

        CheckFinite(frame.Padding, frame.BorderWidth);
        foreach (var paragraph in frame.Paragraphs)
        {
            ArgumentNullException.ThrowIfNull(paragraph, nameof(frame));
            CheckFontSize((paragraph.Style ?? PdfTextStyle.Default).Size);
            foreach (var run in paragraph.Runs ?? [])
            {
                ArgumentNullException.ThrowIfNull(run, nameof(frame));
                CheckFontSize((run.Style ?? PdfTextStyle.Default).Size);
            }

            if (!(paragraph.LineSpacing > 0) || paragraph.LineSpacing > 10)
            {
                throw new ArgumentOutOfRangeException(nameof(frame), paragraph.LineSpacing, "The line spacing must be between 0 and 10.");
            }

            CheckFinite(paragraph.SpaceBefore, paragraph.SpaceAfter, paragraph.Indent);
        }

        static void CheckFinite(params double[] values)
        {
            if (values.Any(value => !double.IsFinite(value)))
            {
                throw new ArgumentOutOfRangeException(nameof(frame), "Spacing, indent, padding and border width must be finite numbers.");
            }
        }
    }

    private static PdfRect ValidateFrameRect(PdfRect rect)
    {
        CheckFiniteRect(rect);
        rect = rect.Normalize();
        if (!(rect.Width > 0))
        {
            throw new ArgumentException("The frame must be wider than 0.", nameof(rect));
        }

        return rect;
    }

    private static PdfRect ValidateImageRect(PdfRect rect)
    {
        CheckFiniteRect(rect);
        rect = rect.Normalize();
        if (rect.IsEmpty)
        {
            throw new ArgumentException("The rectangle must not be empty.", nameof(rect));
        }

        return rect;
    }

    private static void CheckFiniteRect(PdfRect rect)
    {
        if (!double.IsFinite(rect.X) || !double.IsFinite(rect.Y) || !double.IsFinite(rect.Width) || !double.IsFinite(rect.Height))
        {
            throw new ArgumentException("The rectangle must consist of finite numbers.", nameof(rect));
        }
    }
}
