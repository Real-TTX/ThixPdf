namespace ThixPdf.Pdf.Tests;

/// <summary>THE layout of text frames: pure computation on the standard font metrics (Helvetica 10 pt: a = 5.56, space = 2.78).</summary>
public class TextFrameLayoutTests
{
    private const double A = 5.56;
    private const double Space = 2.78;
    private const double SansLine = (1854 + 434 + 67) / 2048.0;

    private static readonly PdfTextStyle Ten = new() { Size = 10 };

    private static PdfParagraph Paragraph(string text, PdfTextAlign align = PdfTextAlign.Left, PdfTextStyle? style = null, PdfListStyle list = PdfListStyle.None) => new()
    {
        Runs = text.Length == 0 ? [] : [new PdfTextRun(text, style ?? Ten)],
        Style = style ?? Ten,
        Align = align,
        LineSpacing = 1,
        SpaceAfter = 0,
        List = list,
    };

    private static PdfTextFrameLayout Layout(double width, params PdfParagraph[] paragraphs) =>
        PdfTextFrameLayout.Create(new PdfTextFrame { Paragraphs = paragraphs, Padding = 0 }, width);

    private static double X(PdfTextFrameLayout layout, int paragraph, int offset) => layout.GetCaret(new PdfTextPosition(paragraph, offset)).X;

    [Fact]
    public void Wrap_BreaksAfterSpaces_TrailingSpacesBelongToTheLine()
    {
        var layout = Layout(40, Paragraph("aaa aaa aaa"));
        Assert.Equal(2, layout.Lines.Count);
        Assert.Equal((0, 8), (layout.Lines[0].Start, layout.Lines[0].End));
        Assert.Equal((8, 11), (layout.Lines[1].Start, layout.Lines[1].End));
        Assert.Equal("aaa aaa ", layout.Lines[0].Segments.Single().Text);
        Assert.Equal(0, layout.Lines[0].Segments[0].X, 6);
        Assert.Equal(6 * A + 2 * Space, layout.Lines[0].Segments[0].Right, 6);
        Assert.Equal(9, layout.Lines[0].Segments[0].CharX.Count);
    }

    [Fact]
    public void Wrap_FittingTextStaysOnOneLine_AndTheLineHeightFollowsTheFont()
    {
        var layout = Layout(200, Paragraph("aaa aaa aaa"));
        Assert.Single(layout.Lines);
        Assert.Equal(10 * SansLine, layout.Lines[0].Height, 6);
        Assert.Equal(10 * SansLine, layout.ContentHeight, 6);
        Assert.InRange(layout.Lines[0].Baseline, 9, 10);
    }

    [Fact]
    public void Alignment_UsesTheWidthWithoutTrailingSpaces()
    {
        var content = 6 * A + Space;
        var right = Layout(40, Paragraph("aaa aaa aaa", PdfTextAlign.Right));
        Assert.Equal(40 - content, right.Lines[0].Segments[0].X, 6);
        Assert.Equal(40, X(right, 0, 7), 6);
        Assert.Equal(40 - 3 * A, right.Lines[1].Segments[0].X, 6);

        var center = Layout(40, Paragraph("aaa aaa aaa", PdfTextAlign.Center));
        Assert.Equal((40 - content) / 2, center.Lines[0].Segments[0].X, 6);
        Assert.Equal((40 - 3 * A) / 2, center.Lines[1].Segments[0].X, 6);
    }

    [Fact]
    public void Justify_SpreadsTheSpaces_ExceptOnTheLastLine()
    {
        var layout = Layout(40, Paragraph("aaa aaa aaa aaa", PdfTextAlign.Justify));
        Assert.Equal(2, layout.Lines.Count);
        var first = layout.Lines[0].Segments[0];
        Assert.Equal(0, first.X, 6);
        Assert.Equal(40, first.CharX[7], 6);
        Assert.Equal(40 - 3 * A, first.CharX[4], 6);

        var last = layout.Lines[1].Segments[0];
        Assert.Equal(0, last.X, 6);
        Assert.Equal(A, last.CharX[1] - last.CharX[0], 6);
        Assert.Equal(Space, last.CharX[4] - last.CharX[3], 6);
    }

