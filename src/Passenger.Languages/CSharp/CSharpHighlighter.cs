using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Languages.CSharp;

/// <summary>Colours a C# document as it is typed, and is the one parse of it that everything else reading its syntax
/// shares (<see cref="Current"/>, <see cref="Parsed"/>). Roslyn reads the document's own snapshots, told the range each
/// edit changed, so each parse is incremental and runs on a worker thread. The editor asks for the lines it draws,
/// which are classified from the newest tree (immutable, so safe to read from any thread) and kept while that tree
/// stands; a parse classifies the lines last asked for on its worker. Edits made since that tree was parsed are mapped
/// back to find the tree's text and forward again to place its colours, so a word being typed keeps its colour and
/// typing never flashes plain. A key costs the UI thread the lines it changed, whatever the size of the file.</summary>
public sealed class CSharpHighlighter : IHighlighter, IBraceMatcher, IMemberTeller, IFoldFinder, IDisposable
{
    private readonly TextDocument document;
    private CSharpParseOptions options;
    private readonly List<(int Version, IReadOnlyList<TextEdit> Edits)> sinceTree = [];
    private SnapshotText text;
    private SyntaxTree? tree;
    private TextSnapshot? treeText;

    /// <summary>What folds in <see cref="tree"/>, which the next parse's folds are found from.</summary>
    private FoldRegions? treeFolds;
    private long parseBytes;
    private int parses;
    private int version;

    /// <summary>The version the parse under way is of, whose change is never joined to a later one: the parse's landing
    /// lets go of the changes up to it.</summary>
    private int parsingVersion = -1;
    private bool parsing;
    private bool disposed;

    /// <summary>The parse under way's hold on the IDE's quiet, let go as it lands or as the highlighter is let go.</summary>
    private IDisposable? parseHold;

    /// <summary>The parse under way, which a caller asking for the syntax before the first has landed waits for.</summary>
    private Task<(SyntaxTree Tree, FoldRegions Folds, Dictionary<int, (int Length, SyntaxSpan[] Spans)> Lines)>? running;

    /// <summary>The syntax given for <see cref="currentVersion"/> of the text.</summary>
    private ParsedText? current;
    private int currentVersion = -1;

    /// <summary>The spans given for each range asked of the newest text: a frame asks for each run of lines between
    /// folds, and a caret's line on its own.</summary>
    private readonly Dictionary<(int Start, int Length), SyntaxSpan[]> cached = [];
    private int cachedVersion = -1;

    /// <summary>The lines asked of the newest text, first and last, which the next parse classifies ahead and hands over as
    /// it lands (<see cref="lines"/>): a frame after a key asks for the lines the frame before it did.</summary>
    private readonly List<(int First, int Last)> asked = [];

    /// <summary>Each line's colours as read from <see cref="tree"/>, by where the line starts in the text of
    /// <see cref="linesVersion"/>: its length with its break, and its colours relative to its start. Carried from one
    /// version to the next while the tree stands (<see cref="CarryLines"/>), let go as another lands; the other is the one
    /// a carry fills.</summary>
    private Dictionary<int, (int Length, SyntaxSpan[] Spans)> lines = [];
    private Dictionary<int, (int Length, SyntaxSpan[] Spans)> spareLines = [];
    private int linesVersion = -1;

    /// <summary>The rainbow brace levels the colours given and kept were classified with.</summary>
    private int braceLevels = BraceLevels.InForce;
    private long classified;

    /// <summary>Whether <see cref="lines"/> still holds every line's colours given since the last parse landed: none let go
    /// but those an edit reached, and no part of a line given apart.</summary>
    private bool linesWhole = true;

    /// <summary>The most lines kept, past which those away from the lines last asked for are let go: a few screens, so a
    /// line scrolled past is let go while it is young, never kept long enough to reach the collector's oldest generation.</summary>
    private const int MostLines = 256;

    /// <summary>The most lines read ahead for the next parse to hand over: the screens asked since the last.</summary>
    private const int MostRead = 4096;

    /// <param name="options">The file's preprocessor symbols (<see cref="CSharpParsing"/>), a Debug build's when not given.</param>
    public CSharpHighlighter(TextDocument document, CSharpParseOptions? options = null)
    {
        this.document = document;
        this.options = options ?? CSharpParsing.Default;
        text = new SnapshotText(document.Snapshot);
        document.Changed += OnChanged;
        Parse();
    }

