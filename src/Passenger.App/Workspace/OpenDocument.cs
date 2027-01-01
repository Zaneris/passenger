using System.Diagnostics;
using System.Text;
using Avalonia;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.Testing;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages;
using Passenger.Languages.CSharp;
using Passenger.Languages.Markup;
using Passenger.Languages.TextMate;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>A file open in a tab: its text and storage, or a read-only asset, with the view left so switching tabs
/// returns to the same carets and scroll. An asset is shared by the file's tabs and released with its last view or hold.</summary>
public sealed class OpenDocument : Observable
{
    private IHighlighter? parser;
    private IHighlighter? highlighter;
    private IReadOnlyList<string> projectContexts = [];
    private string? projectContext;
    private IReadOnlyList<LineMark> lineMarks = [];
    private IReadOnlyList<LineAnnotation> lineAnnotations = [];
    private IReadOnlyList<LineAnnotation> complexityAnnotations = [];
    private IReadOnlyList<LineAnnotation> liveValues = [];
    private IReadOnlyList<LineAnnotation> pinnedValues = [];

    /// <summary>The line of each of <see cref="lineAnnotations"/>, <see cref="liveValues"/> and <see cref="pinnedValues"/>,
    /// carried by the text.</summary>
    private AnchoredLine[] annotationLines = [];
    private AnchoredLine[] liveLines = [];
    private AnchoredLine[] pinnedLines = [];
    private IReadOnlyList<SceneMark> sceneMarks = [];

    /// <summary>The line of each of <see cref="sceneMarks"/>, carried by the text.</summary>
    private AnchoredLine[] sceneLines = [];
    private IReadOnlyList<TestMark> testMarks = [];
    private IReadOnlyList<ChangeMark> changeMarks = [];
    private Vcs.BlameLabels gutterAnnotations = Vcs.BlameLabels.None;
    private IReadOnlyList<int> bookmarks = [];
    private IFoldFinder? finder;
    private bool softWrap;
    private bool showWhitespaces;

    /// <summary>The indentation the file's own lines show, found when its text came from disk; null when they do not tell.</summary>
    private IndentOptions? detected;

    /// <summary>A CR file: each break, held as '\n', is written as '\r'.</summary>
    private bool crBreaks;

    /// <summary>The person chose the line separator, which a save keeps over the .editorconfig's <c>end_of_line</c>.</summary>
    private bool separatorChosen;

    /// <summary>The person chose the encoding, which a save keeps over the .editorconfig's <c>charset</c> and a read from
    /// disk tries first.</summary>
    private bool encodingChosen;

    /// <summary>The image or font owned by this document, null for text: a stand-in (<see cref="AssetPreview.IsPending"/>)
    /// until its first decode lands, then the decoded one, replaced only after a successful reload.</summary>
    public AssetPreview? Asset
    {
        get => asset;
        private set
        {
            asset = value;
            FollowReadOnly();
        }
    }

    private AssetPreview? asset;

    /// <summary>The asset's decode under way off the UI thread, until what it came to has landed.</summary>
    private Task? decoding;

    /// <summary>A reload asked for while a decode was under way: one more follows it rather than running beside it.</summary>
    private bool decodeAgain;

    /// <summary>Closed, so a decode that lands after lets go of what it decoded.</summary>
    private bool closed;

    /// <summary>Why the asset's first decode failed, said once: its tabs close, as a file that could not be opened.</summary>
    public event EventHandler<Words>? PreviewFailed;

    /// <summary>Why the asset's first decode failed, once it has; null while it shows or loads, and for text.</summary>
    public Words? PreviewFailure { get; private set; }

    /// <summary>Whether the asset is being decoded off the UI thread: its first time (the tab says it is loading) or again.</summary>
    public bool IsDecoding => decoding is { IsCompleted: false };

    /// <summary>Waits until no decode of the asset is under way, a reload's that followed another's too.</summary>
    public async Task DecodedAsync()
    {
        while (decoding is { IsCompleted: false } under)
        {
            await under;
        }
    }

    /// <summary>Opens a supported image or font as a read-only asset with an empty text placeholder, otherwise as text.
    /// An asset's tab shows it loading until its decode lands off the UI thread; one missing, empty or oversized, or whose
    /// decode failed before this returns, is refused at once. Other binary content opens as its bytes' text, read-only and
    /// never written (<see cref="FileText.Bytes"/>), or, unless <paramref name="asBytes"/> (for what would edit it), is
    /// refused with an <see cref="IOException"/>, as is one past <see cref="LargestText"/>. C# is parsed with its project's symbols.</summary>
    public static OpenDocument Load(string path, bool asBytes = true, CSharpParseOptions? options = null)
    {
        if (AssetPreview.KindOf(path) is { } kind)
        {
            OpenDocument asset = new(path, new FileText(string.Empty, new UTF8Encoding(false), false))
            {
                Asset = AssetPreview.Pending(path),
                Language = kind == AssetKind.Font ? Language.Font : Language.Image,
            };
            asset.Decode();
            // The thread pool may end the decode before its await, which then said PreviewFailed with nobody yet listening.
            if (asset.PreviewFailure is { } failure)
            {
                asset.Close();
                throw new FileRefusedException(failure);
            }
            return asset;
        }
        // A workbook's tab holds no text, since its table is read from the file itself.
        if (Tables.Workbook.IsWorkbook(path))
        {
            return new OpenDocument(path, new FileText(string.Empty, new UTF8Encoding(false), false));
        }
        return Of(Read(path, asBytes), options);
    }

    /// <summary>What a text taken from the disk was made over (<see cref="TookDisk"/>): the next step of undo by then, the text and where
    /// its undo stood (<see cref="TextDocument.UndoPlace"/>).</summary>
    public readonly record struct DiskTaken(object? Step, TextSnapshot Text, long Place);

    /// <summary>A text file's content as read from the disk, and when.</summary>
    public readonly record struct FileRead(string Path, FileText Text, DiskStamp Stamp)
    {
        /// <summary>What the .editorconfig files over it ask, where they were read with it; null to read them as it opens.</summary>
        public EditorConfig? Conventions { get; init; }
    }

    /// <summary>Whether a file opens as its text, which can be read ahead (<see cref="Read"/>), rather than as a picture, a
    /// font or a workbook.</summary>
    public static bool OpensAsText(string path) => AssetPreview.KindOf(path) is null && !Tables.Workbook.IsWorkbook(path);

    /// <summary>Reads a file as <see cref="Load"/> does one shown as text, on any thread, for <see cref="Of"/> to open.</summary>
    public static FileRead Read(string path, bool asBytes = true)
    {
        string name = System.IO.Path.GetFileName(path);
        DiskStamp stamp = DiskStamp.Of(new FileInfo(path));
        long length = stamp.Length;
        if (length > LargestText)
        {
            throw new FileRefusedException(WorkspaceWords.TooLargeToOpen(name, Sizes.Words(length), Sizes.Words(LargestText)));
        }
        FileText file = FileText.Load(path) ?? (asBytes ? FileText.Bytes(path) : throw new FileRefusedException(WorkspaceWords.LooksBinary(name)));
        return new(path, file, stamp);
    }

    /// <summary>A file read already, open.</summary>
    public static OpenDocument Of(FileRead read, CSharpParseOptions? options = null)
    {
        OpenDocument document = new(read.Path, read.Text, read.Text.IsBinary ? Language.PlainText : Language.ForPath(read.Path), options, read.Conventions);
        document.ReadAt(read.Stamp);
        return document;
    }

    /// <summary>A diff's tab (<see cref="Vcs.DiffTab"/>): named by the file its right side is of, as plain text with no
    /// text of its own, which its groups show as the diff in the editor's place.</summary>
    public static OpenDocument OfDiff(Vcs.DiffTab diff)
    {
        OpenDocument tab = new(diff.Shown.Path, new FileText(string.Empty, new UTF8Encoding(false), false), Language.PlainText, null) { Diff = diff };
        tab.FollowReadOnly();
        return tab;
    }

    /// <summary>The diff this tab shows in the editor's place, for a diff's tab (<see cref="OfDiff"/>); null for a file's.</summary>
    public Vcs.DiffTab? Diff { get; private init; }

    /// <summary>A tool window's tab among the editors (<see cref="Editors.ToolTab"/>): named by the window's id, as plain
    /// text with no text of its own, which its group shows as the window in the editor's place.</summary>
    public static OpenDocument OfTool(Editors.ToolTab tool) =>
        new(tool.Window.Id, new FileText(string.Empty, new UTF8Encoding(false), false), Language.PlainText, null) { Tool = tool };

    /// <summary>The tool window this tab shows in the editor's place, for a tool window's tab (<see cref="OfTool"/>); null
    /// for a file's.</summary>
    public Editors.ToolTab? Tool { get; private init; }

    /// <summary>What DB Deck shows in this tab of no file (<see cref="OfDatabase"/>); null for a file's.</summary>
    public Database.IDatabaseTab? DatabaseTab { get; private init; }

    /// <summary>The table whose rows this tab shows, where it shows one's.</summary>
    public Database.DatabaseTableTab? DatabaseTable => DatabaseTab as Database.DatabaseTableTab;

    /// <summary>A database tab's document (<paramref name="kind"/>: table, diagram), of no file: at a path of its own in its
    /// connection's folder that none holds.</summary>
    public static OpenDocument OfDatabase(Database.IDatabaseTab tab, string folder, string kind)
    {
        string path = System.IO.Path.Combine(folder, $".passenger-{kind}-{Guid.NewGuid():N}");
        OpenDocument document = new(path, new FileText(string.Empty, new UTF8Encoding(false), false), Language.PlainText, null) { DatabaseTab = tab };
        document.FollowReadOnly();
        return document;
    }

    /// <summary>Whether its tab is of no file (a diff's, a tool window's, DB Deck's table or diagram): its path names no file
    /// of its own to read, write or name as the one shown (a diff's is the file its right side is of, a tool window's its id,
    /// DB Deck's made up), so whatever asks for the file shown passes it over (<see cref="Editors.EditorArea.ActiveFile"/>).</summary>
    public bool OfNoFile => Diff is not null || Tool is not null || DatabaseTab is not null;

    /// <summary>Its title or its tab's mark changed: a table's connection renamed or marked, a console's connection marked, a
    /// tool window's title.</summary>
    internal void TitleChanged()
    {
        Raise(nameof(Title));
        Raise(nameof(Name));
    }

    /// <summary>Whether its tab holds changes not yet written anywhere but in it: a table's not yet submitted.</summary>
    public bool HasPending => DatabaseTable is { Edits.IsEmpty: false };

    internal void PendingChanged() => Raise(nameof(HasPending));

    /// <summary>What Save saves with this tab shown: the file, or the open file a diff's tab edits (itself where it edits none).</summary>
    public OpenDocument Saves => Diff?.Shown.File ?? this;

    /// <summary>The diff its tab shows was asked for again, or another file's taken in its place, for its groups to show
    /// what it is now and its tab to name the file it is of.</summary>
    internal void DiffChanged()
    {
        if (Diff is { } diff && Path != diff.Shown.Path)
        {
            Path = diff.Shown.Path;
            Raise(nameof(Path));
            Raise(nameof(Name));
        }
        Raise(nameof(Diff));
    }

    /// <summary>Whether its diff's tab follows the file chosen in the Commit window (<see cref="Vcs.DiffTab.Follows"/>).</summary>
    public bool Follows => Diff?.Follows == true;

    /// <summary>Its diff's tab was kept, for the tab to be drawn as one that follows no more.</summary>
    internal void FollowsChanged() => Raise(nameof(Follows));