    [Fact]
    public void LongWord_IsBrokenBetweenCharacters()
    {
        var layout = Layout(20, Paragraph("aaaaaaaaaa"));
        Assert.Equal(new[] { (0, 3), (3, 6), (6, 9), (9, 10) }, layout.Lines.Select(line => (line.Start, line.End)));
        var tiny = Layout(1, Paragraph("aa"));
        Assert.Equal(2, tiny.Lines.Count);
    }

    [Fact]
    public void Hyphen_BetweenLetters_IsABreakOpportunity()
    {
        var layout = Layout(50, Paragraph("Haus-Garten"));
        Assert.Equal(2, layout.Lines.Count);
        Assert.Equal(5, layout.Lines[0].End);
        Assert.Equal("Haus-", layout.Lines[0].Segments[0].Text);
    }

    [Fact]
    public void MixedStyles_InOneLine_AreSegmentsSideBySide()
    {
        var bold = Ten with { Bold = true };
        var big = Ten with { Size = 20, Color = PdfColor.Red };
        var paragraph = Paragraph("") with { Runs = [new PdfTextRun("aa ", Ten), new PdfTextRun("bb ", bold), new PdfTextRun("cc", big)] };
        var layout = Layout(300, paragraph);
        var segments = layout.Lines.Single().Segments;
        Assert.Equal(3, segments.Count);
        Assert.Equal(new[] { "Helvetica", "Helvetica-Bold", "Helvetica" }, segments.Select(s => s.FontName));
        Assert.Equal(new[] { 0, 3, 6 }, segments.Select(s => s.Start));
        Assert.Equal(segments[0].Right, segments[1].X, 9);
        Assert.Equal(segments[1].Right, segments[2].X, 9);
        Assert.Equal(2 * 6.11, segments[1].CharX[2] - segments[1].CharX[0], 6);
        Assert.Equal(20 * SansLine, layout.Lines[0].Height, 6);
        Assert.DoesNotContain(segments, s => s.IsEmbeddedFont);
    }

    [Theory]
    [InlineData(PdfFontFamily.Serif, false, false, "Times-Roman", 4.44)]
    [InlineData(PdfFontFamily.Serif, true, true, "Times-BoldItalic", 5.0)]
    [InlineData(PdfFontFamily.Mono, true, false, "Courier-Bold", 6.0)]
    [InlineData(PdfFontFamily.Sans, false, true, "Helvetica-Oblique", 5.56)]
    public void Fonts_AreTheStandardFontsWithTheirWidths(PdfFontFamily family, bool bold, bool italic, string name, double widthOfA)
    {
        var style = Ten with { Family = family, Bold = bold, Italic = italic };
        var segment = Layout(300, Paragraph("aa", style: style)).Lines[0].Segments[0];
        Assert.Equal(name, segment.FontName);
        Assert.Equal(widthOfA, segment.CharX[1] - segment.CharX[0], 6);
    }

    [Fact]
    public void Lists_HaveMarkersInAHangingIndent_AndNumbersCountConsecutiveItems()
    {
        var layout = Layout(60,
            Paragraph("aaa aaa aaa", list: PdfListStyle.Bullet),
            Paragraph("eins", list: PdfListStyle.Numbered),
            Paragraph("zwei", list: PdfListStyle.Numbered),
            Paragraph("Text"),
            Paragraph("neu", list: PdfListStyle.Numbered));
        var bullet = layout.Lines[0].Segments[0];
        Assert.Equal(-1, bullet.Start);
        Assert.Equal("•", bullet.Text);
        Assert.Equal(0, bullet.X, 6);
        var textStart = 1.5 * 10;
        Assert.Equal(textStart, layout.Lines[0].Segments[1].X, 6);

        // The second line of the item starts at the same indent, without a marker.
        Assert.Equal(0, layout.Lines[1].Paragraph);
        Assert.Equal(textStart, layout.Lines[1].Segments[0].X, 6);
        Assert.DoesNotContain(layout.Lines[1].Segments, s => s.Start == -1);

        var markers = layout.Lines.SelectMany(line => line.Segments).Where(s => s.Start == -1).Select(s => s.Text).ToList();
        Assert.Equal(new[] { "•", "1.", "2.", "1." }, markers);
        Assert.Equal(textStart, X(layout, 1, 0), 6);
    }

