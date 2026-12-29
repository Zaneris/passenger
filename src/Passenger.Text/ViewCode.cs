namespace Passenger.Text;

/// <summary>What of a .NET Framework view (.cshtml, the Razor of ASP.NET MVC 5) is no markup: its <c>@</c> expressions, statements, directives
/// and comments. Read for its HTML's help and for whether a place is in its C#, as it is typed; what the C# means, Razor's own
/// parser tells. Blanked out, the rest is HTML, each character at the place it has in the view.</summary>
public static class ViewCode
{
    /// <summary>The view's text with its code blanked out: an expression, which writes a value, by a word as long, everything else by
    /// spaces, line breaks kept.</summary>
    public static string Blanked(TextSnapshot view)
    {
        string text = view.ToString();
        IReadOnlyList<ViewPiece> pieces = Read(text);
        return pieces.Count == 0 ? text : string.Create(text.Length, (text, pieces), static (blanked, from) =>
        {
            from.text.CopyTo(blanked);
            foreach (ViewPiece piece in from.pieces)
            {
                foreach (ref char c in blanked[piece.Start..piece.End])
                {
                    c = c is '\r' or '\n' or '\u0085' or '\u2028' or '\u2029' ? c : piece.Kind == ViewPieceKind.Expression ? 'x' : ' ';
                }
            }
        });
    }

    /// <summary>The pieces of a view that are no markup, in order, none in another; one not ended goes to the end.</summary>
    public static IReadOnlyList<ViewPiece> Read(string view)
    {
        Reader reader = new(view);
        reader.Markup(Until.End, 0);
        return reader.Pieces;
    }

    /// <summary>Whether a place is in a view's C#: in a statement or an expression, right after one with the '.' that goes on with it, or after an
    /// '@' alone. A comment is none.</summary>
    public static bool IsCode(string view, int offset)
    {
        if (offset > 0 && view[offset - 1] == '@')
        {
            return offset < 2 || !char.IsLetterOrDigit(view[offset - 2]) && view[offset - 2] != '@';
        }
        IReadOnlyList<ViewPiece> pieces = Read(view);
        return pieces.Any(p => p.Kind != ViewPieceKind.Comment && p.Start < offset && (offset < p.End || offset == p.End && p.Kind != ViewPieceKind.Statements))
            || offset > 1 && view[offset - 1] == '.' && pieces.Any(p => p.Kind == ViewPieceKind.Expression && p.End == offset - 1 && view[p.Start + 1] != '(');
    }

    private enum Until
    {
        End,

        /// <summary>The end of the line, markup after <c>@:</c>.</summary>
        Line,

        /// <summary>The brace that ends a section.</summary>
        Brace,

        /// <summary>The end of the element that starts there, in a statement's block.</summary>
        Element,
    }

    /// <summary>One read of a view from its start. What nests past <see cref="Deepest"/> is read as markup, so no text takes the stack.</summary>
    private sealed class Reader(string text)
    {
        private const int Deepest = 200;

        private static readonly HashSet<string> Statements = new(StringComparer.Ordinal) { "if", "for", "foreach", "while", "switch", "lock", "using", "do", "try" };
        private static readonly HashSet<string> Directives = new(StringComparer.Ordinal) { "model", "inherits", "using", "sessionstate" };

        private int at;

        public List<ViewPiece> Pieces { get; } = [];

        private void Add(ViewPieceKind kind, int start)
        {
            if (at > start)
            {
                Pieces.Add(new ViewPiece(kind, start, at));
            }
        }

        private char Ahead(int by) => at + by < text.Length ? text[at + by] : '\0';

        /// <summary>Markup from a place on, its code found in it, until what ends it.</summary>
        public void Markup(Until until, int depth)
        {
            int open = 0, braces = 0;
            while (at < text.Length)
            {
                char c = text[at];
                if (c == '@' && depth < Deepest && Transition(depth))
                {
                    continue;
                }
                if (until == Until.Line && c == '\n')
                {
                    return;
                }
                if (until == Until.Brace)
                {
                    if (c == '}' && braces == 0)
                    {
                        return;
                    }
                    braces += c == '{' ? 1 : c == '}' ? -1 : 0;
                }
                if (until == Until.Element && c == '<' && Tag(depth) is var step)
                {
                    open += step;
                    if (open <= 0)
                    {
                        return;
                    }
                    continue;
                }
                at++;
            }
        }

