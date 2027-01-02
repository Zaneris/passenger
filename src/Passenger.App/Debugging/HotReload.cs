using System.Diagnostics;
using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Debugging;

/// <summary>How a restart for edits Hot Reload could not apply is made, given what the apply came to and whether it is for
/// the services of a container run with Hot Reload (else the program debugged): true once restarted. The window's asks as
/// Settings say; an agent's never asks.</summary>
public delegate Task<bool> HotReloadRestart(HotReloadOutcome outcome, bool running);

/// <summary>What Apply Hot Reload Changes came to, every program that took the edits said as one, and whether a restart was
/// made for edits one could not take running.</summary>
public sealed record HotReloadApplied(HotReloadOutcome Outcome, bool Restarted);

/// <summary>A program Hot Reload applies edits to (<see cref="DebugController.ApplyAsync"/>): a Debug tab's, or a service's
/// session under Run with Hot Reload, which is quiet (no tab) and is restarted as its run's service.</summary>
internal interface IHotReloadTarget
{
    string Name { get; }

    HotReload? HotReload { get; }

    bool Quiet { get; }

    /// <summary>Says a line of what an apply came to, where the program's own output is.</summary>
    void Say(Words line, bool error);
}

/// <summary>A program's build as Hot Reload checks it against the code the language server reads: the program (as its
/// session is named), its project, and the workspace its launch was worked out in, whose build configuration it was built
/// as (a run's own, or the folder's as it was then).</summary>
public sealed record ProgramBuild(string Name, string Project, WorkspaceModel Workspace)
{
    /// <summary>A launch plan's, where it names its project and was worked out in a workspace; null otherwise.</summary>
    public static ProgramBuild? Of(Run.LaunchPlan? plan) =>
        plan is { Project: { } project, Workspace: { } workspace } ? new ProgramBuild(plan.Name, project, workspace) : null;

    /// <summary>The projects whose code the pages the program serves run in the browser (<see cref="ProjectModel.InBrowser"/>).</summary>
    public IReadOnlyList<ProjectModel> InBrowser() => Workspace.Projects.FirstOrDefault(p => PathNames.Same(p.Path, Project))?.InBrowser(Workspace.Projects) ?? [];
}

/// <summary>Hot Reload of one debugging session (Edit and Continue): Roslyn's own Edit and Continue service, in the language
/// server through Passenger's extension, compares the solution as the editors have it with what was built (and applied
/// since) and emits the deltas; Passenger's debugger applies them to the program, paused or running. The capabilities
/// Roslyn's rules are given are the ones the program's runtime reports. The server reads the code as the folder builds
/// it, so a program built as another configuration or platform takes none (<see cref="Builds"/>). A UI-thread object.</summary>
public sealed class HotReload
{
    private DebugSession? debug;
    private readonly BuiltLines lines;
    private readonly Func<RoslynSession?> server;
    private readonly EditorArea editors;
    private readonly Func<WorkspaceModel?> reads;
    private int? id;
    private Task<Words?>? starting;
    private RoslynSession? startedOn;
    private bool ended;

    /// <summary>The program's build, once its session is given it (<see cref="Builds"/>); null for one not checked.</summary>
    private ProgramBuild? programBuild;

    /// <summary>The workspace the language server read the code as when Roslyn's session began (the folder's then).</summary>
    private WorkspaceModel? startedReading;

    /// <summary>Why Hot Reload stopped for the session: the runtime refused an update part way.</summary>
    private Words? stopped;

    /// <summary>Each file's text before the session's first edit to it (the build's), and those Roslyn has been given.</summary>
    private readonly Dictionary<string, string> originals = new(StringComparer.Ordinal);
    private readonly HashSet<string> given = new(StringComparer.Ordinal);

    /// <summary>The edits made to the files, counted; how many Roslyn had when last asked for an update; and how many the
    /// program has taken in (or a restart for them was declined).</summary>
    private int edits;
    private int read;
    private int settled;

    /// <summary>Each file's last edit, by the count of edits it made: a file whose last is past those taken in waits.</summary>
    private readonly Dictionary<string, int> lastEdits = new(StringComparer.Ordinal);