    [Fact]
    public void Spacing_LiesBetweenParagraphsOnly()
    {
        var first = Paragraph("aaa") with { SpaceBefore = 7, SpaceAfter = 6 };
        var second = Paragraph("aaa") with { SpaceBefore = 4, SpaceAfter = 9 };
        var layout = PdfTextFrameLayout.Create(new PdfTextFrame { Paragraphs = [first, second], Padding = 3 }, 100);
        var line = 10 * SansLine;
        Assert.Equal(3, layout.Lines[0].Top, 6);
        Assert.Equal(3 + line + 10, layout.Lines[1].Top, 6);
        Assert.Equal(3 + 2 * line + 10 + 3, layout.ContentHeight, 6);
        Assert.Equal(3, layout.Lines[0].Segments[0].X, 6);
    }

    [Fact]
    public void LineSpacing_MultipliesTheLineHeight()
    {
        var layout = Layout(100, Paragraph("aaa aaa", style: Ten) with { LineSpacing = 2 }, Paragraph("b") with { LineSpacing = 1.5 });
        Assert.Equal(20 * SansLine, layout.Lines[0].Height, 6);
        Assert.Equal(15 * SansLine, layout.Lines[1].Height, 6);
        // The extra space lies below the text: the baseline is where single spacing puts it.
        Assert.Equal(10 * (1854 + 67 / 2.0) / 2048, layout.Lines[0].Baseline - layout.Lines[0].Top, 6);
    }

    [Fact]
    public void EmptyParagraphs_AreOneLineInTheirStyle()
    {
        var big = Ten with { Size = 30 };
        var layout = Layout(100, Paragraph("aaa"), Paragraph("", style: big), Paragraph("aaa"));
        Assert.Equal(3, layout.Lines.Count);
        Assert.Equal((0, 0), (layout.Lines[1].Start, layout.Lines[1].End));
        Assert.Empty(layout.Lines[1].Segments);
        Assert.Equal(30 * SansLine, layout.Lines[1].Height, 6);

        var empty = PdfTextFrameLayout.Create(new PdfTextFrame(), 100);
        Assert.Single(empty.Lines);
        Assert.Equal(11 * 1.15 * SansLine + 4, empty.ContentHeight, 6);
        Assert.Equal(2, empty.GetCaret(new PdfTextPosition(0, 0)).X, 6);
    }

    [Fact]
    public void Indent_MovesTheParagraph()
    {
        var layout = Layout(100, Paragraph("aaa") with { Indent = 20 });
        Assert.Equal(20, layout.Lines[0].Segments[0].X, 6);
    }

    [Fact]
    public void Caret_AtASoftBreak_StandsOnTheNextLineUnlessAtLineEnd()
    {
        var layout = Layout(40, Paragraph("aaa aaa aaa"));
        var soft = new PdfTextPosition(0, 8);
        var caret = layout.GetCaret(soft);
        Assert.Equal(0, caret.X, 6);
        Assert.Equal(layout.Lines[1].Baseline, caret.Baseline, 6);
        Assert.Equal(1, layout.LineOf(soft));

        var atEnd = layout.GetCaret(soft, atLineEnd: true);
        Assert.Equal(6 * A + 2 * Space, atEnd.X, 6);
        Assert.Equal(layout.Lines[0].Baseline, atEnd.Baseline, 6);
        Assert.Equal(0, layout.LineOf(soft, atLineEnd: true));

        // Ascent + descent of Helvetica's twin at 10 pt.
        Assert.Equal(10 * (1854 + 434) / 2048.0, caret.Height, 6);
        Assert.Equal(caret.Baseline - 10 * 1854 / 2048.0, caret.Top, 6);
        Assert.Equal(2, layout.LineOf(new PdfTextPosition(0, 11)) + 1);
    }

    [Fact]
    public void HitTest_FindsTheNearestEdge_AndKeepsClicksOnTheirLine()
    {
        var layout = Layout(40, Paragraph("aaa aaa aaa"), Paragraph("bbb"));
        var line0 = layout.Lines[0];
        Assert.Equal(new PdfTextPosition(0, 3), layout.HitTest(17, line0.Top + 2));
        Assert.Equal(new PdfTextPosition(0, 7), layout.HitTest(100, line0.Top + 2));
        Assert.Equal(new PdfTextPosition(0, 8), layout.HitTest(100, line0.Top + 2, out var atLineEnd));
        Assert.True(atLineEnd);
        Assert.Equal(new PdfTextPosition(0, 0), layout.HitTest(-50, -50));
        Assert.Equal(new PdfTextPosition(1, 3), layout.HitTest(500, 500, out atLineEnd));
        Assert.False(atLineEnd);
        Assert.Equal(new PdfTextPosition(0, 9), layout.HitTest(A, layout.Lines[1].Top + 1));
    }