        /// <summary>A tag read past, its attributes' code found: 1 for one that opens an element, -1 for one that ends one, 0 for one whole by
        /// itself.</summary>
        private int Tag(int depth)
        {
            if (text.AsSpan(at).StartsWith("<!--"))
            {
                int closes = text.IndexOf("-->", at, StringComparison.Ordinal);
                at = closes < 0 ? text.Length : closes + 3;
                return 0;
            }
            bool ends = Ahead(1) == '/';
            int start = at + (ends ? 2 : 1);
            at = start;
            while (at < text.Length && MarkupNames.IsNameChar(text[at]))
            {
                at++;
            }
            string name = text[start..at];
            char quote = '\0';
            while (at < text.Length)
            {
                char c = text[at];
                if (c == '@' && depth < Deepest && Transition(depth))
                {
                    continue;
                }
                if (quote != '\0')
                {
                    quote = c == quote ? '\0' : quote;
                }
                else if (c is '"' or '\'')
                {
                    quote = c;
                }
                else if (c == '>')
                {
                    bool whole = text[at - 1] == '/' || MarkupNames.IsVoid(name) || name.Length == 0;
                    at++;
                    return ends ? -1 : whole ? 0 : 1;
                }
                at++;
            }
            return 0;
        }

        /// <summary>What an '@' in markup begins, read past; false for one that is text (an address, one doubled).</summary>
        private bool Transition(int depth)
        {
            int start = at;
            switch (Ahead(1))
            {
                case '@':
                    at++;
                    Add(ViewPieceKind.Comment, start);
                    at++;
                    return true;
                case '*':
                    int closes = text.IndexOf("*@", at + 2, StringComparison.Ordinal);
                    at = closes < 0 ? text.Length : closes + 2;
                    Add(ViewPieceKind.Comment, start);
                    return true;
                case '{':
                    at += 2;
                    Block(start, depth + 1);
                    return true;
                case '(':
                    at++;
                    Balanced('(', ')');
                    Add(ViewPieceKind.Expression, start);
                    return true;
            }
            if (!IsNameStart(Ahead(1)) || at > 0 && char.IsLetterOrDigit(text[at - 1]))
            {
                return false;
            }
            at++;
            string word = Name();
            int after = at;
            Spaces();
            bool calls = Ahead(0) == '(';
            if (Statements.Contains(word) && (word != "using" || calls))
            {
                Statement(start, word, depth + 1);
            }
            else if (Directives.Contains(word) && after < text.Length && text[after] is ' ' or '\t')
            {
                int line = text.IndexOfAny(['\r', '\n'], at);
                at = line < 0 ? text.Length : line;
                Add(ViewPieceKind.Directive, start);
            }
            else if (word is "section" or "helper" or "functions" && Opens(word == "functions" || word == "section") is { } brace)
            {
                at = brace + 1;
                if (word == "section")
                {
                    Add(ViewPieceKind.Directive, start);
                    Markup(Until.Brace, depth + 1);
                    int closing = at;
                    at = Math.Min(text.Length, at + 1);
                    Add(ViewPieceKind.Directive, closing);
                }
                else if (word == "helper")
                {
                    Block(start, depth + 1);
                }
                else
                {
                    at = brace;
                    Balanced('{', '}');
                    Add(ViewPieceKind.Statements, start);
                }
            }
            else
            {
                at = after;
                Rest();
                Add(ViewPieceKind.Expression, start);
            }
            return true;
        }

        /// <summary>Where the brace that opens a directive's block stands, past a name or a method's parameters; null where none does.</summary>
        private int? Opens(bool named)
        {
            int before = at;
            while (at < text.Length && text[at] != '{')
            {
                if (text[at] == '(' && !named)
                {
                    Balanced('(', ')');
                }
                else if (text[at] is '\n' or '<' or '@' && named)
                {
                    break;
                }
                else
                {
                    at++;
                }
            }
            int found = at;
            at = before;
            return found < text.Length && text[found] == '{' ? found : null;
        }

        /// <summary>An expression begun by a name, as far as it goes on: its members, calls and indexes.</summary>
        private void Rest()
        {
            while (at < text.Length)
            {
                char c = text[at];
                if (c is '(' or '[')
                {
                    Balanced(c, c == '(' ? ')' : ']');
                }
                else if (c == '.' && IsNameStart(Ahead(1)))
                {
                    at++;
                    Name();
                }
                else if (c == '?' && (Ahead(1) == '[' || Ahead(1) == '.' && IsNameStart(Ahead(2))))
                {
                    at++;
                }
                else
                {
                    return;
                }
            }
        }

        /// <summary>A statement from its keyword on, with the else, catch or while that goes on with it.</summary>
        private void Statement(int start, string begun, int depth)
        {
            while (true)
            {
                // Its header, to the brace that opens its block; one without a block is a line being written.
                while (at < text.Length && text[at] is not ('{' or '\n' or '<'))
                {
                    if (text[at] == '(')
                    {
                        Balanced('(', ')');
                    }
                    else
                    {
                        at++;
                    }
                }
                int line = at;
                Spaces();
                if (at >= text.Length || text[at] != '{')
                {
                    at = line;
                    Add(ViewPieceKind.Statements, start);
                    return;
                }
                at++;
                Block(start, depth);
                int ended = at;
                Spaces();
                start = at;
                if (IsNameStart(Ahead(0)) && Name() is var word && (begun, word) is ("if", "else") or ("try", "catch" or "finally") or ("do", "while"))
                {
                    if (word != "while")
                    {
                        continue;
                    }
                    int semicolon = text.IndexOfAny([';', '\n'], at);
                    at = semicolon < 0 ? text.Length : text[semicolon] == ';' ? semicolon + 1 : semicolon;
                    Add(ViewPieceKind.Statements, start);
                    return;
                }
                at = ended;
                return;
            }
        }

