using MatDesktop;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ThixPdf.Core.Business;
using ThixPdf.Core.Models;

namespace ThixPdf.Controls;

/// <summary>Colours of the document's content (ink, stamps) as Avalonia brushes, and the theme's brushes for a control's own drawing.</summary>
public static class DocumentPaint
{
    public static Color ToColor(this ColorValue value) => new(value.A, value.R, value.G, value.B);

    public static Color ColorOf(string? hex) => ColorValue.Parse(hex).ToColor();

    public static IBrush Of(string? hex) => new SolidColorBrush(ColorOf(hex));

    /// <summary>A brush of MatDesktop's theme for drawing in Render (light or dark as the control shows).</summary>
    public static IBrush Theme(Control control, string key) =>
        control.TryFindResource(key, control.ActualThemeVariant, out var value) && value is IBrush brush ? brush : Transparent;

    /// <summary>Nothing (a control that wants the pointer everywhere fills itself with it).</summary>
    public static IBrush Transparent { get; } = new SolidColorBrush(new Color(0, 0, 0, 0));

    /// <summary>The font family of a handwriting style: the first family of <see cref="SignatureFonts"/> installed here, else an italic serif.</summary>
    public static FontFamily SignatureFont(string style)
    {
        var families = SignatureFonts.All.FirstOrDefault(font => font.Name == style).Families ?? SignatureFonts.All[0].Families;
        foreach (var family in families)
        {
            if (FontManager.Current.TryGetGlyphTypeface(new Typeface(family), out var glyphs) && glyphs.FamilyName.Equals(family, StringComparison.OrdinalIgnoreCase))
            {
                return new FontFamily(family);
            }
        }

        return new FontFamily("Georgia, Times New Roman, serif");
    }
}

/// <summary>
/// The field a signature is drawn in (mouse, pen, finger): strokes in the unit box of <see cref="AspectRatio"/>, drawn smooth in the ink. A line
/// and "Hier unterschreiben" show where. <see cref="StrokesChanged"/> after every stroke; <see cref="Clear"/> and <see cref="UndoStroke"/>.
/// </summary>
public sealed class SignaturePad : Control
{
    public static readonly StyledProperty<double> AspectRatioProperty = AvaloniaProperty.Register<SignaturePad, double>(nameof(AspectRatio), 3);

    public static readonly StyledProperty<string> InkProperty = AvaloniaProperty.Register<SignaturePad, string>(nameof(Ink), SignatureInks.Blue);

    public static readonly StyledProperty<double> StrokeWidthProperty = AvaloniaProperty.Register<SignaturePad, double>(nameof(StrokeWidth), 1.6);

    private readonly List<List<Point>> _strokes = [];
    private List<Point>? _current;

    static SignaturePad()
    {
        AffectsRender<SignaturePad>(AspectRatioProperty, InkProperty, StrokeWidthProperty);
        FocusableProperty.OverrideDefaultValue<SignaturePad>(true);
    }

    public SignaturePad()
    {
        Cursor = new Cursor(StandardCursorType.Cross);
        MinHeight = 160;
    }

    public event EventHandler? StrokesChanged;

    public double AspectRatio
    {
        get => GetValue(AspectRatioProperty);
        set => SetValue(AspectRatioProperty, value);
    }

    public string Ink
    {
        get => GetValue(InkProperty);
        set => SetValue(InkProperty, value);
    }

    public double StrokeWidth
    {
        get => GetValue(StrokeWidthProperty);
        set => SetValue(StrokeWidthProperty, value);
    }

    public bool IsEmpty => _strokes.Count == 0;

    /// <summary>The strokes in the unit box (0…1).</summary>
    public IReadOnlyList<IReadOnlyList<StrokePoint>> Strokes =>
        [.. _strokes.Select(stroke => (IReadOnlyList<StrokePoint>)[.. stroke.Select(point => new StrokePoint(point.X, point.Y))])];

    public void SetStrokes(IReadOnlyList<IReadOnlyList<StrokePoint>> strokes)
    {
        _strokes.Clear();
        _strokes.AddRange(strokes.Select(stroke => stroke.Select(point => new Point(point.X, point.Y)).ToList()));
        InvalidateVisual();
    }

