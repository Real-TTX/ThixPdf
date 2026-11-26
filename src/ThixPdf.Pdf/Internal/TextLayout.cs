namespace ThixPdf.Pdf.Internal;

/// <summary>Greedy word wrapping.</summary>
internal static class TextLayout
{
    /// <summary>
    /// Splits <paramref name="text"/> into lines no wider than <paramref name="maxWidth"/> (as measured by
    /// <paramref name="measure"/>). Explicit line breaks are kept; words longer than a line are broken.
    /// </summary>
    public static List<string> Wrap(string text, Func<string, double> measure, double maxWidth)
    {
        var lines = new List<string>();
        var paragraphs = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        foreach (var paragraph in paragraphs)
        {
            WrapParagraph(paragraph, measure, maxWidth, lines);
        }

        return lines;
    }

    private static void WrapParagraph(string paragraph, Func<string, double> measure, double maxWidth, List<string> lines)
    {
        if (paragraph.Length == 0)
        {
            lines.Add(string.Empty);
            return;
        }

        var current = string.Empty;
        foreach (var token in Tokenize(paragraph))
        {
            var candidate = current + token;
            if (measure(candidate.TrimEnd()) <= maxWidth)
            {
                current = candidate;
                continue;
            }

            if (current.Trim().Length > 0)
            {
                lines.Add(current.TrimEnd());
                current = string.Empty;
            }

            var word = token.TrimEnd();
            if (measure(word) <= maxWidth)
            {
                current = token;
                continue;
            }

            var pieces = BreakWord(word, measure, maxWidth);
            for (var i = 0; i < pieces.Count - 1; i++)
            {
                lines.Add(pieces[i]);
            }

            current = pieces[^1] + token[word.Length..];
        }

        lines.Add(current.TrimEnd());
    }

    /// <summary>Tokens are words with their trailing spaces (leading spaces form their own token).</summary>
    private static IEnumerable<string> Tokenize(string paragraph)
    {
        var start = 0;
        var i = 0;
        while (i < paragraph.Length)
        {
            while (i < paragraph.Length && paragraph[i] != ' ')
            {
                i++;
            }

            while (i < paragraph.Length && paragraph[i] == ' ')
            {
                i++;
            }

            yield return paragraph[start..i];
            start = i;
        }
    }

    private static List<string> BreakWord(string word, Func<string, double> measure, double maxWidth)
    {
        var pieces = new List<string>();
        var current = string.Empty;
        foreach (var c in word)
        {
            if (current.Length > 0 && measure(current + c) > maxWidth)
            {
                pieces.Add(current);
                current = string.Empty;
            }

            current += c;
        }

        pieces.Add(current);
        return pieces;
    }
}
