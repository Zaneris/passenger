using System.Buffers;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;
using Passenger.Workspace.Gherkin;

namespace Passenger.Languages.Markup;

/// <summary>What folds in a file no parser reads (XML and the project files, JSON, HLSL, a Unity shader), found by one
/// scan of its text off the UI thread, a chunk of the rope at a time with nothing copied: one scan at a time, the keys
/// typed while one runs read by one more scan of the newest text. A scan of 20,000 lines takes a few milliseconds and
/// allocates the regions it finds, handed on once.</summary>
public sealed class FoldScan : IFoldFinder, IDisposable
{
    private readonly TextDocument document;
    private readonly Action<TextSnapshot, List<FoldRegion>> find;

    /// <summary>What each scan fills as it reads, scans following one another (<see cref="ScanAsync"/>), so a scan allocates
    /// no list of its own.</summary>
    private readonly List<FoldRegion> scratch = [];
    private int version;
    private bool scanning;
    private bool disposed;
    private long scanBytes;
    private long scanTicks;
    private int scans;

    private FoldScan(TextDocument document, Action<TextSnapshot, List<FoldRegion>> find)
    {
        this.document = document;
        this.find = find;
        document.Changed += OnChanged;
        UnawaitedWork.Observe(ScanAsync());
    }

    /// <summary>An XML file's folds: each element over several lines, folded after its start tag's line to read
    /// <c>&lt;PropertyGroup&gt;...&lt;/PropertyGroup&gt;</c>, and each comment over several lines.</summary>
    public static FoldScan Xml(TextDocument document) => new(document, new XmlFolds().Find);

    /// <summary>A JSON file's folds: each object and array over several lines, each block comment, and each run of line
    /// comments (<see cref="CommentRun"/>).</summary>
    public static FoldScan Json(TextDocument document) => new(document, JsonFolds.Find);

    /// <summary>A file of C's braces and comments (HLSL's) folded as JSON's are: each brace's block over several lines (onto its
    /// header's line where the brace stands alone under one, as C#'s), each block comment and each run of line comments.</summary>
    public static FoldScan Braces(TextDocument document) => new(document, JsonFolds.Find);

    /// <summary>A Unity shader's folds: its ShaderLab blocks and its programs' code by their braces (<see cref="Braces"/>), and
    /// each program from its first word's line to its last word (<see cref="ShaderLabFile.Programs"/>).</summary>
    public static FoldScan ShaderLab(TextDocument document) => new(document, ShaderLabFolds);

    private static void ShaderLabFolds(TextSnapshot text, List<FoldRegion> found)
    {
        JsonFolds.Find(text, found);
        foreach (ShaderLabProgram program in ShaderLabFile.Read(text.ToString()).Programs.Where(p => p.Ended))
        {
            int line = text.GetLineFromOffset(program.Start);
            if (text.GetLineFromOffset(program.End) > line)
            {
                string end = ShaderLabCommands.EndOf(program.Begun) ?? string.Empty;
                found.Add(new FoldRegion(text.GetLine(line).End, program.End, $"{FoldPlaceholder.Hidden} {end}", Kind: FoldKind.Code));
            }
        }
    }

    /// <summary>A .feature file's folds, as Gherkin's reader reads it (<see cref="FeatureReading.Folds"/>): the feature, its
    /// rules, scenarios and examples, its doc strings and tables, each folded after its first line, and its runs of comments
    /// (<see cref="CommentRun"/>).</summary>
    public static FoldScan Gherkin(TextDocument document) => new(document, GherkinFolds);

    private static void GherkinFolds(TextSnapshot text, List<FoldRegion> found)
    {
        FeatureReading reading = FeatureReading.Read(text.ToString(), GherkinDialects.English);
        foreach (FeatureFold fold in reading.Folds())
        {
            found.Add(new FoldRegion(text.GetLine(fold.FirstLine).End, text.GetLine(fold.LastLine).End, FoldPlaceholder.Hidden, Kind: FoldKind.Code));
        }
        CommentRun run = default;
        for (int line = 0; line < reading.Lines.Count; line++)
        {
            if (reading.Lines[line] == FeatureLineKind.Comment)
            {
                run.Add(text, found, line);
            }
        }
        run.End(text, found);
    }