    /// <summary>Hot Reload for a session whose built lines are <paramref name="lines"/>, made as its launch begins so an edit
    /// made while the program starts is one it takes; its program given once open (<see cref="Opened"/>). Roslyn's session
    /// begins at the first edit (most sessions have none, and its start reads every document), given each edited file's
    /// text from before its edits, the build's. <paramref name="reads"/> is the workspace the language server reads the code
    /// as, the folder's.</summary>
    public HotReload(BuiltLines lines, Func<RoslynSession?> server, EditorArea editors, Func<WorkspaceModel?> reads, DebugSession? debug = null)
    {
        this.debug = debug;
        this.lines = lines;
        this.server = server;
        this.editors = editors;
        this.reads = reads;
        Browser = new BrowserHalf(path => ServerPlaces.TextOf(editors, path)?.ToString(), path => originals.GetValueOrDefault(path));
    }

    /// <summary>Whether it only keeps the edits for the programs of a build still to start (<see cref="Kept"/>), beginning no
    /// session of Roslyn's.</summary>
    private bool keeps;

    /// <summary>The edits made since a build kept for each program of it still to start, whose own Hot Reload is
    /// <see cref="Carried"/> from it: each file's text from before its first edit, the edits counted, nothing applied.</summary>
    public static HotReload Kept(BuiltLines lines, Func<RoslynSession?> server, EditorArea editors, Func<WorkspaceModel?> reads) =>
        new(lines, server, editors, reads) { keeps = true };

    /// <summary>The program's session is open: Apply Changes takes the edits to it from now.</summary>
    public void Opened(DebugSession session) => debug = session;

    /// <summary>The program's build, checked at each edit and apply against the code the language server reads: while it
    /// builds the program or what it references as another configuration or platform, no edit is applied, saying why.</summary>
    public void Builds(ProgramBuild? built) => programBuild = built;

    /// <summary>Why the code the language server reads now is not the code the program runs (<see cref="Builds"/>), naming
    /// the first project of the program's the two build unlike; null while they build it alike, or with nothing to check.</summary>
    private string? Unlike() =>
        (programBuild is { } built && reads() is { } read && built.Workspace.BuiltUnlike(read, built.Project) is { } unlike
            ? Refusals.BuiltUnlike(built.Name, Path.GetFileNameWithoutExtension(unlike.Project), unlike.Here.Key, unlike.There.Key)
            : null)?.Shown;

    /// <summary>Hot Reload for this program restarted on the same build, without the edits it took in, whose built lines are
    /// <paramref name="restarted"/>: the files' texts from before their edits kept, every edit since the build one to apply.</summary>
    public HotReload Carried(BuiltLines restarted)
    {
        HotReload carried = new(restarted, server, editors, reads);
        foreach ((string path, string text) in originals)
        {
            carried.originals[path] = text;
        }
        foreach ((string path, int edit) in lastEdits)
        {
            carried.lastEdits[path] = edit;
        }
        carried.edits = edits;
        return carried;
    }

    /// <summary>Whether the files have been edited since the launch or since the edits the last update was made of.</summary>
    public bool Changed => edits != settled;

    /// <summary>The files holding the edits <see cref="Changed"/> says of, each once.</summary>
    public IEnumerable<string> Waiting => lastEdits.Where(file => file.Value > settled).Select(file => file.Key).Union(Browser.Waiting, PathNames.Comparer);

    /// <summary>Whether the program has taken an update from it, even one it took only in part.</summary>
    public bool Updated { get; private set; }

    /// <summary>The half of a web program its pages run in the browser, which takes the server's updates after it.</summary>
    internal BrowserHalf Browser { get; }

    /// <summary>The files whose edits the server alone runs: the browser keeps their old code until the program restarts.</summary>
    public IReadOnlyList<string> KeptInBrowser => Browser.Kept;

    /// <summary>What a program's pages keep of their old code in the browser, said of the files that hold the edits:
    /// <paramref name="applied"/> where the server runs them now.</summary>
    internal static Words BrowserKeeps(IReadOnlyList<string> files, bool applied) =>
        applied ? DebuggingWords.AppliedOnServerAlone(Named(files), DebuggingWords.RestartLink) : DebuggingWords.BrowserKeepsOld(Named(files), DebuggingWords.RestartLink);

