using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.Web;

/// <summary>One open JavaScript, TypeScript, HTML, CSS, JSON, Dockerfile, YAML, GDScript or F# file's share of its language
/// server: kept in step, marked with the diagnostics the server pulls or pushes (moved with the text between them), folded
/// where the server finds its folds (HTML's), and, where the server finds colours (CSS's), a swatch in the gutter beside
/// each line that writes one. Of one server only: a server started again gives the file a new one, so what asks the server
/// asks <see cref="WebLanguages.For"/> each time.</summary>
public sealed class WebDocument : IServerDocument, IDisposable
{
    /// <summary>How long typing must pause before diagnostics and colours are asked for again.</summary>
    private readonly TimeSpan settle = Editors.TypingPauses.WebChecks;

    private readonly OpenDocument document;
    private readonly ServerDiagnostics diagnostics;
    private LanguageSession? session;

    /// <summary>The file's checks held while its server starts: until it is connected, or cannot start.</summary>
    private OpenDocument.CheckHold? waiting;

    /// <summary>The file's checks held, for the Dockerfile, YAML, TypeScript, GDScript and F# servers, which push a file's
    /// diagnostics after each change of it, from the change until a push answering it lands or TypeScript finds the text clean
    /// (<see cref="QuietAsync"/>): what an agent's diagnostics and a screenshot wait for. Given up once its limit passes
    /// (<see cref="PushLimit"/>), the file is said to lack the server's answer until one lands.</summary>
    private OpenDocument.CheckHold? awaitingPush;
    private CancellationTokenSource? pushLimit;

    /// <summary>When the text a push is awaited for was sent, as a Stopwatch timestamp.</summary>
    private long sentAt;

    /// <summary>How long a push is waited for, as its server's entry says (<see cref="WebServer.PushLimit"/>).</summary>
    private TimeSpan PushLimit => WebServers.Of(Kind).PushLimit();

    /// <summary>Who checks the file, as an agent is told while its check is under way.</summary>
    public string Checker => $"the {WebLanguages.Name(Kind)} language server";

    /// <summary>The command of TypeScript's server that hands a request to its tsserver as it stands.</summary>
    private const string TsServerRequest = "typescript.tsserverRequest";

    /// <summary>The file's markers from the container engine's checks (BuildKit's of a Dockerfile, Compose's of a compose
    /// file), which the editor shows with its own server's and its linters'.</summary>
    private readonly AnchoredList<Marker> engine = new(m => m.Range, (m, range) => m with { Range = range });

    /// <summary>A GDScript's marks from Passenger's own reading of it (<see cref="Godot.GodotScriptTypes"/>), shown until its
    /// server has spoken of the file: Godot's own analyzer reads every rule and the whole engine, so once it has, its
    /// marks stand alone and each mark is said once.</summary>
    private readonly AnchoredList<Marker> passengers = new(m => m.Range, (m, range) => m with { Range = range });

    /// <summary>Marks of Passenger's own reading the server never gives (an AppHost's resource names,
    /// <see cref="Aspire.AppHostChecks"/>), shown beside the server's whether it has spoken of the file or not.</summary>
    private readonly AnchoredList<Marker> beside = new(m => m.Range, (m, range) => m with { Range = range });

    /// <summary>Whether the server has pushed its diagnostics for the file since it connected.</summary>
    private bool spoken;

    /// <param name="before">The marks of Passenger's own reading the file's last server had (<see cref="Carried"/>), which
    /// this one shows as that one did from the start, as nothing reads the file again for them.</param>
    internal WebDocument(OpenDocument document, WebServerKind kind, string languageId, CarriedMarks before)
    {
        this.document = document;
        Kind = kind;
        LanguageId = languageId;
        CompiledByProjects = kind == WebServerKind.FSharp && Path.GetExtension(document.Path).ToUpperInvariant() is ".FS" or ".FSI";
        diagnostics = new ServerDiagnostics(document, Checker);
        // What a server before this one marked moves with the text until this one says otherwise.
        diagnostics.Adopt(before.Beside.Count + before.Passengers.Count == 0 ? document.Markers
            : [.. document.Markers.Where(m => !before.Beside.Contains(m) && !before.Passengers.Contains(m))]);
        beside.Set(document.Text, before.Beside);
        passengers.Set(document.Text, before.Passengers);
        // Its marks adopted stand for what the last server said until this one speaks.
        spoken = before.Spoken;
        document.Text.Changed += OnChanged;
        document.Saved += OnSaved;
        document.PropertyChanged += OnDocumentChanged;
        waiting = document.Checking(Checker);
    }