    [Fact]
    public void HitTest_BetweenParagraphs_TakesTheNearerLine()
    {
        var layout = Layout(100, Paragraph("aaa") with { SpaceAfter = 20 }, Paragraph("bbb"));
        var gapTop = layout.Lines[0].Bottom;
        Assert.Equal(0, layout.HitTest(0, gapTop + 2).Paragraph);
        Assert.Equal(1, layout.HitTest(0, gapTop + 18).Paragraph);
    }

    [Fact]
    public void SelectionRects_OnePerLine_ParagraphMarksGetASmallWidth()
    {
        var layout = Layout(40, Paragraph("aaa aaa aaa"), Paragraph(""), Paragraph("bbb"));
        var rects = layout.GetSelectionRects(new PdfTextPosition(0, 2), new PdfTextPosition(0, 9));
        Assert.Equal(2, rects.Count);
        Assert.Equal(2 * A, rects[0].X, 6);
        Assert.Equal(6 * A + 2 * Space, rects[0].Right, 6);
        Assert.Equal(layout.Lines[0].Top, rects[0].Y, 6);
        Assert.Equal(layout.Lines[0].Height, rects[0].Height, 6);
        Assert.Equal(0, rects[1].X, 6);
        Assert.Equal(A, rects[1].Right, 6);

        // Over the empty paragraph: its line gets the width of a paragraph mark, the first paragraph's last line too.
        var across = layout.GetSelectionRects(new PdfTextPosition(2, 1), new PdfTextPosition(0, 10));
        Assert.Equal(3, across.Count);
        Assert.Equal(2 * A, across[0].X, 6);
        Assert.Equal(3 * A + 0.3 * 10, across[0].Right, 6);
        Assert.Equal(0.3 * 10, across[1].Width, 6);
        Assert.Equal(layout.Lines[2].Top, across[1].Y, 6);
        Assert.Equal(A, across[2].Width, 6);
        Assert.Empty(layout.GetSelectionRects(new PdfTextPosition(0, 3), new PdfTextPosition(0, 3)));
    }

    [Fact]
    public void MoveVertically_AndLineBounds()
    {
        var layout = Layout(40, Paragraph("aaa aaa aaa"), Paragraph("bbbbbbbbb"));
        var start = new PdfTextPosition(0, 2);
        Assert.Equal(new PdfTextPosition(0, 10), layout.MoveVertically(start, 2 * A, 1));
        Assert.Equal(1, layout.MoveVertically(start, 2 * A, 2).Paragraph);
        Assert.Equal(new PdfTextPosition(0, 0), layout.MoveVertically(start, 2 * A, -1));
        Assert.Equal(new PdfTextPosition(1, 9), layout.MoveVertically(start, 2 * A, 10));

        // Moving up to a wrapped line keeps the caret on that line (not behind its soft break).
        Assert.Equal(new PdfTextPosition(0, 7), layout.MoveVertically(new PdfTextPosition(0, 11), 100, -1));

        Assert.Equal((new PdfTextPosition(0, 0), new PdfTextPosition(0, 8)), layout.LineBounds(start));
        Assert.Equal((new PdfTextPosition(0, 8), new PdfTextPosition(0, 11)), layout.LineBounds(new PdfTextPosition(0, 8)));
        Assert.Equal((new PdfTextPosition(0, 0), new PdfTextPosition(0, 8)), layout.LineBounds(new PdfTextPosition(0, 8), atLineEnd: true));
    }

    [Fact]
    public void MoveVertically_FromTheEndOfAWrappedLine_CountsFromThatLine()
    {
        var layout = Layout(32, Paragraph("aaaa bbbb cccc dddd eeee"));
        Assert.True(layout.Lines.Count >= 4);
        var end = new PdfTextPosition(0, layout.Lines[0].End);
        Assert.Equal(1, layout.LineOf(layout.MoveVertically(end, 100, 1, atLineEnd: true)));
        Assert.Equal(2, layout.LineOf(layout.MoveVertically(end, 100, 1)));
        Assert.Equal(new PdfTextPosition(0, 0), layout.MoveVertically(end, 100, -1, atLineEnd: true));
    }

