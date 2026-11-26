using ThixPdf.Pdf.Internal;
using ThixPdf.Pdf.Native;

namespace ThixPdf.Pdf;

public sealed unsafe partial class PdfFile
{
    private const int MaxOutlineDepth = 64;
    private const int MaxOutlineItems = 100_000;

    private readonly Dictionary<int, PageGeometry> _geometryCache = [];

    /// <summary>Size (display space), rotation and page label of a page. Loads (parses) the page.</summary>
    public PdfPageInfo GetPageInfo(int pageIndex)
    {
        using var scope = Enter();
        var geometry = GetGeometry(pageIndex);
        var label = NativeStrings.ReadUtf16((buffer, length) => PdfiumNative.FPDF_GetPageLabel(_document, pageIndex, buffer, length));
        return new PdfPageInfo(geometry.DisplayWidth, geometry.DisplayHeight, geometry.RotationDegrees, NullIfEmpty(label));
    }

    /// <summary>Size of a page as displayed, without parsing the page content (cheap; use it for the initial layout).</summary>
    public PdfSize GetPageSize(int pageIndex)
    {
        using var scope = Enter();
        if (_pages.TryGetValue(pageIndex, out var cached) && cached.Geometry is { } geometry)
        {
            return new PdfSize(geometry.DisplayWidth, geometry.DisplayHeight);
        }

        ValidatePageIndex(pageIndex);
        FsSizeF size;
        if (PdfiumNative.FPDF_GetPageSizeByIndexF(_document, pageIndex, &size) == 0)
        {
            throw new PdfFormatException();
        }

        return new PdfSize(size.Width, size.Height);
    }

    /// <summary>The bookmarks (outline) of the document.</summary>
    public IReadOnlyList<PdfOutlineItem> GetOutline()
    {
        using var scope = Enter();
        var visited = new HashSet<nint>();
        var budget = MaxOutlineItems;
        return ReadOutlineLevel(0, 0, visited, ref budget);
    }

    private List<PdfOutlineItem> ReadOutlineLevel(nint parent, int depth, HashSet<nint> visited, ref int budget)
    {
        var items = new List<PdfOutlineItem>();
        if (depth > MaxOutlineDepth)
        {
            return items;
        }

        for (var bookmark = PdfiumNative.FPDFBookmark_GetFirstChild(_document, parent);
             bookmark != 0 && budget > 0 && visited.Add(bookmark);
             bookmark = PdfiumNative.FPDFBookmark_GetNextSibling(_document, bookmark))
        {
            budget--;
            var current = bookmark;
            var title = NativeStrings.ReadUtf16((buffer, length) => PdfiumNative.FPDFBookmark_GetTitle(current, buffer, length));
            var destination = PdfiumNative.FPDFBookmark_GetDest(_document, bookmark);
            string? uri = null;
            if (destination == 0)
            {
                (destination, uri) = ResolveAction(PdfiumNative.FPDFBookmark_GetAction(bookmark));
            }

            var (pageIndex, point) = ResolveDestination(destination);
            var children = ReadOutlineLevel(bookmark, depth + 1, visited, ref budget);
            items.Add(new PdfOutlineItem(title, pageIndex, point, uri, children));
        }

        return items;
    }

    /// <summary>The link annotations of a page.</summary>
    public IReadOnlyList<PdfLink> GetLinks(int pageIndex)
    {
        using var scope = Enter();
        var page = GetPage(pageIndex);
        var geometry = GetGeometry(pageIndex);
        var links = new List<PdfLink>();
        var position = 0;
        nint link;
        while (PdfiumNative.FPDFLink_Enumerate(page, &position, &link) != 0)
        {
            FsRectF rect;
            if (PdfiumNative.FPDFLink_GetAnnotRect(link, &rect) == 0)
            {
                continue;
            }

            var destination = PdfiumNative.FPDFLink_GetDest(_document, link);
            string? uri = null;
            if (destination == 0)
            {
                (destination, uri) = ResolveAction(PdfiumNative.FPDFLink_GetAction(link));
            }

            var (targetPage, point) = ResolveDestination(destination);
            if (targetPage < 0 && uri is null)
            {
                continue;
            }

            links.Add(new PdfLink(geometry.RectToDisplay(rect), targetPage, point, uri));
        }

        return links;
    }

    private (nint Destination, string? Uri) ResolveAction(nint action)
    {
        if (action == 0)
        {
            return (0, null);
        }

        var type = (uint)PdfiumNative.FPDFAction_GetType(action).Value;
        if (type == PdfiumNative.ActionGoTo)
        {
            return (PdfiumNative.FPDFAction_GetDest(_document, action), null);
        }

        if (type == PdfiumNative.ActionUri)
        {
            var uri = ReadAscii((buffer, length) => PdfiumNative.FPDFAction_GetURIPath(_document, action, buffer, length));
            return (0, NullIfEmpty(uri.Trim()));
        }

        return (0, null);
    }

    private (int PageIndex, PdfPoint? Point) ResolveDestination(nint destination)
    {
        if (destination == 0)
        {
            return (-1, null);
        }

        var pageIndex = PdfiumNative.FPDFDest_GetDestPageIndex(_document, destination);
        if (pageIndex < 0 || pageIndex >= PdfiumNative.FPDF_GetPageCount(_document))
        {
            return (-1, null);
        }

        int hasX, hasY, hasZoom;
        float x, y, zoom;
        if (PdfiumNative.FPDFDest_GetLocationInPage(destination, &hasX, &hasY, &hasZoom, &x, &y, &zoom) == 0 || (hasX == 0 && hasY == 0))
        {
            return (pageIndex, null);
        }

        var geometry = GetGeometryForDestination(pageIndex);
        var origin = geometry.DisplayToUser.Transform(0, 0);
        var point = geometry.ToDisplay(hasX != 0 ? x : origin.X, hasY != 0 ? y : origin.Y);
        point = new PdfPoint(Math.Clamp(point.X, 0, geometry.DisplayWidth), Math.Clamp(point.Y, 0, geometry.DisplayHeight));
        return (pageIndex, point);
    }

    /// <summary>Geometry of a page without keeping it loaded (for link targets).</summary>
    private PageGeometry GetGeometryForDestination(int pageIndex)
    {
        if (_pages.TryGetValue(pageIndex, out var cached))
        {
            return cached.Geometry ??= PageGeometry.FromPage(cached.Handle);
        }

        if (_geometryCache.TryGetValue(pageIndex, out var geometry))
        {
            return geometry;
        }

        var page = PdfiumNative.FPDF_LoadPage(_document, pageIndex);
        if (page == 0)
        {
            return PageGeometry.FromBox(0, 0, 612, 792, 0);
        }

        geometry = PageGeometry.FromPage(page);
        PdfiumNative.FPDF_ClosePage(page);
        _geometryCache[pageIndex] = geometry;
        return geometry;
    }

    /// <summary>The display/user space mapping of a page (for the PDFsharp based tools and tests).</summary>
    internal PageGeometry GetPageGeometry(int pageIndex)
    {
        using var scope = Enter();
        return GetGeometry(pageIndex);
    }

    /// <summary>Forgets everything that depends on page indices or page geometry.</summary>
    private void InvalidatePages()
    {
        CloseAllPages();
        _geometryCache.Clear();
        _decorationState = null;
    }
}

/// <summary>A size in points.</summary>
public readonly record struct PdfSize(double Width, double Height);