    public event EventHandler? Changed;

    /// <summary>What the file is parsed with: its project's preprocessor symbols. Others given parse it again whole, once, on
    /// a worker, its colours, folds and syntax landing as a parse's do; the trees until then keep the symbols they had.</summary>
    public CSharpParseOptions Options
    {
        get => options;
        set
        {
            if (!ReferenceEquals(value, options))
            {
                options = value;
                Parse();
            }
        }
    }

    /// <summary>Where the text the newest parse read went too deep to read (<see cref="CSharpParsing.DeepAt(SyntaxTree)"/>);
    /// null where it was read, or before a parse has landed.</summary>
    public int? DeepAt => tree is { } read ? CSharpParsing.DeepAt(read) : null;

    /// <summary>What folds in the text (<see cref="FoldRegions"/>), from the newest parse of the text as it stands.</summary>
    public IReadOnlyList<FoldRegion> Folds { get; private set; } = [];

    /// <summary>A parse of the text as it stands found its folds.</summary>
    public event EventHandler? FoldsChanged;

    /// <summary>What the parses of this file allocated on their worker, its folds and the lines on screen classified ahead
    /// included, and how many there were: what typing costs off the UI thread.</summary>
    public (long Bytes, int Parses) Worked => (Interlocked.Read(ref parseBytes), Volatile.Read(ref parses));

    /// <summary>A parse of the text as it stands landed: its syntax, for work on it off the UI thread. Raised on the UI
    /// thread, once typing has paused long enough for a parse to catch up with it.</summary>
    public event EventHandler<ParsedText>? Parsed;

    /// <summary>The syntax of the text as it stands, for whatever else reads it: the newest parse, carried through the
    /// edits made since by Roslyn's incremental parse, which reads again only around them, so nothing parses the whole
    /// file on the UI thread. Made once for each version of the text, on the UI thread, where the text changes.</summary>
    public ParsedText Current
    {
        get
        {
            if (current is null || currentVersion != version)
            {
                current = tree is not null && sinceTree.Count == 0 ? new ParsedText(tree, treeText!) : new ParsedText(Carried(), text.Snapshot);
                currentVersion = version;
            }
            return current;
        }
    }

    /// <summary>The syntax as the text stands, as <see cref="Current"/> gives it, once the file's first parse has landed:
    /// waited for without holding the thread that asks, as an answer landing while a file opens needs it.</summary>
    public async Task<ParsedText> CurrentAsync()
    {
        while (tree is null && running is { IsCompleted: false } first)
        {
            await first.Ended();
        }
        return Current;
    }

    /// <summary>How many times this thread has waited for a file's first parse, asking for <see cref="Current"/> before it
    /// landed: what the window's thread never does while a file opens.</summary>
    public static int FirstParseWaits => firstParseWaits;

    [ThreadStatic]
    private static int firstParseWaits;

    /// <summary>Every parse begun from now waits for this task to end before it reads the text, until it is set again: a
    /// test's way to ask for a file's syntax before its first parse has landed.</summary>
    public static Task? HeldParses { get; set; }

    /// <summary>The newest parse when it is of the text as it stands, else null until one is (<see cref="Parsed"/>).</summary>
    public ParsedText? Newest => tree is not null && sinceTree.Count == 0 ? Current : null;

    /// <summary>What waits for the parse of the text as it stands to land (<see cref="ParsedAsync"/>), with that text.</summary>
    private List<(TextSnapshot Text, TaskCompletionSource<ParsedText?> Landed)>? waiting;

    /// <summary>The syntax of <paramref name="of"/>, the text as it stands, once its own parse has landed, read off the UI
    /// thread as every parse here is, so nothing is parsed on the UI thread for it: at once where it has; null where the
    /// text changes again, its parse fails or the highlighter is let go first, or <paramref name="of"/> is no longer the
    /// text. Asked and answered on the UI thread.</summary>
    public Task<ParsedText?> ParsedAsync(TextSnapshot of)
    {
        if (Newest is { } now)
        {
            return Task.FromResult(ReferenceEquals(now.Text, of) ? now : null);
        }
        if (disposed || !ReferenceEquals(text.Snapshot, of))
        {
            return Task.FromResult<ParsedText?>(null);
        }
        TaskCompletionSource<ParsedText?> landed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        (waiting ??= []).Add((of, landed));
        return landed.Task;
    }