        /// <summary>A block's C#, past its opening brace to its closing one, the markup among its statements left out.</summary>
        private void Block(int start, int depth)
        {
            int braces = 1;
            bool begins = true;
            while (at < text.Length)
            {
                char c = text[at];
                if (char.IsWhiteSpace(c))
                {
                    at++;
                    continue;
                }
                if (depth < Deepest && begins && c == '<' && (char.IsAsciiLetter(Ahead(1)) || Ahead(1) is '/' or '!'))
                {
                    Add(ViewPieceKind.Statements, start);
                    Markup(Until.Element, depth + 1);
                    start = at;
                    continue;
                }
                if (depth < Deepest && c == '@' && Ahead(1) is not ('"' or '$'))
                {
                    if (begins && Ahead(1) == ':')
                    {
                        at += 2;
                        Add(ViewPieceKind.Statements, start);
                        Markup(Until.Line, depth + 1);
                        start = at;
                        continue;
                    }
                    if (Ahead(1) == '<')
                    {
                        // A template: markup given as a value.
                        at++;
                        Add(ViewPieceKind.Statements, start);
                        Markup(Until.Element, depth + 1);
                        start = at;
                        begins = false;
                        continue;
                    }
                    if (begins || Ahead(1) == '*')
                    {
                        int held = Pieces.Count, before = at;
                        Add(ViewPieceKind.Statements, start);
                        if (Transition(depth + 1))
                        {
                            start = at;
                            continue;
                        }
                        Pieces.RemoveRange(held, Pieces.Count - held);
                        at = before;
                    }
                }
                if (Passed())
                {
                    begins = false;
                    continue;
                }
                braces += c == '{' ? 1 : c == '}' ? -1 : 0;
                begins = c is '{' or '}' or ';' or ':';
                at++;
                if (braces == 0)
                {
                    break;
                }
            }
            Add(ViewPieceKind.Statements, start);
        }

        /// <summary>A bracketed stretch of C# read past, from its opening bracket to the one that closes it.</summary>
        private void Balanced(char opens, char closes)
        {
            int depth = 0;
            while (at < text.Length)
            {
                if (Passed())
                {
                    continue;
                }
                char c = text[at++];
                depth += c == opens ? 1 : c == closes ? -1 : 0;
                if (depth == 0)
                {
                    return;
                }
            }
        }

        /// <summary>A string, a character or a comment of C#'s read past; false where none begins.</summary>
        private bool Passed()
        {
            char c = text[at];
            if (c == '/' && Ahead(1) is '/' or '*')
            {
                bool line = Ahead(1) == '/';
                int ends = text.IndexOf(line ? "\n" : "*/", at + 2, StringComparison.Ordinal);
                at = ends < 0 ? text.Length : line ? ends : ends + 2;
                return true;
            }
            int quote = c is '"' or '\'' ? 0 : c is '@' or '$' ? Ahead(1) == '"' ? 1 : Ahead(1) is '@' or '$' && Ahead(2) == '"' ? 2 : -1 : -1;
            if (quote < 0)
            {
                return false;
            }
            bool verbatim = text.AsSpan(at, quote).Contains('@');
            char mark = text[at + quote];
            at += quote + 1;
            while (at < text.Length)
            {
                char inside = text[at++];
                if (inside == '\\' && !verbatim)
                {
                    at = Math.Min(text.Length, at + 1);
                }
                else if (inside == mark)
                {
                    if (!verbatim || Ahead(0) != mark)
                    {
                        break;
                    }
                    at++;
                }
                else if (inside == '\n' && !verbatim)
                {
                    // Not ended on its line, as it is typed.
                    at--;
                    break;
                }
            }
            return true;
        }

        private string Name()
        {
            int start = at;
            while (at < text.Length && (char.IsLetterOrDigit(text[at]) || text[at] == '_'))
            {
                at++;
            }
            return text[start..at];
        }

        private void Spaces()
        {
            while (at < text.Length && char.IsWhiteSpace(text[at]))
            {
                at++;
            }
        }

        private static bool IsNameStart(char c) => char.IsLetter(c) || c == '_';
    }
}

/// <summary>What a piece of a view that is no markup is.</summary>
public enum ViewPieceKind
{
    /// <summary>What Razor leaves out: a comment, or the first of two '@' that stand for one.</summary>
    Comment,
    Directive,
    Statements,

    /// <summary>A value written where it stands, its '@' and any brackets with it.</summary>
    Expression,
}

/// <summary>A piece of a view by where it stands, its marks with it.</summary>
public readonly record struct ViewPiece(ViewPieceKind Kind, int Start, int End);
