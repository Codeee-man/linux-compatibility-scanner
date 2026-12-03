using System.Text;

namespace LinuxCompatChecker.Core.Scanning.Steam;

/// <summary>
/// Parser for Valve's text KeyValues format used by <c>libraryfolders.vdf</c> and <c>appmanifest_*.acf</c>.
/// Supports quoted and unquoted tokens, <c>\\ \" \n \t</c> escapes, <c>//</c> comments and
/// <c>[$PLATFORM]</c> conditionals (ignored).
/// </summary>
public static class VdfParser
{
    /// <summary>Parses a document and returns a synthetic root whose children are the top-level pairs.</summary>
    /// <exception cref="FormatException">The text is not valid KeyValues.</exception>
    public static VdfNode Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var reader = new Tokenizer(text);
        var root = new VdfNode(string.Empty);
        ParseBlock(reader, root, expectClose: false, depth: 0);
        return root;
    }

    private const int MaxDepth = 64;

    private static void ParseBlock(Tokenizer reader, VdfNode parent, bool expectClose, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new FormatException("KeyValues nesting is too deep.");
        }

        while (true)
        {
            var token = reader.Next();
            switch (token.Kind)
            {
                case TokenKind.End when expectClose:
                    throw new FormatException("Unexpected end of KeyValues document: missing '}'.");
                case TokenKind.End:
                    return;
                case TokenKind.Close when expectClose:
                    return;
                case TokenKind.Close:
                    throw new FormatException("Unexpected '}'.");
                case TokenKind.Open:
                    throw new FormatException("Unexpected '{' without a key.");
            }

            var key = token.Text;
            var next = reader.Next();
            switch (next.Kind)
            {
                case TokenKind.Open:
                    var block = new VdfNode(key);
                    ParseBlock(reader, block, expectClose: true, depth + 1);
                    parent.Add(block);
                    break;
                case TokenKind.String:
                    parent.Add(new VdfNode(key, next.Text));
                    break;
                default:
                    throw new FormatException($"Expected a value or '{{' after key '{key}'.");
            }
        }
    }

    private enum TokenKind
    {
        String,
        Open,
        Close,
        End,
    }

    private readonly record struct Token(TokenKind Kind, string Text);

    private sealed class Tokenizer(string text)
    {
        private int _pos;

        public Token Next()
        {
            while (true)
            {
                SkipWhitespaceAndComments();
                if (_pos >= text.Length)
                {
                    return new Token(TokenKind.End, string.Empty);
                }

                var c = text[_pos];
                if (c == '{')
                {
                    _pos++;
                    return new Token(TokenKind.Open, "{");
                }

                if (c == '}')
                {
                    _pos++;
                    return new Token(TokenKind.Close, "}");
                }

                var value = c == '"' ? ReadQuoted() : ReadUnquoted();

                // Platform conditionals such as [$WIN32] follow keys/values; they are irrelevant here.
                if (c == '[' && value.EndsWith(']'))
                {
                    continue;
                }

                return new Token(TokenKind.String, value);
            }
        }

        private void SkipWhitespaceAndComments()
        {
            while (_pos < text.Length)
            {
                if (char.IsWhiteSpace(text[_pos]))
                {
                    _pos++;
                }
                else if (text[_pos] == '/' && _pos + 1 < text.Length && text[_pos + 1] == '/')
                {
                    while (_pos < text.Length && text[_pos] != '\n')
                    {
                        _pos++;
                    }
                }
                else
                {
                    return;
                }
            }
        }

        private string ReadQuoted()
        {
            _pos++; // opening quote
            var builder = new StringBuilder();
            while (_pos < text.Length)
            {
                var c = text[_pos++];
                if (c == '"')
                {
                    return builder.ToString();
                }

                if (c == '\\' && _pos < text.Length)
                {
                    var escaped = text[_pos++];
                    builder.Append(escaped switch
                    {
                        '\\' => "\\",
                        '"' => "\"",
                        'n' => "\n",
                        't' => "\t",
                        _ => "\\" + escaped,
                    });
                    continue;
                }

                builder.Append(c);
            }

            throw new FormatException("Unterminated quoted string in KeyValues document.");
        }

        private string ReadUnquoted()
        {
            var start = _pos;
            while (_pos < text.Length && !char.IsWhiteSpace(text[_pos]) && text[_pos] is not ('{' or '}' or '"'))
            {
                _pos++;
            }

            return text[start.._pos];
        }
    }
}