    /// <summary>Answers what waits for a parse (<see cref="ParsedAsync"/>): the syntax landed for those of its text, null
    /// for every other.</summary>
    private void AnswerWaiting(ParsedText? landed)
    {
        if (waiting is not { } waiters)
        {
            return;
        }
        waiting = null;
        foreach ((TextSnapshot of, TaskCompletionSource<ParsedText?> answer) in waiters)
        {
            answer.TrySetResult(landed is not null && ReferenceEquals(landed.Text, of) ? landed : null);
        }
    }

    public IReadOnlyList<SyntaxSpan> GetSpans(TextSnapshot snapshot, int start, int length)
    {
        FollowBraceLevels();
        if (tree is null)
        {
            // No colours yet, which the lines kept do not hold.
            linesWhole = false;
            return [];
        }
        if (cached.TryGetValue((start, length), out SyntaxSpan[]? known) && cachedVersion == version)
        {
            return known;
        }
        (int First, int Last)? whole = Ask(snapshot, start, length);
        linesWhole &= whole is not null;
        SyntaxSpan[] result = whole is (int first, int last) ? ByLine(snapshot, first, last) : [.. Classified(start, length)];
        if (cached.Count >= 256)
        {
            cached.Clear();
        }
        cached[(start, length)] = result;
        return result;
    }

    /// <summary>Takes the brace levels in force where a theme laid since gave another count: every colour kept is let go,
    /// read again as it is asked.</summary>
    private void FollowBraceLevels()
    {
        int inForce = BraceLevels.InForce;
        if (inForce != braceLevels)
        {
            braceLevels = inForce;
            lines.Clear();
            cached.Clear();
            linesWhole = false;
        }
    }

    public void Showing(TextSnapshot snapshot, int start, int length)
    {
        if (tree is not null)
        {
            Ask(snapshot, start, length);
        }
    }

    /// <summary>Notes a range asked of the newest text for the next parse to classify ahead: its whole lines, if it is
    /// whole lines.</summary>
    private (int First, int Last)? Ask(TextSnapshot snapshot, int start, int length)
    {
        if (cachedVersion != version)
        {
            cached.Clear();
            asked.Clear();
            cachedVersion = version;
        }
        (int First, int Last)? whole = WholeLines(snapshot, start, length);
        if (asked.Count < 64 && length > 0 && start + length <= snapshot.Length)
        {
            asked.Add(whole ?? (snapshot.GetLineFromOffset(start), snapshot.GetLineFromOffset(start + length - 1)));
        }
        return whole;
    }

    /// <summary>A range's colours read from the tree: the range carried back through the edits since to the tree's text,
    /// classified there, and the colours carried forward again.</summary>
    private List<SyntaxSpan> Classified(int start, int length)
    {
        (int from, int to) = CarriedSpans.Back(sinceTree, static b => b.Edits, start, start + length);
        SyntaxNode root = tree!.GetRoot();
        // One character to the left, so a word being typed at its end is found and its colour carried over the new letters.
        from = sinceTree.Count > 0 ? from - 1 : from;
        TextSpan range = TextSpan.FromBounds(Math.Clamp(from, 0, root.FullSpan.End), Math.Clamp(to, 0, root.FullSpan.End));
        List<SyntaxSpan> spans = CSharpClassifier.Classify(root, range, braceLevels);
        Interlocked.Add(ref classified, range.Length);
        foreach ((_, IReadOnlyList<TextEdit> batch) in sinceTree)
        {
            CarriedSpans.Forward(spans, batch);
        }
        return spans;
    }

    /// <summary>The first and last line of a range of whole lines of the text as it stands (as a frame asks for its runs of
    /// lines), null for any other: part of a line (a wrapped row, a long line's window, a place) is classified as asked.</summary>
    private (int First, int Last)? WholeLines(TextSnapshot snapshot, int start, int length)
    {
        if (!ReferenceEquals(snapshot, text.Snapshot) || length <= 0 || start + length > snapshot.Length)
        {
            return null;
        }
        LineSpan first = snapshot.GetLine(snapshot.GetLineFromOffset(start));
        LineSpan last = snapshot.GetLine(snapshot.GetLineFromOffset(start + length - 1));
        return first.Start == start && last.EndIncludingBreak == start + length ? (first.Line, last.Line) : null;
    }

