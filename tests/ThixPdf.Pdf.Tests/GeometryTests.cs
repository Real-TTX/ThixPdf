using ThixPdf.Pdf.Internal;
using ThixPdf.Pdf.Native;

namespace ThixPdf.Pdf.Tests;

/// <summary>The display-space rule: points, top-left origin, page as displayed (rotation and crop box applied).</summary>
public class GeometryTests
{
    public static TheoryData<int, bool> Cases()
    {
        var data = new TheoryData<int, bool>();
        foreach (var rotation in new[] { 0, 90, 180, 270 })
        {
            data.Add(rotation, false);
            data.Add(rotation, true);
        }

        return data;
    }

    private static TestPdfs.Page PageWithMarker(int rotation, bool offsetCrop)
    {
        // Media box 600 x 800; a black 20 x 10 square at user (150, 600).
        var crop = offsetCrop ? new double[] { 100, 50, 500, 750 } : null;
        return new TestPdfs.Page([0, 0, 600, 800], TestPdfs.FilledRect(150, 600, 20, 10), crop, rotation);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public unsafe void DisplayAndUserSpace_RoundTrip_MatchesPdfium(int rotation, bool offsetCrop)
    {
        using var file = PdfFile.Open(TestPdfs.Build(PageWithMarker(rotation, offsetCrop)));
        var geometry = file.GetPageGeometry(0);
        var info = file.GetPageInfo(0);
        Assert.Equal(rotation, info.Rotation);
        var (width, height) = offsetCrop ? (400.0, 700.0) : (600.0, 800.0);
        if (rotation % 180 != 0)
        {
            (width, height) = (height, width);
        }

        Assert.Equal(width, info.Width, 3);
        Assert.Equal(height, info.Height, 3);

        foreach (var point in new[] { new PdfPoint(0, 0), new PdfPoint(10.5, 20.25), new PdfPoint(width, height), new PdfPoint(width / 3, height / 2) })
        {
            var (x, y) = geometry.ToUser(point);
            var back = geometry.ToDisplay(x, y);
            Assert.Equal(point.X, back.X, 6);
            Assert.Equal(point.Y, back.Y, 6);

            // Compare with PDFium's own page-to-device mapping at 10 device pixels per point.
            lock (PdfiumLibrary.Gate)
            {
                var page = PdfiumNative.FPDF_LoadPage(GetDocument(file), 0);
                int deviceX, deviceY;
                PdfiumNative.FPDF_PageToDevice(page, 0, 0, (int)Math.Round(width * 10), (int)Math.Round(height * 10), 0, x, y, &deviceX, &deviceY);
                PdfiumNative.FPDF_ClosePage(page);
                Assert.InRange(deviceX / 10.0, point.X - 0.15, point.X + 0.15);
                Assert.InRange(deviceY / 10.0, point.Y - 0.15, point.Y + 0.15);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Render_MarkerAppearsWhereDisplaySpaceSaysSo(int rotation, bool offsetCrop)
    {
        using var file = PdfFile.Open(TestPdfs.Build(PageWithMarker(rotation, offsetCrop)));
        var geometry = file.GetPageGeometry(0);
        var marker = geometry.RectToDisplay(150, 600, 170, 610);
        const double Scale = 2;
        var bitmap = file.Render(0, Scale);

        Assert.True(Pixels.IsDark(Pixels.At(bitmap, marker.Center.X * Scale, marker.Center.Y * Scale)));
        var area = marker.Width * marker.Height * Scale * Scale;
        Assert.InRange(Pixels.CountNonWhite(bitmap, marker, Scale), area * 0.8, area * 1.2);
        Assert.InRange(Pixels.CountNonWhite(bitmap, 0, 0, bitmap.Width, bitmap.Height), area * 0.8, area * 1.3);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Annotation_RectRoundTrip_OnRotatedAndCroppedPages(int rotation, bool offsetCrop)
    {
        using var file = PdfFile.Open(TestPdfs.Build(PageWithMarker(rotation, offsetCrop)));
        var rect = new PdfRect(40, 60, 120, 30);
        var index = file.AddShape(0, PdfShapeKind.Rectangle, rect, PdfColor.Red, null, 2, "Test");
        var info = file.GetAnnotations(0).Single(a => a.Index == index);
        Assert.Equal(rect.X, info.Rect.X, 2);
        Assert.Equal(rect.Y, info.Rect.Y, 2);
        Assert.Equal(rect.Width, info.Rect.Width, 2);
        Assert.Equal(rect.Height, info.Rect.Height, 2);

        const double Scale = 2;
        var bitmap = file.Render(0, Scale);
        var border = Pixels.At(bitmap, (rect.X + 1) * Scale, rect.Center.Y * Scale);
        Assert.True(border.R > 200 && border.G < 80, $"Expected the red border at the left edge, got {border}.");
    }

    [Fact]
    public void Text_BoxesOnRotatedPage_AreInDisplaySpace()
    {
        var page = new TestPdfs.Page([0, 0, 600, 800], TestPdfs.TextAt(100, 700, 20, "Drehung"), null, 90);
        using var file = PdfFile.Open(TestPdfs.Build(page));
        var text = file.GetText(0);
        Assert.StartsWith("Drehung", text.Text);
        var geometry = file.GetPageGeometry(0);
        var origin = geometry.ToDisplay(100, 700);
        var box = text.CharBox(0);

        // On a page rotated by 90°, user-space text running right runs downwards on screen.
        Assert.InRange(origin.X, box.X - 25, box.Right + 25);
        Assert.True(text.CharBox(3).Y > box.Y);
        Assert.Equal(0, text.HitTest(box.Center));
    }

    internal static nint GetDocument(PdfFile file)
    {
        var field = typeof(PdfFile).GetField("_document", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        return (nint)field.GetValue(file)!;
    }
}