    /// <summary>A restart for the edits Roslyn last read was declined: they are not applied, or asked about, again until the
    /// next edit.</summary>
    public void RestartDeclined() => settled = read;

    /// <summary>The apply is over: its update's text is no longer kept apart in the built lines.</summary>
    internal void Over() => lines.Unmark();

    /// <summary>A C# file edited while the program runs: its text before its first edit is kept, and Roslyn's session begins
    /// (none for edits only kept).</summary>
    public void Edited(string path, TextSnapshot before)
    {
        UiThread.Check();
        edits++;
        lastEdits[path] = edits;
        if (!originals.ContainsKey(path))
        {
            originals[path] = before.ToString();
        }
        // A session begun where the server reads other code than the program's would compare the wrong code.
        if (!keeps && Unlike() is null)
        {
            starting ??= StartAsync();
        }
    }

    /// <summary>Why Apply Changes cannot run now, or null when it can.</summary>
    public Words? WhyNot => stopped is not null ? stopped
        : debug?.State is not (DebugState.Running or DebugState.Paused) ? Refusals.ProgramNotRunning
        : Unlike();

    /// <summary>The files' texts from before their edits that Roslyn has not been given yet, marked given.</summary>
    private List<HotReloadOriginal> Ungiven()
    {
        List<HotReloadOriginal> ungiven = [.. originals.Where(o => !given.Contains(o.Key)).Select(o => new HotReloadOriginal(o.Key, o.Value))];
        given.UnionWith(ungiven.Select(o => o.Path));
        return ungiven;
    }

    private async Task<Words?> StartAsync()
    {
        if (server() is not { } roslyn)
        {
            return DebuggingWords.HotReloadNeedsServer;
        }
        startedReading = reads();
        try
        {
            HotReloadStarted started = await roslyn.ExtensionAsync<HotReloadStarted>(HotReloadHandlers.Start, new HotReloadStart([], Ungiven()));
            if (started.Problem is { } problem)
            {
                return Words.Verbatim(problem);
            }
            id = started.Session;
            startedOn = roslyn;
            if (ended)
            {
                End();
                return DebuggingWords.DebuggingSessionEnded;
            }
            return null;
        }
        catch (LanguageServerFailed failed)
        {
            return DebuggingWords.HotReloadCouldNotStart(failed.Why);
        }
    }

    /// <summary>Applies the edits made since the launch or the last update (a .NET MAUI app's XAML with them, <paramref name="markup"/>):
    /// Roslyn emits them against the program's code and the debugger applies them; an edit the runtime cannot take, or code
    /// that does not compile, stops it, and nothing is applied. A running program is held stopped from the reading of its
    /// threads' statements to the update's end, so Roslyn places every frame in a method the update changes. An edit made
    /// once Roslyn is asked waits for the next update, the built lines keeping the text Roslyn compiled until <see cref="Over"/>.</summary>
    public async Task<HotReloadOutcome> ApplyAsync(IReadOnlyList<HotReloadMarkup>? markup = null)
    {
        int asked = edits;
        HotReloadOutcome outcome = await ApplyOnceAsync(markup);
        unapplied = outcome.Result is HotReloadResult.Applied or HotReloadResult.NothingToApply ? null : (asked, outcome);
        return outcome;
    }

    /// <summary>The last apply where the program took none of its edits, and how many there had been.</summary>
    private (int Edits, HotReloadOutcome Outcome)? unapplied;

    /// <summary>Why the edits still wait, where an apply took none of them and none has been made since.</summary>
    public Words? WhyWaiting => Changed && unapplied is { } last && last.Edits == edits ? last.Outcome.Said : null;

    /// <summary>Whether a save is to ask for the edits: not again for those the program could not take as they are, but for
    /// code that did not compile, which a change elsewhere may have mended.</summary>
    public bool AsksAtSave => Changed && !(unapplied is { } last && last.Edits == edits && last.Outcome.Result != HotReloadResult.Errors);