    /// <summary>The colours of whole lines, each line's as kept (<see cref="lines"/>) or, for a run of lines with none kept,
    /// classified at once and kept line by line.</summary>
    private SyntaxSpan[] ByLine(TextSnapshot snapshot, int first, int last)
    {
        if (linesVersion != version)
        {
            linesWhole &= lines.Count == 0;
            lines.Clear();
            linesVersion = version;
        }
        else if (lines.Count > MostLines)
        {
            LetGoAwayFrom(snapshot, first, last);
        }
        int count = 0;
        for (int line = first; line <= last;)
        {
            if (Kept(snapshot.GetLine(line)) is { } kept)
            {
                count += kept.Length;
                line++;
                continue;
            }
            int run = line;
            while (line <= last && Kept(snapshot.GetLine(line)) is null)
            {
                line++;
            }
            LineSpan top = snapshot.GetLine(run);
            LineSpan bottom = snapshot.GetLine(line - 1);
            List<SyntaxSpan> found = Classified(top.Start, bottom.EndIncludingBreak - top.Start);
            for (int each = run; each < line; each++)
            {
                LineSpan of = snapshot.GetLine(each);
                SyntaxSpan[] pieces = Pieces(found, of.Start, of.EndIncludingBreak);
                lines[of.Start] = (of.EndIncludingBreak - of.Start, pieces);
                count += pieces.Length;
            }
        }
        if (count == 0)
        {
            return [];
        }
        // Every line is kept by now, so the colours are copied once, into an array of their number.
        SyntaxSpan[] spans = new SyntaxSpan[count];
        int at = 0;
        for (int line = first; line <= last; line++)
        {
            LineSpan of = snapshot.GetLine(line);
            foreach (SyntaxSpan piece in Kept(of)!)
            {
                spans[at++] = piece with { Start = piece.Start + of.Start };
            }
        }
        return spans;
    }

    /// <summary>Lets go of the lines kept further from those asked for than their own number of lines: the lines asked for
    /// stay, and as many either side.</summary>
    private void LetGoAwayFrom(TextSnapshot snapshot, int first, int last)
    {
        int margin = last - first + 1;
        int from = snapshot.GetLineStart(Math.Max(0, first - margin));
        int to = snapshot.GetLine(Math.Min(snapshot.LineCount - 1, last + margin)).EndIncludingBreak;
        foreach (int start in lines.Keys)
        {
            if (start < from || start >= to)
            {
                lines.Remove(start);
                linesWhole = false;
            }
        }
    }

    /// <summary>A line's colours as kept for the text as it stands, relative to its start; null when none are kept.</summary>
    private SyntaxSpan[]? Kept(LineSpan line) =>
        lines.TryGetValue(line.Start, out (int Length, SyntaxSpan[] Spans) kept) && kept.Length == line.EndIncludingBreak - line.Start ? kept.Spans : null;

    /// <summary>The parts of colours that fall on a line, relative to its start: a comment over several lines is a piece on
    /// each.</summary>
    private static SyntaxSpan[] Pieces(List<SyntaxSpan> spans, int start, int end)
    {
        List<SyntaxSpan>? pieces = null;
        foreach (SyntaxSpan span in spans)
        {
            int from = Math.Max(span.Start, start);
            int to = Math.Min(span.Start + span.Length, end);
            if (to > from)
            {
                (pieces ??= []).Add(new SyntaxSpan(from - start, to - from, span.Kind));
            }
        }
        return pieces is null ? [] : [.. pieces];
    }

    /// <summary>The lines' colours carried through an edit while the tree they were read from stands, which would read them
    /// the same: those of the lines it did not reach kept, moved with the text after it, so a key classifies again only the
    /// lines it changed rather than every line on screen (each key while a solution loads, the parse falling behind).</summary>
    private void CarryLines(IReadOnlyList<TextEdit> edits)
    {
        if (linesVersion != version || lines.Count == 0 || edits.Count == 0)
        {
            linesWhole &= lines.Count == 0;
            lines.Clear();
            linesVersion = version + 1;
            return;
        }
        Carry(lines, spareLines, edits);
        (lines, spareLines) = (spareLines, lines);
        linesVersion = version + 1;
    }

