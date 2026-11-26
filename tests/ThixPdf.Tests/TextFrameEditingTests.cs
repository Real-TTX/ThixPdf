using ThixPdf.Core.Business;
using ThixPdf.Pdf;

namespace ThixPdf.Tests;

/// <summary>Editing the text of a text frame like in Word: typing over paragraphs, deleting, the looks of characters and paragraphs, lists, the caret.</summary>
public sealed class TextFrameEditingTests
{
    private static readonly PdfTextStyle Plain = PdfTextStyle.Default;
    private static readonly PdfTextStyle Bold = PdfTextStyle.Default with { Bold = true };

    private static PdfTextPosition At(int paragraph, int offset) => new(paragraph, offset);

    private static PdfTextFrame Lines(params string[] lines) => PdfTextFrame.FromPlainText(string.Join('\n', lines), Plain);

    [Fact]
    public void Typing_inserts_at_the_caret_and_a_line_break_starts_a_paragraph()
    {
        var frame = TextFrameEditing.Empty(Plain);
        var (typed, caret) = TextFrameEditing.Replace(frame, At(0, 0), At(0, 0), "Hallo Welt", Plain);
        Assert.Equal("Hallo Welt", typed.PlainText);
        Assert.Equal(At(0, 10), caret);

        var (split, after) = TextFrameEditing.Replace(typed, At(0, 5), At(0, 5), "\n", Plain);
        Assert.Equal(["Hallo", " Welt"], split.Paragraphs.Select(paragraph => paragraph.Text));
        Assert.Equal(At(1, 0), after);

        var (pasted, end) = TextFrameEditing.Replace(split, At(1, 5), At(1, 5), "\r\nzwei\r\ndrei", Plain);
        Assert.Equal(["Hallo", " Welt", "zwei", "drei"], pasted.Paragraphs.Select(paragraph => paragraph.Text));
        Assert.Equal(At(3, 4), end);
    }

    [Fact]
    public void A_new_paragraph_keeps_the_formatting_of_the_one_it_splits()
    {
        var frame = new PdfTextFrame
        {
            Paragraphs = [new PdfParagraph { Runs = [new PdfTextRun("Punkt eins", Plain)], Align = PdfTextAlign.Center, List = PdfListStyle.Bullet }],
        };
        var (split, _) = TextFrameEditing.Replace(frame, At(0, 10), At(0, 10), "\n", Plain);
        Assert.All(split.Paragraphs, paragraph =>
        {
            Assert.Equal(PdfTextAlign.Center, paragraph.Align);
            Assert.Equal(PdfListStyle.Bullet, paragraph.List);
        });
        Assert.Equal("", split.Paragraphs[1].Text);
    }

    [Fact]
    public void Deleting_over_paragraphs_joins_them_and_keeps_the_first_ones_formatting()
    {
        var frame = Lines("Erste Zeile", "Zweite", "Dritte Zeile");
        frame = TextFrameEditing.ApplyParagraphs(frame, At(0, 0), At(0, 0), paragraph => paragraph with { Align = PdfTextAlign.Right });
        var (joined, caret) = TextFrameEditing.Delete(frame, At(2, 7), At(0, 5));
        Assert.Equal(["ErsteZeile"], joined.Paragraphs.Select(paragraph => paragraph.Text));
        Assert.Equal(PdfTextAlign.Right, joined.Paragraphs[0].Align);
        Assert.Equal(At(0, 5), caret);
    }

    [Fact]
    public void Formatting_splits_and_joins_runs()
    {
        var frame = Lines("eins zwei drei");
        var bolded = TextFrameEditing.ApplyStyle(frame, At(0, 5), At(0, 9), style => style with { Bold = true });
        Assert.Equal(["eins ", "zwei", " drei"], bolded.Paragraphs[0].Runs.Select(run => run.Text));
        Assert.True(bolded.Paragraphs[0].Runs[1].Style.Bold);
        Assert.Equal(Plain, bolded.Paragraphs[0].Style); // only part of the paragraph: its mark keeps its look

        var all = TextFrameEditing.ApplyStyle(bolded, At(0, 0), At(0, 14), style => style with { Bold = true });
        Assert.Single(all.Paragraphs[0].Runs);
        Assert.True(all.Paragraphs[0].Style.Bold);

        var format = TextFrameEditing.FormatOf(bolded, At(0, 0), At(0, 14));
        Assert.False(format.Bold);
        Assert.Equal(PdfFontFamily.Sans, format.Family);
        Assert.True(TextFrameEditing.FormatOf(bolded, At(0, 5), At(0, 9)).Bold);
    }

    [Fact]
    public void What_is_typed_takes_the_look_of_the_character_before_it()
    {
        var frame = new PdfTextFrame { Paragraphs = [new PdfParagraph { Runs = [new PdfTextRun("fett", Bold), new PdfTextRun(" normal", Plain)] }] };
        Assert.True(TextFrameEditing.StyleAt(frame, At(0, 4)).Bold);
        Assert.False(TextFrameEditing.StyleAt(frame, At(0, 5)).Bold);
        Assert.True(TextFrameEditing.StyleAt(frame, At(0, 0)).Bold); // the start of a paragraph: the first character's look

        var empty = TextFrameEditing.Empty(Bold);
        Assert.True(TextFrameEditing.StyleAt(empty, At(0, 0)).Bold);
    }

