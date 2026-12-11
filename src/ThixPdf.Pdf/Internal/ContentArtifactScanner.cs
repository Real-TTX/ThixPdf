using System.Text;

namespace ThixPdf.Pdf.Internal;

/// <summary>
/// Reads the marked-content structure of a page's content stream: every <c>/Artifact … BDC</c> whose properties have a /Subtype, in the order of
/// the stream, with its subtype and whether it paints anything. PDFium's API cannot read name values of mark parameters (Acrobat writes
/// <c>/Artifact &lt;&lt;/Subtype /Watermark /Type /Pagination&gt;&gt; BDC</c>), so the engine reads them from the content itself.
/// </summary>
internal static class ContentArtifactScanner
{
    private static readonly HashSet<string> PaintOperators = new(StringComparer.Ordinal)
    {
        "S", "s", "f", "F", "f*", "B", "B*", "b", "b*", "Tj", "TJ", "'", "\"", "Do", "sh",
    };

    /// <summary>An artifact sequence: its /Subtype (name without slash, or the string), and whether something is painted inside.</summary>
    internal sealed class ArtifactBlock(string? subtype, bool isName)
    {
        public string? Subtype { get; } = subtype;

        public bool IsName { get; } = isName;

        public bool HasPaint { get; set; }
    }

    /// <param name="content">The decoded content (all streams of the page, concatenated).</param>
    /// <param name="resolveProperties">For <c>/Artifact /Name BDC</c>: the /Subtype of the named properties resource.</param>
    public static List<ArtifactBlock> Scan(byte[] content, Func<string, (string? Value, bool IsName)?> resolveProperties)
    {
        var blocks = new List<ArtifactBlock>();
        var open = new List<ArtifactBlock?>();
        var operands = new List<Token>();
        var lexer = new Lexer(content);
        while (lexer.Next(out var token))
        {
            if (token.Kind != TokenKind.Operator)
            {
                operands.Add(token);
                continue;
            }

            switch (token.Text)
            {
                case "BDC":
                    var block = ParseArtifact(operands, resolveProperties);
                    open.Add(block);
                    if (block is not null)
                    {
                        blocks.Add(block);
                    }

                    break;
                case "BMC":
                    open.Add(null);
                    break;
                case "EMC":
                    if (open.Count > 0)
                    {
                        open.RemoveAt(open.Count - 1);
                    }

                    break;
                case "BI":
                    lexer.SkipInlineImage();
                    MarkPaint(open);
                    break;
                default:
                    if (PaintOperators.Contains(token.Text))
                    {
                        MarkPaint(open);
                    }

                    break;
            }

            operands.Clear();
        }

        return blocks;
    }

    /// <summary>
    /// The byte ranges of the watermark sequences (<c>/Artifact … BDC … EMC</c> with /Subtype Watermark, not inside ThixPdf's own
    /// <c>/ThixPdf</c> marked content) that can be cut out cleanly: the sequence lies in this stream and leaves the graphics state (q/Q) and text
    /// objects (BT/ET) as it found them. Outermost sequences only, in stream order.
    /// </summary>
    public static List<(int Start, int End)> FindWatermarkRanges(byte[] content, Func<string, (string? Value, bool IsName)?> resolveProperties)
    {
        var ranges = new List<(int Start, int End)>();
        var open = new List<OpenSequence>();
        var operands = new List<Token>();
        var lexer = new Lexer(content);
        var graphicsDepth = 0;
        var textDepth = 0;
        while (lexer.Next(out var token))
        {
            if (token.Kind != TokenKind.Operator)
            {
                operands.Add(token);
                continue;
            }

            switch (token.Text)
            {
                case "BDC" or "BMC":
                    var tag = operands.Count > 0 && operands[0].Kind == TokenKind.Name ? operands[0].Text : string.Empty;
                    open.Add(new OpenSequence
                    {
                        Start = operands.Count > 0 ? operands[0].Start : token.Start,
                        IsElement = tag == ContentMarks.ElementTag,
                        IsWatermark = token.Text == "BDC" && ParseArtifact(operands, resolveProperties)?.Subtype == "Watermark",
                        GraphicsDepth = graphicsDepth,
                        TextDepth = textDepth,
                    });
                    break;
                case "EMC" when open.Count > 0:
                    var sequence = open[^1];
                    open.RemoveAt(open.Count - 1);
                    if (sequence.IsWatermark && !sequence.Unbalanced && graphicsDepth == sequence.GraphicsDepth && textDepth == sequence.TextDepth
                        && !open.Any(outer => outer.IsElement))
                    {
                        ranges.Add((sequence.Start, token.End));
                    }

                    break;
                case "q":
                    graphicsDepth++;
                    break;
                case "Q":
                    graphicsDepth--;
                    MarkUnbalanced(open, graphicsDepth, textDepth);
                    break;
                case "BT":
                    textDepth++;
                    break;
                case "ET":
                    textDepth--;
                    MarkUnbalanced(open, graphicsDepth, textDepth);
                    break;
                case "BI":
                    lexer.SkipInlineImage();
                    break;
            }

            operands.Clear();
        }

        // Inner sequences close first: keep only the outermost ones.
        var outermost = new List<(int Start, int End)>();
        foreach (var range in ranges.OrderBy(r => r.Start).ThenByDescending(r => r.End))
        {
            if (outermost.Count == 0 || range.Start >= outermost[^1].End)
            {
                outermost.Add(range);
            }
        }

        return outermost;
    }