    /// <summary>The file's length and last write time as found just before the editor last read all of it, with the version of
    /// the text it then held: while both hold, the editor holds what the disk does (<see cref="TakeDiskTextAsync"/>).</summary>
    private (DiskStamp Stamp, int Version)? readAt;

    private void ReadAt(DiskStamp? stamp) => readAt = stamp is { } found ? (found, Text.Version) : null;

    /// <summary>The largest file opened as text or as its bytes: the editor holds about six and a half times a file's
    /// size, and .NET holds no string past a billion characters.</summary>
    public const long LargestText = 64 * 1024 * 1024;

    /// <summary>Decodes the asset off the UI thread, the one shown (the stand-in at first) kept until the new one lands;
    /// while one decode is under way, one more follows it, so a file written in several steps is read once more, never
    /// twice at once.</summary>
    private void Decode()
    {
        if (IsDecoding)
        {
            decodeAgain = true;
            return;
        }
        decoding = DecodeAsync();
    }

    /// <summary>One decode and what it came to: the new asset in place of the one shown, or why not, said in the banner
    /// over a picture already shown, or as <see cref="PreviewFailed"/> over the stand-in.</summary>
    private async Task DecodeAsync()
    {
        string path = Path;
        AssetPreview? decoded = null;
        Words? failed = null;
        try
        {
            decoded = await BackgroundWork.Run(() => AssetPreview.Load(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            failed = RefusedException.Of(error);
        }
        catch (Exception error)
        {
            // A fault of the IDE's rather than the file's: reported, and the tab never left loading for good.
            IdeErrors.Report(error);
            failed = WorkspaceWords.PassengerFailed(error.GetType().Name, RefusedException.Of(error));
        }
        // Moved meanwhile, it is read again where it is now.
        if (closed || decodeAgain || path != Path)
        {
            decoded?.Dispose();
            if (!closed)
            {
                decodeAgain = false;
                decoding = DecodeAsync();
            }
            return;
        }
        AssetPreview shown = Asset!;
        if (decoded is not null)
        {
            Asset = decoded;
            Raise(nameof(Asset));
            shown.Dispose();
            Notice = null;
        }
        else if (!shown.IsPending)
        {
            Notice = WorkspaceWords.PreviewReloadFailed(failed ?? Words.Verbatim(string.Empty));
        }
        else
        {
            PreviewFailure = failed;
            PreviewFailed?.Invoke(this, failed!);
        }
    }

    /// <summary>Opens text with the encoding and line endings read from disk, and the conventions its path supplies.</summary>
    /// <param name="options">A C# file's preprocessor symbols (<see cref="CSharpParsing"/>), a Debug build's when not given.</param>
    public OpenDocument(string path, FileText file, CSharpParseOptions? options = null)
        : this(path, file, file.IsBinary ? Language.PlainText : Language.ForPath(path), options)
    {
    }

    /// <summary>The version the next file opened begins at, above every one a closed file reached: a language server that
    /// keeps a file's last version (FsAutoComplete) says nothing of what it finds in a lower one, so a file opened again
    /// would stand unmarked. On the UI thread.</summary>
    private static int nextVersion;

    private OpenDocument(string path, FileText file, Language language, CSharpParseOptions? options, EditorConfig? conventions = null)
    {
        Path = path;
        Text = new TextDocument(file.Text, nextVersion);
        Text.HoldToThread();
        Decorations = new DocumentDecorations(Text);
        Decorations.Changed += (_, kind) =>
        {
            if (kind == DecorationKind.Folds && ownFolds.Count > 0 && FoldRegions.Any(r => r is { Kind: FoldKind.Own, Folded: false }))
            {
                FoldRegions = WithOwn(FoldRegions);
            }
        };
        Encoding = file.Encoding;
        HasBom = file.HasBom;
        EncodingName = file.EncodingName;
        crBreaks = file.CrBreaks;
        IsBinary = file.IsBinary;
        Language = language;
        detected = Language.Detect(file.Text);
        Conventions = conventions ?? EditorConfig.For(path);
        Indentation = Choose();
        FollowLineEnding(file.Text.Contains('\n', StringComparison.Ordinal));
        parser = Parser(options);
        highlighter = parser;
        finder = Finder();
        Text.Changed += (_, change) =>
        {
            // Ahead of what moves with the change (the caret, then the breadcrumbs), which found afresh would read the file.
            ServerLines.After(change);
            Selections = TextEditing.MapThrough(Selections, change.Edits).Clamp(change.After.Length);
            if (lineAnnotations.Count > 0 && Set(ref lineAnnotations, Carried(lineAnnotations, annotationLines, static (a, line) => a with { Line = line }), nameof(LineAnnotations)))
            {
                Decorations.SetLineAnnotations(ShownAnnotations);
            }
            if (liveValues.Count > 0 && Set(ref liveValues, Carried(liveValues, liveLines, static (a, line) => a with { Line = line }), nameof(LiveValues)))
            {
                Decorations.SetLineAnnotations(ShownAnnotations);
            }
            if (pinnedValues.Count > 0 && Set(ref pinnedValues, Carried(pinnedValues, pinnedLines, static (a, line) => a with { Line = line }), nameof(PinnedValues)))
            {
                Decorations.SetLineAnnotations(ShownAnnotations);
            }
            if (sceneMarks.Count > 0 && Carried(sceneMarks, sceneLines, static (m, line) => m with { Line = line }) is var carried && !ReferenceEquals(carried, sceneMarks))
            {
                Set(ref sceneMarks, carried, nameof(SceneMarks));
            }
            FollowHeld(change.Edits);
            if (Markers.Count > 0)
            {
                // Moved with the text, so what lists them follows.
                Raise(nameof(Markers));
            }
            Raise(nameof(IsModified));
        };
        FollowReadOnly();
    }

    private Words? encodingWarning;

    /// <summary>What the editor's banner says once the text holds a character the file's encoding cannot (windows-1252
    /// has no '→'): that the next save writes the file as UTF-8, said before that save changes every other non-ASCII
    /// byte of it. Null while the encoding holds the whole text.</summary>
    public Words? EncodingWarning
    {
        get => encodingWarning;
        private set => Set(ref encodingWarning, value);
    }

    /// <summary>Follows whether the encoding holds the text: only what an edit put in while it does, the whole text while
    /// it does not (so taking the character out again takes the warning away) or when <paramref name="edits"/> is null.</summary>
    private void FollowHeld(IReadOnlyList<TextEdit>? edits)
    {
        if (Encoding is UTF8Encoding or UnicodeEncoding or UTF32Encoding)
        {
            EncodingWarning = null;
            return;
        }
        string? unheld = null;
        if (encodingWarning is null && edits is not null)
        {
            foreach (TextEdit edit in edits)
            {
                if (edit.Text.Length > 0 && FileText.Unheld(Encoding, edit.Text) is { } first)
                {
                    unheld = first;
                    break;
                }
            }
        }
        else
        {
            unheld = FileText.Unheld(Encoding, Text.Snapshot.ToString());
        }
        EncodingWarning = unheld is null ? null : WorkspaceWords.EncodingCannotHold(EncodingName, unheld, Name);
    }

    /// <summary>Raised after a save, once the file holds what it wrote, so the language server hears of it.</summary>
    public event EventHandler? Saved;

    /// <summary>The last save still on its way to the disk, Windows having refused it at first while another program held
    /// the file (<see cref="FileText.Landed(string)"/>): ends once it lands (true), or once its text is taken for unsaved
    /// again. Null, or ended, when every save has landed.</summary>
    public Task<bool>? Landing { get; private set; }

    /// <summary>Where the text was saved before the saves still landing, which the text is taken as saved at again when
    /// the last of them never lands.</summary>
    private SaveMark landingFrom;

    /// <summary>A parse of the C# text as it stands landed (<see cref="CSharpHighlighter.Parsed"/>), for work on its
    /// syntax off the UI thread.</summary>
    public event EventHandler<ParsedText>? Parsed;

    /// <summary>The file's C# syntax, parsed as it is typed, which everything else reading it shares rather than parse
    /// the file again; null for a file that is not C#.</summary>
    public CSharpHighlighter? Syntax => parser as CSharpHighlighter;

    /// <summary>The grammar colouring the file, for a language with one.</summary>
    public Languages.TextMate.TextMateHighlighter? Grammar => parser as Languages.TextMate.TextMateHighlighter;

    /// <summary>Raised when a save wrote the file as UTF-8 because its own encoding could not hold the text, with what
    /// the status bar says of it.</summary>
    public event EventHandler<Words>? Converted;

    /// <summary>Raised when an undo or redo of a line separator or encoding change could not write the file, or a save never
    /// landed (<see cref="Landing"/>), with what the status bar says; the file is left modified, for the next save to try
    /// again.</summary>
    public event EventHandler<Words>? WriteFailed;

    /// <summary>Colours from the in-process parser, replaced by the language server's layered over it
    /// once that is running; null for a language with neither.</summary>
    public IHighlighter? Highlighter
    {
        get => highlighter;
        set => Set(ref highlighter, value);
    }

    /// <summary>What every editor showing the file draws on its text: its markers, hints, folds, annotations, change bars
    /// and bookmarks, which the properties here set.</summary>
    public DocumentDecorations Decorations { get; }

    /// <summary>The language service's markers (diagnostics), in this text's offsets: set when a service reports, and
    /// carried with the text between reports (<see cref="DocumentDecorations.Markers"/>). A report of the markers the text
    /// carries already, marker for marker, changes nothing, so nothing that lists them lists them again.</summary>
    public IReadOnlyList<Marker> Markers
    {
        get => Decorations.Markers;
        set
        {
            if (!Lists.Same(Decorations.Markers, value))
            {
                Decorations.SetMarkers(value);
                Raise();
            }
        }
    }

    private int checks;

    /// <summary>The checks held under way, and those whose answer for the text never came (<see cref="CheckHold.Lapse"/>).</summary>
    private readonly List<CheckHold> holds = [];

    /// <summary>Whether the file's own checks of the text as it stands are under way, or waiting for typing to pause, for
    /// their server to start or for its answer (XAML's, an MSBuild file's, a web language server's, ESLint's), which an
    /// agent's diagnostics waits out rather than all of the IDE's work.</summary>
    public bool IsChecking => checks > 0;

    /// <summary>Who has yet to answer for the text as it stands, each named once: the checks under way, and those that gave
    /// up waiting for their answer.</summary>
    public IReadOnlyList<string> Unanswered => [.. holds.Select(h => h.By).Distinct(StringComparer.Ordinal)];

    /// <summary>The file's own checks are all done again (<see cref="IsChecking"/> false), on the UI thread: what an agent's
    /// diagnostics waits on.</summary>
    public event EventHandler? Checked;

    /// <summary>Holds <see cref="IsChecking"/> until the scope ends, on the UI thread, for the check <paramref name="by"/>
    /// names as an agent is told of it (the TypeScript language server, ESLint).</summary>
    public CheckHold Checking(string by)
    {
        UiThread.Check();
        checks++;
        CheckHold hold = new(this, by);
        holds.Add(hold);
        return hold;
    }

    /// <summary>One check of the file held (<see cref="Checking"/>), ended when its answer has come.</summary>
    public sealed class CheckHold(OpenDocument document, string by) : IDisposable
    {
        private bool released;

        public string By { get; } = by;

        /// <summary>Whether its wait for its answer was given up (<see cref="Lapse"/>).</summary>
        public bool Lapsed { get; private set; }

        /// <summary>Gives up waiting for the answer: the file is no longer checking for it, but is said to lack it until the
        /// hold ends.</summary>
        public void Lapse()
        {
            if (!released && !Lapsed)
            {
                Lapsed = true;
                Release();
            }
        }

        public void Dispose()
        {
            if (!released)
            {
                released = true;
                document.holds.Remove(this);
                if (!Lapsed)
                {
                    Release();
                }
            }
        }

        private void Release()
        {
            if (--document.checks == 0)
            {
                document.Checked?.Invoke(document, EventArgs.Empty);
            }
        }
    }

    private Words? notice;

    /// <summary>What the editor's banner says of the file beyond where it comes from: why its language server cannot
    /// run for it (no Node.js); null for nothing.</summary>
    public Words? Notice
    {
        get => notice;
        set => Set(ref notice, value);
    }

    private NoticeAction? noticeAction;

    /// <summary>What the banner offers after its notice or a read-only file's origin, such as Generate Alter Script.</summary>
    public NoticeAction? NoticeAction
    {
        get => noticeAction;
        set => Set(ref noticeAction, value);
    }

    private bool inConflict;

    /// <summary>Whether Git has the file in conflict, as its last status read it: the banner says so, offering its merge.</summary>
    public bool InConflict
    {
        get => inConflict;
        set => Set(ref inConflict, value);
    }

    private History.UnsavedText? leftUnsaved;

    /// <summary>Text typed in the file and never saved, as an earlier Passenger ended first: the banner says so, offering it
    /// back; null for none.</summary>
    public History.UnsavedText? LeftUnsaved
    {
        get => leftUnsaved;
        set => Set(ref leftUnsaved, value);
    }

    /// <summary>The text as it stands, with the text the disk was last known to hold, before a save still landing on a share, for
    /// Local History to keep.</summary>
    public History.UnsavedEdit AsTyped => new(Text.Snapshot, Landing is { IsCompleted: false } && writtenOver is [var held, ..] ? held : Text.Saved, Encoding, HasBom, crBreaks);

    /// <summary>The projects the language server compiles the file in (a target framework of a multi-targeted project
    /// each), by the server's names for them; none while it has not said, or for a file it does not know.</summary>
    public IReadOnlyList<string> ProjectContexts
    {
        get => projectContexts;
        set => Set(ref projectContexts, value);
    }

    /// <summary>The one of <see cref="ProjectContexts"/> the server answers for the file in: its colours, diagnostics and
    /// everything else asked of it.</summary>
    public string? ProjectContext
    {
        get => projectContext;
        set => Set(ref projectContext, value);
    }

    /// <summary>The debugger's marks in the gutter: breakpoints and the execution point.</summary>
    public IReadOnlyList<LineMark> LineMarks
    {
        get => lineMarks;
        set => Set(ref lineMarks, value);
    }

    /// <summary>The ranges drawn faded, as its owner (the debugger's code a stop won't run) sets them; none once the text
    /// changes.</summary>
    public IReadOnlyList<TextRange> Faded
    {
        get => Decorations.Faded;
        set => Decorations.SetFaded(value);
    }

    /// <summary>The tests' run icons beside the test methods and classes it declares.</summary>
    public IReadOnlyList<TestMark> TestMarks
    {
        get => testMarks;
        set => Set(ref testMarks, value);
    }

    /// <summary>How each step of a feature went in the run that last took it (<see cref="Bdd.StepRuns"/>), beside its line,
    /// a failure's words after it.</summary>
    public IReadOnlyList<Testing.StepMark> StepMarks
    {
        get => stepMarks;
        set
        {
            if (Set(ref stepMarks, value))
            {
                Decorations.SetLineAnnotations(ShownAnnotations);
            }
        }
    }

    private IReadOnlyList<Testing.StepMark> stepMarks = [];

    /// <summary>The coverage a run measured, marked on the file's lines and carried with its text; null for none. Marks set
    /// in place of others let the others go.</summary>
    public Testing.CoveredLines? Coverage
    {
        get => coverage;
        set
        {
            Testing.CoveredLines? was = coverage;
            if (Set(ref coverage, value))
            {
                was?.Clear();
            }
        }
    }

    private Testing.CoveredLines? coverage;

    /// <summary>Its lines' shares of the recording open in the profiler window, null while none holds any.</summary>
    public Profiling.TimedLines? Times
    {
        get => times;
        set
        {
            Profiling.TimedLines? was = times;
            if (Set(ref times, value))
            {
                was?.Clear();
            }
        }
    }

    private Profiling.TimedLines? times;

    /// <summary>Which tests run the file's lines and how they last ended, as continuous testing mapped them, marked on its lines
    /// and carried with its text; null while it tests nothing here. Marks set in place of others let the others go.</summary>
    public Testing.ReachedLines? Reach
    {
        get => reach;
        set
        {
            Testing.ReachedLines? was = reach;
            if (Set(ref reach, value))
            {
                was?.Clear();
            }
        }
    }

    private Testing.ReachedLines? reach;

    /// <summary>The run icons beside what a run configuration runs from it: a program's entry point, a launch profile, a
    /// compose file's services, a Dockerfile's image.</summary>
    public IReadOnlyList<RunMark> RunMarks
    {
        get => runMarks;
        set
        {
            gutterRunMarks = null;
            Set(ref runMarks, value);
        }
    }

    private IReadOnlyList<RunMark> runMarks = [];

    /// <summary>The icons beside the web routes it declares, or an .http file's requests, each sending its request; drawn as
    /// the run icons are.</summary>
    public IReadOnlyList<RunMark> RouteMarks
    {
        get => routeMarks;
        set
        {
            gutterRunMarks = null;
            Set(ref routeMarks, value);
        }
    }

    private IReadOnlyList<RunMark> routeMarks = [];
    private IReadOnlyList<RunMark>? gutterRunMarks;

    /// <summary>Every run icon its gutter draws: a run configuration's and a route's, put together once for each of theirs.</summary>
    public IReadOnlyList<RunMark> GutterRunMarks => gutterRunMarks ??= routeMarks.Count == 0 ? runMarks : [.. runMarks, .. routeMarks];

    /// <summary>The marks of a Godot script's code leading into its scenes (a class's, a handler's), each carried with its
    /// line as the text is edited until the next reading of the scenes replaces them.</summary>
    public IReadOnlyList<SceneMark> SceneMarks
    {
        get => sceneMarks;
        set
        {
            if (value.Count == 0 && sceneMarks.Count == 0)
            {
                return;
            }
            sceneLines = Anchored(value, static m => m.Line, sceneLines);
            Set(ref sceneMarks, value);
        }
    }

    /// <summary>The change bars: the lines that differ from the last commit.</summary>
    public IReadOnlyList<ChangeMark> ChangeMarks
    {
        get => changeMarks;
        set
        {
            if (!ReferenceEquals(changeMarks, value))
            {
                changeMarks = value;
                Decorations.SetChangeMarks(value);
                Raise();
            }
        }
    }

    /// <summary>What folds in the text and which of it is folded, in this text's offsets: the decorations', which a fold
    /// in any editor of the file changes and the text carries through its changes.</summary>
    public IReadOnlyList<FoldRegion> FoldRegions
    {
        get => Decorations.FoldRegions;
        set => Decorations.SetFoldRegions(value);
    }

    /// <summary>Which of the regions first found in the file fold as it opens (the window's: those folded as it last
    /// closed, else those Settings folds by default); none while unset. A region that holds a caret stays open.</summary>
    public Func<FoldRegion, bool>? FoldsAtFirst { get; set; }

    /// <summary>The stretches the person folded themselves, carried through every edit by their anchors; one an edit emptied
    /// or the person unfolded is let go.</summary>
    private readonly List<AnchoredRange> ownFolds = [];

    /// <summary>The person's own folds the file opens with (kept with its other folds), laid as its regions are first found.</summary>
    public IReadOnlyList<(int Start, int End)> OwnFoldsAtFirst { get; set; } = [];

    /// <summary>The stretches the person folded themselves, as they stand now.</summary>
    public IReadOnlyList<(int Start, int End)> OwnFolds => [.. ownFolds.Where(f => f.End > f.Start).Select(f => (f.Start, f.End))];

    /// <summary>Folds a stretch of the person's own (Collapse Selection, Collapse Block), kept folded through every edit by
    /// its anchors until it is unfolded or an edit takes its text away.</summary>
    public void FoldOwn(TextRange range)
    {
        ownFolds.Add(Text.RangeAt(range, AnchorGravity.After, AnchorGravity.Before));
        FoldRegions = WithOwn(FoldRegions);
    }

    /// <summary>The regions with the person's own folds laid over them, folded, where their anchors stand now: those the
    /// regions hold unfolded (the person opened them) or an edit emptied are let go first.</summary>
    private IReadOnlyList<FoldRegion> WithOwn(IReadOnlyList<FoldRegion> regions)
    {
        if (ownFolds.Count == 0)
        {
            return regions;
        }
        HashSet<(int, int)> opened = [.. FoldRegions.Where(r => r is { Kind: FoldKind.Own, Folded: false }).Select(r => (r.Start, r.End))];
        ownFolds.RemoveAll(fold =>
        {
            bool gone = fold.End <= fold.Start || opened.Contains((fold.Start, fold.End));
            if (gone)
            {
                fold.Remove();
            }
            return gone;
        });
        return [.. regions.Where(r => r.Kind != FoldKind.Own).Concat(ownFolds.Select(f => new FoldRegion(f.Start, f.End, FoldPlaceholder.Hidden, Folded: true, Kind: FoldKind.Own)))
            .OrderBy(r => r.Start).ThenByDescending(r => r.End)];
    }

    /// <summary>Whether the file's regions have been found, so which of them are folded is the person's to keep.</summary>
    public bool FoldsFound { get; private set; }

    /// <summary>What finds the file's regions: its C# parse (<see cref="Syntax"/>), XML's or JSON's scan, or its server's
    /// answers (<see cref="ServerFolds"/>: a Razor, HTML, stylesheet or script file's).</summary>
    public IFoldFinder? FoldFinder => finder;

    /// <summary>The bookmarked lines.</summary>
    public IReadOnlyList<int> Bookmarks => bookmarks;

    /// <summary>The bookmarked lines and the digits of the numbered ones, by line.</summary>
    public void ShowBookmarks(IReadOnlyList<int> lines, IReadOnlyDictionary<int, char> mnemonics)
    {
        bookmarks = lines;
        Decorations.SetBookmarks(lines, mnemonics);
        Raise();
    }

    /// <summary>Text per line at the gutter's left (Git blame's), empty for none.</summary>
    public Vcs.BlameLabels GutterAnnotations
    {
        get => gutterAnnotations;
        set => Set(ref gutterAnnotations, value);
    }

    /// <summary>The language service's words inside lines (parameter names before arguments), in this text's offsets: the
    /// decorations' <see cref="HintList"/>, which the text carries through each edit, the swatches apart.</summary>
    public IReadOnlyList<InlayHint> InlayHints
    {
        get => Decorations.Hints;
        set => Decorations.SetInlayHints(value);
    }

    /// <summary>The colours its text writes or names (C#'s, XAML's, a web server's), each a swatch before it
    /// (<see cref="Editors.ColourSwatches"/>), carried through each edit as the hints are.</summary>
    public IReadOnlyList<InlayHint> Swatches
    {
        get => Decorations.Swatches;
        set => Decorations.SetSwatches(value);
    }

    /// <summary>The debugger's text after lines: inline values, the exception it stopped on. Each goes with its line as
    /// the text is edited.</summary>
    public IReadOnlyList<LineAnnotation> LineAnnotations
    {
        get => lineAnnotations;
        set
        {
            annotationLines = Anchored(value, static a => a.Line, annotationLines);
            if (Set(ref lineAnnotations, value))
            {
                Decorations.SetLineAnnotations(ShownAnnotations);
            }
        }
    }

    /// <summary>A debugged Avalonia app's values after an .axaml file's lines: each binding's value on the control it is read
    /// for (LiveTree/BindingValues), shown after <see cref="LineAnnotations"/>.</summary>
    public IReadOnlyList<LineAnnotation> LiveValues
    {
        get => liveValues;
        set
        {
            liveLines = Anchored(value, static a => a.Line, liveLines);
            if (Set(ref liveValues, value))
            {
                Decorations.SetLineAnnotations(ShownAnnotations);
            }
        }
    }

    /// <summary>The values pinned to its lines (<see cref="Debugging.PinnedValues"/>), each its expression and, at a stop, its
    /// value: shown after <see cref="LineAnnotations"/>, whether or not anything is debugged.</summary>
    public IReadOnlyList<LineAnnotation> PinnedValues
    {
        get => pinnedValues;
        set
        {
            pinnedLines = Anchored(value, static a => a.Line, pinnedLines);
            if (Set(ref pinnedValues, value))
            {
                Decorations.SetLineAnnotations(ShownAnnotations);
            }
        }
    }

    /// <summary>The increments for the function selected in the current C# parse, recomputed as the source changes.</summary>
    internal IReadOnlyList<LineAnnotation> ComplexityAnnotations
    {
        get => complexityAnnotations;
        set
        {
            if (Set(ref complexityAnnotations, value))
            {
                Decorations.SetLineAnnotations(ShownAnnotations);
            }
        }
    }

    /// <summary>The lines of what is shown on them (annotations, scene marks), anchored in the text, those of what it
    /// replaces let go.</summary>
    private AnchoredLine[] Anchored<T>(IReadOnlyList<T> shown, Func<T, int> lineOf, AnchoredLine[] replaced)
    {
        foreach (AnchoredLine line in replaced)
        {
            line.Detach();
        }
        AnchoredLine[] lines = new AnchoredLine[shown.Count];
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = new AnchoredLine(lineOf(shown[i]));
            lines[i].Attach(Text);
        }
        return lines;
    }

    /// <summary>What is shown on lines with the lines their anchors carried it to (<paramref name="movedTo"/> one to a line);
    /// the same list when none moved.</summary>
    private static IReadOnlyList<T> Carried<T>(IReadOnlyList<T> shown, AnchoredLine[] lines, Func<T, int, T> movedTo)
    {
        T[]? moved = null;
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].Follow())
            {
                moved ??= [.. shown];
                moved[i] = movedTo(moved[i], lines[i].Line);
            }
        }
        return moved ?? shown;
    }

    /// <summary>What its editors show after its lines: complexity increments, the values the person pinned, nearest the
    /// code, so a stop's own words and values after them never push one out of sight, debugger annotations, live values,
    /// and the errors of a run or failed step.</summary>
    public IReadOnlyList<LineAnnotation> ShownAnnotations => complexityAnnotations.Count == 0 && pinnedValues.Count == 0
        && liveValues.Count == 0 && errorPins.Count == 0 && stepMarks.Count == 0 ? lineAnnotations
        : [.. complexityAnnotations, .. pinnedValues, .. lineAnnotations, .. liveValues, .. errorPins.Select(p => new LineAnnotation(p.Line, p.Last, p.Warnings ? LineAnnotationLook.Muted : LineAnnotationLook.Error)),
            .. stepMarks.Where(m => m.Failure is not null).Select(m => new LineAnnotation(m.Line, m.Failure!, LineAnnotationLook.Error))];

    private IReadOnlyList<Editors.ErrorPin> errorPins = [];

    /// <summary>The errors a run raised pinned to the file's lines (a Godot game's), each badged in the gutter with its count
    /// and its last words after its line; its lines are the run's model's, which follows the text.</summary>
    public IReadOnlyList<Editors.ErrorPin> ErrorPins
    {
        get => errorPins;
        set
        {
            if (Set(ref errorPins, value))
            {
                Decorations.SetLineAnnotations(ShownAnnotations);
            }
        }
    }

    /// <summary>Whether the editors showing the file wrap its lines at their width: Settings' soft wrap masks decide as it
    /// opens, View, Active Editor, Soft-Wrap after.</summary>
    public bool SoftWrap
    {
        get => softWrap;
        set => Set(ref softWrap, value);
    }

    /// <summary>Whether the editors showing the file draw its spaces and tabs: Settings' Show whitespaces as it opens, View,
    /// Active Editor, Show Whitespaces after.</summary>
    public bool ShowWhitespaces
    {
        get => showWhitespaces;
        set => Set(ref showWhitespaces, value);
    }

    /// <summary>Lets go of the file's asset (one still decoding as it lands), colours and folds after its last view or hold
    /// closes: the language server's colours and the parse beneath them, a parse under way among them.</summary>
    public void Close()
    {
        closed = true;
        nextVersion = Math.Max(nextVersion, Text.Version + 1);
        Diff?.LetGo();
        Tool?.LetGo();
        DatabaseTab?.Dispose();
        Asset?.Dispose();
        (Highlighter as IDisposable)?.Dispose();
        if (!ReferenceEquals(parser, Highlighter))
        {
            (parser as IDisposable)?.Dispose();
        }
        LetGoOfFinder();
    }

    public string Path { get; private set; }

    /// <summary>The file its tab is of, a diff's the one its right side is of; null where <see cref="Path"/> names none (a
    /// tool window's id, DB Deck's made up).</summary>
    public string? FilePath => Tool is null && DatabaseTab is null ? Path : null;

    /// <summary>What it is called wherever it is named: its file's name, and with none its <see cref="Title"/>, never the
    /// path made up for its tab.</summary>
    public string Name => System.IO.Path.GetFileName(FilePath) ?? Title;

    /// <summary>What its tab is called: its name, a diff's title ("Shop.cs: HEAD and your version"), or for release notes the
    /// app carries what they are ("What's New in 0.2.0").</summary>
    public Words Titled => DatabaseTab?.Title ?? Tool?.Window.Title ?? Diff?.Shown.Title ?? (Updates.ReleaseNotes.VersionOf(Path) is { } version ? Updates.ReleaseNotes.TitleOf(version) : Words.Verbatim(Migration?.Name ?? Name));

    /// <summary>For an EF Core migration's file, the migration its tab is named by; null for any other tab.</summary>
    public Migrations.MigrationFile? Migration
    {
        get
        {
            if (migration is not { } kept || kept.Path != Path)
            {
                migration = kept = (Path, OfNoFile ? null : Migrations.MigrationFile.Of(Path));
            }
            return kept.File;
        }
    }

    private (string Path, Migrations.MigrationFile? File)? migration;

    /// <summary><see cref="Titled"/> as the person reads it now.</summary>
    public string Title => Titled.Shown;

    /// <summary>Whether this is release notes the app carries, which its tab shows rendered (What's New), read-only.</summary>
    public bool IsReleaseNotes => Updates.ReleaseNotes.VersionOf(Path) is not null;

    /// <summary>Takes the file's new path once it moved on disk, keeping its text, undo, carets and folds; a new name
    /// of another language takes that language's parser. An asset keeps its preview, and a binary file its bytes' plain
    /// text, rather than becoming another language's.</summary>
    public void MoveTo(string path)
    {
        Path = path;
        FollowReadOnly();
        Language language = Asset is null && !IsBinary ? Language.ForPath(path) : Language;
        if (language != Language)
        {
            Language = language;
            LetGoOfFinder();
            (parser as IDisposable)?.Dispose();
            parser = Parser();
            FoldRegions = [];
            FoldsFound = false;
            finder = Finder();
            TestMarks = [];
            Highlighter = parser;
        }
        Raise(nameof(Path));
        Raise(nameof(Name));
        ReadConventions();
    }

    /// <summary>Whether the file's code is Visual Basic's where it doesn't say, as its site's configuration does
    /// (<see cref="Languages.Language.MayHoldBasic"/>): coloured so from then on.</summary>
    public bool BasicByDefault
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }
            field = value;
            if (!Language.MayHoldBasic)
            {
                return;
            }
            LetGoOfFinder();
            (parser as IDisposable)?.Dispose();
            parser = Parser();
            finder = Finder();
            Highlighter = parser;
        }
    }

    /// <summary>What the .editorconfig files over the file say of it, as last read.</summary>
    public EditorConfig Conventions { get; private set; }

    /// <summary>How Enter, Tab, a paste, a template and the language server's edits indent the file, and why.</summary>
    public FileIndent Indentation { get; private set; }

    /// <summary>Reads the .editorconfig files over the file again and follows them: its indentation, and the line break a
    /// file with none yet starts with. As one it was read from changes (<see cref="ConventionsWatch"/>) and the file moves;
    /// and as a save or a layout (Reformat Code, Code Cleanup) begins, which writes by them, as a watcher hears a change
    /// only a while after it is made. A share's are read off the window's thread, a save there writing by those last read.</summary>
    public void ReadConventions()
    {
        if (FoundPaths.IsRemote(Path))
        {
            IdeErrors.Observe(ReadOnShareAsync());
        }
        else
        {
            Take(EditorConfig.For(Path));
        }
    }

    private async Task ReadOnShareAsync()
    {
        string path = Path;
        EditorConfig? read = await BackgroundWork.UnheldThread(() => ShareFiles.Look(path) == ShareAnswer.Unreached ? null : EditorConfig.For(path));
        if (read is not null && !closed && path == Path)
        {
            Take(read);
        }
    }

    private void Take(EditorConfig conventions)
    {
        Conventions = conventions;
        Raise(nameof(Conventions));
        FollowLineEnding(Text.Snapshot.LineCount > 1);
        Choose(raise: true);
    }

    /// <summary>The indentation chosen for the file on the indent widget, over every other, until the file closes; null
    /// to follow its .editorconfig, its own lines and its language.</summary>
    public IndentOptions? ChosenIndent
    {
        get => chosenIndent;
        set
        {
            chosenIndent = value;
            Choose(raise: true);
        }
    }

    private IndentOptions? chosenIndent;

    /// <summary>Every line's indentation written in tabs, or in spaces, at the file's indent size, alignment within a line
    /// and each line that begins inside a string (<see cref="LinesInStrings"/>) left as they are, as one undoable step that
    /// makes it the indentation chosen for the file, the choice before back on Undo. How many lines changed and how many
    /// inside strings were left; none changed changes nothing, and what <see cref="WhyNotConverted"/> names is refused.</summary>
    public (int Changed, int InStrings) ConvertIndentation(bool toTabs)
    {
        if (WhyNotConverted(toTabs) is { } why)
        {
            throw new IOException(why.English);
        }
        IndentOptions from = Indentation.Options;
        // Tabs as wide as a level, so the lines stand where they stood.
        IndentOptions to = new(from.Size, toTabs, toTabs ? from.Size : from.TabWidth);
        TextSnapshot before = Text.Snapshot;
        (List<TextEdit> edits, int inStrings) = Passenger.Text.Indentation.Convert(before, from, to, LinesInStrings());
        if (edits.Count == 0)
        {
            return (0, inStrings);
        }
        IndentOptions? was = chosenIndent;
        int length = before.Length + edits.Sum(e => e.Text.Length - e.Length);
        SelectionSet carets = Selections;
        Text.Perform(edits, carets, TextEditing.MapThrough(carets, edits).Clamp(length), () => ChosenIndent = was, () => ChosenIndent = to);
        ChosenIndent = to;
        return (edits.Count, inStrings);
    }

    /// <summary>Why converting the indentation could change what the file means, so is refused: it is read-only, its language
    /// takes no tabs, the lines that begin inside a string are not known, as C#'s are from its syntax at once and another
    /// language's once its grammar has read the whole file (never, once it failed; a language with neither has none known
    /// unless it holds none), or its language would read a block of the result otherwise.</summary>
    public Words? WhyNotConverted(bool toTabs) =>
        ReadOnlyWhy is { } readOnly ? readOnly
        : toTabs && Language.IndentsWithSpacesAlone ? Refusals.SpacesAlone(Name, Language.Name)
        : parser is TextMateHighlighter { Failure: { } failure } ? Refusals.GrammarFailed(Name, Language.Name, RefusedException.Of(failure))
        : parser is TextMateHighlighter grammar && !grammar.HasRead(Text.Snapshot) ? Refusals.ReadingStrings(Name)
        : parser is null && !Language.HoldsNoStrings(Path) ? Refusals.UnreadStrings(Name)
        : Language.BlockWords is { } words && FirstBlockAtRisk(toTabs, words) is { } line ? Refusals.BlockAtRisk(Name, Language.Name, line + 1)
        : null;

    /// <summary>The first line whose block converting could change, read once for each text, indent and way, as a menu or Find
    /// Action asks of every action it lists: a line inside a string or going on from the line before opens none.</summary>
    private int? FirstBlockAtRisk(bool toTabs, IReadOnlySet<string> words)
    {
        TextSnapshot text = Text.Snapshot;
        IndentOptions from = Indentation.Options;
        int way = toTabs ? 1 : 0;
        if (!ReferenceEquals(blocksAtRisk[way].Text, text) || blocksAtRisk[way].From != from)
        {
            IReadOnlySet<int>? strings = LinesInStrings();
            IReadOnlySet<int>? none = Language.Continued?.Invoke(text) is { } continued ? (strings?.Union(continued) ?? continued).ToHashSet() : strings;
            blocksAtRisk[way] = (text, from, Passenger.Text.Indentation.FirstBlockAtRisk(text, from, toTabs, none, words));
        }
        return blocksAtRisk[way].Line;
    }

    private readonly (TextSnapshot? Text, IndentOptions From, int? Line)[] blocksAtRisk = new (TextSnapshot?, IndentOptions, int?)[2];

    /// <summary>The lines that begin inside a string, whose leading whitespace is the string's text: C#'s verbatim and raw
    /// strings from its syntax, another language's from where its grammar's states say a string runs on, with those its
    /// language finds apart (<see cref="Language.Literals"/>); none for a file that holds no strings.</summary>
    private IReadOnlySet<int>? LinesInStrings() => parser switch
    {
        CSharpHighlighter csharp => StringLines.Of(csharp.Current.Root, csharp.Current.Text),
        TextMateHighlighter grammar when grammar.StringLines(Text.Snapshot) is { } read => Language.Literals?.Invoke(Text.Snapshot).Union(read).ToHashSet() ?? read,
        _ => null,
    };

    /// <summary>What strings hold of the white space of what was just pasted from one offset to another: of the lines
    /// <see cref="LinesInStrings"/> has all of it, but C#'s raw strings' shared indentation (<see cref="StringLines.Pasted"/>); none in
    /// YAML, whose text is told from its indentation by the key above it.</summary>
    public PastedStrings? StringsOfPaste(int start, int end) => parser switch
    {
        CSharpHighlighter csharp => StringLines.Pasted(csharp.Current.Root, csharp.Current.Text, start, end),
        TextMateHighlighter grammar when Language != Language.Yaml =>
            PastedStrings.Whole((Language.Literals?.Invoke(Text.Snapshot) ?? new HashSet<int>())
                .Union(grammar.StringLinesNow(Text.Snapshot, Text.Snapshot.GetLineFromOffset(start), Text.Snapshot.GetLineFromOffset(end)))),
        _ => null,
    };

    /// <summary>The indentation the file has with none chosen.</summary>
    public FileIndent Unchosen => FileIndent.Choose(Conventions, detected, Language.Indent);

    /// <summary>The indentation chosen, else from the .editorconfig, else the file's own lines, else its language; raised as
    /// changed.</summary>
    private FileIndent Choose(bool raise = false)
    {
        FileIndent chosen = FileIndent.Choose(Conventions, detected, Language.Indent, chosenIndent);
        if (raise && chosen != Indentation)
        {
            Indentation = chosen;
            Raise(nameof(Indentation));
        }
        return chosen;
    }

    /// <summary>A file with no line break yet takes the .editorconfig's <c>end_of_line</c> for the first one, unless the
    /// person chose one; one with breaks keeps its own until it is saved.</summary>
    private void FollowLineEnding(bool hasBreak)
    {
        if (!hasBreak && !separatorChosen)
        {
            SetSeparator(Conventions.EndOfLine ?? LineSeparator.LF);
        }
    }

    /// <summary>What Enter inserts: the file's own line break, or the one its .editorconfig gives it ('\n' in a CR file,
    /// whose breaks are held so).</summary>
    public string LineEnding => Text.LineEnding;

    /// <summary>How the file's lines end on disk, as the status bar's line separator widget shows it.</summary>
    public LineSeparator Separator => crBreaks ? LineSeparator.CR : Text.LineEnding == "\r\n" ? LineSeparator.CRLF : LineSeparator.LF;

    /// <summary>The line separator a file read from disk has, by its first break.</summary>
    private static LineSeparator SeparatorOf(FileText file) =>
        file.CrBreaks ? LineSeparator.CR : TextDocument.DetectLineEnding(file.Text) == "\r\n" ? LineSeparator.CRLF : LineSeparator.LF;

    private void SetSeparator(LineSeparator separator)
    {
        if (Separator != separator)
        {
            crBreaks = separator == LineSeparator.CR;
            Text.LineEnding = separator.Held();
            Raise(nameof(LineEnding));
        }
    }

    /// <summary>The line separator widget's tip, with what the .editorconfig says of it.</summary>
    public Words SeparatorTip
    {
        get
        {
            Words tip = WorkspaceWords.SeparatorTip(Separator.Escaped());
            if (Conventions.EndOfLine is not { } asked)
            {
                return tip;
            }
            Words said = Conventions.Said("end_of_line")!;
            return asked == Separator ? WorkspaceWords.AsEditorConfigAsks(tip, said)
                : separatorChosen ? WorkspaceWords.ChosenOverEditorConfig(tip, said)
                : WorkspaceWords.NextSaveMakesIt(tip, Words.Named(asked), said);
        }
    }

    /// <summary>The encoding widget's tip, with what the .editorconfig says of it.</summary>
    public Words EncodingTip
    {
        get
        {
            Words tip = WorkspaceWords.EncodingTip(EncodingName);
            if (Conventions.Charset is not { } asked)
            {
                return tip;
            }
            Words said = Conventions.Said("charset")!;
            return asked.Name == EncodingName ? WorkspaceWords.AsEditorConfigAsks(tip, said)
                : encodingChosen ? WorkspaceWords.ChosenOverEditorConfig(tip, said)
                : WorkspaceWords.NextSaveMakesIt(tip, asked.Name, said);
        }
    }

    /// <summary>Line Separators: every break made <paramref name="to"/>'s and the file written so, as one undoable step
    /// whose undo and redo write it too, and which a save keeps over the .editorconfig's <c>end_of_line</c>. An asset
    /// preview is left unchanged.</summary>
    public void ConvertLineSeparators(LineSeparator to)
    {
        if (Asset is not null)
        {
            return;
        }
        IReadOnlyList<TextEdit> edits = TextEditing.Saving(Text.Snapshot.ToString(), Selections, false, null, to.Held(), Text.LineEnding)?.Edits ?? [];
        Change(edits, Current with { Separator = to, SeparatorChosen = true }, write: true);
    }

    /// <summary>What another encoding would do to the file, read again or written in it. An asset has no text encoding
    /// and is refused with an <see cref="InvalidOperationException"/>.</summary>
    public EncodingChange Weigh(FileEncoding to)
    {
        if (Asset is not null)
        {
            throw new UnreachableException("Asset previews do not have a text encoding.");
        }
        byte[]? bytes;
        try
        {
            bytes = File.Exists(Path) ? FileText.Read(Path) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            bytes = null;
        }
        return EncodingChange.Weigh(bytes, Text.Snapshot.ToString(), Encoding, crBreaks, to);
    }

    /// <summary>Reload: the file's bytes read again in the encoding replace the text, as one undoable step; the file is
    /// left as it is. An asset preview is left unchanged.</summary>
    public void ReloadIn(FileEncoding to)
    {
        if (Asset is not null)
        {
            return;
        }
        FileText read = FileText.Decode(FileText.Read(Path), to.Encoding);
        LineSeparator separator = read.Text.Contains('\n', StringComparison.Ordinal) ? SeparatorOf(read) : Separator;
        // UTF-16 is written with its BOM, the only way it is read back as UTF-16.
        bool bom = read.HasBom || to.CodePage is 1200 or 1201;
        Change(LineDiff.Edits(Text.Snapshot.ToString(), read.Text), Current with { Encoding = to.Encoding, Bom = bom, Separator = separator, EncodingChosen = true }, write: false);
    }

    /// <summary>Convert: the text written in the encoding, as one undoable step whose undo and redo write it too. A
    /// character it cannot hold, converted anyway, becomes '?' in the text as on disk. Asset previews are
    /// unchanged.</summary>
    public void ConvertTo(FileEncoding to) =>
        Change(EncodingChange.Lost(to.Encoding, Text.Snapshot.ToString()), Current with { Encoding = to.Encoding, Bom = to.Bom, EncodingChosen = true }, write: true);

    /// <summary>Local History's revert: a version's bytes read as that version was written (UTF-8 before the encoding the
    /// file has now, which a Convert since may have changed), its text and how it was stored taken as one undoable step
    /// and written, as Convert writes, its undo and redo writing too. Nothing changes when the version is what it holds.</summary>
    public void Revert(byte[] bytes) => Take(bytes, write: true);

    /// <summary>A version's text and how it was stored taken as <see cref="Revert"/> takes them, but unsaved: the file is
    /// written by its next save.</summary>
    public void PutBack(byte[] bytes) => Take(bytes, write: false);

    /// <summary>A version another program wrote over the file (Git's rollback), taken as <see cref="Revert"/> takes one: its
    /// undo and redo write, where what is on disk is the version already.</summary>
    public void TakeWritten(byte[] bytes) => Take(bytes, write: true, isThere: true);

    private void Take(byte[] bytes, bool write, bool isThere = false)
    {
        FileEncoding now = FileEncoding.Of(Encoding, HasBom);
        if (FileText.FromBytes(bytes, null, () => now.IsUnicode ? Conventions.Charset : now) is not { } version)
        {
            // Bytes are no text to take: an empty one in their place would be written over them.
            return;
        }
        string text = Text.Snapshot.ToString();
        LineSeparator separator = version.Text.Contains('\n', StringComparison.Ordinal) ? SeparatorOf(version) : Separator;
        // Bytes the encoding now writes as the version had them (ASCII in UTF-8 or Latin-1) keep it.
        bool stored = version.IsStoredAs(Encoding, HasBom);
        if (version.Text == text && stored && separator == Separator)
        {
            return;
        }
        Change(LineDiff.Edits(text, version.Text), stored ? Current with { Separator = separator } : Current with { Encoding = version.Encoding, Bom = version.HasBom, Separator = separator }, write, isThere);
    }

    /// <summary>An encoding taken as it is: one that reads the file's bytes as the text it has and writes the text as
    /// the bytes it has (an ASCII file) is taken with nothing read or written, as one undoable step. Asset previews are
    /// left unchanged.</summary>
    public void TakeEncoding(FileEncoding to) =>
        Change([], Current with { Encoding = to.Encoding, Bom = to.Bom, EncodingChosen = true }, write: false);

    /// <summary>How the file is stored, which an undoable change of it puts back.</summary>
    private sealed record Stored(Encoding Encoding, bool Bom, LineSeparator Separator, bool SeparatorChosen, bool EncodingChosen);

    private Stored Current => new(Encoding, HasBom, Separator, separatorChosen, encodingChosen);

    /// <summary>One undoable step that changes how the file is stored, and its text with it: undone or redone, the file
    /// goes back to how it was or on again, written when the step wrote it, else saved as far as the file, read in the
    /// encoding taken, is the text.</summary>
    private void Change(IReadOnlyList<TextEdit> edits, Stored after, bool write, bool isThere = false)
    {
        // A workbook's empty stand-in or a binary file's signs, written, would replace the file.
        if (!HoldsText)
        {
            return;
        }
        if (ReadOnlyWhy is { } readOnly)
        {
            throw new FileRefusedException(readOnly);
        }
        Stored before = Current;
        SelectionSet carets = Selections;
        TextEdit[] sorted = [.. edits.OrderBy(e => e.Start)];
        string changed = Text.Snapshot.Apply(sorted).ToString();
        // Written before anything changes, so a write that fails leaves the file and the editor as they were.
        (FileText, Words?, Task<Exception?>?)? written = write && !isThere ? Put(changed, after.Encoding, after.Bom, after.Separator == LineSeparator.CR, makeFolder: false) : null;
        Text.Perform(sorted, carets, TextEditing.MapThrough(carets, sorted).Clamp(changed.Length),
            () => Undoable(() => Settle(before, write)),
            () => Undoable(() => Settle(after, write)));
        Restore(after);
        if (written is { } done)
        {
            Wrote(done);
        }
        else
        {
            MarkSavedIfOnDisk();
        }
    }

    /// <summary>The file as an undo or redo leaves it: stored so, written when the step wrote it.</summary>
    private void Settle(Stored stored, bool write)
    {
        Restore(stored);
        if (write)
        {
            Write(Encoding, HasBom);
        }
        else
        {
            MarkSavedIfOnDisk();
        }
    }

    private void Restore(Stored stored)
    {
        separatorChosen = stored.SeparatorChosen;
        encodingChosen = stored.EncodingChosen;
        SetSeparator(stored.Separator);
        Encoding = stored.Encoding;
        HasBom = stored.Bom;
        EncodingName = FileEncoding.Of(Encoding, HasBom).Name;
        // The widgets' tips name the choices as well.
        Raise(nameof(LineEnding));
        Raise(nameof(EncodingName));
        FollowHeld(null);
    }

    private void MarkSavedIfOnDisk()
    {
        if (OnDisk())
        {
            Text.MarkSaved();
            Raise(nameof(IsModified));
        }
    }

    /// <summary>Whether the file's bytes, read in the encoding taken, are the text as it stands; a share's, whose host may be
    /// away, are never asked for.</summary>
    private bool OnDisk()
    {
        try
        {
            return !FoundPaths.IsRemote(Path) && File.Exists(Path) && FileText.Decode(FileText.Read(Path), Encoding).Text == Text.Snapshot.ToString();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>An undo or redo's write, which says why when it fails rather than end the key press that asked for it.</summary>
    private void Undoable(Action settle)
    {
        try
        {
            settle();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            WriteFailed?.Invoke(this, EditorWords.CouldNotBeSaved(Name, RefusedException.Of(error)));
        }
    }

    /// <summary>The in-process parser's colours and folds for the file's language (C#'s parse, with the file's
    /// <paramref name="options"/>, another language's TextMate grammar); null for a language with neither.</summary>
    private IHighlighter? Parser(CSharpParseOptions? options = null)
    {
        IHighlighter? colours = Highlighters.For(Language, Text, options, BasicByDefault);
        if (colours is CSharpHighlighter csharp)
        {
            csharp.Parsed += (_, parsed) => Parsed?.Invoke(this, parsed);
        }
        else if (colours is Languages.TextMate.TextMateHighlighter grammar)
        {
            grammar.Failed += (_, error) => IdeErrors.Report(error);
        }
        return colours;
    }

    /// <summary>Lets go of a fold finder of its own (a scan, a server's), never the parser that finds the folds too.</summary>
    private void LetGoOfFinder()
    {
        if (!ReferenceEquals(finder, parser))
        {
            (finder as IDisposable)?.Dispose();
        }
    }

    /// <summary>What finds the file's folds: C#'s parse, XML's and JSON's scan, a web language's server
    /// (<see cref="ServerFolds"/>); none for another language.</summary>
    private IFoldFinder? Finder()
    {
        IFoldFinder? found = Highlighters.FoldsFor(Language, Text, parser);
        if (found is not null)
        {
            found.FoldsChanged += (_, _) =>
            {
                if (ReferenceEquals(found, finder))
                {
                    TakeFolds(found.Folds);
                }
            };
        }
        return found;
    }

    /// <summary>Regions found for the text as it stands. The first fold as <see cref="FoldsAtFirst"/> says; after, they keep
    /// the folds of the ones they replace, matched by where they start, a folded one whose code is now commented out kept
    /// (<see cref="FoldList.Refolded"/>). The regions carried through the keys are usually the finder's already, and stay;
    /// with none folded the finder's own are taken.</summary>
    private void TakeFolds(IReadOnlyList<FoldRegion> found)
    {
        if (!FoldsFound)
        {
            FoldsFound = true;
            TextSnapshot text = Text.Snapshot;
            foreach ((int start, int end) in OwnFoldsAtFirst.Where(f => f.Start >= 0 && f.End <= text.Length && f.End > f.Start))
            {
                ownFolds.Add(Text.RangeAt(TextRange.FromBounds(start, end), AnchorGravity.After, AnchorGravity.Before));
            }
            FoldRegions = WithOwn(Opening(found));
            return;
        }
        if (ownFolds.Count == 0 && Same(FoldRegions, found))
        {
            return;
        }
        IReadOnlyList<FoldRegion> regions = FoldRegions;
        bool folded = false;
        for (int i = 0; i < regions.Count && !folded; i++)
        {
            folded = regions[i] is { Folded: true, Kind: not FoldKind.Own };
        }
        FoldRegions = WithOwn(folded ? FoldList.Of(found).Refolded(regions) : found);
    }

    /// <summary>The first regions, folded as the file opens: as <see cref="FoldsAtFirst"/> says, but for one hiding a caret.</summary>
    private IReadOnlyList<FoldRegion> Opening(IReadOnlyList<FoldRegion> found)
    {
        if (FoldsAtFirst is not { } folds || found.Count == 0)
        {
            return found;
        }
        TextSnapshot text = Text.Snapshot;
        int[] carets = [.. Selections.Items.Select(s => text.GetLineFromOffset(Math.Min(s.Caret, text.Length)))];
        FoldRegion[] opened = new FoldRegion[found.Count];
        for (int i = 0; i < opened.Length; i++)
        {
            FoldRegion region = found[i];
            bool hides = region.End <= text.Length && carets.Any(line => line > text.GetLineFromOffset(region.Start) && line <= text.GetLineFromOffset(region.End));
            opened[i] = region with { Folded = !hides && folds(region) };
        }
        return opened;
    }

    /// <summary>Whether two lists of regions fold the same text, whatever is folded.</summary>
    private static bool Same(IReadOnlyList<FoldRegion> kept, IReadOnlyList<FoldRegion> found)
    {
        if (kept.Count != found.Count)
        {
            return false;
        }
        for (int i = 0; i < kept.Count; i++)
        {
            if (kept[i].Start != found[i].Start || kept[i].End != found[i].End || kept[i].Placeholder != found[i].Placeholder || kept[i].Kind != found[i].Kind)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Whether the language server made this file from an assembly's metadata (Go to Declaration on a
    /// library's symbol), where nothing typed would reach the library.</summary>
    public bool IsDecompiled => Decompiled(Path);

    /// <summary>Whether a file (a canonical path) is one a language server made from an assembly's metadata (<see cref="IsDecompiled"/>).</summary>
    public static bool Decompiled(string path) => MetadataAsSource.Holds(path);

    /// <summary>Whether the editor shows it read-only, under a bar that says why: decompiled, what the app carries, a workbook,
    /// an asset preview, a diff's tab, a binary file shown as its bytes, an MSBuild file of the .NET SDK, a package's file as
    /// NuGet restored it, or a copy made to be read, those its path decides read-only whether open or not
    /// (<see cref="ReadOnlyFiles"/>); and code a build wrote for its project to compile (<see cref="BuiltCode"/>), read-only
    /// in its tab alone, as a rename across the solution still reaches the file.</summary>
    public bool IsReadOnly => Asset is not null || Diff is not null || Tool is not null || DatabaseTab is not null || IsWorkbook || IsBinary || ReadOnlyFiles.Holds(Path)
        || BuiltCode.Holds(Path);

    /// <summary>Why every change of it is refused, in Refusals' words, while it is read-only (<see cref="IsReadOnly"/>); null
    /// while it is not. Its text read-only by where it lies is refused as every write of such a file is, open or not, a
    /// package's naming the package (<see cref="ReadOnlyFiles.Refused"/>); a tab holding none of its file's text as read-only.</summary>
    public Words? ReadOnlyWhy => !IsReadOnly ? null : (HoldsText ? Refused(Path, Name) : null) ?? Refusals.ReadOnly(Name);

    /// <summary>Why a change of a file's text is refused, open or not, by where it lies (<see cref="ReadOnlyFiles.Refused"/>)
    /// or as code a build wrote, read-only in its tab (<see cref="BuiltCode"/>); null for a file that takes one.</summary>
    public static Words? Refused(string path, string name) => ReadOnlyFiles.Refused(path, name) ?? (BuiltCode.Holds(path) ? Refusals.OfBuild(name) : null);

    /// <summary>The text refuses every change while the file is read-only, whatever asks it: the one place that holds it so.</summary>
    private void FollowReadOnly() => Text.IsReadOnly = IsReadOnly;

    /// <summary>Read-only as the package folders and the builds' code learned since it opened say, its editors and bar
    /// following.</summary>
    internal void FollowWhereItLies()
    {
        if (Text.IsReadOnly != IsReadOnly)
        {
            FollowReadOnly();
            Raise(nameof(IsReadOnly));
        }
    }

    /// <summary>Whether this is an Excel workbook, shown as its sheets' cells: its tab holds no text, and nothing is ever
    /// written over it.</summary>
    public bool IsWorkbook => Tables.Workbook.IsWorkbook(Path);

    /// <summary>Whether this is a binary file with no view of its own, shown as its bytes' text (<see cref="FileText.Bytes"/>),
    /// which written back would no longer be the file.</summary>
    public bool IsBinary { get; }

    /// <summary>Whether its tab holds the file's text: an asset preview's and a workbook's hold an empty stand-in, a
    /// binary file's its bytes drawn as signs, release notes' their Markdown shown rendered and a diff's none, so nothing searches, reads,
    /// edits or writes it as the file's (<see cref="ShownAs"/> says what the file is instead).</summary>
    public bool HoldsText => Asset is null && Diff is null && Tool is null && DatabaseTab is null && !IsWorkbook && !IsBinary && !IsReleaseNotes;

    /// <summary>What a file whose tab holds no text is shown as, for what refuses its text to say; null for text.</summary>
    public Words? ShownAs => DatabaseTab is { } shown ? shown.ShownAs
        : Asset is { Kind: AssetKind.Image } ? WorkspaceWords.ShownAsImage
        : Asset is not null ? WorkspaceWords.ShownAsFont
        : IsWorkbook ? WorkspaceWords.ShownAsWorkbook
        : IsBinary ? WorkspaceWords.ShownAsBytes
        : IsReleaseNotes ? WorkspaceWords.ShownAsReleaseNotes
        : Diff is not null ? WorkspaceWords.ShownAsDiff : null;

    /// <summary>What the bar over a read-only file says it is and where it came from.</summary>
    public Words Origin => Asset is { Kind: AssetKind.Image } ? WorkspaceWords.OriginImage
        : Asset is not null ? WorkspaceWords.OriginFont
        : IsWorkbook ? WorkspaceWords.OriginWorkbook
        : IsBinary ? WorkspaceWords.OriginBytes
        : IsReleaseNotes ? WorkspaceWords.OriginReleaseNotes
        : Diff is not null ? WorkspaceWords.OriginDiff
        : Product.Carries(Path) ? WorkspaceWords.OriginCarried
        : MSBuild.MSBuildFiles.IsInstalled(Path) ? WorkspaceWords.OriginMSBuild
        : Packages.PackageFolders.PackageOf(Path) is { } package ? Refusals.PackagesFileReadOnly(package)
        : Unity.UnityPackageCache.PackageOf(Path) is { } fetched ? Refusals.UnityPackagesFileReadOnly(fetched)
        : Containers.ContainerFilesPane.IsCopy(Path) ? WorkspaceWords.OriginContainer
        : Endpoints.RequestLog.IsCommandCopy(Path) ? WorkspaceWords.OriginSql
        : CSharp.GeneratedCode.IsCopy(Path) ? WorkspaceWords.OriginGenerated
        : BuiltCode.Holds(Path) ? WorkspaceWords.OriginBuilt
        : Web.RemoteStylesheets.IsCopy(Path) ? WorkspaceWords.OriginStylesheet
        : Database.DatabaseDdl.IsCopy(Path) ? WorkspaceWords.OriginDatabase
        : Path.Contains("SourceLink", StringComparison.OrdinalIgnoreCase) || Path.Contains("Embedded", StringComparison.OrdinalIgnoreCase)
        ? WorkspaceWords.OriginSourceLink
        : Xaml.LibrarySources.Holds(Path) ? WorkspaceWords.OriginDecompiled
        : WorkspaceWords.OriginServerDecompiled;
    /// <summary>The editable text, or an empty placeholder for an asset that must never be serialized over its file.</summary>
    public TextDocument Text { get; }

    /// <summary>How the file is stored, which a save keeps: as it was read, as it is on disk since (a BOM a formatter
    /// added), or UTF-8 once a save needed it.</summary>
    public Encoding Encoding { get; private set; }
    public bool HasBom { get; private set; }
    public string EncodingName { get; private set; }
    public Language Language { get; private set; }

    /// <summary>Whether text has unsaved changes; a read-only asset is never considered modified.</summary>
    public bool IsModified => Asset is null && Text.IsModified;
    /// <summary>The theme's key of its tab's icon: its tool window's, a diff's, or its file's by its name.</summary>
    public string IconKey => DatabaseTab is not null ? IconKeys.Database : Tool is { } tool ? tool.Window.Icon : Diff is not null ? Explorer.FileIcons.DiffKey : Explorer.FileIcons.FileKey(Path);

    /// <summary>The theme's key of its tab's icon's tint, its file's.</summary>
    public string IconBrushKey => Explorer.FileIcons.FileBrushKey(Path);

    /// <summary>The carets: the editor's while the file is shown there, as left otherwise, moved by every change to the text.</summary>
    public SelectionSet Selections { get; set; } = SelectionSet.Single(0);
    public Vector Scroll { get; set; }

    /// <summary>Whether something other than this IDE changed the file's text on disk since it was last loaded or saved.
    /// A change only to how it is stored there (a BOM a formatter added, a conversion to UTF-8) is taken at once, over
    /// unsaved edits too, since they were made over the same text: the next save keeps it, and no question is asked.
    /// An asset answers false with nothing read: it has no text to conflict, and the folder watcher's word that its file
    /// changed is what decodes it again (<see cref="Reload"/>).</summary>
    public bool ChangedOnDisk()
    {
        // A share's save looks as it lands (Clashed).
        if (Asset is not null || IsWorkbook || FoundPaths.IsRemote(Path))
        {
            return false;
        }
        FileText? file;
        try
        {
            file = File.Exists(Path) ? FromDisk() : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        if (file is null)
        {
            return false;
        }
        if (file.IsBinary != IsBinary || file.Text != Text.Saved.ToString())
        {
            return true;
        }
        StoreAs(file);
        return false;
    }

    /// <summary>Whether a file holds the text this one was last loaded or saved with, read as this one is read (an asset's
    /// bytes): the same file under another name, once its folder was moved.</summary>
    public bool IsSavedAt(string path)
    {
        try
        {
            return Asset is { } asset ? asset.IsOf(path) : File.Exists(path) && FromDisk(path).Text == Text.Saved.ToString();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The encoding the person chose for the file, which a read from disk tries before guessing.</summary>
    private Encoding? Chosen => encodingChosen ? Encoding : null;

    /// <summary>A file's text on disk (this one's, unless another is named) in the encoding chosen for this one, a binary file's as
    /// its bytes, whichever this one is.</summary>
    private FileText FromDisk(string? path = null) => FromDisk(path ?? Path, Chosen, IsBinary, Encoding, Text.Saved);

    private static FileText FromDisk(string path, Encoding? chosen, bool binary, Encoding encoding, TextSnapshot saved) =>
        FileText.Load(path, chosen)
        // A text typed here may hold what reads as binary: as it was saved, it is this text still.
        ?? (!binary && FileText.Decode(FileText.Read(path), encoding) is var own && own.Text == saved.ToString() ? own : FileText.Bytes(path));

    /// <summary>Raised where the disk's file is found to have become binary under a tab holding text, or text under one showing bytes:
    /// its tabs are then another document's (<see cref="Editors.EditorArea"/> opens it anew), and nothing is taken into this one.</summary>
    public event EventHandler? BecameOther;

    /// <summary>Takes the file's text and encoding from disk again when something else changed them there (a checkout, a
    /// rollback), as one undoable step over only the lines that differ, so what is anchored elsewhere stays put; over unsaved
    /// changes only when asked (File Cache Conflict's Load File System Changes). An asset is decoded again off the UI
    /// thread and replaced once that succeeds, the previous preview kept and <see cref="Notice"/> set on failure. Whether
    /// the text changed; false for an asset, whose change lands later.</summary>
    public bool Reload(bool overUnsaved = false)
    {
        if (Asset is not null)
        {
            Decode();
            return false;
        }
        if (IsWorkbook)
        {
            return false;
        }
        FileText? file;
        DiskStamp? stamp = null;
        try
        {
            file = (IsModified && !overUnsaved) || (stamp = DiskStamp.Of(Path)) is null ? null : FromDisk();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        if (file is null)
        {
            return false;
        }
        bool taken = Take(file, same: Text.Snapshot.ToString() == file.Text);
        ReadAt(stamp);
        return taken;
    }

    /// <summary>What the file holds on its share, read as this one is and off the window's thread, where that is not what was last
    /// loaded or saved here; null where it is, or cannot be read now.</summary>
    public async Task<FileRead?> WrittenOnShareAsync()
    {
        string path = Path;
        bool binary = IsBinary;
        Encoding? chosen = Chosen;
        Encoding encoding = Encoding;
        TextSnapshot saved = Text.Saved;
        FileRead? read = await BackgroundWork.UnheldThread(() =>
        {
            try
            {
                return DiskStamp.Of(path) is { } stamp ? new FileRead(path, FromDisk(path, chosen, binary, encoding, saved), stamp) : (FileRead?)null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        });
        return read is { } found && path == Path && (found.Text.IsBinary != IsBinary || found.Text.Text != Text.Saved.ToString()) ? read : null;
    }

    /// <summary><see cref="Reload(bool)"/> from what was read of a file on a share, over unsaved changes too.</summary>
    public void Reload(FileRead read)
    {
        Take(read.Text, same: Text.Snapshot.ToString() == read.Text.Text);
        ReadAt(read.Stamp);
    }

    /// <summary>Takes the file's text from disk when another program wrote it since the editor last read it, never over unsaved
    /// changes, as <see cref="Reload"/> would: its length and time looked at, and only once they changed the file read and compared,
    /// off the UI thread, so an agent's many questions of one file cost the window nothing of the disk. A preview has no text to
    /// take. A share's file has one look under way and one to come, however long its host takes: a caller waits as it may.</summary>
    public Task<DiskLook> TakeDiskTextAsync(CancellationToken cancel) =>
        !ShareFiles.Is(Path) ? TakeDiskAsync(shared: false, cancel)
        : lookingOnShare is not { IsCompleted: false } under ? lookingOnShare = TakeDiskAsync(shared: true, CancellationToken.None)
        : nextOnShare ??= LookAfterAsync(under);

    /// <summary>The look at the file on its share under way, or the last; and the one for all who asked while it was, which may have
    /// read the file before it was written.</summary>
    private Task<DiskLook>? lookingOnShare;
    private Task<DiskLook>? nextOnShare;

    /// <summary>A look at the file on its share begun once the one <paramref name="under"/> way has ended.</summary>
    private async Task<DiskLook> LookAfterAsync(Task under)
    {
        await under.Ended();
        nextOnShare = null;
        // One begun since it ended is as new as this.
        return await (lookingOnShare is { IsCompleted: false } begun ? begun : lookingOnShare = TakeDiskAsync(shared: true, CancellationToken.None));
    }

    private async Task<DiskLook> TakeDiskAsync(bool shared, CancellationToken cancel)
    {
        // A save still landing: the disk holds the text from before it.
        if (!HoldsText || Landing is { IsCompleted: false })
        {
            return default;
        }
        bool unsaved = IsModified;
        (DiskStamp Stamp, int Version)? known = readAt is { } at && (unsaved || at.Version == Text.Version) ? at : null;
        int version = Text.Version;
        TextSnapshot held = unsaved ? Text.Saved : Text.Snapshot;
        string path = Path;
        bool binary = IsBinary;
        Encoding? chosen = Chosen;
        Encoding encoding = Encoding;
        TextSnapshot saved = Text.Saved;
        (DiskStamp? stamp, FileText? file, bool same, bool unanswered) = await (shared ? BackgroundWork.UnheldThread(Look) : BackgroundWork.Run(Look, cancel));
        if (unsaved || unanswered)
        {
            return new DiskLook(IsModified && !same ? stamp : null, unanswered);
        }
        // Typed into, or taken from disk by the watcher, while the disk was read: what the editor holds now stands.
        if (file is null || IsModified || Text.Version != version || Landing is { IsCompleted: false })
        {
            return default;
        }
        Take(file, same);
        ReadAt(stamp);
        return default;

        (DiskStamp? Stamp, FileText? File, bool Same, bool Unanswered) Look()
        {
            if (shared && ShareFiles.Look(path) is not ShareAnswer.There and var gone)
            {
                return (null, null, true, gone == ShareAnswer.Unreached);
            }
            try
            {
                DiskStamp? now = DiskStamp.Of(path);
                if (now is not { } found || known is { } kept && kept.Stamp.Holds(found))
                {
                    return (null, null, true, false);
                }
                FileText read = FromDisk(path, chosen, binary, encoding, saved);
                return (now, read, held.ToString() == read.Text, false);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return (null, null, true, false);
            }
        }
    }

    /// <summary>The disk's text taken, as one undoable step over only the lines that differ, unless it is the
    /// <paramref name="same"/> as the editor's; how it is stored taken either way. Whether the text changed. Nothing is taken of
    /// a file that became binary, or text again (<see cref="BecameOther"/>).</summary>
    private bool Take(FileText file, bool same)
    {
        if (file.IsBinary != IsBinary)
        {
            BecameOther?.Invoke(this, EventArgs.Empty);
            return false;
        }
        StoreAs(file);
        if (same)
        {
            return false;
        }
        DiskTaken over = new(Text.NextUndo, Text.Snapshot, Text.UndoPlace);
        // What the disk holds now is what even a read-only file shows.
        Text.IsReadOnly = false;
        try
        {
            Text.SetText(file.Text, Selections);
        }
        finally
        {
            FollowReadOnly();
        }
        Text.MarkSaved();
        if (file.Text.Contains('\n', StringComparison.Ordinal))
        {
            // Enter goes on writing the breaks the file has now.
            SetSeparator(SeparatorOf(file));
        }
        // Text written elsewhere may indent otherwise than what it replaced.
        detected = Language.Detect(file.Text);
        Choose(raise: true);
        Raise(nameof(IsModified));
        TookDisk?.Invoke(this, over);
        return true;
    }

    /// <summary>The text was taken from the disk as a step of undo, told with what it was made over.</summary>
    public event EventHandler<DiskTaken>? TookDisk;

    /// <summary>Whether a save ends the file with a line break where no .editorconfig sets <c>insert_final_newline</c> for
    /// it (Settings' Ensure a final line break on save).</summary>
    public Func<bool>? EnsuresFinalLineBreak { get; set; }

    /// <summary>Writes the file, first doing to its text what its .editorconfig asks of a save (trailing whitespace off every
    /// line without one of <paramref name="carets"/>, a final line break or none, else <see cref="EnsuresFinalLineBreak"/>'s,
    /// every break its <c>end_of_line</c>, as one undoable step) and in its <c>charset</c>; a line separator or encoding the
    /// person chose stays. Its folder, moved or deleted elsewhere, is made again only when <paramref name="makeFolder"/>. A
    /// file with no changes is written only <paramref name="overDisk"/>; a read-only one never, refused with why.</summary>
    public void Save(SelectionSet? carets = null, bool makeFolder = false, bool overDisk = false)
    {
        if (Asset is not null)
        {
            return;
        }
        if (IsWorkbook)
        {
            // Its tab's text is no workbook's: written, it would empty the file.
            throw new FileRefusedException(WorkspaceWords.WorkbookReadOnly(Name));
        }
        if (IsBinary)
        {
            // Its control characters are shown as signs: written, they would replace the bytes.
            throw new FileRefusedException(WorkspaceWords.BinaryReadOnly(Name));
        }
        if (ReadOnlyWhy is { } readOnly)
        {
            throw new FileRefusedException(readOnly);
        }
        if (!IsModified && !overDisk)
        {
            return;
        }
        if (!FoundPaths.IsRemote(Path))
        {
            ReadConventions();
        }
        string text = Text.Snapshot.ToString();
        SelectionSet kept = carets ?? Selections;
        LineSeparator? asked = separatorChosen ? null : Conventions.EndOfLine;
        bool? finalLineBreak = Conventions.FinalNewline ?? (EnsuresFinalLineBreak?.Invoke() == true ? true : null);
        if (TextEditing.Saving(text, kept, Conventions.TrimTrailingWhitespace, finalLineBreak, asked?.Held(), Text.LineEnding) is { } plan)
        {
            Text.BreakUndoGroup();
            Text.Edit(plan.Edits, kept, plan.Selections);
            Text.BreakUndoGroup();
        }
        if (asked is { } separator)
        {
            SetSeparator(separator);
        }
        FileEncoding? charset = encodingChosen ? null : Conventions.Charset;
        Write(charset?.Encoding ?? Encoding, charset?.Bom ?? HasBom, makeFolder, overDisk);
    }

    /// <summary>Writes the text as it stands, in an encoding and the file's line separator, and takes that as how the
    /// file is stored.</summary>
    private void Write(Encoding encoding, bool bom, bool makeFolder = false, bool overDisk = false) =>
        Wrote(Put(Text.Snapshot.ToString(), encoding, bom, crBreaks, makeFolder, overDisk));

    /// <summary>Writes a text to the file: how it was stored, and, on a share, its landing (<see cref="FileText.SaveOnShare"/>), which
    /// refuses to go over what something else wrote there unless <paramref name="overDisk"/>.</summary>
    private (FileText Written, Words? Converted, Task<Exception?>? Landing) Put(string text, Encoding encoding, bool bom, bool breaks, bool makeFolder, bool overDisk = false)
    {
        if (!FoundPaths.IsRemote(Path))
        {
            (FileText stored, Words? said) = FileText.Save(Path, text, encoding, bom, breaks, makeFolder);
            return (stored, said, null);
        }
        // The disk may hold what an earlier save still landing was over, where that one never lands.
        writtenOver = Landing is { IsCompleted: false } ? [.. writtenOver, Text.Saved] : [Text.Saved];
        IReadOnlyList<TextSnapshot> over = writtenOver;
        Encoding? chosen = Chosen;
        Encoding now = Encoding;
        return FileText.SaveOnShare(Path, text, encoding, bom, breaks, makeFolder, first: held =>
        {
            if (!overDisk && held is not null && (FileText.FromBytes(held, chosen) ?? FileText.Decode(held, now)) is var there && !over.Any(o => o.ToString() == there.Text))
            {
                throw new ChangedOnDiskException();
            }
        });
    }

    /// <summary>The texts a save still landing on a share may find on the disk: what the file held as each was made.</summary>
    private IReadOnlyList<TextSnapshot> writtenOver = [];

    /// <summary>Raised when a save that landed apart found the file changed on the disk by something else, and wrote nothing.</summary>
    public event EventHandler? Clashed;

    /// <summary>Takes how a write stored the file, which now holds the text, or will once the save lands.</summary>
    private void Wrote((FileText Written, Words? Converted, Task<Exception?>? Landing) write)
    {
        (FileText written, Words? converted, Task<Exception?>? apart) = write;
        StoreAs(written);
        // Written, the text is in the encoding it was written in.
        EncodingWarning = null;
        SaveMark was = Landing is { IsCompleted: false } ? landingFrom : Text.LastSave;
        Text.MarkSaved();
        Task<Exception?>? landing = apart ?? FileText.Landed(Path);
        if (landing is not null)
        {
            landingFrom = was;
            Landing = LandedAsync(landing, was, Text.Saved);
            IdeErrors.Observe(Landing);
        }
        // Told once its landing is known, by which who hears it keeps the text until then.
        Raise(nameof(IsModified));
        if (landing is null)
        {
            Saved?.Invoke(this, EventArgs.Empty);
        }
        if (converted is not null)
        {
            Converted?.Invoke(this, converted);
        }
    }

    /// <summary>A save on its way to the disk: once it lands, the save is told; once it never will, the text it wrote is
    /// unsaved again and why is said, unless a later save is on its way after it.</summary>
    private async Task<bool> LandedAsync(Task<Exception?> landing, SaveMark was, TextSnapshot written)
    {
        if (await landing is not { } refused)
        {
            Saved?.Invoke(this, EventArgs.Empty);
            return true;
        }
        if (ReferenceEquals(Text.Saved, written))
        {
            Text.MarkSaved(was);
            Raise(nameof(IsModified));
            if (refused is ChangedOnDiskException)
            {
                Clashed?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                WriteFailed?.Invoke(this, EditorWords.CouldNotBeSaved(Name, ShareFiles.IsAway(Path, refused) ? EditorWords.ShareAway(ShareFiles.ShareOf(Path)) : RefusedException.Of(refused)));
            }
        }
        return false;
    }

    /// <summary>Takes the text as unsaved again: what its last save wrote is gone, or lies where nobody will look.</summary>
    public void TakeUnsaved()
    {
        Text.MarkUnsaved();
        Raise(nameof(IsModified));
    }

    /// <summary>Takes how the file is stored now, unless that is what it has already in all but name (ASCII reads as
    /// UTF-8 but is the same bytes in Latin-1), so the next save writes it the same way.</summary>
    private void StoreAs(FileText file)
    {
        if (file.CrBreaks != crBreaks && file.Text.Contains('\n', StringComparison.Ordinal))
        {
            SetSeparator(SeparatorOf(file));
        }
        if (file.IsStoredAs(Encoding, HasBom))
        {
            return;
        }
        Encoding = file.Encoding;
        HasBom = file.HasBom;
        EncodingName = file.EncodingName;
        Raise(nameof(EncodingName));
        // The file may be stored otherwise under unsaved edits (a conversion on disk).
        FollowHeld(null);
    }
}

/// <summary>A file the editor will not open or write as asked, its words kept (<see cref="IWordedFailure"/>): the window
/// says why in the person's language, an agent and a log in English.</summary>
public sealed class FileRefusedException(Words why, Exception? inner = null) : IOException(why.English, inner), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A save not made as something else changed the file on the disk since it was last loaded or saved.</summary>
public sealed class ChangedOnDiskException() : IOException("The file changed on the disk");

/// <summary>A link the editor's banner offers after its notice: its words and what it does.</summary>
public sealed record NoticeAction(Words Text, Action Run);

/// <summary>What came of an open file's look at the disk (<see cref="OpenDocument.TakeDiskTextAsync"/>): the stamp of what another program
/// wrote under unsaved changes, which stand, null for none; and whether its share did not answer.</summary>
public readonly record struct DiskLook(DiskStamp? UnderUnsaved, bool Unanswered);

/// <summary>What open files that were to take the disk's text did not: those whose unsaved changes stand over what another program
/// wrote, each with the stamp of that, and those whose share did not answer in time, as they were last read.</summary>
public sealed record DiskLooks(IReadOnlyList<(OpenDocument Document, DiskStamp Written)> Unsaved, IReadOnlyList<OpenDocument> Unanswered);

/// <summary>A file's length and last write time on disk, and when they were found.</summary>
public readonly record struct DiskStamp(long Length, DateTime Written, DateTime Found)
{
    /// <summary>How long after its last write a file's time is trusted to show a second write: a coarse clock's tick (FAT's two
    /// seconds) could hide one made in it.</summary>
    private static readonly TimeSpan Racy = TimeSpan.FromSeconds(2);

    /// <summary>A file's stamp now, or null when there is none there.</summary>
    public static DiskStamp? Of(string path)
    {
        FileInfo info = new(path);
        return info.Exists ? Of(info) : null;
    }

    public static DiskStamp Of(FileInfo info) => new(info.Length, info.LastWriteTimeUtc, DateTime.UtcNow);

    /// <summary>Whether a file found as <paramref name="now"/> still holds what was read once this was found: its length and
    /// time the same, that time far enough before the read for no second write to hide in its tick.</summary>
    public bool Holds(DiskStamp now) => now.Length == Length && now.Written == Written && Found - Written > Racy;
}