    private async Task<HotReloadOutcome> ApplyOnceAsync(IReadOnlyList<HotReloadMarkup>? markup)
    {
        UiThread.Check();
        Stopwatch took = Stopwatch.StartNew();
        string? why = WhyNot?.Shown;
        if (why is not null || debug is not { } program)
        {
            return new HotReloadOutcome(HotReloadResult.Failed, why ?? Refusals.ProgramNotRunning);
        }
        starting ??= StartAsync();
        if (await starting is not null)
        {
            // The server may have been loading at the first edit: Roslyn checks edited files against the PDB's checksums.
            given.Clear();
            starting = StartAsync();
            if (await starting is { } notStarted)
            {
                return new HotReloadOutcome(HotReloadResult.Failed, notStarted);
            }
        }
        if (id is not int session || startedOn is not { } roslyn || roslyn != server())
        {
            return new HotReloadOutcome(HotReloadResult.Failed, DebuggingWords.ServerRestartedSinceLaunch);
        }
        if (programBuild is { } built && startedReading is { } then && reads() is { } now && then.BuiltUnlike(now, built.Project) is not null)
        {
            // Begun over code other than the program's (its build not yet known), so it applied nothing: begun again over the code now.
            roslyn.TellExtension(HotReloadHandlers.End, new HotReloadSessionMessage(session));
            id = null;
            given.Clear();
            starting = StartAsync();
            if (await starting is { } notStarted)
            {
                return new HotReloadOutcome(HotReloadResult.Failed, notStarted);
            }
            if (id is not int again || startedOn is not { } restarted)
            {
                return new HotReloadOutcome(HotReloadResult.Failed, DebuggingWords.ServerRestartedSinceLaunch);
            }
            session = again;
            roslyn = restarted;
        }
        HotReloadStateResponse state;
        try
        {
            state = await program.HotReloadStateAsync(hold: program.State == DebugState.Running);
        }
        catch (DapException failed)
        {
            return new HotReloadOutcome(HotReloadResult.Failed, DebuggingWords.DebuggerCouldNotSay(failed.Why));
        }
        HotReloadOutcome outcome;
        try
        {
            outcome = await ApplyAsync(program, state, session, roslyn, took, markup);
        }
        finally
        {
            if (state.Held)
            {
                await ReleaseAsync(program);
            }
        }
        // The pages are reached through the server, so only once it runs on.
        return await InBrowserAsync(outcome);
    }

    /// <summary>What an apply the server took came to in both halves, the browser's sent its part: the files both run now, those
    /// the browser takes once both run on, and those whose old code it keeps, each said as it is.</summary>
    private async Task<HotReloadOutcome> InBrowserAsync(HotReloadOutcome outcome)
    {
        if (outcome.Result is not (HotReloadResult.Applied or HotReloadResult.NothingToApply))
        {
            return outcome;
        }
        BrowserEdits took = await Browser.SendAsync();
        (IReadOnlyList<string> kept, IReadOnlyList<string> waits) = (Browser.Kept, Browser.Waiting);
        IReadOnlyList<string> starts = took.Pages == 0 ? took.Files : [];
        if (kept.Count + waits.Count + took.Files.Count == 0)
        {
            return outcome;
        }
        List<Words> said = [];
        List<string> whole = [.. outcome.Files.Where(f => !kept.Concat(waits).Concat(starts).Contains(PathNames.Canonical(f), PathNames.Comparer))];
        if (outcome.Result == HotReloadResult.Applied && whole.Count > 0)
        {
            Words applied = took.Pages > 0 && kept.Count + waits.Count == 0 ? outcome.Said
                : DebuggingWords.CSharpAppliedTo(Numbers.Words(outcome.Took.TotalMilliseconds, 0), Named(whole), outcome.Methods - outcome.BrowserMethods);
            said.Add(took.Pages > 0 ? DebuggingWords.AppliedInPagesToo(applied, took.Pages) : applied);
        }
        if (starts.Count > 0)
        {
            said.Add(DebuggingWords.BrowserTakesAsItStarts(Named(starts)));
        }
        if (waits.Count > 0)
        {
            said.Add(DebuggingWords.BrowserTakesAsItGoesOn(Named(waits)));
        }
        if (kept.Count > 0)
        {
            said.Add(BrowserKeeps(kept, applied: outcome.Result == HotReloadResult.Applied && !outcome.AsItLoads));
        }
        return outcome with { Said = said.Count == 0 ? outcome.Said : said.Aggregate(Clauses.Then), KeptInBrowser = kept, RunInBrowser = took.Files };
    }