    private static void MarkUnbalanced(List<OpenSequence> open, int graphicsDepth, int textDepth)
    {
        foreach (var sequence in open)
        {
            if (graphicsDepth < sequence.GraphicsDepth || textDepth < sequence.TextDepth)
            {
                sequence.Unbalanced = true;
            }
        }
    }

    private sealed class OpenSequence
    {
        public int Start { get; init; }

        public bool IsElement { get; init; }

        public bool IsWatermark { get; init; }

        public int GraphicsDepth { get; init; }

        public int TextDepth { get; init; }

        public bool Unbalanced { get; set; }
    }

    private static void MarkPaint(List<ArtifactBlock?> open)
    {
        foreach (var block in open)
        {
            if (block is not null)
            {
                block.HasPaint = true;
            }
        }
    }

    private static ArtifactBlock? ParseArtifact(List<Token> operands, Func<string, (string? Value, bool IsName)?> resolveProperties)
    {
        if (operands.Count < 2 || operands[0].Kind != TokenKind.Name || operands[0].Text != "Artifact")
        {
            return null;
        }

        if (operands[1].Kind == TokenKind.Name)
        {
            return resolveProperties(operands[1].Text) is { Value: not null } resolved ? new ArtifactBlock(resolved.Value, resolved.IsName) : null;
        }

        if (operands[1].Kind != TokenKind.DictStart)
        {
            return null;
        }

        // Key/value pairs at the top level of the dictionary.
        var i = 2;
        while (i < operands.Count && operands[i].Kind != TokenKind.DictEnd)
        {
            var key = operands[i];
            i++;
            if (i >= operands.Count)
            {
                break;
            }

            var value = operands[i];
            if (key.Kind == TokenKind.Name && key.Text == "Subtype" && value.Kind is TokenKind.Name or TokenKind.String)
            {
                return new ArtifactBlock(value.Text, value.Kind == TokenKind.Name);
            }

            i = SkipValue(operands, i);
        }

        return null;
    }

    /// <summary>The index after the value starting at <paramref name="index"/> (arrays and dictionaries as a whole).</summary>
    private static int SkipValue(List<Token> tokens, int index)
    {
        if (tokens[index].Kind is not (TokenKind.DictStart or TokenKind.ArrayStart))
        {
            return index + 1;
        }

        var depth = 0;
        for (var i = index; i < tokens.Count; i++)
        {
            depth += tokens[i].Kind switch
            {
                TokenKind.DictStart or TokenKind.ArrayStart => 1,
                TokenKind.DictEnd or TokenKind.ArrayEnd => -1,
                _ => 0,
            };
            if (depth == 0)
            {
                return i + 1;
            }
        }

        return tokens.Count;
    }

    private enum TokenKind
    {
        Name,
        Number,
        String,
        DictStart,
        DictEnd,
        ArrayStart,
        ArrayEnd,
        Operator,
    }

    /// <summary>A token with its byte range [Start, End) in the content.</summary>
    private readonly record struct Token(TokenKind Kind, string Text)
    {
        public int Start { get; init; }

        public int End { get; init; }
    }

    /// <summary>A PDF content stream lexer (names with #hh escapes, literal and hex strings, numbers, operators, inline images).</summary>
    private sealed class Lexer(byte[] data)
    {
        private int _position;

        public bool Next(out Token token)
        {
            SkipWhitespaceAndComments();
            var start = _position;
            if (!NextCore(out token))
            {
                return false;
            }

            token = token with { Start = start, End = _position };
            return true;
        }

        private bool NextCore(out Token token)
        {
            token = default;
            if (_position >= data.Length)
            {
                return false;
            }

            var c = data[_position];
            switch (c)
            {
                case (byte)'/':
                    _position++;
                    token = new Token(TokenKind.Name, ReadName());
                    return true;
                case (byte)'(':
                    _position++;
                    token = new Token(TokenKind.String, ReadLiteralString());
                    return true;
                case (byte)'<':
                    if (Peek(1) == '<')
                    {
                        _position += 2;
                        token = new Token(TokenKind.DictStart, "<<");
                        return true;
                    }

                    _position++;
                    token = new Token(TokenKind.String, ReadHexString());
                    return true;
                case (byte)'>':
                    _position += Peek(1) == '>' ? 2 : 1;
                    token = new Token(TokenKind.DictEnd, ">>");
                    return true;
                case (byte)'[':
                    _position++;
                    token = new Token(TokenKind.ArrayStart, "[");
                    return true;
                case (byte)']':
                    _position++;
                    token = new Token(TokenKind.ArrayEnd, "]");
                    return true;
                case (byte)'{' or (byte)'}' or (byte)')':
                    _position++;
                    token = new Token(TokenKind.Operator, ((char)c).ToString());
                    return true;
            }

            var start = _position;
            while (_position < data.Length && !IsWhitespace(data[_position]) && !IsDelimiter(data[_position]))
            {
                _position++;
            }

            var text = Encoding.Latin1.GetString(data, start, _position - start);
            var isNumber = text.Length > 0 && text.All(ch => ch is >= '0' and <= '9' or '+' or '-' or '.');
            token = new Token(isNumber ? TokenKind.Number : TokenKind.Operator, text);
            return true;
        }