    public void Clear()
    {
        _strokes.Clear();
        _current = null;
        InvalidateVisual();
        StrokesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void UndoStroke()
    {
        if (_strokes.Count == 0)
        {
            return;
        }

        _strokes.RemoveAt(_strokes.Count - 1);
        InvalidateVisual();
        StrokesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Adds a stroke given in the unit box (tests, the sample signature of the snapshots).</summary>
    public void AddStroke(IReadOnlyList<StrokePoint> stroke)
    {
        _strokes.Add([.. stroke.Select(point => new Point(point.X, point.Y))]);
        InvalidateVisual();
        StrokesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The box the signature is drawn in: the largest one of <see cref="AspectRatio"/> in the control, centred.</summary>
    public Rect Box => SignatureGeometry.Fit(new Rect(Bounds.Size).Deflate(12), AspectRatio);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        Focus();
        e.Pointer.Capture(this);
        _current = [ToUnit(e.GetPosition(this))];
        _strokes.Add(_current);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_current is null)
        {
            return;
        }

        var box = Box;
        foreach (var point in e.GetIntermediatePoints(this))
        {
            var unit = ToUnit(point.Position);
            var last = _current[^1];
            if (Math.Abs(unit.X - last.X) * box.Width + Math.Abs(unit.Y - last.Y) * box.Height >= 1.2)
            {
                _current.Add(unit);
            }
        }

        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_current is null)
        {
            return;
        }

        if (_current.Count == 1)
        {
            _current.Add(new Point(_current[0].X + 0.002, _current[0].Y)); // a dot
        }

        _current = null;
        e.Pointer.Capture(null);
        StrokesChanged?.Invoke(this, EventArgs.Empty);
    }

    public override void Render(DrawingContext context)
    {
        var box = Box;
        context.FillRectangle(DocumentPaint.Transparent, new Rect(Bounds.Size)); // hit test everywhere
        var line = new Pen(DocumentPaint.Theme(this, "Mat.BorderStrong"), 1, new DashStyle([4, 4], 0));
        var baseline = box.Y + box.Height * 0.78;
        context.DrawLine(line, new Point(box.X, baseline), new Point(box.Right, baseline));
        if (_strokes.Count == 0)
        {
            var hint = new FormattedText(T("Hier unterschreiben", "Sign here"), System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                Typeface.Default, 13, DocumentPaint.Theme(this, "Mat.TextFaint"));
            context.DrawText(hint, new Point(box.X, baseline + 6));
            context.DrawText(new FormattedText("✕", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, 16,
                DocumentPaint.Theme(this, "Mat.TextFaint")), new Point(box.X, baseline - 22));
        }

        SignatureGeometry.DrawStrokes(context, _strokes, box, DocumentPaint.Of(Ink), StrokeWidth);
    }

    private Point ToUnit(Point point)
    {
        var box = Box;
        return new Point(
            Math.Round(Math.Clamp((point.X - box.X) / Math.Max(1, box.Width), 0, 1), 4),
            Math.Round(Math.Clamp((point.Y - box.Y) / Math.Max(1, box.Height), 0, 1), 4));
    }
}

/// <summary>Drawing a saved signature: the box of its aspect in a rectangle and its strokes as smooth lines.</summary>
public static class SignatureGeometry
{
    /// <summary>The largest rectangle of <paramref name="aspectRatio"/> (width : height) inside <paramref name="bounds"/>, centred.</summary>
    public static Rect Fit(Rect bounds, double aspectRatio)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return bounds;
        }

        var width = Math.Min(bounds.Width, bounds.Height * aspectRatio);
        var height = width / aspectRatio;
        return new Rect(bounds.X + (bounds.Width - width) / 2, bounds.Y + (bounds.Height - height) / 2, width, height);
    }

    /// <summary>Strokes of the unit box drawn into <paramref name="box"/>; the width is given for a box 40 pt high and scales with it.</summary>
    public static void DrawStrokes(DrawingContext context, IEnumerable<IReadOnlyList<Point>> strokes, Rect box, IBrush ink, double strokeWidth)
    {
        var pen = new Pen(ink, Math.Max(0.6, strokeWidth * box.Height / 40), lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        foreach (var stroke in strokes)
        {
            if (stroke.Count < 2)
            {
                continue;
            }

            var geometry = new StreamGeometry();
            using (var draw = geometry.Open())
            {
                Point At(int index) => new(box.X + stroke[index].X * box.Width, box.Y + stroke[index].Y * box.Height);
                draw.BeginFigure(At(0), false);
                for (var index = 1; index < stroke.Count - 1; index++)
                {
                    var control = At(index);
                    var next = At(index + 1);
                    draw.QuadraticBezierTo(control, new Point((control.X + next.X) / 2, (control.Y + next.Y) / 2));
                }

                draw.LineTo(At(stroke.Count - 1));
                draw.EndFigure(false);
            }

            context.DrawGeometry(null, pen, geometry);
        }
    }
}