    /// <summary>The server cannot start (no Node.js, too old, missing): the file waits for no checks of its.</summary>
    internal void Unreached()
    {
        waiting?.Dispose();
        waiting = null;
    }

    public WebServerKind Kind { get; }

    /// <summary>The stylesheets the folder's pages link, whose classes an HTML file's are checked against.</summary>
    public PageStylesheets? Stylesheets { get; init; }

    /// <summary>What the pages link changed: an HTML file's classes are checked again.</summary>
    public void StylesheetsChanged() => Pull(TimeSpan.Zero);

    /// <summary>The language the server is told the file is in (<c>typescriptreact</c>, <c>scss</c>, <c>jsonc</c>).</summary>
    public string LanguageId { get; }

    /// <summary>Whether the file is JSON .NET reads as configuration, whose reader takes a trailing comma: the server's word
    /// of one (<see cref="TrailingComma"/>) is left unmarked.</summary>
    public bool Configuration { get; init; }

    /// <summary>The JSON server's code for a comma after an object's or array's last item.</summary>
    private const string TrailingComma = "519";

    public LspDocument? Lsp { get; private set; }

    /// <summary>The server's characters after which completion opens unasked, none until it has started.</summary>
    public IReadOnlyList<string> CompletionTriggers => session?.Server.CompletionTriggers ?? [];

    /// <summary>Whether the server answers a request (its capability, as <c>renameProvider</c>): the JSON server has no
    /// definitions or renames, which Passenger then gives itself.</summary>
    public bool Provides(string capability) => session?.Server.Provides(capability) == true;

    /// <summary>Whether its server has started and answers for it.</summary>
    public bool Serving => session is not null;

    /// <summary>Whether its server says it has no refactorings among its code actions (<see cref="LanguageServer.RefactorsNone"/>).</summary>
    public bool RefactorsNone => session?.Server.RefactorsNone == true;

    /// <summary>What asks for its server where none serves it, for what Passenger's own reading has no answer for; none
    /// but for a GDScript, whose server starts only so.</summary>
    public Action? AskServer { get; init; }

    /// <summary>The Godot project a GDScript is in, whose editor is its server; null for another language's file or a script in none.</summary>
    internal string? GodotProject { get; init; }

    public IReadOnlyList<Diagnostic> Diagnostics => diagnostics.Placed;

    public IReadOnlyList<Diagnostic> DiagnosticsIn(TextRange range) => diagnostics.In(range);

    /// <summary>The file's share of each of the folder's tools that serves it (ESLint, Oxlint, Biome, Oxfmt), in the order
    /// their problems are listed (<see cref="FolderTools"/>).</summary>
    public List<ToolDocument> Tools { get; } = [];

    /// <summary>A linter's problems changed (<see cref="ToolDocument.Markers"/>): shown with the server's own.</summary>
    public void ShowLint() => document.Markers = Shown();

    /// <summary>The markers of every linter that checks the file, in the order of their starts.</summary>
    private IReadOnlyList<Marker> Linted()
    {
        IReadOnlyList<Marker> linted = [];
        foreach (ToolDocument tool in Tools)
        {
            linted = Merged(linted, tool.Markers);
        }
        return linted;
    }

    /// <summary>The container engine's checks of the file as it stands, shown with the server's own
    /// (<see cref="Containers.EngineChecks"/>).</summary>
    public void ShowEngine(IReadOnlyList<Marker> markers)
    {
        engine.Set(document.Text, [.. markers.OrderBy(m => m.Range.Start).Select(m => m with { StartGravity = AnchorGravity.After })]);
        document.Markers = Shown();
    }