        /// <summary>After BI: skips the image dictionary up to ID, the binary data and EI.</summary>
        public void SkipInlineImage()
        {
            while (Next(out var token))
            {
                if (token.Kind == TokenKind.Operator && token.Text == "ID")
                {
                    break;
                }
            }

            // One whitespace byte follows ID, then the data; EI stands between whitespace and whitespace (or the end).
            _position++;
            for (var i = _position; i + 1 < data.Length; i++)
            {
                if (data[i] == 'E' && data[i + 1] == 'I' && i > 0 && IsWhitespace(data[i - 1]) && (i + 2 >= data.Length || IsWhitespace(data[i + 2]) || IsDelimiter(data[i + 2])))
                {
                    _position = i + 2;
                    return;
                }
            }

            _position = data.Length;
        }

        private int Peek(int offset) => _position + offset < data.Length ? data[_position + offset] : -1;

        private void SkipWhitespaceAndComments()
        {
            while (_position < data.Length)
            {
                var c = data[_position];
                if (IsWhitespace(c))
                {
                    _position++;
                }
                else if (c == '%')
                {
                    while (_position < data.Length && data[_position] is not ((byte)'\r' or (byte)'\n'))
                    {
                        _position++;
                    }
                }
                else
                {
                    return;
                }
            }
        }

        private string ReadName()
        {
            var builder = new StringBuilder();
            while (_position < data.Length && !IsWhitespace(data[_position]) && !IsDelimiter(data[_position]))
            {
                var c = data[_position];
                if (c == '#' && _position + 2 < data.Length && IsHex(data[_position + 1]) && IsHex(data[_position + 2]))
                {
                    builder.Append((char)Convert.ToByte(Encoding.ASCII.GetString(data, _position + 1, 2), 16));
                    _position += 3;
                    continue;
                }

                builder.Append((char)c);
                _position++;
            }

            return builder.ToString();
        }

        private string ReadLiteralString()
        {
            var builder = new StringBuilder();
            var depth = 1;
            while (_position < data.Length)
            {
                var c = data[_position++];
                if (c == '\\' && _position < data.Length)
                {
                    var next = data[_position++];
                    switch (next)
                    {
                        case (byte)'n': builder.Append('\n'); break;
                        case (byte)'r': builder.Append('\r'); break;
                        case (byte)'t': builder.Append('\t'); break;
                        case (byte)'b': builder.Append('\b'); break;
                        case (byte)'f': builder.Append('\f'); break;
                        case (byte)'\r':
                            if (_position < data.Length && data[_position] == '\n')
                            {
                                _position++;
                            }

                            break;
                        case (byte)'\n':
                            break;
                        case >= (byte)'0' and <= (byte)'7':
                            var value = next - '0';
                            for (var k = 0; k < 2 && _position < data.Length && data[_position] is >= (byte)'0' and <= (byte)'7'; k++)
                            {
                                value = value * 8 + (data[_position++] - '0');
                            }

                            builder.Append((char)(value & 0xFF));
                            break;
                        default:
                            builder.Append((char)next);
                            break;
                    }

                    continue;
                }

                if (c == '(')
                {
                    depth++;
                }
                else if (c == ')' && --depth == 0)
                {
                    break;
                }

                builder.Append((char)c);
            }

            return builder.ToString();
        }

        private string ReadHexString()
        {
            var digits = new StringBuilder();
            while (_position < data.Length && data[_position] != '>')
            {
                if (IsHex(data[_position]))
                {
                    digits.Append((char)data[_position]);
                }

                _position++;
            }

            _position++;
            if (digits.Length % 2 == 1)
            {
                digits.Append('0');
            }

            var builder = new StringBuilder();
            for (var i = 0; i < digits.Length; i += 2)
            {
                builder.Append((char)Convert.ToByte(digits.ToString(i, 2), 16));
            }

            return builder.ToString();
        }

        private static bool IsWhitespace(byte c) => c is 0 or 9 or 10 or 12 or 13 or 32;

        private static bool IsDelimiter(byte c) => c is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';

        private static bool IsHex(byte c) => c is >= (byte)'0' and <= (byte)'9' or >= (byte)'a' and <= (byte)'f' or >= (byte)'A' and <= (byte)'F';
    }
}