/// <summary>A saved signature drawn as it will look in the PDF (lists, the ribbon's gallery, the placement under the pointer).</summary>
public sealed class SignaturePreview : Control
{
    private SavedSignature? _signature;
    private Bitmap? _picture;

    public SavedSignature? Signature
    {
        get => _signature;
        set
        {
            _signature = value;
            _picture?.Dispose();
            _picture = null;
            if (value is { ImageBase64: { Length: > 0 } image } && value.Kind != SignatureKind.Drawn)
            {
                try
                {
                    _picture = new Bitmap(new MemoryStream(Convert.FromBase64String(image)));
                }
                catch (Exception exception) when (exception is FormatException or ArgumentException or InvalidOperationException)
                {
                    _picture = null;
                }
            }

            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        if (_signature is not { } signature)
        {
            return;
        }

        var box = SignatureGeometry.Fit(new Rect(Bounds.Size), signature.AspectRatio);
        if (signature.Kind == SignatureKind.Drawn)
        {
            SignatureGeometry.DrawStrokes(context, signature.Strokes.Select(stroke => (IReadOnlyList<Point>)[.. stroke.Select(point => new Point(point.X, point.Y))]),
                box, DocumentPaint.Of(signature.Color), signature.StrokeWidth);
            return;
        }

        if (_picture is { } picture)
        {
            var size = picture.Size;
            var fitted = SignatureGeometry.Fit(new Rect(Bounds.Size), size.Width / Math.Max(1, size.Height));
            context.DrawImage(picture, new Rect(size), fitted);
            return;
        }

        if (signature.Kind == SignatureKind.Typed && signature.Text.Length > 0)
        {
            DrawTyped(context, signature, box);
        }
    }

    /// <summary>A typed signature: its text in the handwriting style, as large as the box allows.</summary>
    internal static void DrawTyped(DrawingContext context, SavedSignature signature, Rect box)
    {
        var typeface = new Typeface(DocumentPaint.SignatureFont(signature.Font), FontStyle.Normal, FontWeight.Normal);
        var brush = DocumentPaint.Of(signature.Color);
        var size = box.Height * 0.62;
        var text = Text(size);
        if (text.Width > box.Width * 0.96)
        {
            size *= box.Width * 0.96 / text.Width;
            text = Text(size);
        }

        context.DrawText(text, new Point(box.X + (box.Width - text.Width) / 2, box.Y + (box.Height - text.Height) / 2));

        FormattedText Text(double fontSize) => new(signature.Text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, Math.Max(4, fontSize), brush);
    }
}

/// <summary>
/// A stamp as it is placed: the frame (round, square or none) in its colour, the word in bold capitals and the second line with author and
/// date. <see cref="Layout"/> gives its size in points, the same on screen and in the PDF.
/// </summary>
public sealed class StampPreview : Control
{
    private SavedStamp? _stamp;
    private string _subtext = "";

    public SavedStamp? Stamp
    {
        get => _stamp;
        set
        {
            _stamp = value;
            InvalidateVisual();
            InvalidateMeasure();
        }
    }

    /// <summary>The second line as stamped (author and date filled in).</summary>
    public string Subtext
    {
        get => _subtext;
        set
        {
            _subtext = value;
            InvalidateVisual();
            InvalidateMeasure();
        }
    }

