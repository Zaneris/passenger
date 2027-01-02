using System.Collections;
using System.Globalization;
using Passenger.App.Editors;
using Passenger.App.Settings;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages;
using Passenger.Languages.CSharp;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App.CSharp;

/// <summary>What a signpost's word says, which a press on it shows.</summary>
internal enum SignpostKind
{
    Usages,
    Inheriting,
    Authors,
}

/// <summary>A signpost's word as its row holds it: what it says, the declaration under it by its name and which of the
/// declarations of that name it is (as its counts are kept), for its authors the newest commit among them, and for usages
/// that could not be counted why not, whether only what is outside the code calls it, and how many generated code has. It holds no place in the text, so a row an edit only moved is kept as it was.</summary>
internal sealed record SignpostWord(SignpostKind Kind, string Name, int Nth, BlameLine? Commit = null, Words? Uncounted = null, bool Outside = false, int Generated = 0);

/// <summary>A Blazor component's word: where it runs, and the place that sets it; none for one nothing makes interactive or several places set.</summary>
internal sealed record ComponentWord(BlazorMode Mode);

/// <summary>A complexity word: its function by name and which of the functions of that name it is, and its score.</summary>
internal sealed record ComplexityWord(string Name, int Nth, int Score);

/// <summary>Signposts: a row above each C# type and member of a file shown, a Razor file's <c>@code</c> too, saying how many places of the person's own code use it, what implements,
/// overrides or derives from it, and who changed it most (its file's one blame, <see cref="VcsController.BlameOf"/>), a word
/// pressed to see them; what a test runner calls (<see cref="Declared.ByRunner"/>) says nothing of having no usages. Once anything is known of a file, a row stands for every declaration its parse finds, so the code
/// never moves again as counts come; those on screen are counted by the extension as typing, scrolling and folding pause,
/// a screen's worth a request (<see cref="AtOnce"/>), a count kept by its declaration's name until counted again. A row's
/// words are made as it is first read (drawn, pressed, asked for), its authors read from the blame then, and kept by its
/// declaration until what they say changes, so a pause, an answer or a blame costs the rows it reached that someone has
/// seen. A UI-thread object of the window's.</summary>
internal sealed class Signposts
{
    /// <summary>How many rows past those on screen are counted, so a short scroll finds them counted.</summary>
    private const int Beyond = 20;

    /// <summary>How many declarations one request asks the server to count at most, a screen's worth: however many a screen
    /// of folded code holds, the server is asked for them in turn, those nearest a caret first.</summary>
    public const int AtOnce = 32;

    private readonly EditorArea editors;
    private readonly Func<CSharpService?> csharp;
    private readonly Debounce pause;

    /// <summary>The rest after C# files no editor holds were written on disk, after which the server takes them in before
    /// they are counted again (<see cref="Written"/>).</summary>
    private readonly Debounce writes;
    private ProjectSession session;
    private readonly Dictionary<OpenDocument, Kept> kept = [];
    private AppSettings settings;
    private CancellationTokenSource? counting;

    /// <summary>How many times the C# files, the XAML or the server's projects changed: a count from before a change is asked again.</summary>
    private int generation;

    /// <summary>How many counts in a row the server cancelled or refused as stale, each asked again at the next pause up to
    /// <see cref="AskedAgain"/> times.</summary>
    private int stale;

    /// <summary>How many times in a row a count the server cancelled is asked again before the next change does.</summary>
    private const int AskedAgain = 5;

    /// <summary>The words of a declaration's row while its counts are on their way.</summary>
    private static readonly IReadOnlyList<RowAboveWord> Unsaid = [new RowAboveWord("…")];

    /// <summary>The rows a pause sets in the place of a run of those standing.</summary>
    private readonly List<RowAbove> replacing = [];

    /// <summary>The runs of lines an editor shows, as a pause reads them.</summary>
    private readonly List<(int First, int Last)> sight = [];

    /// <summary>The declarations in sight a pause has yet to count, each by its place among the file's and how many lines
    /// it stands from the caret of an editor showing it.</summary>
    private readonly List<(int Away, int Index)> uncounted = [];

    /// <summary>The places among the file's declarations of those a request takes.</summary>
    private readonly HashSet<int> taken = [];

    /// <summary>For a C# file whose symbols may be used where its server can't see, what finds those uses of the symbol at
    /// an offset beside the places the server counted; null for any other file.</summary>
    public Func<OpenDocument, Task<Func<LspDocument, int, IReadOnlyList<LspLocation>, Task<IReadOnlyList<LspLocation>>>?>>? UsedBeside { get; init; }

    /// <summary>The test attributes a C# file's project derives from a framework's (<see cref="Testing.TestFinder.AttributesOf"/>).</summary>
    public Func<string, IReadOnlySet<string>>? TestAttributes { get; init; }

    /// <summary>Why a file's uses can't be counted whole (<see cref="ProjectSession.WhyUsesUncounted"/>), said in the place of
    /// every count of it; null where they can.</summary>
    public Func<OpenDocument, Words?>? Uncountable { get; init; }

    public Signposts(EditorArea editors, Func<CSharpService?> csharp, ProjectSession session, AppSettings settings)
    {
        this.editors = editors;
        this.csharp = csharp;
        this.session = session;
        this.settings = settings;
        pause = new Debounce(TypingPauses.Signposts, ShowAsync);
        writes = new Debounce(TypingPauses.Signposts, TakeInWrittenAsync);
        editors.Opened += (_, document) => Track(document);
        editors.Closed += (_, document) => Forget(document);
        editors.ActiveChanged += (_, _) => Soon();
        editors.ForEachEditor(editor =>
        {
            editor.ScrollChanged += (_, _) => Soon();
            editor.FoldsToggled += (_, _) => Soon();
        });
        session.Blamed += OnBlamed;
        foreach (OpenDocument document in editors.Documents)
        {
            Track(document);
        }
    }

    /// <summary>Follows the window's session from now, each file by the Git of the repository it lies in, the files it keeps blamed for their authors.</summary>
    public void Bind(ProjectSession next)
    {
        UiThread.Check();
        session.Blamed -= OnBlamed;
        session = next;
        session.Blamed += OnBlamed;
        foreach (OpenDocument document in kept.Keys)
        {
            session.GitOf(document).WantBlame(document, IsOn && settings.SignpostAuthors);
        }
    }

    /// <summary>A XAML file open was typed in, whose bindings are counted among the usages of the C# they name: the counts on screen are asked again at the next pause, and those of a file not in sight as it is shown.</summary>
    private void OnMarkupChanged(object? sender, DocumentChangedEventArgs change)
    {
        generation++;
        stale = 0;
        foreach (OpenDocument document in kept.Keys)
        {
            if (IsShown(document))
            {
                Soon();
                return;
            }
        }
    }