    public IReadOnlyList<FoldRegion> Folds { get; private set; } = [];

    public event EventHandler? FoldsChanged;

    /// <summary>What the scans allocated on their worker, how many there were and how long they took: what typing costs off
    /// the UI thread.</summary>
    public (long Bytes, int Scans, TimeSpan Time) Worked =>
        (Interlocked.Read(ref scanBytes), Volatile.Read(ref scans), System.Diagnostics.Stopwatch.GetElapsedTime(0, Interlocked.Read(ref scanTicks)));

    public void Dispose()
    {
        disposed = true;
        document.Changed -= OnChanged;
    }

    private void OnChanged(object? sender, DocumentChangedEventArgs e)
    {
        version++;
        if (!scanning)
        {
            UnawaitedWork.Observe(ScanAsync());
        }
    }

    /// <summary>Scans until a scan's text is still the document's, then tells of its regions. Never inside the change
    /// that started it, even when a small file's scan is done before it is awaited: the document's later listeners have
    /// yet to hear of the change, and the first scan's listener of being added.</summary>
    private async Task ScanAsync()
    {
        scanning = true;
        using IDisposable held = BackgroundWork.Scope();
        try
        {
            while (!disposed)
            {
                int scanned = version;
                TextSnapshot text = document.Snapshot;
                IReadOnlyList<FoldRegion> found = await BackgroundWork.Run(() => Scan(text))
                    .ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.ForceYielding);
                if (disposed)
                {
                    return;
                }
                if (scanned == version)
                {
                    Folds = found;
                    FoldsChanged?.Invoke(this, EventArgs.Empty);
                    return;
                }
            }
        }
        finally
        {
            scanning = false;
        }
    }

    /// <summary>The regions of a text, found in the scans' own list and handed on in runs (<see cref="FoldList"/>) made here,
    /// so the window's thread copies none of them as it carries them.</summary>
    private FoldList Scan(TextSnapshot text)
    {
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        scratch.Clear();
        find(text, scratch);
        // In order of where they start, the widest first of those starting on one line.
        scratch.Sort(static (a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : b.End.CompareTo(a.End));
        FoldList found = FoldList.Of(scratch);
        Interlocked.Add(ref scanTicks, System.Diagnostics.Stopwatch.GetTimestamp() - started);
        Interlocked.Add(ref scanBytes, GC.GetAllocatedBytesForCurrentThread() - allocated);
        Interlocked.Increment(ref scans);
        return found;
    }

    /// <summary>Where a bracket or an element opened: its line, that line's end once the scan has read past it (where its
    /// region starts, its placeholder after the line's code), and the element's name in the scan's buffer or the bracket.</summary>
    private struct Opened
    {
        public int Line;
        public int LineEnd;
        public int NameStart;
        public int NameLength;
        public char Bracket;

        /// <summary>Whether a brace or bracket stands alone on its line, so its region starts at the end of the line before, its
        /// header's.</summary>
        public bool Alone;
    }

    /// <summary>What every scan shares: the offset and line being read, and the ends of the lines things opened on,
    /// filled as the scan reads each line's break.</summary>
    private abstract class Scanner(List<FoldRegion> found)
    {
        protected readonly List<FoldRegion> found = found;
        protected Opened[] stack = new Opened[32];
        protected int depth;
        protected int pos;
        protected int line;
        protected char previous;

        /// <summary>The stack's entries from here on opened on the line being read.</summary>
        private int pendingFrom;

        /// <summary>The line end of what is being read that opened on the line being read (a tag, a comment), once known.</summary>
        protected int markupLineEnd = -1;

        /// <summary>Where the line before the one being read ends.</summary>
        protected int previousLineEnd = -1;

        public void Read(TextSnapshot text)
        {
            text.VisitChunks(0, text.Length, chunk =>
            {
                ReadOnlySpan<char> span = chunk.Span;
                int i = 0;
                while (i < span.Length)
                {
                    // Most of a file is text, values and attributes, passed over a vector at a time to what matters there.
                    int skip = Skip(span[i..]);
                    if (skip != 0)
                    {
                        skip = skip < 0 ? span.Length - i : skip;
                        previous = span[i + skip - 1];
                        pos += skip;
                        i += skip;
                        continue;
                    }
                    char c = span[i];
                    if (c == '\n')
                    {
                        Break();
                    }
                    Next(c);
                    previous = c;
                    pos++;
                    i++;
                }
            });
        }

        /// <summary>How many characters from the start of <paramref name="rest"/> mean nothing in the state the scan is in
        /// (none of them a line break), as <c>IndexOfAny</c> gives it: -1 for all of them.</summary>
        protected abstract int Skip(ReadOnlySpan<char> rest);

        protected abstract void Next(char c);

        protected void Push(Opened opened)
        {
            if (depth == stack.Length)
            {
                Array.Resize(ref stack, depth * 2);
            }
            stack[depth++] = opened;
        }

        /// <summary>Drops the stack to a depth, the line ends still to come with it.</summary>
        protected void PopTo(int to)
        {
            depth = to;
            pendingFrom = Math.Min(pendingFrom, depth);
        }

        /// <summary>A region from the end of the line something opened on to the character being read, when it is on a
        /// later line.</summary>
        protected void Close(int openLine, int openLineEnd, string placeholder, FoldKind kind)
        {
            if (line > openLine && openLineEnd >= 0)
            {
                found.Add(new FoldRegion(openLineEnd, pos + 1, placeholder, Kind: kind));
            }
        }

        private void Break()
        {
            int end = previous == '\r' ? pos - 1 : pos;
            for (int i = pendingFrom; i < depth; i++)
            {
                if (stack[i].LineEnd < 0)
                {
                    stack[i].LineEnd = end;
                }
            }
            pendingFrom = depth;
            if (markupLineEnd < 0)
            {
                markupLineEnd = end;
            }
            previousLineEnd = end;
            line++;
        }
    }

    /// <summary>The XML scan, which knows no schema: start and end tags paired by name (an end tag with no start tag open
    /// is passed over, and the start tags it would skip are dropped), self-closing tags, comments, CDATA, processing
    /// instructions and declarations, attributes' quotes respected. Tag names are kept in one buffer, never as strings; a
    /// placeholder is made once for each name.</summary>
    private sealed class XmlFolds
    {
        private readonly Dictionary<string, string> closers = new(StringComparer.Ordinal);

        public void Find(TextSnapshot text, List<FoldRegion> found) => new XmlScanner(this, found).Read(text);

        /// <summary>The placeholder of an element named so: its end tag after the ellipsis.</summary>
        private string Closer(ReadOnlySpan<char> name)
        {
            Dictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> lookup = closers.GetAlternateLookup<ReadOnlySpan<char>>();
            if (!lookup.TryGetValue(name, out string? closer))
            {
                closer = FoldPlaceholder.BeforeEndTag(name);
                if (closers.Count < 4096)
                {
                    closers[name.ToString()] = closer;
                }
            }
            return closer;
        }

        private enum State
        {
            Text,
            Open,
            StartName,
            Attributes,
            EndName,
            EndRest,
            Bang,
            BangDash,
            Comment,
            Cdata,
            Declaration,
            Instruction,
        }

        private sealed class XmlScanner(XmlFolds owner, List<FoldRegion> found) : Scanner(found)
        {
            private static readonly SearchValues<char> InText = SearchValues.Create("<\n");
            private static readonly SearchValues<char> InTag = SearchValues.Create("\"'>/\n");
            private static readonly SearchValues<char> InDoubleQuotes = SearchValues.Create("\"\n");
            private static readonly SearchValues<char> InSingleQuotes = SearchValues.Create("'\n");
            private static readonly SearchValues<char> InComment = SearchValues.Create("->\n");
            private static readonly SearchValues<char> InCdata = SearchValues.Create("]>\n");
            private static readonly SearchValues<char> InDeclaration = SearchValues.Create("[]>\n");
            private static readonly SearchValues<char> InInstruction = SearchValues.Create(">\n");

            private State state;
            private char[] names = new char[256];
            private int namesLength;
            private int nameStart;
            private int markupLine;
            private char quote;
            private bool selfClosing;
            private int run;
            private int brackets;

            protected override int Skip(ReadOnlySpan<char> rest)
            {
                int skip = state switch
                {
                    State.Text => rest.IndexOfAny(InText),
                    State.Attributes => rest.IndexOfAny(quote switch { '"' => InDoubleQuotes, '\'' => InSingleQuotes, _ => InTag }),
                    State.Comment => rest.IndexOfAny(InComment),
                    State.Cdata => rest.IndexOfAny(InCdata),
                    State.Declaration => rest.IndexOfAny(InDeclaration),
                    State.Instruction => rest.IndexOfAny(InInstruction),
                    _ => 0,
                };
                if (skip != 0)
                {
                    // What was passed over ends a tag's '/' and a comment's run of '-' (or CDATA's of ']') before it.
                    selfClosing = false;
                    run = 0;
                }
                return skip;
            }

            protected override void Next(char c)
            {
                switch (state)
                {
                    case State.Text:
                        if (c == '<')
                        {
                            markupLine = line;
                            markupLineEnd = -1;
                            state = State.Open;
                        }
                        break;
                    case State.Open:
                        nameStart = namesLength;
                        if (c == '/')
                        {
                            state = State.EndName;
                        }
                        else if (c == '!')
                        {
                            state = State.Bang;
                        }
                        else if (c == '?')
                        {
                            state = State.Instruction;
                        }
                        else if (MarkupNames.IsNameStart(c))
                        {
                            Append(c);
                            state = State.StartName;
                        }
                        else
                        {
                            state = State.Text;
                        }
                        break;
                    case State.StartName:
                        if (MarkupNames.IsNameChar(c))
                        {
                            Append(c);
                            break;
                        }
                        quote = '\0';
                        selfClosing = false;
                        state = State.Attributes;
                        Attribute(c);
                        break;
                    case State.Attributes:
                        Attribute(c);
                        break;
                    case State.EndName:
                        if (MarkupNames.IsNameChar(c))
                        {
                            Append(c);
                        }
                        else if (c == '>')
                        {
                            EndTag();
                        }
                        else
                        {
                            state = State.EndRest;
                        }
                        break;
                    case State.EndRest:
                        if (c == '>')
                        {
                            EndTag();
                        }
                        break;
                    case State.Bang:
                        run = 0;
                        brackets = 0;
                        state = c switch
                        {
                            '-' => State.BangDash,
                            '[' => State.Cdata,
                            _ => State.Declaration,
                        };
                        break;
                    case State.BangDash:
                        state = c == '-' ? State.Comment : State.Declaration;
                        break;
                    case State.Comment:
                        if (c == '>' && run >= 2)
                        {
                            Close(markupLine, markupLineEnd, FoldPlaceholder.BeforeXmlCommentEnd, FoldKind.Comment);
                            state = State.Text;
                        }
                        run = c == '-' ? run + 1 : 0;
                        break;
                    case State.Cdata:
                        if (c == '>' && run >= 2)
                        {
                            state = State.Text;
                        }
                        run = c == ']' ? run + 1 : 0;
                        break;
                    case State.Declaration:
                        if (MarkupNames.EndsDeclaration(c, ref brackets))
                        {
                            state = State.Text;
                        }
                        break;
                    case State.Instruction:
                        if (c == '>' && previous == '?')
                        {
                            state = State.Text;
                        }
                        break;
                }
            }

            /// <summary>A start tag's attributes, read to its end: an element opened, or one closed by its own <c>/&gt;</c>.</summary>
            private void Attribute(char c)
            {
                if (quote != '\0')
                {
                    if (c == quote)
                    {
                        quote = '\0';
                    }
                    return;
                }
                if (c is '"' or '\'')
                {
                    quote = c;
                    selfClosing = false;
                    return;
                }
                if (c != '>')
                {
                    selfClosing = c == '/';
                    return;
                }
                state = State.Text;
                if (selfClosing)
                {
                    Close(markupLine, markupLineEnd, FoldPlaceholder.BeforeEmptyTagEnd, FoldKind.Tag);
                    namesLength = nameStart;
                    return;
                }
                Push(new Opened { Line = markupLine, LineEnd = markupLineEnd, NameStart = nameStart, NameLength = namesLength - nameStart });
            }

            /// <summary>An end tag read: the innermost element open of its name closed, those open inside it dropped.</summary>
            private void EndTag()
            {
                state = State.Text;
                ReadOnlySpan<char> name = names.AsSpan(nameStart, namesLength - nameStart);
                for (int k = depth - 1; k >= 0; k--)
                {
                    Opened open = stack[k];
                    if (names.AsSpan(open.NameStart, open.NameLength).SequenceEqual(name))
                    {
                        Close(open.Line, open.LineEnd, owner.Closer(name), FoldKind.Tag);
                        PopTo(k);
                        namesLength = open.NameStart;
                        return;
                    }
                }
                namesLength = nameStart;
            }

            private void Append(char c)
            {
                if (namesLength == names.Length)
                {
                    Array.Resize(ref names, names.Length * 2);
                }
                names[namesLength++] = c;
            }
        }
    }

    /// <summary>The JSON scan: braces and brackets outside strings paired, a closer that pairs with nothing open passed
    /// over, a brace or bracket alone on its line (but for white space and a comment) folded onto the line before where that
    /// is its header, code ending in no brace, bracket, comma or semicolon, as C# folds a brace, and the comments JSON with
    /// comments allows (appsettings.json, tsconfig.json).</summary>
    private static class JsonFolds
    {
        public static void Find(TextSnapshot text, List<FoldRegion> found)
        {
            JsonScanner scanner = new(found, text);
            scanner.Read(text);
            scanner.Ended();
        }

        private enum State
        {
            Value,
            String,
            Escape,
            Slash,
            LineComment,
            BlockComment,
            BlockStar,
        }

        private sealed class JsonScanner(List<FoldRegion> found, TextSnapshot text) : Scanner(found)
        {
            private static readonly SearchValues<char> InValue = SearchValues.Create("\"/{}[]\n");
            private static readonly SearchValues<char> InString = SearchValues.Create("\"\\\n");
            private static readonly SearchValues<char> InBlockComment = SearchValues.Create("*\n");
            private static readonly SearchValues<char> Blank = SearchValues.Create(" \t\r");

            private State state;
            private int commentLine;

            /// <summary>Whether the line being read holds anything but white space before the place read.</summary>
            private bool code;

            /// <summary>Whether the line comment being read stands alone on its line.</summary>
            private bool alone;

            /// <summary>Whether the line held anything but white space before the character being read.</summary>
            private bool codeBefore;

            /// <summary>The stack's entry of a brace or bracket that began the line being read, alone on it so far; -1 for none.</summary>
            private int tentative = -1;

            /// <summary>The last character of code (no comment's) on the line being read, and on the line before; '\0' for none.</summary>
            private char lastCode;

            private char previousCode;

            private CommentRun run;

            protected override int Skip(ReadOnlySpan<char> rest) => state switch
            {
                State.Value => Passed(rest, rest.IndexOfAny(InValue)),
                State.String => rest.IndexOfAny(InString),
                State.LineComment => rest.IndexOf('\n'),
                State.BlockComment => rest.IndexOfAny(InBlockComment),
                _ => 0,
            };

            /// <summary>The run under way folded once the text is read, a line comment the text ends in taken first.</summary>
            public void Ended()
            {
                if (state == State.LineComment && alone)
                {
                    run.Add(text, found, line);
                }
                run.End(text, found);
            }

            private int Passed(ReadOnlySpan<char> rest, int skip)
            {
                ReadOnlySpan<char> passed = skip < 0 ? rest : rest[..skip];
                if (passed.LastIndexOfAnyExcept(Blank) is int last and >= 0)
                {
                    code = true;
                    lastCode = passed[last];
                    Demote();
                }
                return skip;
            }

            /// <summary>Whether a line whose code ends in <paramref name="last"/> is a header a brace or bracket alone on the next line
            /// folds onto: it holds code ('\0' none, a blank or comment's line), ending in no brace, bracket, comma or semicolon.</summary>
            private static bool Header(char last) => last is not ('\0' or '{' or '[' or ',' or '}' or ']' or ';');

            /// <summary>The brace or bracket that began the line, code found after it there, folded from its own line after all.</summary>
            private void Demote()
            {
                if (tentative >= 0 && tentative < depth && stack[tentative].Alone)
                {
                    stack[tentative].Line = line;
                    stack[tentative].LineEnd = -1;
                    stack[tentative].Alone = false;
                }
                tentative = -1;
            }

            protected override void Next(char c)
            {
                codeBefore = code;
                if (c == '\n')
                {
                    tentative = -1;
                    previousCode = lastCode;
                    lastCode = '\0';
                }
                else if (state == State.Value && c != '/' || state == State.Slash && c is not ('/' or '*'))
                {
                    Demote();
                    lastCode = c;
                }
                else if (state == State.String && c == '"')
                {
                    lastCode = c;
                }
                if (c == '\n')
                {
                    if (state == State.LineComment && alone)
                    {
                        // The line was counted at its break, just read.
                        run.Add(text, found, line - 1);
                    }
                    code = false;
                }
                else
                {
                    // Anything read but a slash beginning a comment is the line's code: a block comment too, or a line comment after it.
                    code |= state is State.Slash ? c != '/' : state is State.BlockStar ? c == '/' : state is State.Value && c != '/';
                }
                switch (state)
                {
                    case State.Value:
                        Value(c);
                        break;
                    case State.String:
                        // A break ends a string JSON never lets run on, so one left open spoils no more than its line.
                        state = c == '\\' ? State.Escape : c is '"' or '\n' ? State.Value : State.String;
                        break;
                    case State.Escape:
                        state = State.String;
                        break;
                    case State.Slash:
                        if (c == '/')
                        {
                            alone = !code;
                            code = true;
                            state = State.LineComment;
                        }
                        else if (c == '*')
                        {
                            commentLine = line;
                            markupLineEnd = -1;
                            state = State.BlockComment;
                        }
                        else
                        {
                            state = State.Value;
                            Value(c);
                        }
                        break;
                    case State.LineComment:
                        state = c == '\n' ? State.Value : State.LineComment;
                        break;
                    case State.BlockComment:
                        state = c == '*' ? State.BlockStar : State.BlockComment;
                        break;
                    case State.BlockStar:
                        if (c == '/')
                        {
                            Close(commentLine, markupLineEnd, FoldPlaceholder.BeforeCommentEnd, FoldKind.Comment);
                            state = State.Value;
                        }
                        else
                        {
                            state = c == '*' ? State.BlockStar : State.BlockComment;
                        }
                        break;
                }
            }

            private void Value(char c)
            {
                switch (c)
                {
                    case '"':
                        state = State.String;
                        break;
                    case '/':
                        state = State.Slash;
                        break;
                    case '{' or '[' when !codeBefore && line > 0 && Header(previousCode):
                        tentative = depth;
                        Push(new Opened { Line = line - 1, LineEnd = previousLineEnd, Bracket = c, Alone = true });
                        break;
                    case '{' or '[':
                        Push(new Opened { Line = line, LineEnd = -1, Bracket = c });
                        break;
                    case '}' or ']':
                        char opener = c == '}' ? '{' : '[';
                        for (int k = depth - 1; k >= 0; k--)
                        {
                            if (stack[k].Bracket == opener)
                            {
                                Close(stack[k].Line, stack[k].LineEnd, (c, stack[k].Alone) switch
                                {
                                    ('}', true) => FoldPlaceholder.InBraces,
                                    ('}', false) => FoldPlaceholder.BeforeBrace,
                                    (_, true) => FoldPlaceholder.InBrackets,
                                    _ => FoldPlaceholder.BeforeBracket,
                                }, FoldKind.Code);
                                PopTo(k);
                                break;
                            }
                        }
                        break;
                }
            }
        }
    }
}
