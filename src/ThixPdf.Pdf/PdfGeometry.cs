namespace ThixPdf.Pdf;

/// <summary>A point in display space: points (1/72 in), origin top-left of the page as displayed.</summary>
public readonly record struct PdfPoint(double X, double Y)
{
    public PdfPoint Offset(double dx, double dy) => new(X + dx, Y + dy);
}

/// <summary>
/// A rectangle in display space: points (1/72 in), origin top-left of the page as displayed (rotation and crop box applied).
/// </summary>
public readonly record struct PdfRect(double X, double Y, double Width, double Height)
{
    public static PdfRect Empty => default;

    public double Left => X;

    public double Top => Y;

    public double Right => X + Width;

    public double Bottom => Y + Height;

    public PdfPoint Center => new(X + Width / 2, Y + Height / 2);

    public bool IsEmpty => Width <= 0 || Height <= 0;

    public static PdfRect FromEdges(double left, double top, double right, double bottom)
    {
        return new PdfRect(Math.Min(left, right), Math.Min(top, bottom), Math.Abs(right - left), Math.Abs(bottom - top));
    }

    public static PdfRect FromPoints(IEnumerable<PdfPoint> points)
    {
        var minX = double.MaxValue;
        var minY = double.MaxValue;
        var maxX = double.MinValue;
        var maxY = double.MinValue;
        var any = false;
        foreach (var point in points)
        {
            any = true;
            minX = Math.Min(minX, point.X);
            minY = Math.Min(minY, point.Y);
            maxX = Math.Max(maxX, point.X);
            maxY = Math.Max(maxY, point.Y);
        }

        return any ? FromEdges(minX, minY, maxX, maxY) : Empty;
    }

    /// <summary>The same rectangle with non-negative width and height.</summary>
    public PdfRect Normalize() => FromEdges(X, Y, X + Width, Y + Height);

    public PdfRect Inflate(double dx, double dy) => new(X - dx, Y - dy, Width + 2 * dx, Height + 2 * dy);

    public PdfRect Offset(double dx, double dy) => new(X + dx, Y + dy, Width, Height);

    public bool Contains(PdfPoint point) => point.X >= X && point.X <= Right && point.Y >= Y && point.Y <= Bottom;

    public bool Contains(PdfRect other) => other.X >= X && other.Right <= Right && other.Y >= Y && other.Bottom <= Bottom;

    public bool IntersectsWith(PdfRect other)
    {
        return other.X < Right && other.Right > X && other.Y < Bottom && other.Bottom > Y;
    }

    public PdfRect Intersect(PdfRect other)
    {
        var left = Math.Max(X, other.X);
        var top = Math.Max(Y, other.Y);
        var right = Math.Min(Right, other.Right);
        var bottom = Math.Min(Bottom, other.Bottom);
        return right <= left || bottom <= top ? Empty : new PdfRect(left, top, right - left, bottom - top);
    }

    public PdfRect Union(PdfRect other)
    {
        if (IsEmpty)
        {
            return other;
        }

        if (other.IsEmpty)
        {
            return this;
        }

        return FromEdges(Math.Min(X, other.X), Math.Min(Y, other.Y), Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));
    }
}

/// <summary>
/// A quadrilateral in display space (used for text markup). The corners are named as seen by the reader of the text.
/// </summary>
public readonly record struct PdfQuad(PdfPoint TopLeft, PdfPoint TopRight, PdfPoint BottomLeft, PdfPoint BottomRight)
{
    public static PdfQuad FromRect(PdfRect rect)
    {
        var r = rect.Normalize();
        return new PdfQuad(new PdfPoint(r.X, r.Y), new PdfPoint(r.Right, r.Y), new PdfPoint(r.X, r.Bottom), new PdfPoint(r.Right, r.Bottom));
    }

    public PdfRect Bounds => PdfRect.FromPoints([TopLeft, TopRight, BottomLeft, BottomRight]);
}

/// <summary>A rectangle in device pixels (used to render a part of a page).</summary>
public readonly record struct PdfPixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;
}