    /// <summary>Lines' colours carried through an edit into another set, those it reaches left out.</summary>
    private static void Carry(Dictionary<int, (int Length, SyntaxSpan[] Spans)> from, Dictionary<int, (int Length, SyntaxSpan[] Spans)> into, IReadOnlyList<TextEdit> edits)
    {
        (int first, int last, int shift) = TextEdit.Reach(edits);
        into.Clear();
        foreach ((int start, (int Length, SyntaxSpan[] Spans) kept) in from)
        {
            if (start + kept.Length < first)
            {
                into[start] = kept;
            }
            else if (start > last)
            {
                into[start + shift] = kept;
            }
        }
    }

    /// <summary>The colours of the lines asked of the text before a parse, read from the parse on its worker, by where each
    /// line starts in the parsed text, as <see cref="lines"/> keeps them: what its landing hands the screen's next frame,
    /// which then classifies nothing again. A worker's.</summary>
    private static Dictionary<int, (int Length, SyntaxSpan[] Spans)> Read(SyntaxNode root, TextSnapshot text, (int First, int Last)[] warm, int levels)
    {
        Dictionary<int, (int Length, SyntaxSpan[] Spans)> read = [];
        int lineCount = text.LineCount;
        foreach ((int firstAsked, int lastAsked) in warm)
        {
            int first = Math.Min(firstAsked, lineCount - 1);
            int last = Math.Min(lastAsked, lineCount - 1);
            if (read.Count > MostRead || (read.ContainsKey(text.GetLineStart(first)) && read.ContainsKey(text.GetLineStart(last))))
            {
                continue;
            }
            LineSpan top = text.GetLine(first);
            LineSpan bottom = text.GetLine(last);
            List<SyntaxSpan> found = CSharpClassifier.Classify(root, TextSpan.FromBounds(top.Start, Math.Min(bottom.EndIncludingBreak, root.FullSpan.End)), levels);
            for (int line = first; line <= last; line++)
            {
                LineSpan of = text.GetLine(line);
                read[of.Start] = (of.EndIncludingBreak - of.Start, Pieces(found, of.Start, of.EndIncludingBreak));
            }
        }
        return read;
    }

    /// <summary>How many lines' colours are kept for the text as it stands: a few screens' around those last asked for.</summary>
    public int LinesKept => linesVersion == version ? lines.Count : 0;

    /// <summary>How many characters the editor's asks have had classified from the tree on the UI thread: what drawing the
    /// lines on screen costs a key.</summary>
    public long CharactersClassified => Interlocked.Read(ref classified);

    /// <summary>A bracket and its pair (<see cref="BracePairs"/>), read from <see cref="Current"/> once the first parse has
    /// landed, so a frame never waits for one. Near or <paramref name="far"/>, the pair is read from the bracket's own node,
    /// never from the lines between them.</summary>
    public BracePair? PairAt(TextSnapshot snapshot, int offset, bool far = false) =>
        tree is not null && ReferenceEquals(snapshot, document.Snapshot) ? BracePairs.At(Current.Root, offset) : null;

    /// <summary>How many brackets are open before an offset, read from the newest parse as the brackets' colours are: the
    /// offset carried back through the edits made since to the text it read.</summary>
    public int? DepthAt(TextSnapshot snapshot, int offset)
    {
        if (tree is null || !ReferenceEquals(snapshot, text.Snapshot))
        {
            return null;
        }
        (int from, _) = CarriedSpans.Back(sinceTree, static b => b.Edits, offset, offset);
        return CSharpClassifier.DepthAt(tree.GetRoot(), from);
    }