    /// <summary>The size of a stamp in points (text 20 pt bold, the second line 8 pt).</summary>
    public static Size Layout(SavedStamp stamp, string subtext)
    {
        var (title, sub) = Texts(stamp, subtext, 1, Brushes_Black);
        var width = Math.Max(title.Width, sub?.Width ?? 0) + 24;
        var height = title.Height + (sub?.Height ?? 0) + 14;
        return new Size(Math.Ceiling(width), Math.Ceiling(height));
    }

    protected override Size MeasureOverride(Size availableSize) => _stamp is { } stamp ? Layout(stamp, _subtext) : default;

    public override void Render(DrawingContext context)
    {
        if (_stamp is not { } stamp)
        {
            return;
        }

        var natural = Layout(stamp, _subtext);
        var scale = Math.Min(Bounds.Width / natural.Width, Bounds.Height / natural.Height);
        if (scale <= 0 || double.IsNaN(scale))
        {
            return;
        }

        using var push = context.PushTransform(Matrix.CreateTranslation((Bounds.Width - natural.Width * scale) / 2, (Bounds.Height - natural.Height * scale) / 2)
                                                * Matrix.CreateScale(1, 1));
        Draw(context, stamp, _subtext, scale);
    }

    /// <summary>Draws the stamp at <paramref name="scale"/> × its natural size, at the origin.</summary>
    internal static void Draw(DrawingContext context, SavedStamp stamp, string subtext, double scale)
    {
        var brush = DocumentPaint.Of(stamp.Color);
        var natural = Layout(stamp, subtext);
        var frame = new Rect(1.5 * scale, 1.5 * scale, (natural.Width - 3) * scale, (natural.Height - 3) * scale);
        if (stamp.Shape != StampShape.TextOnly)
        {
            var pen = new Pen(brush, 2.2 * scale);
            var radius = stamp.Shape == StampShape.Rounded ? 7 * scale : 0;
            context.DrawRectangle(null, pen, frame, radius, radius);
        }

        var (title, sub) = Texts(stamp, subtext, scale, brush);
        var y = 7 * scale;
        context.DrawText(title, new Point((natural.Width * scale - title.Width) / 2, y));
        if (sub is not null)
        {
            context.DrawText(sub, new Point((natural.Width * scale - sub.Width) / 2, y + title.Height));
        }
    }

    private static (FormattedText Title, FormattedText? Sub) Texts(SavedStamp stamp, string subtext, double scale, IBrush brush)
    {
        var culture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
        var title = new FormattedText(stamp.Text.ToUpper(culture), culture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold), 20 * scale, brush);
        var sub = subtext.Length == 0 ? null : new FormattedText(subtext, culture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold), 8 * scale, brush);
        return (title, sub);
    }

    private static readonly IBrush Brushes_Black = new SolidColorBrush(new Color(255, 0, 0, 0));
}

/// <summary>
/// Pictures of signatures and stamps for the PDF: a typed signature or a stamp drawn into a PNG at a resolution that stays sharp when printed
/// (the PDF engine places it as an image stamp). Runs on the UI thread (Avalonia renders the text).
/// </summary>
public static class LibraryPictures
{
    /// <summary>A typed signature as PNG, <paramref name="height"/> pixels high (transparent background).</summary>
    public static byte[] TypedSignaturePng(SavedSignature signature, int height = 240)
    {
        var width = (int)Math.Ceiling(height * signature.AspectRatio);
        return Render(width, height, context => SignaturePreview.DrawTyped(context, signature, new Rect(0, 0, width, height)));
    }

    /// <summary>A stamp as PNG at <paramref name="scale"/> pixels per point, with its size in points.</summary>
    public static (byte[] Png, Size Points) StampPng(SavedStamp stamp, string subtext, double scale = 4)
    {
        var size = StampPreview.Layout(stamp, subtext);
        var png = Render((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale), context => StampPreview.Draw(context, stamp, subtext, scale));
        return (png, size);
    }

    private static byte[] Render(int width, int height, Action<DrawingContext> draw)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(Math.Max(1, width), Math.Max(1, height)), new Vector(96, 96));
        using (var context = bitmap.CreateDrawingContext())
        {
            draw(context);
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream);
        return stream.ToArray();
    }
}
