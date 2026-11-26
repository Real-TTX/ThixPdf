using System.Runtime.InteropServices;
using ThixPdf.Pdf.Internal;
using ThixPdf.Pdf.Native;

namespace ThixPdf.Pdf;

public sealed unsafe partial class PdfFile
{
    /// <summary>Extracts the text of a page with the boxes of all characters (display space).</summary>
    public PdfPageText GetText(int pageIndex)
    {
        using var scope = Enter();
        var page = GetPage(pageIndex);
        var geometry = GetGeometry(pageIndex);
        var textPage = PdfiumNative.FPDFText_LoadPage(page);
        if (textPage == 0)
        {
            return new PdfPageText(pageIndex, [], [], []);
        }

        try
        {
            var count = Math.Max(0, PdfiumNative.FPDFText_CountChars(textPage));
            var codePoints = new int[count];
            var boxes = new PdfRect[count];
            var generated = new bool[count];
            for (var i = 0; i < count; i++)
            {
                codePoints[i] = (int)PdfiumNative.FPDFText_GetUnicode(textPage, i);
                generated[i] = PdfiumNative.FPDFText_IsGenerated(textPage, i) == 1;
                boxes[i] = generated[i] ? PdfRect.Empty : ReadCharBox(textPage, i, geometry);
            }

            return new PdfPageText(pageIndex, codePoints, boxes, generated);
        }
        finally
        {
            PdfiumNative.FPDFText_ClosePage(textPage);
        }
    }

    private static PdfRect ReadCharBox(nint textPage, int index, PageGeometry geometry)
    {
        FsRectF loose;
        if (PdfiumNative.FPDFText_GetLooseCharBox(textPage, index, &loose) != 0 && loose.Right > loose.Left)
        {
            return geometry.RectToDisplay(loose);
        }

        double left, right, bottom, top;
        if (PdfiumNative.FPDFText_GetCharBox(textPage, index, &left, &right, &bottom, &top) != 0 && right > left)
        {
            return geometry.RectToDisplay(left, bottom, right, top);
        }

        return PdfRect.Empty;
    }

    /// <summary>Finds all occurrences in the whole document (pages in order). The lock is released between pages.</summary>
    public IReadOnlyList<PdfSearchHit> Search(string text, bool matchCase, bool wholeWord, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        var hits = new List<PdfSearchHit>();
        if (text.Length == 0)
        {
            return hits;
        }

        for (var pageIndex = 0; pageIndex < PageCount; pageIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            hits.AddRange(SearchPage(pageIndex, text, matchCase, wholeWord));
        }

        return hits;
    }

    /// <summary>Finds all occurrences on one page (for progressive search in the UI).</summary>
    public IReadOnlyList<PdfSearchHit> SearchPage(int pageIndex, string text, bool matchCase, bool wholeWord)
    {
        ArgumentNullException.ThrowIfNull(text);
        using var scope = Enter();
        var hits = new List<PdfSearchHit>();
        if (text.Length == 0 || pageIndex < 0 || pageIndex >= PdfiumNative.FPDF_GetPageCount(_document))
        {
            return hits;
        }

        var page = GetPage(pageIndex);
        var geometry = GetGeometry(pageIndex);
        var textPage = PdfiumNative.FPDFText_LoadPage(page);
        if (textPage == 0)
        {
            return hits;
        }

        try
        {
            var flags = (matchCase ? PdfiumNative.FindMatchCase : 0) | (wholeWord ? PdfiumNative.FindMatchWholeWord : 0);
            var search = PdfiumNative.FPDFText_FindStart(textPage, text, new CULong(flags), 0);
            if (search == 0)
            {
                return hits;
            }

            try
            {
                while (PdfiumNative.FPDFText_FindNext(search) != 0)
                {
                    var start = PdfiumNative.FPDFText_GetSchResultIndex(search);
                    var count = PdfiumNative.FPDFText_GetSchCount(search);
                    hits.Add(new PdfSearchHit(pageIndex, start, count, ReadTextRects(textPage, start, count, geometry)));
                }
            }
            finally
            {
                PdfiumNative.FPDFText_FindClose(search);
            }
        }
        finally
        {
            PdfiumNative.FPDFText_ClosePage(textPage);
        }

        return hits;
    }

    private static List<PdfRect> ReadTextRects(nint textPage, int start, int count, PageGeometry geometry)
    {
        var rects = new List<PdfRect>();
        var rectCount = PdfiumNative.FPDFText_CountRects(textPage, start, count);
        for (var i = 0; i < rectCount; i++)
        {
            double left, top, right, bottom;
            if (PdfiumNative.FPDFText_GetRect(textPage, i, &left, &top, &right, &bottom) != 0)
            {
                rects.Add(geometry.RectToDisplay(left, bottom, right, top));
            }
        }

        return rects;
    }
}