    /// <summary>The marks of Passenger's own reading as the text has carried them.</summary>
    public IReadOnlyList<Marker> Passengers => passengers.Items;

    /// <summary>A GDScript's marks from Passenger's own reading, shown while its server has not spoken of the file.</summary>
    public void ShowPassengers(IReadOnlyList<Marker> markers)
    {
        if (markers.Count == 0 && passengers.Count == 0)
        {
            return;
        }
        passengers.Set(document.Text, markers);
        if (!spoken)
        {
            document.Markers = Shown();
        }
    }

    /// <summary>The marks of Passenger's own reading shown beside the server's, as the text has carried them.</summary>
    public IReadOnlyList<Marker> Beside => beside.Items;

    /// <summary>The marks of Passenger's own reading as they stand now, for a server after this one to show as this one does.</summary>
    internal CarriedMarks Carried => new(beside.Items, passengers.Items, spoken);

    /// <summary>Marks of Passenger's own reading the server never gives, in the order of their starts, shown beside the server's.</summary>
    public void ShowBeside(IReadOnlyList<Marker> markers)
    {
        if (markers.Count == 0 && beside.Count == 0)
        {
            return;
        }
        beside.Set(document.Text, markers);
        document.Markers = Shown();
    }

    /// <summary>Every source's markers where the text has carried them, in the order of their starts, but an engine's on a
    /// line the server already marks as gravely: the engine's checks and the server's often find the same problem, so the
    /// line is marked once. Each source's are in order already, so a key merges them rather than sorting them.</summary>
    private IReadOnlyList<Marker> Shown()
    {
        IReadOnlyList<Marker> own = Merged(spoken || passengers.Count == 0 ? diagnostics.Markers : Merged(diagnostics.Markers, passengers.Items), beside.Items);
        IReadOnlyList<Marker> lint = Linted();
        if (engine.Count == 0)
        {
            return Merged(own, lint);
        }
        TextSnapshot text = document.Text.Snapshot;
        int Line(Marker m) => text.GetLineFromOffset(Math.Min(m.Range.Start, text.Length));
        HashSet<(int, MarkerKind)> marked = [.. own.Select(m => (Line(m), m.Kind))];
        return Merged(Merged(own, lint), [.. engine.Items.Where(m => !marked.Contains((Line(m), m.Kind)))]);
    }

    /// <summary>Two lists of markers each in the order of their starts as one in that order, the first's first where two
    /// start together.</summary>
    private static IReadOnlyList<Marker> Merged(IReadOnlyList<Marker> first, IReadOnlyList<Marker> second)
    {
        if (second.Count == 0)
        {
            return first;
        }
        Marker[] merged = new Marker[first.Count + second.Count];
        int i = 0;
        int j = 0;
        for (int k = 0; k < merged.Length; k++)
        {
            merged[k] = j == second.Count || i < first.Count && first[i].Range.Start <= second[j].Range.Start ? first[i++] : second[j++];
        }
        return merged;
    }

    /// <summary>Whether the file's server runs a tsserver (TypeScript's server over TypeScript 6 or earlier), which pushes the
    /// file's diagnostics, is asked through tsserver whether a text is clean and told how the file indents; TypeScript 7's
    /// own server, as the HTML server, is asked for them.</summary>
    internal bool Tsserver { get; private set; }

    /// <summary>The settings of TypeScript 7's own server where it is the file's, which the file tells how it indents
    /// (<see cref="TellIndentation"/>); null for any other server.</summary>
    private NativeTypeScriptSettings? native;

    /// <summary>How the file lays itself out as last read, for TypeScript 7's server, told it before each request whose
    /// answer may write in the file.</summary>
    private FormattingOptions? laid;

