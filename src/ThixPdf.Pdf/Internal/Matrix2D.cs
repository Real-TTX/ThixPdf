namespace ThixPdf.Pdf.Internal;

/// <summary>
/// A 2D affine matrix in PDF convention: x' = A·x + C·y + E, y' = B·x + D·y + F (row vector times matrix).
/// </summary>
internal readonly record struct Matrix2D(double A, double B, double C, double D, double E, double F)
{
    public static Matrix2D Identity => new(1, 0, 0, 1, 0, 0);

    public static Matrix2D Translation(double dx, double dy) => new(1, 0, 0, 1, dx, dy);

    public static Matrix2D Scale(double sx, double sy) => new(sx, 0, 0, sy, 0, 0);

    /// <summary>Counter-clockwise rotation in a y-up system (clockwise on screen in a y-down system).</summary>
    public static Matrix2D Rotation(double radians)
    {
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        return new Matrix2D(cos, sin, -sin, cos, 0, 0);
    }

    /// <summary>Maps the rectangle <paramref name="from"/> onto <paramref name="to"/> (scale + translate).</summary>
    public static Matrix2D RectToRect(PdfRect from, PdfRect to)
    {
        var sx = from.Width == 0 ? 1 : to.Width / from.Width;
        var sy = from.Height == 0 ? 1 : to.Height / from.Height;
        return new Matrix2D(sx, 0, 0, sy, to.X - from.X * sx, to.Y - from.Y * sy);
    }

    public (double X, double Y) Transform(double x, double y) => (A * x + C * y + E, B * x + D * y + F);

    public PdfPoint Transform(PdfPoint point)
    {
        var (x, y) = Transform(point.X, point.Y);
        return new PdfPoint(x, y);
    }

    /// <summary>The matrix that applies this matrix first, then <paramref name="next"/>.</summary>
    public Matrix2D Then(Matrix2D next)
    {
        return new Matrix2D(
            A * next.A + B * next.C,
            A * next.B + B * next.D,
            C * next.A + D * next.C,
            C * next.B + D * next.D,
            E * next.A + F * next.C + next.E,
            E * next.B + F * next.D + next.F);
    }

    public Matrix2D Invert()
    {
        var determinant = A * D - B * C;
        if (Math.Abs(determinant) < 1e-12)
        {
            return Identity;
        }

        var a = D / determinant;
        var b = -B / determinant;
        var c = -C / determinant;
        var d = A / determinant;
        var e = -(E * a + F * c);
        var f = -(E * b + F * d);
        return new Matrix2D(a, b, c, d, e, f);
    }
}