    private void OnBlamed(object? sender, OpenDocument document)
    {
        if (kept.TryGetValue(document, out Kept? known))
        {
            known.Blamed++;
            Set(document, known);
        }
    }

    private bool CountsOrAuthors => settings.SignpostUsages || settings.SignpostInheriting || settings.SignpostAuthors;

    /// <summary>Whether any part of a signpost shows.</summary>
    private bool IsOn => settings.Signposts && (CountsOrAuthors || settings.SignpostComplexity);

    /// <summary>Takes in the settings as they stand: where the signposts' changed, shown again and counted again, as a count
    /// turned on was not asked for before, every row gone when off.</summary>
    public void Follow(AppSettings next)
    {
        UiThread.Check();
        bool same = settings.Signposts == next.Signposts && settings.SignpostUsages == next.SignpostUsages
            && settings.SignpostInheriting == next.SignpostInheriting && settings.SignpostAuthors == next.SignpostAuthors
            && settings.SignpostComplexity == next.SignpostComplexity
            && settings.SignpostComplexityMinimum == next.SignpostComplexityMinimum
            && settings.SignpostComplexityYellowFrom == next.SignpostComplexityYellowFrom
            && settings.SignpostComplexityRedFrom == next.SignpostComplexityRedFrom;
        bool minimumChanged = settings.SignpostComplexityMinimum != next.SignpostComplexityMinimum;
        settings = next;
        if (same)
        {
            return;
        }
        foreach ((OpenDocument component, BlazorMode? mode) in placed)
        {
            PlaceRow(component, mode);
        }
        foreach ((OpenDocument document, Kept known) in kept)
        {
            session.GitOf(document).WantBlame(document, IsOn && settings.SignpostAuthors);
            known.LetGoOfRows();
            if (!settings.Signposts || !settings.SignpostComplexity)
            {
                HideComplexity(document, known);
            }
            else if (minimumChanged && known.Version == document.Text.Version)
            {
                RefreshComplexity(document, known);
            }
            if (IsOn)
            {
                Set(document, known);
            }
            else
            {
                RowAboveList rows = document.Decorations.RowsAbove;
                int placedRows = PlacedRows(rows);
                document.Decorations.SetRowsAbove(rows.Replaced(placedRows, rows.Count - placedRows, []));
            }
        }
        if (IsOn)
        {
            Recount();
            return;
        }
        counting?.Cancel();
        pause.Stop();
        writes.Stop();
    }

    /// <summary>Every file's signposts said again in the language put in force, as Settings previews or applies it.</summary>
    public void FollowLanguage()
    {
        UiThread.Check();
        foreach ((OpenDocument component, BlazorMode? mode) in placed)
        {
            PlaceRow(component, mode);
        }
        if (!IsOn)
        {
            return;
        }
        foreach ((OpenDocument document, Kept known) in kept)
        {
            known.LetGoOfRows();
            Set(document, known);
        }
    }

    /// <summary>The counts asked again soon, every one of them: the server loaded projects, or a C# file or XAML changed.</summary>
    public void Recount()
    {
        generation++;
        stale = 0;
        Soon();
    }

    /// <summary>C# files no editor holds were written on disk (a pull, a branch switch, another program's edit), which the
    /// server holds as they were until it takes them in: once the writes rest, every count is asked again each time the
    /// server is found to have taken more in, those on screen at once, so a burst it takes in at once costs one recount.</summary>
    public void Written()
    {
        if (IsOn && (settings.SignpostUsages || settings.SignpostInheriting) && kept.Count > 0)
        {
            writes.Restart();
        }
    }

    /// <summary>Follows what was written on disk until the server has taken it in, counting again as it does
    /// (<see cref="CSharpService.FollowWrittenAsync"/>): the rest's work holds the window's quiet for its first look alone.</summary>
    private async Task TakeInWrittenAsync()
    {
        if (!IsOn || csharp() is not { IsReady: true } service)
        {
            return;
        }
        await service.FollowWrittenAsync(Recount);
    }

    /// <summary>The Blazor components shown, each with where it runs as last read.</summary>
    private readonly Dictionary<OpenDocument, BlazorMode?> placed = [];

    /// <summary>The row above a Razor component's first line says where it runs and what sets that; none where nobody can say.</summary>
    public void Place(OpenDocument document, BlazorMode? mode)
    {
        UiThread.Check();
        placed[document] = mode;
        PlaceRow(document, mode);
    }

    private void PlaceRow(OpenDocument document, BlazorMode? mode)
    {
        IReadOnlyList<RowAbove> rows = settings.Signposts && mode is not null ? [new RowAbove(0, [new RowAboveWord(RunsWords(document, mode).Shown, new ComponentWord(mode))])] : [];
        RowAboveList standing = document.Decorations.RowsAbove;
        int stood = PlacedRows(standing);
        if (rows.Count != stood || rows is [var row] && !row.DrawnAlike(standing[0]))
        {
            document.Decorations.SetRowsAbove(standing.Replaced(0, stood, rows));
        }
    }

    /// <summary>How many of a file's rows, the first, say where its component runs: one or none, over those of what it declares.</summary>
    private static int PlacedRows(RowAboveList rows) => rows.Count > 0 && rows[0].Words is not KeptRow && rows[0].Words is [{ Data: ComponentWord }, ..] ? 1 : 0;

    /// <summary>Where a component runs, and the file that sets it.</summary>
    private static Words RunsWords(OpenDocument document, BlazorMode mode)
    {
        if (mode.Runs == BlazorRuns.Static)
        {
            return AssistWords.ComponentStatic;
        }
        Words where = mode.Runs switch
        {
            BlazorRuns.Server => AssistWords.ComponentOnServer,
            BlazorRuns.Auto => AssistWords.ComponentAuto,
            _ => AssistWords.ComponentInBrowser,
        };
        if (mode.SetBy is not { } by)
        {
            return where;
        }
        return PathNames.Same(PathNames.Canonical(by.Path), document.Path) ? AssistWords.ComponentSetHere(where) : AssistWords.ComponentSetBy(where: where, file: Words.Verbatim(Path.GetFileName(by.Path)));
    }

    /// <summary>The counts asked again soon: the text, the scroll or what is shown changed, or the server came to answer for a
    /// file (ready, or a file opened in it), which a count asked before it was could not be.</summary>
    public void Soon()
    {
        if (IsOn && kept.Count > 0)
        {
            pause.Restart();
        }
    }