    /// <summary>Connects the file to its server: a tsserver's (<paramref name="tsserver"/>), or TypeScript 7's own, whose
    /// settings (<paramref name="native"/>) it tells how it indents.</summary>
    internal void Connect(LanguageSession started, bool tsserver, NativeTypeScriptSettings? native)
    {
        if (Lsp is not null)
        {
            return;
        }
        session = started;
        Tsserver = tsserver;
        this.native = native;
        Lsp = started.Open(document.Path, document.Text, LanguageId, document.Language == Language.WebForms ? PageCode.Blanked : null);
        Lsp.DiagnosticsPushed += OnPushed;
        Lsp.Analyzed += OnAnalyzed;
        if (native is not null)
        {
            Lsp.Laying = cancel => Volatile.Read(ref laid) is { } layout ? native.TellAsync(started.Server, layout, cancel) : Task.CompletedTask;
        }
        TellIndentation();
        Uncompiled = IsUncompiled() == true;
        AwaitPush();
        Refresh();
        Unreached();
    }

    /// <summary>Whether the file is one its server checks only as a project's: F#'s source and signature files, never a script.</summary>
    public bool CompiledByProjects { get; }

    /// <summary>Whether no project compiles the file, so its server checks nothing in it and says nothing of it: it is waited
    /// for no more, until one does (<see cref="ProjectsLoaded"/>).</summary>
    public bool Uncompiled { get; private set; }

    private bool? IsUncompiled() => CompiledByProjects && session?.Server.Compiles(document.Path) is { } compiles ? !compiles : null;

    /// <summary>The server's projects moved on: a file none compiles is let go of, what was found in it before gone, and one
    /// that a project compiles from now on told to the server again, which checks it only then. Whether that changed.</summary>
    internal bool ProjectsLoaded()
    {
        if (IsUncompiled() is not { } uncompiled || uncompiled == Uncompiled)
        {
            return false;
        }
        Uncompiled = uncompiled;
        if (uncompiled)
        {
            PushLanded();
            Show([]);
            return true;
        }
        AwaitPush();
        Lsp?.TellAgain();
        return true;
    }

    /// <summary>Holds the file's checks until its server's push for the text as it stands (<see cref="awaitingPush"/>).</summary>
    private void AwaitPush()
    {
        if (Lsp is null || Uncompiled || !WebServers.Of(Kind).AwaitsPush || Kind == WebServerKind.TypeScript && !Tsserver)
        {
            return;
        }
        sentAt = Stopwatch.GetTimestamp();
        if (awaitingPush is not { Lapsed: false })
        {
            awaitingPush?.Dispose();
            awaitingPush = document.Checking(Checker);
            BackgroundWork.Begin();
        }
        pushLimit?.Cancel();
        CancellationTokenSource limit = pushLimit = new CancellationTokenSource();
        IdeErrors.Observe(Task.Delay(PushLimit, limit.Token).ContinueWith(waited =>
        {
            if (!waited.IsCanceled)
            {
                UiThread.Post(() =>
                {
                    if (pushLimit == limit)
                    {
                        PushLapsed();
                    }
                });
            }
        }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default));
    }

    private void PushLanded()
    {
        pushLimit?.Cancel();
        pushLimit = null;
        if (awaitingPush is { } held)
        {
            awaitingPush = null;
            if (!held.Lapsed)
            {
                BackgroundWork.End();
            }
            held.Dispose();
        }
    }

    /// <summary>The push waited for its limit and never came: the file no longer waits for it, but lacks it.</summary>
    private void PushLapsed()
    {
        pushLimit = null;
        if (awaitingPush is { Lapsed: false } held)
        {
            held.Lapse();
            BackgroundWork.End();
        }
    }

    /// <summary>The diagnostics and colours asked for again (the server's refresh, a server started again).</summary>
    public void Refresh() => Pull(TimeSpan.Zero);

    public void Dispose()
    {
        diagnostics.Stop();
        engine.Clear();
        passengers.Clear();
        PushLanded();
        Unreached();
        document.Text.Changed -= OnChanged;
        document.Saved -= OnSaved;
        document.PropertyChanged -= OnDocumentChanged;
        if (Lsp is { } lsp)
        {
            lsp.DiagnosticsPushed -= OnPushed;
            lsp.Analyzed -= OnAnalyzed;
            lsp.Dispose();
        }
        Lsp = null;
    }