    [Fact]
    public void Lists_toggle_and_indents_never_go_below_zero()
    {
        var frame = Lines("a", "b", "c");
        var listed = TextFrameEditing.ToggleList(frame, At(0, 0), At(2, 1), PdfListStyle.Numbered);
        Assert.All(listed.Paragraphs, paragraph => Assert.Equal(PdfListStyle.Numbered, paragraph.List));
        var off = TextFrameEditing.ToggleList(listed, At(0, 0), At(2, 1), PdfListStyle.Numbered);
        Assert.All(off.Paragraphs, paragraph => Assert.Equal(PdfListStyle.None, paragraph.List));

        var mixed = TextFrameEditing.ToggleList(frame, At(1, 0), At(1, 0), PdfListStyle.Bullet);
        Assert.Null(TextFrameEditing.FormatOf(mixed, At(0, 0), At(2, 1)).List);

        var indented = TextFrameEditing.ChangeIndent(frame, At(0, 0), At(0, 0), 2);
        Assert.Equal(2 * TextFrameEditing.IndentStep, indented.Paragraphs[0].Indent);
        Assert.Equal(0, TextFrameEditing.ChangeIndent(indented, At(0, 0), At(0, 0), -5).Paragraphs[0].Indent);
    }

    [Fact]
    public void The_caret_moves_by_characters_words_and_over_paragraphs()
    {
        var frame = Lines("Das ist ein Satz.", "Zweite");
        Assert.Equal(At(0, 17), TextFrameEditing.PreviousCharacter(frame, At(1, 0)));
        Assert.Equal(At(1, 0), TextFrameEditing.NextCharacter(frame, At(0, 17)));
        Assert.Equal(At(0, 0), TextFrameEditing.PreviousCharacter(frame, At(0, 0)));
        Assert.Equal(At(0, 4), TextFrameEditing.WordRight(frame, At(0, 0)));
        Assert.Equal(At(0, 8), TextFrameEditing.WordRight(frame, At(0, 5)));
        Assert.Equal(At(0, 4), TextFrameEditing.WordLeft(frame, At(0, 7)));
        Assert.Equal(At(0, 4), TextFrameEditing.WordLeft(frame, At(0, 8)));
        Assert.Equal(new FrameSelection(At(0, 4), At(0, 7)), TextFrameEditing.WordAt(frame, At(0, 5)));
        Assert.Equal(new FrameSelection(At(1, 0), At(1, 6)), TextFrameEditing.ParagraphAt(frame, At(1, 3)));

        var emoji = Lines("a👍b");
        Assert.Equal(At(0, 3), TextFrameEditing.NextCharacter(emoji, At(0, 1)));
        Assert.Equal(At(0, 1), TextFrameEditing.PreviousCharacter(emoji, At(0, 3)));
    }

    [Fact]
    public void A_piece_is_copied_with_its_looks_and_pasted_with_its_paragraphs()
    {
        var frame = new PdfTextFrame
        {
            Paragraphs =
            [
                new PdfParagraph { Runs = [new PdfTextRun("eins ", Plain), new PdfTextRun("fett", Bold)] },
                new PdfParagraph { Runs = [new PdfTextRun("zwei", Plain)], Align = PdfTextAlign.Center },
            ],
        };
        var fragment = TextFrameEditing.Fragment(frame, At(0, 5), At(1, 4));
        Assert.Equal("fett\nzwei", fragment.PlainText);
        Assert.Equal($"fett{Environment.NewLine}zwei", TextFrameEditing.PlainText(frame, At(0, 5), At(1, 4)));

        var target = Lines("[]");
        var (pasted, caret) = TextFrameEditing.ReplaceWithFragment(target, At(0, 1), At(0, 1), fragment);
        Assert.Equal(["[fett", "zwei]"], pasted.Paragraphs.Select(paragraph => paragraph.Text));
        Assert.True(pasted.Paragraphs[0].Runs[1].Style.Bold);
        Assert.Equal(PdfTextAlign.Center, pasted.Paragraphs[1].Align);
        Assert.Equal(At(1, 4), caret);
    }

    [Fact]
    public void An_empty_frame_is_empty_and_sizes_are_kept_within_bounds()
    {
        Assert.True(TextFrameEditing.IsEmpty(Lines("  ", "")));
        Assert.False(TextFrameEditing.IsEmpty(Lines("", "x")));
        Assert.Equal(10.5, TextFrameEditing.ClampSize(10.4));
        Assert.Equal(TextFrameEditing.MaxFontSize, TextFrameEditing.ClampSize(5000));
        Assert.Equal(TextFrameEditing.MinFontSize, TextFrameEditing.ClampSize(0));
        Assert.Equal(At(1, 1), TextFrameEditing.Clamp(Lines("abc", "d"), At(7, 9)));
    }
}