    /// <summary>What a rest over a signpost's word shows.</summary>
    public static Words? HoverOf(RowAboveWord word) => word.Data switch
    {
        SignpostWord { Kind: SignpostKind.Authors, Commit: { IsCommitted: true } commit } =>
            Clauses.Below(Words.Verbatim($"{commit.Short} {commit.Summary}"), Clauses.Beside(Words.Verbatim(commit.Author), Moments.Words(commit.Time, MomentParts.Long))),
        ComplexityWord complexity => AssistWords.ComplexityTip(Words.Verbatim(complexity.Name), complexity.Score),
        SignpostWord { Uncounted: not null } uncounted => UncountedWhy(uncounted),
        SignpostWord { Generated: > 0 } made => AssistWords.GeneratedUsagesTip(made.Generated, Words.Verbatim(made.Name)),
        SignpostWord { Outside: true } outside => AssistWords.CalledFromOutsideTip(Words.Verbatim(outside.Name)),
        ComponentWord { Mode.SetBy: not null } => AssistWords.ComponentSetTip,
        _ => null,
    };

    /// <summary>Why a word in the place of a count says it was not counted, by what it would count; null for any other word.</summary>
    public static Words? UncountedWhy(SignpostWord word) => word.Uncounted is not { } why ? null
        : word.Kind == SignpostKind.Inheriting ? Refusals.InheritingUnread(word.Name, why) : Refusals.UsagesUnread(word.Name, why);

    /// <summary>Shows one function's increments at the ends of its lines, or hides them if it was already chosen; nothing
    /// while the text changed since its file was last read.</summary>
    public void ToggleComplexity(TextDocument text, ComplexityWord word)
    {
        UiThread.Check();
        if (!settings.Signposts || !settings.SignpostComplexity
            || editors.Documents.FirstOrDefault(document => document.Text == text) is not { } document
            || !kept.TryGetValue(document, out Kept? known) || known.Version != text.Version
            || FunctionOf(known, word) is not { } function || function.Score < settings.SignpostComplexityMinimum)
        {
            return;
        }
        bool sameFunction = IsExpanded(known, function);
        HideComplexity(document, known);
        if (!sameFunction)
        {
            known.ExpandedComplexity = (text.AnchorAt(function.Offset, AnchorGravity.After), function.Name);
            SetComplexityLines(document, function);
        }
    }

    /// <summary>Whether what each line of a function adds to its complexity shows at the lines' ends.</summary>
    public bool ShowsComplexity(TextDocument text, ComplexityWord word)
    {
        UiThread.Check();
        return editors.Documents.FirstOrDefault(document => document.Text == text) is { } document && kept.TryGetValue(document, out Kept? known)
            && FunctionOf(known, word) is { } function && IsExpanded(known, function);
    }

    private static bool IsExpanded(Kept known, FunctionComplexity function) =>
        known.ExpandedComplexity is { } expanded && expanded.Place.Offset == function.Offset && expanded.Name == function.Name;

    private static void SetComplexityLines(OpenDocument document, FunctionComplexity function) =>
        document.ComplexityAnnotations = [.. function.Lines.Select(line => new LineAnnotation(line.Line, string.Create(CultureInfo.InvariantCulture, $"+{line.Points}"), LineAnnotationLook.Muted))];

    private static void HideComplexity(OpenDocument document, Kept known)
    {
        known.ExpandedComplexity?.Place.Remove();
        known.ExpandedComplexity = null;
        document.ComplexityAnnotations = [];
    }

    /// <summary>Finds the chosen function in the new parse after its name's offset has moved with the text.</summary>
    private void RefreshComplexity(OpenDocument document, Kept known)
    {
        if (known.ExpandedComplexity is not { } expanded)
        {
            return;
        }
        int offset = expanded.Place.Offset;
        FunctionComplexity? found = null;
        foreach (Scored scored in known.Complexity ?? [])
        {
            if (scored.Function.Offset == offset && scored.Function.Name == expanded.Name)
            {
                found = scored.Function;
                break;
            }
        }
        if (found is { } function && function.Score >= settings.SignpostComplexityMinimum)
        {
            SetComplexityLines(document, function);
        }
        else
        {
            HideComplexity(document, known);
        }
    }

    private void Track(OpenDocument document)
    {
        if (document.Language == Language.Xaml)
        {
            document.Text.Changed -= OnMarkupChanged;
            document.Text.Changed += OnMarkupChanged;
            return;
        }
        if (document.Language != Language.CSharp && document.Language != Language.Razor || kept.ContainsKey(document))
        {
            return;
        }
        Kept known = new(() =>
        {
            document.ComplexityAnnotations = [];
            Recount();
        });
        kept[document] = known;
        document.Text.Changed += known.OnChanged;
        session.GitOf(document).WantBlame(document, IsOn && settings.SignpostAuthors);
        Soon();
    }

    private void Forget(OpenDocument document)
    {
        document.Text.Changed -= OnMarkupChanged;
        placed.Remove(document);
        if (kept.Remove(document, out Kept? known))
        {
            document.Text.Changed -= known.OnChanged;
            HideComplexity(document, known);
            session.GitOf(document).WantBlame(document, false);
        }
    }

    /// <summary>The rows of every C# file shown, from their parse as the text stands, then the counts of the declarations on
    /// screen not yet counted for it, a request at a time; a later pause cancels this one.</summary>
    private async Task ShowAsync()
    {
        counting?.Cancel();
        if (!IsOn)
        {
            return;
        }
        CancellationTokenSource mine = counting = new CancellationTokenSource();
        foreach ((OpenDocument document, Kept known) in kept.ToList())
        {
            if (!IsShown(document) || mine.IsCancellationRequested)
            {
                continue;
            }
            await ShowAsync(document, known, mine.Token);
        }
    }