    /// <summary>Whether a line's first token is in a member's own words, before its body, accessors or value, read from the
    /// newest parse as <see cref="DepthAt"/> is; a type, a namespace and a statement (a local function's too) are none.</summary>
    public bool? BeginsMember(TextSnapshot snapshot, int line)
    {
        if (tree is null || !ReferenceEquals(snapshot, text.Snapshot))
        {
            return null;
        }
        int start = TextNavigation.IndentEnd(snapshot, snapshot.GetLine(line));
        (int from, _) = CarriedSpans.Back(sinceTree, static b => b.Edits, start, start);
        SyntaxNode root = tree.GetRoot();
        for (SyntaxNode? node = root.FindToken(Math.Clamp(from, 0, root.FullSpan.End)).Parent; node is not null; node = node.Parent)
        {
            switch (node)
            {
                case StatementSyntax or AccessorListSyntax or ArrowExpressionClauseSyntax or EqualsValueClauseSyntax:
                case BaseTypeDeclarationSyntax or BaseNamespaceDeclarationSyntax or DelegateDeclarationSyntax or EnumMemberDeclarationSyntax or GlobalStatementSyntax:
                    return false;
                case MemberDeclarationSyntax:
                    return true;
            }
        }
        return false;
    }

    public bool ClosesWhole(TextSnapshot snapshot, int offset) =>
        tree is not null && ReferenceEquals(snapshot, document.Snapshot) && BracePairs.ClosesWhole(Current.Root, offset);

    public void Dispose()
    {
        disposed = true;
        document.Changed -= OnChanged;
        AnswerWaiting(null);
        // What a parse under way finds lands nowhere now, so nothing waits for it.
        parseHold?.Dispose();
    }

    private void OnChanged(object? sender, DocumentChangedEventArgs e)
    {
        AnswerWaiting(null);
        text = text.With(e.After, e.Edits);
        CarryLines(e.Edits);
        version++;
        if (sinceTree.Count == 0 || sinceTree[^1].Version == parsingVersion || !CarriedSpans.Join(sinceTree, version, e.Edits))
        {
            sinceTree.Add((version, e.Edits));
        }
        Parse();
    }