    /// <summary>Sends the browser's half what waited for both to run on: the files it runs now and in how many pages, or, where
    /// it could not take them, what it keeps, in words; null where nothing waited.</summary>
    internal async Task<(BrowserEdits Took, Words Said)?> GoneOnAsync()
    {
        if (Browser.Waiting.Count == 0)
        {
            return null;
        }
        IReadOnlyList<string> before = Browser.Waiting;
        BrowserEdits took = await Browser.SendAsync();
        List<string> kept = [.. Browser.Kept.Where(f => before.Contains(f, PathNames.Comparer))];
        return kept.Count > 0 ? (took, BrowserKeeps(kept, applied: true))
            : took.Files.Count == 0 ? null
            : (took, took.Pages > 0 ? DebuggingWords.BrowserTook(Named(took.Files), took.Pages) : DebuggingWords.BrowserTakesAsItStarts(Named(took.Files)));
    }

    private static string Named(IEnumerable<string> files) => string.Join(", ", files.Select(Path.GetFileName));

    /// <summary>Lets the program held for an update go on; a debugger gone meanwhile has let it go already.</summary>
    private static async Task ReleaseAsync(DebugSession program)
    {
        try
        {
            await program.ReleaseHotReloadAsync();
        }
        catch (DapException failed)
        {
            IdeLog.Write(IdeLog.Debugger, $"Hot Reload could not let the program go on: {failed.Reason}");
        }
    }

    /// <summary>The first edited project whose module was built with a PDB in Windows' own format, by name; null for none. Roslyn
    /// reads one through a native reader that ends the language server where it fails.</summary>
    private async Task<string?> WindowsPdbAsync(HotReloadStateResponse state)
    {
        string[] waiting = [.. Waiting];
        ProjectModel[] edited = [.. (reads()?.Projects ?? []).Where(p => waiting.Any(file => PathNames.IsUnder(file, p.Folder)))];
        (string Project, string Pdb)[] built = [.. edited.SelectMany(project => state.Modules
            .Where(m => m.Path is not null && Path.GetFileNameWithoutExtension(m.Path).Equals(project.Evaluated?.AssemblyName is { Length: > 0 } named ? named : project.Name, StringComparison.OrdinalIgnoreCase))
            .Select(m => (project.Name, Path.ChangeExtension(m.Path!, ".pdb"))))];
        return built.Length == 0 ? null : await BackgroundWork.Run(() => built.FirstOrDefault(b => FoundPaths.Askable(b.Pdb) && FileKinds.Begins(b.Pdb, PortablePdbs.WindowsMagic)).Project);
    }