    private async Task ShowAsync(OpenDocument document, Kept known, CancellationToken cancel)
    {
        int version = document.Text.Version;
        if (await ParsedAsync(document, known, cancel) is not { } parsed || cancel.IsCancellationRequested || version != document.Text.Version)
        {
            return;
        }
        bool withComplexity = settings.SignpostComplexity;
        IReadOnlySet<string>? attributes = TestAttributes?.Invoke(document.Path);
        if (!ReferenceEquals(known.Parsed, parsed) || (known.Complexity is not null) != withComplexity || !SameAttributes(known.TestAttributes, attributes))
        {
            Declared[] declarations;
            Scored[]? complexity;
            FileComplexity? scored;
            FileComplexity? before = known.Scored;
            try
            {
                (declarations, complexity, scored) = await BackgroundWork.Run(() => Read(parsed, attributes, withComplexity ? before : null, withComplexity, cancel), cancel);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                return;
            }
            if (cancel.IsCancellationRequested || version != document.Text.Version || !kept.ContainsKey(document)
                || !IsOn || withComplexity != settings.SignpostComplexity)
            {
                return;
            }
            known.Parsed = parsed;
            known.TestAttributes = attributes;
            known.Declarations = declarations;
            known.Complexity = complexity;
            known.Scored = scored;
            known.Version = version;
            RefreshComplexity(document, known);
        }
        Set(document, known);
        if (!(settings.SignpostUsages || settings.SignpostInheriting) || csharp() is not { IsReady: true } service || service.For(document)?.Lsp is not { } lsp)
        {
            return;
        }
        // A library's code the server writes apart from the solution: nothing of the solution's is counted in it.
        if (MetadataAsSource.HoldsDocument(lsp.Uri))
        {
            return;
        }
        // A project that may use the file's code did not load: a count leaving its uses out would read as the whole.
        if (Uncountable?.Invoke(document) is { } unloaded)
        {
            if (known.Refused is not { } was || !Equals(was.Why, unloaded))
            {
                known.Refused = (unloaded, generation);
                Set(document, known);
            }
            return;
        }
        Func<LspDocument, int, IReadOnlyList<LspLocation>, Task<IReadOnlyList<LspLocation>>>? beside = settings.SignpostUsages && UsedBeside is { } used ? await used(document) : null;
        if (cancel.IsCancellationRequested || version != document.Text.Version || !kept.ContainsKey(document))
        {
            return;
        }
        int asking = generation;
        // A request at a time, each for the declarations nearest a caret still to count, until none in sight is left.
        while (asking == generation && known.Refused?.Generation != asking && NextToCount(document, known, asking) is { Count: > 0 } asked)
        {
            IReadOnlyList<Passenger.Roslyn.Extension.SignpostCount> counts;
            LanguageServer.NobodyWaits();
            try
            {
                counts = await lsp.SignpostsAsync([.. asked.Select(a => a.Declaration.NameOffset)], settings.SignpostUsages, settings.SignpostInheriting,
                    places: beside is not null, cancel: cancel);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                return;
            }
            catch (LanguageServerFailed failed)
            {
                // Gone with the server, its start makes it ready again; made stale by a change the server took in, asked again.
                if ((failed.Cancelled || failed.Outdated) && stale++ < AskedAgain)
                {
                    Soon();
                }
                else if (!failed.Cancelled && !failed.Outdated && !failed.Ended && !failed.PortTaken && kept.ContainsKey(document) && version == document.Text.Version)
                {
                    // Refused: the rows say so until a change is counted, never a count from elsewhere; a library's read where it lies says nothing.
                    known.Refused = (lsp.IsLibraryCode ? null : failed.Why, asking);
                    Set(document, known);
                }
                return;
            }
            if (cancel.IsCancellationRequested || version != document.Text.Version || !kept.ContainsKey(document) || counts.Count != asked.Count)
            {
                return;
            }
            known.Refused = null;
            for (int i = 0; i < asked.Count; i++)
            {
                // Counted once the uses beside are in too, so a pause that drops those counts it again.
                known.Counts[asked[i].Key] = beside is null ? new Counted(counts[i].Usages, counts[i].Inheriting, asking, counts[i].Generated, counts[i].Outside)
                    : new Counted(UsagesMeanwhile(known, asked[i].Key, counts[i].Usages), counts[i].Inheriting, Counted.Partly, counts[i].Generated, counts[i].Outside);
            }
            Set(document, known);
            if (beside is not null && !await CountBesideAsync(document, known, lsp, beside, asked, counts, version, asking, cancel))
            {
                return;
            }
            stale = 0;
        }
    }