    private void OnChanged(object? sender, DocumentChangedEventArgs e)
    {
        diagnostics.Moved();
        // An engine's markers are shown again, as a key may take one onto or off a line the server marks.
        if (engine.Count > 0)
        {
            document.Markers = Shown();
        }
        AwaitPush();
        Pull(settle);
    }

    private void OnSaved(object? sender, EventArgs e) => Lsp?.Saved();

    private void OnDocumentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OpenDocument.Indentation))
        {
            TellIndentation();
        }
    }

    /// <summary>Tells TypeScript's server how the file indents, as Reformat Code lays it out (<see cref="FormattingOptions.Of"/>),
    /// as it opens and whenever that changes: a tsserver lays out all it writes from the file (a quick fix, a refactoring's
    /// new file and every other file it edits) by what it was told of the file, else by its own default of four spaces;
    /// TypeScript 7's own server keeps one layout for every file, so it is told the file's again before each request whose
    /// answer may write in it (<see cref="LspDocument.Laying"/>).</summary>
    private void TellIndentation()
    {
        if (!Tsserver && native is null || Lsp is not { } lsp || session is not { } running)
        {
            return;
        }
        FormattingOptions layout = FormattingOptions.Of(document.Indentation.Options, document.Conventions, document.Text.Snapshot);
        if (native is not null)
        {
            Volatile.Write(ref laid, layout);
            IdeErrors.Observe(TellAsync(() => native.TellAsync(running.Server, layout, CancellationToken.None)));
            return;
        }
        object told = new { file = lsp.Uri, formatOptions = new { tabSize = layout.TabSize, indentSize = layout.TabSize, convertTabsToSpaces = layout.InsertSpaces } };
        LspCommand request = new("configure", TsServerRequest, [JsonSerializer.SerializeToElement("configure"), JsonSerializer.SerializeToElement(told)]);
        IdeErrors.Observe(TellAsync(() => running.Server.ExecuteCommandAsync(request)));
    }

    private static async Task TellAsync(Func<Task> telling)
    {
        try
        {
            await telling();
        }
        catch (LanguageServerFailed failed) when (failed.Ended)
        {
            // The server started in its place is told as the file connects to it.
        }
    }

    /// <summary>A push from the server, on its thread: taken on the window's, if it answers the text as it stands (the
    /// version it answers told as it arrived, <see cref="LspDocument.Pushed"/>), which lets the file's checks go unless it
    /// came sooner after the text than its server answers one (a clean push is shown for any text) or its server says when it
    /// is done with one (<see cref="OnAnalyzed"/>); one for a text typed over leaves them held for the next.</summary>
    private void OnPushed(object? sender, EventArgs e)
    {
        if (sender is LspDocument lsp)
        {
            long arrived = Stopwatch.GetTimestamp();
            UiThread.Post(() =>
            {
                if (lsp == Lsp)
                {
                    (IReadOnlyList<Diagnostic> pushed, int version) = lsp.Pushed;
                    if (version == document.Text.Version)
                    {
                        Show(pushed);
                        if (session?.Pushes.SaysWhenDone != true && Stopwatch.GetElapsedTime(sentAt, arrived) >= (session?.Pushes.Rest ?? TimeSpan.Zero))
                        {
                            PushLanded();
                        }
                    }
                }
            });
        }
    }

    /// <summary>The server is done with a version, on its thread: the file's checks are let go where it is the text's as it
    /// stands, after the pushes before it are shown.</summary>
    private void OnAnalyzed(object? sender, int version) => UiThread.Post(() =>
    {
        if (sender == Lsp && version == document.Text.Version)
        {
            PushLanded();
        }
    });

    private void Pull(TimeSpan delay)
    {
        if (Lsp is not { } lsp)
        {
            return;
        }
        // A tsserver's server pushes its diagnostics and finds no colours: it is asked for the file's folds and whether a text is clean.
        if (Tsserver)
        {
            if (awaitingPush is { Lapsed: false } || Folds is not null)
            {
                diagnostics.Pull(delay, cancel => FoldsAndQuietAsync(lsp, cancel));
            }
            return;
        }
        if (Provides("diagnosticProvider") || Provides("colorProvider") || Folds is not null)
        {
            diagnostics.Pull(delay, cancel => PullAsync(lsp, cancel));
        }
    }

    /// <summary>What finds the file's folds where its server answers them (an HTML, CSS or script file's); null for another file.</summary>
    private ServerFolds? Folds => document.FoldFinder is ServerFolds folds && Provides("foldingRangeProvider") ? folds : null;

    /// <summary>A tsserver's file's folds, then whether its text is clean while its push is awaited.</summary>
    private async Task FoldsAndQuietAsync(LspDocument lsp, CancellationToken cancel)
    {
        if (Folds is { } folds)
        {
            await folds.AskAsync(lsp, document.Text, cancel);
        }
        if (awaitingPush is { Lapsed: false })
        {
            await QuietAsync(lsp, cancel);
        }
    }

    /// <summary>Whether TypeScript finds nothing in the text as it stands, asked of its tsserver, as its server pushes nothing
    /// for a clean text after a clean one: the file is then answered clean, else the push its problems make is waited for.</summary>
    private async Task QuietAsync(LspDocument lsp, CancellationToken cancel)
    {
        int version = document.Text.Version;
        foreach (string asked in (string[])["syntacticDiagnosticsSync", "semanticDiagnosticsSync", "suggestionDiagnosticsSync"])
        {
            if (session is not { } running)
            {
                return;
            }
            LspCommand request = new(asked, TsServerRequest, [JsonSerializer.SerializeToElement(asked), JsonSerializer.SerializeToElement(new { file = lsp.Uri })]);
            JsonElement answer = await running.Server.ExecuteCommandAsync(request, cancel);
            if (JsonMembers.Value(answer, "body") is not { ValueKind: JsonValueKind.Array } found || found.GetArrayLength() != 0)
            {
                return;
            }
        }
        if (!cancel.IsCancellationRequested && lsp == Lsp && version == document.Text.Version && awaitingPush is not null)
        {
            Show([]);
            PushLanded();
        }
    }

    /// <summary>The file's folds where its server answers them (<see cref="ServerFolds"/>), an F# file's inlay hints, its
    /// diagnostics where its server is asked for them (the rest push theirs), then its colours where it finds them, each for
    /// the text as it stands.</summary>
    private async Task PullAsync(LspDocument lsp, CancellationToken cancel)
    {
        if (Folds is { } folds)
        {
            await folds.AskAsync(lsp, document.Text, cancel);
        }
        if (WebServers.Of(Kind).ShowsHints && session?.Server.Provides("inlayHintProvider") == true)
        {
            await ShowHintsAsync(lsp, cancel);
        }
        if (session?.Server.Provides("diagnosticProvider") == true && await diagnostics.PulledAsync(lsp, cancel) is { } pulled)
        {
            int version = document.Text.Version;
            IReadOnlyList<Diagnostic> classes = await StylesheetFindingsAsync(cancel);
            if (cancel.IsCancellationRequested || version != document.Text.Version)
            {
                return;
            }
            Show([.. pulled, .. classes]);
        }
        if (session?.Server.Provides("colorProvider") == true)
        {
            (IReadOnlyList<ColorInformation> colours, int coloured) = await lsp.ColoursAsync(cancel);
            if (!cancel.IsCancellationRequested && coloured == document.Text.Version)
            {
                document.Swatches = Editors.ColourSwatches.Of(lsp, colours);
            }
        }
    }

    /// <summary>Which kinds of inlay hint the editors show, as Settings has them: parameters' names, inferred types.</summary>
    public Func<(bool Parameters, bool Types)> HintsShown { get; init; } = () => (true, true);

    /// <summary>The file's inlay hints of the kinds the editors show, for the text as it stands, placed off the window's
    /// thread; none asked for while they show neither.</summary>
    private async Task ShowHintsAsync(LspDocument lsp, CancellationToken cancel)
    {
        (bool parameters, bool types) = HintsShown();
        if (!parameters && !types)
        {
            document.InlayHints = [];
            return;
        }
        (IReadOnlyList<LspInlayHint> hints, int hinted) = await lsp.InlayHintsAsync(cancel);
        if (cancel.IsCancellationRequested || hinted != document.Text.Version)
        {
            return;
        }
        TextSnapshot text = document.Text.Snapshot;
        HintList shown = await BackgroundWork.Run(() =>
        {
            ServerLines lines = ServerLines.Of(text);
            return HintList.Of([.. hints.Where(hint => hint.Kind == Passenger.Lsp.InlayHintKind.Type ? types : parameters)
                .Select(hint => new InlayHint(lines.OffsetOf(hint.Position), hint.Label.Trim(), hint.PaddingLeft, hint.PaddingRight,
                    hint.Kind == Passenger.Lsp.InlayHintKind.Type ? Passenger.Editor.InlayHintKind.Type : Passenger.Editor.InlayHintKind.Parameter, hint))]);
        }, cancel);
        if (!cancel.IsCancellationRequested && hinted == document.Text.Version)
        {
            document.InlayHints = shown;
        }
    }

    private void Show(IReadOnlyList<Diagnostic> reported)
    {
        spoken = true;
        // The server's own codes stay with the diagnostics, which its quick fixes are asked for by.
        diagnostics.Take(Configuration ? [.. reported.Where(d => d.Code != TrailingComma)] : reported, (d, range) => DiagnosticMarks.Marker(Named(d), range));
        document.Markers = Shown();
    }

    /// <summary>A diagnostic with its code before its message: TypeScript's as TS2322 (from its own server, or the HTML
    /// server's script), a GDScript warning's as Godot names it (UNUSED_PARAMETER, which its message begins with or its code
    /// says), none for the rest, whose codes are lint rules' names or the JSON server's numbers.</summary>
    private static Diagnostic Named(Diagnostic diagnostic)
    {
        string? code = diagnostic is { CodeIsNumber: true, Code: { } number } && diagnostic.Source is "typescript" or "ts" or "js" ? $"TS{number}" : null;
        string message = diagnostic.Message;
        if (Godot.GodotServerWords.Warning(message, diagnostic is { Source: "gdscript", CodeIsNumber: false } ? diagnostic.Code : null) is ({ } warning, { } said))
        {
            (code, message) = (warning, said);
        }
        return new Diagnostic
        {
            Range = diagnostic.Range,
            Severity = diagnostic.Severity,
            Code = code,
            CodeDescription = diagnostic.CodeDescription,
            Source = diagnostic.Source,
            Message = message,
            Tags = diagnostic.Tags,
            Data = diagnostic.Data,
        };
    }

    /// <summary>The classes an HTML file writes that no stylesheet it links defines, for the text as it stands; none for
    /// another file, or while one linked could not be read.</summary>
    private async Task<IReadOnlyList<Diagnostic>> StylesheetFindingsAsync(CancellationToken cancel)
    {
        if (Kind != WebServerKind.Html || Stylesheets is not { } stylesheets)
        {
            return [];
        }
        TextSnapshot text = document.Text.Snapshot;
        PageClasses classes = await stylesheets.ClassesAsync(document.Path, cancel);
        return await BackgroundWork.Run(() => PageStylesheets.Unknown(text, razor: false, classes), cancel);
    }

}

/// <summary>A file's marks of Passenger's own reading as its last server had them: those beside the server's
/// (<see cref="WebDocument.ShowBeside"/>), a GDScript's shown until the server speaks (<see cref="WebDocument.ShowPassengers"/>),
/// and whether it had spoken of the file.</summary>
internal sealed record CarriedMarks(IReadOnlyList<Marker> Beside, IReadOnlyList<Marker> Passengers, bool Spoken)
{
    /// <summary>A file's first server's: none.</summary>
    public static readonly CarriedMarks None = new([], [], false);
}