    [Fact]
    public void SurrogatePairs_AreNeverSplit_AlsoWhenNoFontHasThem()
    {
        // A private-use character of plane 16: no font has it, it is shown as "??".
        var text = "a\U0010FFFDb";
        var layout = Layout(300, Paragraph(text));
        var segment = layout.Lines[0].Segments.Single();
        Assert.Equal("a??b", segment.Text);
        for (var x = 0.0; x < 40; x += 0.5)
        {
            Assert.NotEqual(2, layout.HitTest(x, 1).Offset);
            Assert.NotEqual(2, layout.HitTest(x, 1, out _).Offset);
        }

        // Breaking a long word between characters keeps the pair on one line.
        var narrow = Layout(8, Paragraph(text));
        Assert.DoesNotContain(narrow.Lines, line => line.Start == 2);
    }

    [Fact]
    public void Underlines_LieBelowTheBaseline_WithoutTrailingSpaces()
    {
        var underlined = Ten with { Underline = true, Color = PdfColor.Blue };
        var paragraph = Paragraph("") with { Runs = [new PdfTextRun("aa ", Ten), new PdfTextRun("aaa ", underlined)] };
        var layout = Layout(200, paragraph);
        var underline = Assert.Single(layout.Underlines);
        Assert.Equal(PdfColor.Blue, underline.Color);
        Assert.Equal(2 * A + Space, underline.Rect.X, 6);
        Assert.Equal(3 * A, underline.Rect.Width, 6);
        Assert.Equal(layout.Lines[0].Baseline + 1, underline.Rect.Y + underline.Rect.Height / 2, 6);
        Assert.Equal(0.5, underline.Rect.Height, 6);
    }

    [Fact]
    public void FallbackCharacters_UseASystemFont_SegmentBySegment()
    {
        var layout = Layout(300, Paragraph("Łódź Ελλάδα"));
        var segments = layout.Lines[0].Segments;
        Assert.Equal("Łódź Ελλάδα".Length, segments.Sum(s => s.Text.Length));
        Assert.Equal("Łódź Ελλάδα".Length, segments[^1].Start + segments[^1].Text.Length);
        var embedded = segments.Where(s => s.IsEmbeddedFont).ToList();
        if (embedded.Count == 0)
        {
            // No system font with these characters: they become '?' in the standard font.
            Assert.Contains('?', string.Concat(segments.Select(s => s.Text)));
            return;
        }

        Assert.Equal("Ł", segments[0].Text);
        Assert.True(segments[0].IsEmbeddedFont);
        Assert.False(segments[1].IsEmbeddedFont);
        Assert.Equal("ód", segments[1].Text);
        Assert.Equal("Helvetica", segments[1].FontName);
        Assert.All(embedded, s => Assert.False(string.IsNullOrEmpty(s.FontName)));
        for (var i = 1; i < segments.Count; i++)
        {
            Assert.Equal(segments[i - 1].Right, segments[i].X, 9);
        }
    }

    [Fact]
    public void Tabs_CountAsSpaces()
    {
        var segment = Layout(300, Paragraph("a\ta")).Lines[0].Segments[0];
        Assert.Equal("a a", segment.Text);
        Assert.Equal(Space, segment.CharX[2] - segment.CharX[1], 6);
    }

    [Fact]
    public void Layout_IsDeterministicAndThreadSafe()
    {
        var frame = new PdfTextFrame { Paragraphs = [Paragraph("Größe Prüfung aaa aaa aaa Ελλάδα", PdfTextAlign.Justify), Paragraph("zwei", list: PdfListStyle.Numbered)] };
        var reference = PdfTextFrameLayout.Create(frame, 80);
        var results = new PdfTextFrameLayout[16];
        Parallel.For(0, results.Length, i => results[i] = PdfTextFrameLayout.Create(frame, 80));
        foreach (var result in results)
        {
            Assert.Equal(reference.ContentHeight, result.ContentHeight);
            Assert.Equal(
                reference.Lines.SelectMany(l => l.Segments).SelectMany(s => s.CharX),
                result.Lines.SelectMany(l => l.Segments).SelectMany(s => s.CharX));
        }
    }
}