    private void Parse()
    {
        if (parsing || disposed)
        {
            return;
        }
        parsing = true;
        FollowBraceLevels();
        int levels = braceLevels;
        SnapshotText parsedText = text;
        CSharpParseOptions parsedWith = options;
        // A tree of other symbols reads its directives otherwise, so the text is parsed whole.
        SyntaxTree? previous = ReferenceEquals(tree?.Options, parsedWith) ? tree : null;
        FoldRegions? previousFolds = previous is null ? null : treeFolds;
        int parsedVersion = version;
        parsingVersion = parsedVersion;
        (int First, int Last)[] warm = [.. asked];
        Task? held = HeldParses;
        SynchronizationContext? landing = SynchronizationContext.Current;
        // Held from here, the parse's own start holding nothing, until what it parsed lands on the UI thread that asked.
        IDisposable hold = parseHold = BackgroundWork.Scope();
        Task<(SyntaxTree Tree, FoldRegions Folds, Dictionary<int, (int Length, SyntaxSpan[] Spans)> Lines)> parse = BackgroundWork.Unheld(async () =>
        {
            if (held is not null)
            {
                await held.Ended();
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() + DeepText.ReadBytes;
            SyntaxTree parsed = previous is null ? CSharpParsing.Parse(parsedText, parsedWith) : CSharpParsing.Changed(previous, parsedText);
            // The screen's lines classified here build the tree's nodes off the UI thread, which classifies them no more.
            Dictionary<int, (int Length, SyntaxSpan[] Spans)> read = Read(parsed.GetRoot(), parsedText.Snapshot, warm, levels);
            FoldRegions folds = FoldRegions.Of(new ParsedText(parsed, parsedText.Snapshot), previousFolds);
            Interlocked.Add(ref parseBytes, GC.GetAllocatedBytesForCurrentThread() + DeepText.ReadBytes - allocated);
            Interlocked.Increment(ref parses);
            return (Tree: parsed, Folds: folds, Lines: read);
        });
        running = parse;
        UnawaitedWork.Observe(parse.ContinueWith(done => OnUi(landing, () =>
        {
            try
            {
                parsing = false;
                parsingVersion = -1;
                if (done.IsCompletedSuccessfully && !disposed)
                {
                    tree = done.Result.Tree;
                    treeText = parsedText.Snapshot;
                    treeFolds = done.Result.Folds;
                    parsedText.ForgetHistory();
                    sinceTree.RemoveAll(batch => batch.Version <= parsedVersion);
                    cached.Clear();
                    if (current is not null && !ReferenceEquals(current.Tree.Options, parsedWith))
                    {
                        current = null;
                    }
                    if (levels == braceLevels)
                    {
                        KeptColours = TakeLines(done.Result.Lines);
                    }
                    else
                    {
                        // Lines read with brace levels since changed are classified again as they are asked.
                        ChangedWithin = null;
                        KeptColours = false;
                    }
                    Changed?.Invoke(this, EventArgs.Empty);
                    ChangedWithin = null;
                    if (parsedVersion == version)
                    {
                        Folds = done.Result.Folds.All;
                        FoldsChanged?.Invoke(this, EventArgs.Empty);
                        AnswerWaiting(Current);
                        Parsed?.Invoke(this, Current);
                    }
                }
                else if (parsedVersion == version)
                {
                    AnswerWaiting(null);
                }
                if (parsedVersion != version || !ReferenceEquals(parsedWith, options))
                {
                    Parse();
                }
            }
            finally
            {
                hold.Dispose();
            }
        }), TaskScheduler.Default));
    }

    /// <summary>The lines the landing parse classified on its worker, as the lines kept for the text as it stands: carried
    /// through the edits made since it was asked for, which <see cref="sinceTree"/> holds once the parse has landed.</summary>
    private bool TakeLines(Dictionary<int, (int Length, SyntaxSpan[] Spans)> read)
    {
        foreach ((_, IReadOnlyList<TextEdit> edits) in sinceTree)
        {
            if (read.Count == 0 || edits.Count == 0)
            {
                break;
            }
            Carry(read, spareLines, edits);
            (read, spareLines) = (spareLines, read);
        }
        bool whole = linesWhole && linesVersion == version;
        ChangedWithin = whole ? Differing(read, lines) : null;
        bool kept = whole && ChangedWithin is null;
        spareLines = lines;
        lines = read;
        linesVersion = version;
        linesWhole = true;
        return kept;
    }

    /// <summary>Where lines' colours read anew differ from those given before: from the first line given that reads
    /// otherwise to the last; null where every line given reads as it was.</summary>
    private static TextRange? Differing(Dictionary<int, (int Length, SyntaxSpan[] Spans)> read, Dictionary<int, (int Length, SyntaxSpan[] Spans)> given)
    {
        int from = int.MaxValue;
        int to = -1;
        foreach ((int start, (int Length, SyntaxSpan[] Spans) line) in given)
        {
            if (!read.TryGetValue(start, out (int Length, SyntaxSpan[] Spans) now) || now.Length != line.Length || !now.Spans.AsSpan().SequenceEqual(line.Spans))
            {
                from = Math.Min(from, start);
                to = Math.Max(to, start + line.Length);
            }
        }
        return to < 0 ? null : TextRange.FromBounds(from, to);
    }

    /// <summary>While <see cref="Changed"/> is raised, the lines given before whose colours the landing parse read
    /// otherwise; null where it does not know them all.</summary>
    public TextRange? ChangedWithin { get; private set; }

    /// <summary>Whether the parse that last landed gave every line it had given colours to the colours it had: the lines
    /// drawn with them stand.</summary>
    public bool KeptColours { get; private set; }

    /// <summary>The newest tree carried to the text as it stands. Asked before the first parse has landed, that parse is
    /// waited for rather than made twice.</summary>
    private SyntaxTree Carried()
    {
        SyntaxTree? basis = tree;
        if (basis is null && running is { } first)
        {
            firstParseWaits += first.IsCompleted ? 0 : 1;
            // Synchronous as Current's getter is: the parse runs to its end on the pool, never on the thread held here.
            Blocking.Until(first);
            basis = first.IsCompletedSuccessfully ? first.Result.Tree : null;
        }
        return basis is null ? CSharpParsing.Parse(text, options) : CSharpParsing.Changed(basis, text);
    }

    /// <summary>Runs work where a parse was asked for: on the UI thread that asked, else at once.</summary>
    private static void OnUi(SynchronizationContext? landing, Action action)
    {
        if (landing is null)
        {
            action();
        }
        else
        {
            landing.Post(_ => action(), null);
        }
    }

}