    private async Task<HotReloadOutcome> ApplyAsync(DebugSession program, HotReloadStateResponse state, int session, RoslynSession roslyn, Stopwatch took,
        IReadOnlyList<HotReloadMarkup>? markup)
    {
        if (state.Capabilities is not { } capabilities)
        {
            return new HotReloadOutcome(HotReloadResult.Failed, state.CapabilitiesUnknown is { } unknown ? unknown.Said : DebuggingWords.RuntimeDidNotSay);
        }
        if (await WindowsPdbAsync(state) is { } unread)
        {
            return new HotReloadOutcome(HotReloadResult.Failed, DebuggingWords.HotReloadWindowsPdb(unread));
        }
        bool paused = program.State == DebugState.Paused;
        HotReloadEmitted emitted;
        try
        {
            // Roslyn compiles the text as it is now: an edit made while it works waits for the next update, at its lines.
            read = edits;
            lines.Mark();
            emitted = await roslyn.ExtensionAsync<HotReloadEmitted>(HotReloadHandlers.Emit, new HotReloadEmit(session, paused, state.Held, capabilities,
                [.. state.Modules.Where(m => m.Editable).Select(m => m.Mvid)],
                [.. state.ActiveStatements.Select(s => new HotReloadActiveStatement(s.Module, s.Token, s.Version, s.ILOffset, s.Document,
                    s.StartLine, s.StartColumn, s.EndLine, s.EndColumn, s.Flags))],
                [.. state.Modules.Where(m => !m.Editable).Select(m => new HotReloadLockedModule(m.Mvid, m.WhyNot?.Format ?? $"{m.Name} cannot be edited"))],
                Ungiven(), markup,
                [.. state.Modules.Select(m => m.Path).OfType<string>().Where(FoundPaths.Askable).Select(Path.GetDirectoryName).OfType<string>().Distinct(PathNames.Comparer)]));
        }
        catch (LanguageServerFailed failed)
        {
            return new HotReloadOutcome(HotReloadResult.Failed, DebuggingWords.HotReloadFailedInServer(failed.Why));
        }
        if (emitted.Problem is { } problem)
        {
            return new HotReloadOutcome(HotReloadResult.Failed, DebuggingWords.HotReloadFailed(problem));
        }
        Func<string, TextSnapshot?> texts = ServerPlaces.Texts(editors);
        List<Problem> problems = [.. emitted.Problems.Select(p => ToProblem(p, texts))];
        foreach (string detail in emitted.Problems.Select(p => p.Detail).OfType<string>())
        {
            IdeLog.Write(IdeLog.Debugger, $"Hot Reload: {detail}");
        }
        switch (emitted.Status)
        {
            case "none":
                settled = read;
                Browser.Keep([]);
                return new HotReloadOutcome(HotReloadResult.NothingToApply, NothingApplied(problems))
                {
                    Problems = problems,
                    Files = emitted.ChangedDocuments,
                    Took = took.Elapsed,
                };
            case "blocked":
                bool compiles = !emitted.Problems.Any(p => p.Error && !p.RestartRequired);
                return new HotReloadOutcome(compiles ? HotReloadResult.RestartNeeded : HotReloadResult.Errors,
                    compiles ? DebuggingWords.RestartNeededToApply(Describe(problems.Where(p => p.Severity == ProblemSeverity.Error)))
                        : DebuggingWords.CompilationErrors(Describe(problems.Where(p => p.Severity == ProblemSeverity.Error))))
                {
                    Problems = problems,
                    Took = took.Elapsed,
                };
        }
        ApplyChangesResponse applied;
        try
        {
            applied = await program.ApplyChangesAsync([.. emitted.Updates.Select(u => new DapModuleUpdate(u.Module, u.Name, u.Metadata, u.IL, u.Pdb,
                u.UpdatedMethods, u.UpdatedTypes,
                [.. u.Lines.Select(l => new DapLineUpdates(l.Document, [.. l.Updates.Select(x => new DapLineUpdate(x.OldLine, x.NewLine))]))],
                [.. u.ActiveStatements.Select(a => new DapStatementUpdate(a.Token, a.Version, a.ILOffset, a.StartLine, a.StartColumn, a.EndLine, a.EndColumn))],
                [.. u.FirstChanges.Select(c => new DapFirstChange(c.Document, c.Line, c.TailWas, c.TailNow))]))]);
        }
        catch (DapException failed)
        {
            await TellAsync(roslyn, HotReloadHandlers.Discard, session);
            return new HotReloadOutcome(HotReloadResult.Failed, DebuggingWords.DebuggerCouldNotApply(failed.Why)) { Problems = problems, Took = took.Elapsed };
        }
        // A module the runtime took has changed the program, whatever it made of the rest.
        Updated |= applied.Modules.Any(m => m.Applied);
        if (applied.Modules.FirstOrDefault(m => !m.Applied) is { } refused)
        {
            await TellAsync(roslyn, HotReloadHandlers.Discard, session);
            stopped = refused.Message is { } message ? message.Said : DebuggingWords.RuntimeRefusedUpdate(refused.Name);
            return new HotReloadOutcome(HotReloadResult.Failed, stopped) { Problems = problems, Took = took.Elapsed };
        }
        await TellAsync(roslyn, HotReloadHandlers.Commit, session);
        settled = read;
        Updated = true;
        int methods = emitted.Updates.Sum(u => u.UpdatedMethods.Count);
        List<string> files = [.. emitted.ChangedDocuments];
        Words ms = Numbers.Words(took.ElapsedMilliseconds);
        IReadOnlyList<ProjectModel> inBrowser = programBuild?.InBrowser() ?? [];
        List<HotReloadModuleUpdate> halves = [.. emitted.Updates.Where(u => u.Project is { } project && inBrowser.Any(p => PathNames.Same(p.Path, PathNames.Canonical(project))) && ChangesCode(u))];
        if (halves.Count > 0)
        {
            Browser.Add(inBrowser[0].RunFramework, halves);
        }
        return new HotReloadOutcome(HotReloadResult.Applied, files.Count == 0 ? DebuggingWords.CSharpApplied(ms, methods)
            : DebuggingWords.CSharpAppliedTo(ms, string.Join(", ", files.Select(Path.GetFileName)), methods))
        {
            BrowserMethods = halves.Sum(u => u.UpdatedMethods.Count),
            AsItLoads = applied.Modules.Any(m => m.Message is not null),
            Problems = problems,
            Files = files,
            Modules = [.. emitted.Updates.Select(u => u.Name)],
            UpdatedTypes = emitted.Updates.ToDictionary(u => u.Module, u => u.UpdatedTypes),
            Methods = methods,
            Took = took.Elapsed,
            Remade = [.. (emitted.Remade ?? []).Select(PathNames.Canonical)],
            Generated = [.. (emitted.Generated ?? []).Select(g => (PathNames.Canonical(g.Markup), g.Document, g.Text))],
        };
    }