    /// <summary>A file's C# as its text stands: a C# file's parse, or that of a Razor file's <c>@code</c> where Razor's parser finds
    /// it (<see cref="RazorCode"/>), its places the file's own; null where the text moved on or no server can say.</summary>
    private async Task<ParsedText?> ParsedAsync(OpenDocument document, Kept known, CancellationToken cancel)
    {
        TextSnapshot text = document.Text.Snapshot;
        if (document.Syntax is { } syntax)
        {
            ParsedText current = await syntax.CurrentAsync();
            return ReferenceEquals(current.Text, document.Text.Snapshot) ? current : null;
        }
        if (known.Markup is { } read && read.Text == text)
        {
            return read.Code;
        }
        if (csharp() is not { IsReady: true } service)
        {
            return null;
        }
        try
        {
            Passenger.Roslyn.Extension.RazorPartsRead parts = await service.RazorPartsAsync(text, document.Path.EndsWith(RazorFiles.Component, StringComparison.OrdinalIgnoreCase), cancel);
            ParsedText code = await BackgroundWork.Run(() => SafeDeletion.Parse(RazorCode.In(text, parts.Code), CSharpParsing.Default), cancel);
            known.Markup = (text, code);
            return code;
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>What a declaration says of its usages once the server counted them and the uses beside the server's are still
    /// looked for: what it says already, which may hold some of those, else the server's count. With none counted it says
    /// nothing yet, never that nothing uses it.</summary>
    private static int? UsagesMeanwhile(Kept known, (string, int) key, int? served) =>
        known.Counts.TryGetValue(key, out Counted counted) && counted.Usages is { } said ? said : served is 0 ? null : served;

    /// <summary>Adds to the counts just set the uses Passenger finds beside the server's (<see cref="UsedBeside"/>), a
    /// declaration at a time once the server's have landed, so no finder of Passenger's holds a signpost back; false where
    /// the text or the counting moved on or the server failed one, which leaves those not yet looked for among the
    /// declarations the next pause counts.</summary>
    private async Task<bool> CountBesideAsync(OpenDocument document, Kept known, LspDocument lsp, Func<LspDocument, int, IReadOnlyList<LspLocation>, Task<IReadOnlyList<LspLocation>>> beside,
        List<Declared> asked, IReadOnlyList<Passenger.Roslyn.Extension.SignpostCount> counts, int version, int asking, CancellationToken cancel)
    {
        bool whole = true;
        bool outdated = false;
        for (int i = 0; i < asked.Count; i++)
        {
            IReadOnlyList<LspLocation>? found = [];
            if (counts[i] is { Usages: not null, Places: { } places })
            {
                try
                {
                    found = await beside(lsp, asked[i].Declaration.NameOffset, [.. places.Select(LspDocument.Located)]);
                }
                catch (LanguageServerFailed failed)
                {
                    found = null;
                    outdated |= failed.Cancelled || failed.Outdated;
                }
            }
            if (cancel.IsCancellationRequested || version != document.Text.Version || !kept.ContainsKey(document) || asking != generation)
            {
                return false;
            }
            if (found is null)
            {
                whole = false;
                continue;
            }
            Counted counted = new(counts[i].Usages + found.Count, counts[i].Inheriting, asking, counts[i].Generated, counts[i].Outside);
            bool moved = known.Counts[asked[i].Key].Usages != counted.Usages;
            known.Counts[asked[i].Key] = counted;
            if (moved)
            {
                Set(document, known);
            }
        }
        // Made stale by a change the server took in, looked for again soon; else at the next pause.
        if (outdated && stale++ < AskedAgain)
        {
            Soon();
        }
        return whole;
    }

    /// <summary>The declarations a pause counts next: those on the rows the editors showing the file show, and a few rows
    /// past them, not counted yet for <paramref name="asking"/>, the nearest a caret first, <see cref="AtOnce"/> at most.
    /// A declaration a fold hides waits until it shows.</summary>
    private List<Declared> NextToCount(OpenDocument document, Kept known, int asking)
    {
        Declared[] declared = known.Declarations;
        uncounted.Clear();
        foreach (EditorGroup group in editors.Groups)
        {
            if (group.Editor is not { IsVisible: true } editor || editor.Document != document.Text)
            {
                continue;
            }
            int caret = editor.CaretPosition.Line;
            sight.Clear();
            editor.AddLinesShown(Beyond, sight);
            foreach ((int first, int last) in sight)
            {
                for (int i = Sorted.FirstAtOrAfter(declared.AsSpan(), static d => d.Declaration.Line, first); i < declared.Length && declared[i].Declaration.Line <= last; i++)
                {
                    if (!(known.Counts.TryGetValue(declared[i].Key, out Counted counted) && counted.Generation == asking))
                    {
                        uncounted.Add((Math.Abs(declared[i].Declaration.Line - caret), i));
                    }
                }
            }
        }
        uncounted.Sort();
        List<Declared> next = new(Math.Min(AtOnce, uncounted.Count));
        taken.Clear();
        foreach ((_, int index) in uncounted)
        {
            // A declaration two editors show is listed for each, and counted once, as near as its nearer caret.
            if (next.Count < AtOnce && taken.Add(index))
            {
                next.Add(declared[index]);
            }
        }
        return next;
    }

    /// <summary>Whether an editor in sight shows a file.</summary>
    private bool IsShown(OpenDocument document)
    {
        foreach (EditorGroup group in editors.Groups)
        {
            if (group.Editor is { IsVisible: true } editor && editor.Document == document.Text)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A file's rows above its declarations, each with what is known of it, for the text as it was parsed. Each row's
    /// words are those kept for its declaration where nothing they say changed, and only the runs of rows that differ from
    /// those standing are set in their place, so the rows an edit only moved stay as they stand; a row nobody has read yet
    /// takes what it now says as it stands, its words made when it is read.</summary>
    private void Set(OpenDocument document, Kept known)
    {
        if (known.Version != document.Text.Version || !IsOn)
        {
            return;
        }
        IReadOnlyList<BlameLine>? blame = settings.SignpostAuthors ? session.GitOf(document).BlameOf(document) : null;
        if (blame is null)
        {
            // The authors kept are read again from the next blame there is.
            known.Blamed++;
        }
        known.Blame = (blame, known.Blamed);
        Wanted wanted = new(CountsOrAuthors ? known.Declarations : [], settings.SignpostComplexity ? known.Complexity ?? [] : []);
        bool said = blame is not null || AnyCounted(known, wanted.Declarations);
        int moved = document.Text.Snapshot.LineCount - known.Lines;
        int stamp = ++known.Sets;
        RowAboveList standing = document.Decorations.RowsAbove;
        RowAboveList next = standing;
        replacing.Clear();
        // The place in the rows standing of the first of a run of them that differs, and what the runs set so far moved the rest.
        int from = -1;
        int shift = 0;
        int at = 0;
        using IEnumerator<RowAbove> stood = standing.GetEnumerator();
        bool standingRow = stood.MoveNext();
        if (PlacedRows(standing) == 1)
        {
            // Where a component runs is said apart from what it declares.
            at++;
            standingRow = stood.MoveNext();
        }
        bool wantedRow = NextWanted(known, ref wanted, blame, said, moved, stamp, out RowAbove row);
        while (standingRow || wantedRow)
        {
            RowAbove was = standingRow ? stood.Current : default;
            if (standingRow && wantedRow && was.Offset == row.Offset && Alike(was.Words, row.Words))
            {
                Replace(at);
                at++;
                standingRow = stood.MoveNext();
                wantedRow = NextWanted(known, ref wanted, blame, said, moved, stamp, out row);
                continue;
            }
            from = from < 0 ? at : from;
            bool goes = standingRow && (!wantedRow || was.Offset <= row.Offset);
            bool comes = wantedRow && (!standingRow || row.Offset <= was.Offset);
            if (goes)
            {
                at++;
                standingRow = stood.MoveNext();
            }
            if (comes)
            {
                replacing.Add(row);
                wantedRow = NextWanted(known, ref wanted, blame, said, moved, stamp, out row);
            }
        }
        Replace(at);
        if (known.Rows.Count > wanted.Rows)
        {
            foreach ((RowKey key, KeptRow held) in known.Rows)
            {
                if (held.Stamp != stamp)
                {
                    known.Rows.Remove(key);
                }
            }
        }
        known.Touched = null;
        known.Lines = document.Text.Snapshot.LineCount;
        if (!ReferenceEquals(next, standing))
        {
            document.Decorations.SetRowsAbove(next);
        }

        // The run of rows standing that differ, up to the one at a place in them, in the place of those wanted there.
        void Replace(int to)
        {
            if (from >= 0)
            {
                next = next.Replaced(from + shift, to - from, replacing);
                shift += replacing.Count - (to - from);
                replacing.Clear();
                from = -1;
            }
        }
    }

    /// <summary>The next row the file's rows hold, in offset order: a declaration's and the functions' at one place, those
    /// saying nothing passed over; false once there are no more.</summary>
    private bool NextWanted(Kept known, ref Wanted wanted, IReadOnlyList<BlameLine>? blame, bool said, int moved, int stamp, out RowAbove row)
    {
        Declared[] declarations = wanted.Declarations;
        Scored[] functions = wanted.Functions;
        while (wanted.Declaration < declarations.Length || wanted.Function < functions.Length)
        {
            int declaredAt = wanted.Declaration < declarations.Length ? declarations[wanted.Declaration].Declaration.LineCode : int.MaxValue;
            int scoredAt = wanted.Function < functions.Length ? functions[wanted.Function].Function.RowOffset : int.MaxValue;
            int offset = Math.Min(declaredAt, scoredAt);
            Declared? declared = declaredAt == offset ? declarations[wanted.Declaration++] : null;
            int first = wanted.Function;
            while (wanted.Function < functions.Length && functions[wanted.Function].Function.RowOffset == offset)
            {
                wanted.Function++;
            }
            wanted.Rows++;
            if (WordsOf(known, declared, new ArraySegment<Scored>(functions, first, wanted.Function - first), blame, said, moved, stamp) is { } words)
            {
                row = new RowAbove(offset, words);
                return true;
            }
        }
        row = default;
        return false;
    }

    /// <summary>The row at one place, of its declaration and the functions there: the one kept for it where what it says is
    /// as it was, or where nobody has read it yet, which then says what it now does; else one made in its place, as unread;
    /// null where the row says nothing.</summary>
    private KeptRow? WordsOf(Kept known, Declared? declared, ArraySegment<Scored> functions, IReadOnlyList<BlameLine>? blame,
        bool said, int moved, int stamp)
    {
        RowKey key = declared is { } declaration ? new RowKey(declaration.Declaration.Name, declaration.Nth, Function: false)
            : new RowKey(functions[0].Function.Name, functions[0].Nth, Function: true);
        if (!known.Rows.TryGetValue(key, out KeptRow? held))
        {
            known.Rows.Add(key, held = new KeptRow(this, known));
        }
        held.Stamp = stamp;
        int? usages = null;
        int? inheriting = null;
        int generated = 0;
        bool outside = false;
        Words? uncounted = null;
        Heritage heritage = Heritage.None;
        if (declared is { } d)
        {
            known.Counts.TryGetValue(d.Key, out Counted counted);
            heritage = d.Declaration.Heritage;
            if (known.Refused is { } refused)
            {
                uncounted = (settings.SignpostUsages && !d.ByRunner) || (settings.SignpostInheriting && heritage != Heritage.None) ? refused.Why : null;
            }
            else
            {
                usages = settings.SignpostUsages && !(d.ByRunner && counted.Usages is 0) ? counted.Usages : null;
                (generated, outside) = usages is null ? default : (counted.Generated, usages is 0 && counted.Outside);
                inheriting = settings.SignpostInheriting && heritage != Heritage.None ? counted.Inheriting : null;
            }
        }
        if (declared is { ByRunner: true })
        {
            // No row waits for a count that says nothing: it comes only where something uses the test after all.
            said = blame is not null || (said && settings.SignpostInheriting && heritage != Heritage.None);
        }
        int minimum = settings.SignpostComplexityMinimum;
        bool shared = functions.Count > 1;
        bool scored = Scores(held, functions, minimum);
        if (held.IsRead)
        {
            StretchAuthors? authors = declared is { } named && blame is not null ? AuthorsOf(known, held, named.Declaration, blame, moved) : null;
            if (held.Usages == usages && held.Generated == generated && held.Outside == outside && Equals(held.Uncounted, uncounted) && held.Inheriting == inheriting && held.Heritage == heritage && Equals(held.Authors, authors)
                && held.Said == said && held.Shared == shared && scored)
            {
                return held.Says ? held : null;
            }
            // Someone read what it said, which stands: a row of its own says what it says now, its authors as just read.
            known.Rows[key] = held = new KeptRow(this, known) { Stamp = stamp, Read = held.Read, Blamed = held.Blamed, First = held.First, Last = held.Last, Scores = held.Scores };
        }
        if (declared is { } unread && blame is not null && !Stands(known, held, unread.Declaration, moved))
        {
            // Its authors are read from the blame as it now stands once someone reads the row.
            held.Blamed = -1;
        }
        held.Declared = declared;
        held.Usages = usages;
        held.Generated = generated;
        held.Outside = outside;
        held.Uncounted = uncounted;
        held.Inheriting = inheriting;
        held.Heritage = heritage;
        held.Said = said;
        held.Shared = shared;
        held.WithAuthors = declared is not null && blame is not null;
        if (!scored)
        {
            List<(string Name, int Nth, int Score)> scores = [];
            foreach (Scored function in functions)
            {
                if (function.Function.Score >= minimum)
                {
                    scores.Add((function.Function.Name, function.Nth, function.Function.Score));
                }
            }
            held.Scores = [.. scores];
        }
        return held.Says ? held : null;
    }

    /// <summary>A row's words, as it is first read: its declaration's counts, its authors from the file's blame as last set
    /// (those read for it before where they still stand), and its functions' scores; the words of a declaration with nothing
    /// to say yet while its counts are on their way.</summary>
    private IReadOnlyList<RowAboveWord> Made(Kept known, KeptRow row)
    {
        List<RowAboveWord>? words = null;
        if (row.Declared is { } named)
        {
            string name = named.Declaration.Name;
            if (row.Usages is int used)
            {
                (words ??= []).Add(new RowAboveWord(SignpostDeclarations.Usages(used, row.Generated, row.Outside).Shown,
                    new SignpostWord(SignpostKind.Usages, name, named.Nth, Outside: row.Outside, Generated: row.Generated)));
            }
            else if (row.Uncounted is { } why && settings.SignpostUsages && !named.ByRunner)
            {
                (words ??= []).Add(new RowAboveWord(SignpostDeclarations.Uncounted.Shown, new SignpostWord(SignpostKind.Usages, name, named.Nth, Uncounted: why)));
            }
            if (row.Inheriting is int count)
            {
                (words ??= []).Add(new RowAboveWord(SignpostDeclarations.Inheriting(row.Heritage, count).Shown, new SignpostWord(SignpostKind.Inheriting, name, named.Nth)));
            }
            else if (row.Uncounted is { } unread && settings.SignpostInheriting && row.Heritage != Heritage.None)
            {
                (words ??= []).Add(new RowAboveWord(SignpostDeclarations.InheritingUncounted(row.Heritage).Shown, new SignpostWord(SignpostKind.Inheriting, name, named.Nth, Uncounted: unread)));
            }
            if (row.WithAuthors && known.Blame is ({ } blame, int blamed))
            {
                if (row.Blamed != blamed)
                {
                    row.Read = BlameAuthors.Of(blame, named.Declaration.FirstLine, named.Declaration.LastLine);
                    row.Blamed = blamed;
                }
                row.Authors = row.Read;
            }
            if (row.Authors is { } authors)
            {
                (words ??= []).Add(new RowAboveWord(authors.Label.Shown, new SignpostWord(SignpostKind.Authors, name, named.Nth, authors.Latest)));
            }
        }
        foreach ((string name, int nth, int score) in row.Scores)
        {
            (words ??= []).Add(ComplexityScore(name, nth, score, row.Shared));
        }
        return words is not null ? words : row.Declared is not null && row.Said ? Unsaid : [];
    }

    /// <summary>Whether two rows' words are the same: the row kept for a declaration, or words another window showing the
    /// file set for it, saying the same of the same declaration. A row of this window's own that gave way to another says
    /// otherwise than it, so neither is read to tell.</summary>
    private bool Alike(IReadOnlyList<RowAboveWord> standing, IReadOnlyList<RowAboveWord> wanted)
    {
        if (ReferenceEquals(standing, wanted))
        {
            return true;
        }
        if (standing is KeptRow own && own.Owner == this)
        {
            return false;
        }
        if (standing.Count != wanted.Count)
        {
            return false;
        }
        for (int i = 0; i < standing.Count; i++)
        {
            if (standing[i] != wanted[i])
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Whether the scores a row says are those of the functions at its place now, as shown at a minimum.</summary>
    private static bool Scores(KeptRow held, ArraySegment<Scored> functions, int minimum)
    {
        int i = 0;
        foreach (Scored scored in functions)
        {
            if (scored.Function.Score < minimum)
            {
                continue;
            }
            if (i >= held.Scores.Length || held.Scores[i] != (scored.Function.Name, scored.Nth, scored.Function.Score))
            {
                return false;
            }
            i++;
        }
        return i == held.Scores.Length;
    }

    /// <summary>A declaration's authors: those read for its row before where they still stand, else read from the blame.</summary>
    private static StretchAuthors? AuthorsOf(Kept known, KeptRow held, SignpostDeclaration declaration, IReadOnlyList<BlameLine> blame, int moved)
    {
        if (!Stands(known, held, declaration, moved))
        {
            held.Read = BlameAuthors.Of(blame, declaration.FirstLine, declaration.LastLine);
            held.Blamed = known.Blamed;
        }
        return held.Read;
    }

    /// <summary>Whether the authors last read for a row still stand: the blame is the one they were read from and none of its
    /// declaration's lines changed since. The lines are noted as they now stand either way.</summary>
    private static bool Stands(Kept known, KeptRow held, SignpostDeclaration declaration, int moved)
    {
        int first = declaration.FirstLine;
        int last = declaration.LastLine;
        // Lines before those edited stand where they stood, those after them moved by the lines the edits added.
        int shift = known.Touched is not { } touched || last < touched.First ? 0 : first > touched.Last ? moved : int.MinValue;
        bool stood = held.Blamed == known.Blamed && shift != int.MinValue && held.First + shift == first && held.Last + shift == last;
        held.First = first;
        held.Last = last;
        return stood;
    }

    /// <summary>Whether any declaration has a count to show or on its way, which keeps a row above each of the others as theirs come.</summary>
    private bool AnyCounted(Kept known, Declared[] declarations)
    {
        if (known.Counts.Count == 0 || !(settings.SignpostUsages || settings.SignpostInheriting))
        {
            return false;
        }
        foreach (Declared declared in declarations)
        {
            if (known.Counts.TryGetValue(declared.Key, out Counted counted)
                && ((settings.SignpostUsages && (counted.Usages is not null || counted.Generation == Counted.Partly))
                    || (settings.SignpostInheriting && declared.Declaration.Heritage != Heritage.None && counted.Inheriting is not null)))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A function's score as its row says it, named where another function shares the row.</summary>
    private RowAboveWord ComplexityScore(string name, int nth, int score, bool shared)
    {
        string dotBrush = score < settings.SignpostComplexityYellowFrom ? TokenKeys.Editor_Fine
            : score < settings.SignpostComplexityRedFrom ? TokenKeys.Editor_Warning
            : TokenKeys.Editor_Error;
        Words label = shared ? AssistWords.ComplexitySignpostOf(score, Words.Verbatim(name)) : AssistWords.ComplexitySignpost(score);
        return new RowAboveWord(label.Shown, new ComplexityWord(name, nth, score), dotBrush);
    }

    /// <summary>The function a complexity word says, in the file as last read.</summary>
    private static FunctionComplexity? FunctionOf(Kept known, ComplexityWord word)
    {
        foreach (Scored scored in known.Complexity ?? [])
        {
            if (scored.Nth == word.Nth && scored.Function.Name == word.Name)
            {
                return scored.Function;
            }
        }
        return null;
    }

    /// <summary>Where the name of the declaration under a signpost's word stands in the text as it stands, read from the
    /// file's parse; null while the text changed since it was parsed.</summary>
    public int? NameOffsetOf(TextDocument text, SignpostWord word)
    {
        UiThread.Check();
        if (editors.Documents.FirstOrDefault(document => document.Text == text) is not { } document
            || !kept.TryGetValue(document, out Kept? known) || known.Version != text.Version)
        {
            return null;
        }
        foreach (Declared declared in known.Declarations)
        {
            if (declared.Nth == word.Nth && declared.Declaration.Name == word.Name)
            {
                return declared.Declaration.NameOffset;
            }
        }
        return null;
    }

    private static bool SameAttributes(IReadOnlySet<string>? before, IReadOnlySet<string>? now) =>
        ReferenceEquals(before, now) || before is not null && now is not null && before.SetEquals(now);

    /// <summary>A file's declarations, each with which of those of its name it is and whether a test runner calls it, and its functions' complexity in the order
    /// of the rows they stand on, each told whether another shares its row, scored beside those of the parse
    /// <paramref name="before"/>: read off the window's thread.</summary>
    private static (Declared[] Declarations, Scored[]? Complexity, FileComplexity? Scored) Read(ParsedText parsed, IReadOnlySet<string>? attributes, FileComplexity? before,
        bool withComplexity, CancellationToken cancel)
    {
        IReadOnlySet<int> byRunner = Testing.TestsAtCaret.CalledByRunner(parsed, attributes);
        Declared[] declarations = Numbered([.. SignpostDeclarations.Of(parsed).Where(static d => d.Name.Length > 0)], d => d.Name, (d, nth) => new Declared(d, nth, byRunner.Contains(d.NameOffset)));
        if (!withComplexity)
        {
            return (declarations, null, null);
        }
        FileComplexity scored = CognitiveComplexity.Of(parsed, before, cancel);
        FunctionComplexity[] functions = [.. scored.Functions.OrderBy(f => f.RowOffset)];
        return (declarations, Numbered(functions, f => f.Name, (f, nth) => new Scored(f, nth)), scored);
    }

    /// <summary>Each of <paramref name="items"/> made with which of the items of its name it is, counted in order from zero.</summary>
    private static TMade[] Numbered<TItem, TMade>(IReadOnlyList<TItem> items, Func<TItem, string> name, Func<TItem, int, TMade> make)
    {
        Dictionary<string, int> seen = new(items.Count, StringComparer.Ordinal);
        TMade[] made = new TMade[items.Count];
        for (int i = 0; i < items.Count; i++)
        {
            int nth = seen.GetValueOrDefault(name(items[i]));
            seen[name(items[i])] = nth + 1;
            made[i] = make(items[i], nth);
        }
        return made;
    }

    /// <summary>A declaration a signpost heads, which of the declarations of its name it is, which its counts are kept by, and
    /// whether a test runner calls it, whose row says no count of none.</summary>
    private readonly record struct Declared(SignpostDeclaration Declaration, int Nth, bool ByRunner)
    {
        public (string, int) Key => (Declaration.Name, Nth);
    }

    /// <summary>A function whose complexity a signpost says and which of the functions of its name it is.</summary>
    private readonly record struct Scored(FunctionComplexity Function, int Nth);

    /// <summary>What a row's words are kept by: its declaration's name and place among those of that name, else its first
    /// function's.</summary>
    private readonly record struct RowKey(string Name, int Nth, bool Function);

    /// <summary>The declarations and functions a pause's rows are made from, how far it has come through each, and how many
    /// rows it has made.</summary>
    private record struct Wanted(Declared[] Declarations, Scored[] Functions)
    {
        public int Declaration { get; set; }

        public int Function { get; set; }

        public int Rows { get; set; }
    }

    /// <summary>A row's words, made the first time they are read (drawn, pressed, asked for) from what the row says then, and
    /// what it says: its declaration and its counts, whether its authors are named, its functions' scores, and the pause
    /// that last wanted it; with its declaration's authors as last read, from which blame and for which lines. Until it is
    /// read, what it says is set as it changes; once read it stands, and a row saying otherwise takes its place.</summary>
    private sealed class KeptRow(Signposts owner, Kept file) : IReadOnlyList<RowAboveWord>
    {
        private IReadOnlyList<RowAboveWord>? words;

        public Signposts Owner => owner;
        public int Stamp { get; set; }

        /// <summary>Whether its words were read, and so made.</summary>
        public bool IsRead => words is not null;
        public Declared? Declared { get; set; }
        public int? Usages { get; set; }

        /// <summary>How many usages generated code has beside those counted.</summary>
        public int Generated { get; set; }

        /// <summary>Whether nothing in the code uses it and something outside calls it.</summary>
        public bool Outside { get; set; }

        /// <summary>Why its declaration's usages could not be counted, which its words say in their place.</summary>
        public Words? Uncounted { get; set; }
        public int? Inheriting { get; set; }
        public Heritage Heritage { get; set; }
        public bool Said { get; set; }
        public bool Shared { get; set; }
        public (string Name, int Nth, int Score)[] Scores { get; set; } = [];

        /// <summary>Whether its words name its declaration's authors, read from the file's blame as they are made.</summary>
        public bool WithAuthors { get; set; }

        /// <summary>The authors its words name, once made.</summary>
        public StretchAuthors? Authors { get; set; }
        public StretchAuthors? Read { get; set; }
        public int Blamed { get; set; } = -1;
        public int First { get; set; }
        public int Last { get; set; }

        /// <summary>Whether the row has anything to say: a count or why none, a score, or a declaration's row kept while its counts come.</summary>
        public bool Says => Usages is not null || Uncounted is not null || Inheriting is not null || Scores.Length > 0 || (Declared is not null && Said);

        public int Count => Made().Count;

        public RowAboveWord this[int index] => Made()[index];

        public IEnumerator<RowAboveWord> GetEnumerator() => Made().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        /// <summary>Says nothing from now on where nobody read it: its file's rows are all made again.</summary>
        public void LetGo() => words ??= [];

        private IReadOnlyList<RowAboveWord> Made() => words ??= owner.Made(file, this);
    }

    /// <summary>What is known of one file: its declarations and functions as last parsed and the text's version then, each
    /// declaration's counts with when they were counted, each row's words, and what changed since the rows were last set
    /// (the lines edited, and how many lines the file had).</summary>
    private sealed class Kept
    {
        public Kept(Action changed) => OnChanged = (_, change) =>
        {
            Touch(change);
            changed();
        };

        public EventHandler<DocumentChangedEventArgs> OnChanged { get; }
        public Declared[] Declarations { get; set; } = [];
        public Scored[]? Complexity { get; set; }

        /// <summary>The functions' scores with the parse they were read from, which the next parse's are read beside.</summary>
        public FileComplexity? Scored { get; set; }
        public (Anchor Place, string Name)? ExpandedComplexity { get; set; }
        public ParsedText? Parsed { get; set; }

        /// <summary>A Razor file's text whose C# was last read, with it.</summary>
        public (TextSnapshot Text, ParsedText Code)? Markup { get; set; }

        /// <summary>The test attributes of its project its declarations were read with.</summary>
        public IReadOnlySet<string>? TestAttributes { get; set; }
        public int Version { get; set; } = -1;
        public Dictionary<(string, int), Counted> Counts { get; } = [];

        /// <summary>Why the server refused to count the file's declarations (nothing to say, for a library's code), and the
        /// <see cref="generation"/> it refused in, which is not asked again; null once it counts them.</summary>
        public (Words? Why, int Generation)? Refused { get; set; }
        public Dictionary<RowKey, KeptRow> Rows { get; } = [];

        /// <summary>The file's blame as its rows were last set and which of its blames that was (<see cref="Blamed"/> then),
        /// which a row read after that reads its authors from.</summary>
        public (IReadOnlyList<BlameLine>? Lines, int Blamed) Blame { get; set; }

        /// <summary>How many times its rows were set.</summary>
        public int Sets { get; set; }

        /// <summary>How many blames it has had: authors read from an earlier one are read again.</summary>
        public int Blamed { get; set; }

        /// <summary>The lines the edits since its rows were set reached, from the first to the last, as the text stands.</summary>
        public (int First, int Last)? Touched { get; set; }

        /// <summary>How many lines the text had when its rows were set.</summary>
        public int Lines { get; set; }

        /// <summary>Lets go of every row, each made again as its rows are next set: one nobody read says nothing from now.</summary>
        public void LetGoOfRows()
        {
            foreach (KeptRow row in Rows.Values)
            {
                row.LetGo();
            }
            Rows.Clear();
        }

        /// <summary>Takes in the lines a change reached, those reached before carried through it.</summary>
        private void Touch(DocumentChangedEventArgs change)
        {
            IReadOnlyList<TextEdit> edits = change.Edits;
            if (edits.Count == 0)
            {
                return;
            }
            int first = change.Before.GetLineFromOffset(edits[0].Start);
            int last = change.Before.GetLineFromOffset(edits[^1].End);
            int moved = change.After.LineCount - change.Before.LineCount;
            (int First, int Last) reached = (first, Math.Max(first, last + moved));
            if (Touched is { } was)
            {
                int from = was.First < first ? was.First : was.First > last ? was.First + moved : first;
                int to = was.Last > last ? was.Last + moved : was.Last < first ? was.Last : reached.Last;
                reached = (Math.Min(reached.First, from), Math.Max(reached.Last, to));
            }
            Touched = reached;
        }
    }

    /// <summary>A declaration's counts as the extension gave them, how many usages generated code has beside them, whether something outside the code calls it, and the <see cref="generation"/> they were counted in.</summary>
    private readonly record struct Counted(int? Usages, int? Inheriting, int Generation, int Generated = 0, bool Outside = false)
    {
        /// <summary>No <see cref="generation"/>: the uses beside the server's are still to add.</summary>
        public const int Partly = -1;
    }
}