    /// <summary>Whether an update changes what a module's code does, not only where its lines are.</summary>
    private static bool ChangesCode(HotReloadModuleUpdate update) => update.UpdatedMethods.Count > 0 || update.UpdatedTypes.Count > 0;

    /// <summary>Ends Roslyn's session with the debugging session's end.</summary>
    public void End()
    {
        ended = true;
        if (id is int session && startedOn is { } roslyn)
        {
            id = null;
            roslyn.TellExtension(HotReloadHandlers.End, new HotReloadSessionMessage(session));
        }
    }

    private static async Task TellAsync(RoslynSession roslyn, string handler, int session)
    {
        try
        {
            HotReloadDone done = await roslyn.ExtensionAsync<HotReloadDone>(handler, new HotReloadSessionMessage(session));
            if (done.Problem is { } problem)
            {
                IdeLog.Write(IdeLog.Debugger, $"Hot Reload {handler}: {problem}");
            }
        }
        catch (LanguageServerFailed failed)
        {
            IdeLog.Write(IdeLog.Debugger, $"Hot Reload {handler}: {failed.Reason}");
        }
    }

    /// <summary>An apply that changed nothing, with what Roslyn said of it when it said anything (a file of a stale project,
    /// ENC1008, whose edits wait for a build), in its words: why an edit made did not reach the program.</summary>
    internal static Words NothingApplied(IEnumerable<Problem> problems)
    {
        List<Words> said = [.. problems.Select(p => (p.Worded ?? Words.Verbatim(p.Message)).WithoutFullStop()).DistinctBy(p => p.English, StringComparer.Ordinal)];
        return said.Count == 0 ? DebuggingWords.NoChangesToApply : DebuggingWords.NoChangesToApplyBecause(said.Take(2).Aggregate(Clauses.Then), Math.Max(0, said.Count - 2));
    }

    /// <summary>The first edits named, each with its file and line, as the status bar says them.</summary>
    private static Words Describe(IEnumerable<Problem> problems)
    {
        List<Problem> named = [.. problems];
        Words first = named.Count == 0 ? Words.Verbatim(string.Empty)
            : named.Take(2).Select(p => DebuggingWords.EditAt(p.Worded ?? Words.Verbatim(p.Message), p.Where)).Aggregate(Clauses.Then);
        return named.Count > 2 ? DebuggingWords.AndMore(first, named.Count - 2) : first;
    }

    /// <summary>An edit Roslyn could not take, as Problems lists it: its id (ENC0020) the code, its place from zero as the
    /// editor counts its file's lines (Roslyn's are the server's, <see cref="ServerPlaces"/>).</summary>
    private static Problem ToProblem(HotReloadProblem problem, Func<string, TextSnapshot?> texts)
    {
        string? path = problem.Path is { } named ? PathNames.Canonical(named) : null;
        LspPosition at = new(problem.StartLine, problem.StartColumn);
        return new Problem(
            problem.Error ? ProblemSeverity.Error : ProblemSeverity.Warning,
            problem.Message,
            problem.Id,
            path,
            path is not null ? ServerPlaces.PositionOf(texts(path), at) : new TextPosition(at.Line, at.Character),
            problem.Project)
        {
            Worded = problem.Worded?.Said,
        };
    }
}
