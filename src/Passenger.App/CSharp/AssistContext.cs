using Passenger.App.Editors;
using Passenger.App.MSBuild;
using Passenger.App.Web;
using Passenger.App.Workspace;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.CSharp;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>What every part of the code assistance shares: the editor shown and its file, the language services that
/// answer for it, each asked for every time it is used since a server started again is a new one, and what the parts
/// tell the window (the status bar's words, a place to go, a page to open, usages found, files changed).</summary>
internal sealed class AssistContext(EditorArea editors, Func<CSharpService?> service, Func<Words> whyNone)
{
    public EditorArea Editors => editors;

    /// <summary>The folder's C# language server, null without one.</summary>
    public CSharpService? CSharp => service();

    /// <summary>Why the folder has no C# language server (<see cref="CSharp"/> null): it is not trusted, or it has none.</summary>
    public Words WhyNoCSharp => whyNone();

    /// <summary>The window's JavaScript, TypeScript, HTML, CSS and JSON, for a web file shown.</summary>
    public Func<WebLanguages?>? Web { get; set; }

    /// <summary>The window's XAML, for a XAML file shown.</summary>
    public Func<XamlService?>? Xaml { get; set; }

    /// <summary>The window's MSBuild code help, for a project file shown.</summary>
    public Func<MSBuildService?>? MSBuild { get; set; }

    /// <summary>The stylesheets the window's pages link, for a Razor or HTML file shown.</summary>
    public Func<PageStylesheets?>? Stylesheets { get; set; }

    /// <summary>The scenes of the window's Godot projects, C# or GDScript alone, for a scene shown.</summary>
    public Func<Godot.GodotSceneIndex?>? GodotScenes { get; set; }

    /// <summary>The open shaders' marks from Godot's compiler, which its compiler and what it read of their uniforms come from.</summary>
    public Func<Godot.GodotShaderMarks?>? GodotShaders { get; set; }

    /// <summary>The open GDScripts' own trees and types.</summary>
    public Func<Godot.GodotScriptTypes?>? GodotScriptTypes { get; set; }

    /// <summary>The project of a game engine keeping companions beside its files that a path is of; null for none.</summary>
    public Func<string, Passenger.Workspace.CompanionProject?> CompanionsOf { get; set; } = _ => null;

    /// <summary>The open folder's projects, whether or not a language server has loaded them.</summary>
    public Func<IReadOnlyList<Passenger.Workspace.ProjectModel>> Projects { get; set; } = () => [];

    /// <summary>The text-serialized assets of the window's Unity project.</summary>
    public Func<Unity.UnityAssetIndex?>? UnityAssets { get; set; }

    /// <summary>The assets of the Unity project a file lies in among its own folders and that project's folder; null for a file of none.</summary>
    public (Unity.UnityAssetIndex Index, string Folder)? UnityOf(string path) =>
        UnityAssets?.Invoke() is { } index && CompanionsOf(path) is { Engine: Passenger.Workspace.GameEngine.Unity, Folder: var folder } ? (index, folder) : null;

    /// <summary>The scenes of the Godot project a file is of and that project's folder; null for a file of none.</summary>
    public (Godot.GodotSceneIndex Index, string Folder)? GodotOf(string path) =>
        GodotScenes?.Invoke() is { } index && index.GameOf(path) is { } folder ? (index, folder) : null;

    /// <summary>The languages' own answers, in the one order each command asks them.</summary>
    public LanguageAssists Languages { get; set; } = null!;

    public event EventHandler<(string Path, TextPosition Position)>? Navigated;

    public event EventHandler<UsagesFound>? UsagesFound;

    public event EventHandler<Words>? Message;

    public event EventHandler<Uri>? Browsed;

    public event EventHandler<object>? Followed;

    /// <summary>The keys that follow a link, as a tip shows them; null with none.</summary>
    public Func<Words?> FollowKeys { get; set; } = () => null;

    public event EventHandler<string>? Played;

    public CodeEditor Editor => editors.CodeEditor;

    public int Caret => Editor.Selections.Primary.Caret;

    /// <summary>The shown file's share of its language server: C#'s or Razor's, else a web language's.</summary>
    public IServerDocument? Current => editors.Active is { } active ? ServerOf(active) : null;

    /// <summary>What an ask of a place in a file answers, null once the file's text has moved on since it was asked: its
    /// offset is of that text, and in a shorter one may lie past the end, so what still reads there is let go of, a fault of
    /// its own too. Every ask holding an offset over a wait is made through it, or maps the offset (<see cref="ChangeTracker"/>).</summary>
    public static async Task<T?> AsAskedAsync<T>(OpenDocument document, Func<Task<T?>> ask) where T : class
    {
        TaskCompletionSource moved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<DocumentChangedEventArgs> changed = (_, _) => moved.TrySetResult();
        document.Text.Changed += changed;
        try
        {
            Task<T?> asked = ask();
            await Task.WhenAny(asked, moved.Task);
            if (!moved.Task.IsCompleted)
            {
                return await asked;
            }
            UnawaitedWork.Dismiss(asked);
            return null;
        }
        finally
        {
            document.Text.Changed -= changed;
        }
    }

    /// <summary>A file's share of its language server: C#'s or Razor's, else a web language's.</summary>
    public IServerDocument? ServerOf(OpenDocument document) => service()?.For(document) ?? (IServerDocument?)WebOf(document);

    public WebDocument? WebOf(OpenDocument document) => Web?.Invoke()?.For(document);

    /// <summary>The shown file's web language document, null for a file of none.</summary>
    public WebDocument? WebCurrent => editors.Active is { } active ? WebOf(active) : null;

    /// <summary>The shown file's XAML, null for a file that is not XAML of a project Passenger reads.</summary>
    public XamlDocument? XamlCurrent => editors.Active is { } active ? XamlOf(active) : null;

    public XamlDocument? XamlOf(OpenDocument? document) => document is null ? null : Xaml?.Invoke()?.For(document);

    public MSBuildDocument? MSBuildCurrent => editors.Active is { } active ? MSBuildOf(active) : null;

    public MSBuildDocument? MSBuildOf(OpenDocument? document) => document is null ? null : MSBuild?.Invoke()?.For(document);

    /// <summary>The shown file's syntax as it stands, the one parse of it everything shares; null for a file not C#.</summary>
    public ParsedText? Syntax => editors.Active?.Syntax?.Current;

    /// <summary>Whether the file shown is a Razor file, whose completion's words are markup's as well as C#'s.</summary>
    public bool InRazor => Current?.Lsp?.IsRazor == true;

    /// <summary>The server's document for the file shown: null for a file no server reads, and, said in the status bar for
    /// a command (<paramref name="what"/>), while the server cannot take it.</summary>
    public LspDocument? Ask(Words? what = null)
    {
        if (what is not null && Unready(what) is { } unready)
        {
            Say(unready);
        }
        return Current?.Lsp;
    }

    /// <summary>Why a command (<paramref name="what"/>) gets no server's document for the file shown, a server's file it
    /// cannot take yet, in the status bar's words; null where it has one, or no server reads the file.</summary>
    public Words? Unready(Words what) => Current is not { Lsp: null } current ? null
        : current is WebDocument && Web?.Invoke() is { } web && editors.Active is { } shown ? web.Unready(what, shown)
        : service() is { } csharp ? csharp.Unready(what, editors.Active)
        : null;

    /// <summary>An open file's server document as it is now, for what the person chose from an answer (a fix, a new
    /// name): the server that answered may have been started again while they chose.</summary>
    public LspDocument Now(OpenDocument document) => service()?.For(document)?.Lsp ?? WebOf(document)?.Lsp ?? throw new LanguageServerFailed(
        WebOf(document) is not null ? AssistWords.ItsServerNotRunning
        : service() is { } csharp ? AssistWords.CSharpNotReady(csharp.State) : WhyNoCSharp);

    /// <summary>Waits, for a change at an offset of a C# file, until the server holds in their projects the C# files come
    /// under the projects it reaches (<see cref="CSharpService.ReachedAsync"/>), for up to <see cref="Patience.Limit"/>, the
    /// status bar saying which meanwhile. Why not when the time is up, else null; null at once, the caller's offsets still
    /// standing, for a file of another server's or with none come.</summary>
    public async Task<Words?> TakenInAsync(OpenDocument document, Func<int> offset) =>
        CSharp is { IsReady: true, Arriving: true } csharp && csharp.For(document) is not null
            ? NotTakenIn(await csharp.ReachedAsync(document, offset, Patience.Limit, SayWaiting, CancellationToken.None))
            : null;

    /// <summary>Waits, for an edit the server worked out, until it holds in their projects the C# files come under the
    /// projects of the files the edit reaches (<see cref="CSharpService.ReachedAsync(System.Text.Json.JsonElement, TimeSpan,
    /// Action{string?}?, CancellationToken)"/>), for up to <see cref="Patience.Limit"/>, the status bar saying which
    /// meanwhile: why not when the time is up, else null; and whether any was waited for, which the edit went without.</summary>
    public async Task<(Words? Unloaded, bool Waited)> TakenInAsync(System.Text.Json.JsonElement edit)
    {
        if (CSharp is not { IsReady: true } csharp)
        {
            return (null, false);
        }
        (IReadOnlyList<(string Path, string Project)> left, bool waited) = await csharp.ReachedAsync(edit, Patience.Limit, SayWaiting, CancellationToken.None);
        return (NotTakenIn(left), waited);
    }

    /// <summary>Waits, for a question of another language's file that its project's C# answers (a MAUI page's expression),
    /// until the server holds in their projects the C# files come under the projects the file sees (<see
    /// cref="CSharpService.SeenFrom"/>), for up to <see cref="Patience.Limit"/>, the status bar saying which meanwhile. Why
    /// not when the time is up, else null.</summary>
    public async Task<Words?> TakenInAsync(string path) =>
        CSharp is { IsReady: true, Arriving: true } csharp
            ? NotTakenIn(await csharp.UnplacedAsync(Patience.Limit, looking: false, csharp.SeenFrom(path), SayWaiting, CancellationToken.None))
            : null;

    /// <summary>For a question about an offset of a C# file (Find Usages): waits until the server holds the file itself in
    /// its project, if it just came, for up to <see cref="Patience.Limit"/>; then the C# files come under the projects that
    /// can change the answer that it has not taken in yet, looked at once, which the answer says it went without.</summary>
    public async Task<IReadOnlyList<(string Path, string Project)>> UntakenAsync(OpenDocument document, Func<int> offset)
    {
        if (CSharp is not { IsReady: true, Arriving: true } csharp || csharp.For(document) is null)
        {
            return [];
        }
        IReadOnlyList<(string Path, string Project)> itself = await csharp.PlacedAsync(document.Path, Patience.Limit, looking: false, SayWaiting, CancellationToken.None);
        return itself.Count > 0 ? itself : await csharp.UntakenAsync(document, offset(), CancellationToken.None);
    }

    /// <summary>How many times in a row <see cref="AnsweredAsync"/> asks again a server that could not answer.</summary>
    private const int AskedAgain = 5;

    /// <summary>The C# server's answer of an open file for a box, card or list a person waits on, given to <paramref name="answered"/>:
    /// a question it could not answer (cancelled for a change it took in, refused, or gone with the server) asked again once a
    /// server answers for the file, at once where the one asked still does, else once another has taken the file in, up to
    /// <see cref="AskedAgain"/> times in a row while <paramref name="open"/> lets it, then its failure thrown; a file no C#
    /// server reads asked once. Each question is held as background work with its answer.</summary>
    public async Task AnsweredAsync<T>(OpenDocument document, LspDocument served, Func<LspDocument, CancellationToken, Task<T>> ask, Action<T> answered,
        CancellationToken open)
    {
        for (int failed = 0; ; failed++)
        {
            CSharpService waiting;
            LspDocument? gone;
            using (BackgroundWork.Scope())
            {
                try
                {
                    answered(await ask(served, open));
                    return;
                }
                catch (LanguageServerFailed refused) when (failed < AskedAgain && CSharp is { } csharp && csharp.For(document) is not null)
                {
                    (waiting, gone) = (csharp, refused.Ended ? served : null);
                }
            }
            // Not held: a server's start or a project's load may take long, or not end while what waits is open.
            served = await waiting.TakenInAsync(document, gone, open);
        }
    }

    private void SayWaiting(string? waiting) => Say(waiting is null ? string.Empty
        : global::Passenger.Workspace.WorkspaceModel.IsProjectFile(waiting) ? AssistWords.WaitingToLoadAgain(Words.Verbatim(Path.GetFileName(waiting)))
        : AssistWords.WaitingToLoadIntoProject(Words.Verbatim(Path.GetFileName(waiting))));

    /// <summary>The window's actions' work, which a change says its waits through.</summary>
    public ActionWork? Work { get; set; }

    /// <summary>What the Explorer has chosen for Reformat Code, Code Cleanup and Optimize Imports to run over where one is
    /// asked of it (its menu, or its keys while it has them); null where they act on the file shown.</summary>
    public Func<ActionContext, ChosenFiles?> Chosen { get; set; } = _ => null;

    /// <summary>The wait a run over many files takes for the C# language server, giving why a file it holds in no project yet
    /// is left (<see cref="Mcp.PassengerTools.WholeCodeAsync"/>).</summary>
    public Func<CancellationToken, Task<Func<string, string?>>>? WholeCode { get; set; }

    /// <summary>The open folder's Local History, which names a run over many files one change set.</summary>
    public Func<Passenger.App.History.LocalHistory?> History { get; set; } = () => null;

    /// <summary>Settings' C# formatter: what lays C# out for Reformat Code, Code Cleanup and Reformat on save.</summary>
    public Settings.CSharpFormatter CSharpFormatter { get; set; }

    /// <summary>dotnet format over C# files (canonical paths), whitespace alone or everything it fixes, as the window runs it
    /// for the open folder: null once it ran, else why not.</summary>
    public Func<IReadOnlyList<string>, bool, CancellationToken, Task<Words?>>? DotnetFormat { get; set; }

    /// <summary>A change the window makes of a server's edit, run in a <see cref="Patience"/>: made again once the server has
    /// read the files not open written a moment before it was asked (by Undo, another change, another program), what it
    /// waits for said as the work of the <paramref name="action"/> that asked for it.</summary>
    public async Task<RefactorOutcome> PatientlyAsync(string action, Func<Patience, Task<RefactorOutcome>> attempt)
    {
        (RefactorOutcome made, Words? unread) = await PatientlyAsync(action, attempt, made => made.Problem is not null);
        return made.Telling(unread);
    }

    /// <summary>As <see cref="PatientlyAsync(string, Func{Patience, Task{RefactorOutcome}})"/>, for an answer <paramref name="refused"/>
    /// tells a refusal of, with what is to be told beside it of open files on a share that did not answer, null for none. Every open file first takes what another program wrote in it, as the
    /// server is asked of each as the editor holds it (<see cref="EditorArea.TakeDiskTextsAsync(CancellationToken)"/>).</summary>
    public async Task<(T Answer, Words? Unread)> PatientlyAsync<T>(string action, Func<Patience, Task<T>> attempt, Func<T, bool> refused)
    {
        Action<Words?> waits = Work?.Waits(action, Say) ?? (stage =>
        {
            if (stage is not null)
            {
                Say(stage);
            }
        });
        int unread = (await Editors.TakeDiskTextsAsync(CancellationToken.None)).Unanswered.Count;
        T answer = await Patience.RunAsync(Editors.Commands, () => CSharp?.Session, attempt, refused, stage => waits(stage is null ? null : AssistWords.Waiting(stage)), CancellationToken.None,
            stages: waits);
        return (answer, unread == 0 ? null : AssistWords.ShareTakenAsLastRead(unread));
    }

    private static Words? NotTakenIn(IReadOnlyList<(string Path, string Project)> left) =>
        left.Count == 0 ? null
        : CSharpService.IsReload(left[0]) ? Refusals.NotLoadedAgain(Path.GetFileNameWithoutExtension(left[0].Project))
        : Refusals.NotTakenIn(Path.GetFileName(left[0].Path), Path.GetFileNameWithoutExtension(left[0].Project));

    /// <summary>The folder the open file's places are named from: the C# server's, else the web servers'.</summary>
    public string? Root => service()?.Session?.Folder ?? Web?.Invoke()?.Folder;

    /// <summary>Something to say in the status bar ("No usages found"), in the person's language.</summary>
    public void Say(Words message) => Message?.Invoke(this, message);

    /// <summary>Says in the status bar why a command got nothing from the server.</summary>
    public void Failed(Words what, LanguageServerFailed failed) => Say(SharedWords.Failed(what, failed.Why));

    /// <summary>A place to go: a file and a line and column (from zero).</summary>
    public void Navigate((string Path, TextPosition Position) place) => Navigated?.Invoke(this, place);

    /// <summary>Whether places to choose from (several declarations, implementations, base or derived symbols) are kept in
    /// the Find window rather than chosen in a popup.</summary>
    public Func<bool> KeepsPlaces { get; set; } = () => false;

    /// <summary>What a list of the uses of what a file declares went without (<see cref="ProjectSession.UsesWithout"/>);
    /// null where it went without none.</summary>
    public Func<string, NameReach, Words?> UsesWithout { get; set; } = (_, _) => null;

    /// <summary>What a change of a symbol's every use goes without (<see cref="UsesWithout"/>), by where the name declared at a
    /// place may be used from; null where nothing that did not load could use it.</summary>
    public Words? ChangedWithout(LspLocation declared)
    {
        if (DocumentUris.GeneratedName(declared.Uri) is not null)
        {
            return null;
        }
        string path = DocumentUris.ToPath(declared.Uri);
        if (UsesWithout(path, NameReach.Everywhere) is null)
        {
            return null;
        }
        ParsedText? syntax = Editors.Find(path)?.Syntax?.Current ?? (FileText.Load(path) is { } file ? SafeDeletion.Parse(file.Text, Editors.ParseOptions(path)) : null);
        return UsesWithout(path, syntax is null ? NameReach.Everywhere : DeclarationReach.Of(syntax, ServerLines.Of(syntax.Text).OffsetOf(declared.Range.Start)));
    }

    /// <summary>What a list of what implements, overrides or derives from what a file declares went without (<see
    /// cref="ProjectSession.DeclaredWithout"/>); null where it went without none.</summary>
    public Func<OpenDocument, Words?> DeclaredWithout { get; set; } = _ => null;

    /// <summary>Find Usages' answer, for the Find window, or Show Usages' for its popup at an offset: what was searched for,
    /// where it is used, and what the answer went without, when it did.</summary>
    /// <param name="of">The symbol they were asked for (<see cref="Listed"/>), which Rename and its kin act on in their list.</param>
    /// <param name="declares">Whether each place declares a symbol of its own (<see cref="CSharp.UsagesFound.Declares"/>).</param>
    public void ShowUsages(Words title, IReadOnlyList<LspLocation> usages, int? popupAt, Words? note = null, ToolWindows.ListedSymbol? of = null, bool declares = false) =>
        UsagesFound?.Invoke(this, new UsagesFound(title, usages, note, popupAt) { Of = of, Declares = declares, From = declaredHere.Value });

    /// <summary>The usages found of a place asked of, whichever file is shown by now: for the Find window, or the popup there while its
    /// file still is.</summary>
    public void ShowUsages(AskedPlace asked, Words title, IReadOnlyList<LspLocation> usages, bool inPopup, Words? note = null, Func<string, Words>? titled = null) =>
        ShowUsages(title, usages, inPopup ? asked.InSight : null, note, asked.Listed(titled));

    /// <summary>A place of a file to ask of, held while the answer is waited for.</summary>
    public AskedPlace Asked(OpenDocument document, int offset) => new(Editors, document, offset);

    /// <summary>Whether Find Usages answers in a file.</summary>
    public Func<OpenDocument, bool> FindsUsages { get; set; } = _ => false;

    /// <summary>The declaration whose usages Go to Declaration asks for, while it does.</summary>
    private readonly AsyncLocal<UsagesFrom?> declaredHere = new();

    /// <summary>Go to Declaration's one rule on a declaration itself: where one of the places it found is the very place asked,
    /// an offset of the file shown, it goes to the usages (<see cref="UsagesFound.From"/>), in every language that finds
    /// them; whether it does. A generator's code goes to the person's part of it as ever, and <paramref name="parts"/> offers
    /// the declaration's parts, where a generator made one and nothing uses it.</summary>
    public bool GoesToUses(IReadOnlyList<LspLocation> places, int offset, Action parts)
    {
        if (Editors.Active is not { OfNoFile: false } shown || GeneratedCode.IsCopy(shown.Path) || !FindsUsages(shown))
        {
            return false;
        }
        string uri = DocumentUris.FromPath(shown.Path);
        ServerLines lines = ServerLines.Of(shown.Text.Snapshot);
        LspPosition asked = lines.PositionOf(offset);
        LspPosition named = lines.PositionOf(WordStart(offset));
        if (!places.Any(p => DocumentUris.Same(p.Uri, uri) && (p.Range.Holds(asked) || p.Range.Start == named)))
        {
            return false;
        }
        IdeErrors.Observe(ToUsesAsync());
        return true;

        async Task ToUsesAsync()
        {
            using IDisposable held = BackgroundWork.Scope();
            declaredHere.Value = new UsagesFrom(places, parts);
            await Languages.UsagesAsync(offset, inPopup: !KeepsPlaces());
        }
    }

    /// <summary>The usages found of a name at a place asked of, for the Find window or the popup there; said where there are none.</summary>
    public void ShowFound(AskedPlace asked, string name, IReadOnlyList<LspLocation> usages, bool inPopup)
    {
        if (usages.Count == 0)
        {
            Say(AssistWords.NoUsagesFound);
            return;
        }
        ShowUsages(asked, AssistWords.UsagesOf(Words.Verbatim(name)), usages, inPopup);
    }

    /// <summary>The symbol named at an offset of a file, as a list asked for there keeps it, titled by its name as
    /// <paramref name="titled"/> says (<see cref="AssistWords.UsagesOf"/> where it doesn't); null with no name there.</summary>
    public static ToolWindows.ListedSymbol? Listed(OpenDocument document, int offset, Func<string, Words>? titled = null)
    {
        TextSnapshot text = document.Text.Snapshot;
        offset = Math.Min(offset, text.Length);
        return !document.OfNoFile && NameAt(text, offset) is { Length: > 0 } name
            ? new ToolWindows.ListedSymbol(name, document.Path, text.GetPosition(TextNavigation.WordAt(text, offset).Start), titled ?? (now => AssistWords.UsagesOf(Words.Verbatim(now)))) : null;
    }

    /// <summary>A name was renamed, its files written: a list of its usages goes by the new one.</summary>
    public event EventHandler<(string Old, string New)>? Renamed;

    /// <summary>Tells that a name was renamed.</summary>
    public void TellRenamed(string old, string now) => Renamed?.Invoke(this, (old, now));

    /// <summary>How the window runs a change of files beyond the open ones (<see cref="ChangeFilesAsync"/>).</summary>
    public Func<IReadOnlyCollection<string>, CommandHistory.Recording, Action, Task>? FilesChanging { get; set; }

    /// <summary>Where the files nested under one go as it takes a new name, as a form's .resx, each language's too.</summary>
    public Func<string, string, IEnumerable<(string From, string To)>> Nested { get; set; } = (_, _) => [];

    /// <summary>What names files by their paths, as a project that lists its own, follows them within a command; why one could not, else null.</summary>
    public Func<IReadOnlyList<(string From, string To)>, CommandHistory.Recording, Words?> FollowMoved { get; set; } = (_, _) => null;

    /// <summary>Runs a refactoring's change of files beyond the open ones within its command's recording, which writes the
    /// files not open it changes (<see cref="CommandHistory.Recording.WriteAsync"/>); the window follows it once they are
    /// written: what it made, moved or deleted among <paramref name="paths"/>, which the Explorer and Git then show, and the
    /// projects and XAML that read a text it changed. Throws <see cref="WorkspaceEditFailed"/> for a file the disk refused,
    /// once all the command did is taken back.</summary>
    public async Task ChangeFilesAsync(IReadOnlyCollection<string> paths, CommandHistory.Recording recording, Action change)
    {
        if (FilesChanging is { } following)
        {
            await following(paths, recording, change);
            return;
        }
        change();
        await WorkspaceEdits.WrittenAsync(recording, await recording.WriteAsync());
    }

    /// <summary>A page to open in the browser: an ESLint rule's, an image's registry page.</summary>
    public void Browse(Uri page) => Browsed?.Invoke(this, page);

    /// <summary>A link to follow: an address written in a file's comment or string, by what it opens.</summary>
    public void Follow(object target) => Followed?.Invoke(this, target);

    /// <summary>A sound file to play: one a path in the code names, its card's Play pressed.</summary>
    public void Play(string file) => Played?.Invoke(this, file);

    /// <summary>A file's text as the editor has it, else the disk's (<see cref="EditorArea.TextOf"/>); empty when it cannot be read.</summary>
    public string ReadOpenOrDisk(string path) => editors.TextOf(path)?.ToString() ?? string.Empty;

    /// <summary>Whether a character is a C# name's, as Roslyn reads one: a letter, a decimal digit, connector punctuation, a
    /// combining mark or a format character. The names of XAML, MSBuild and a shader are read by it too.</summary>
    public static bool IsIdentifierChar(char c) => Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsIdentifierPartCharacter(c);

    /// <summary>Whether a C# name may start with a character, as Roslyn reads one: a letter or '_'.</summary>
    public static bool IsIdentifierStart(char c) => Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsIdentifierStartCharacter(c);

    /// <summary>Whether the character just typed before an offset of the editor's text starts a name there: one a name may
    /// start with, after none of a name's.</summary>
    public bool StartsName(char typed, int caret) => IsIdentifierStart(typed) && WordStart(caret) == caret - 1;

    /// <summary>Where the identifier before an offset of the editor's text starts.</summary>
    public int WordStart(int caret) => WordStart(Editor.Document.Snapshot, caret);

    /// <summary>Where the identifier before an offset of a text starts: of what is asked about, where a wait came between.</summary>
    public static int WordStart(TextSnapshot text, int caret)
    {
        int start = Math.Min(caret, text.Length);
        while (start > 0 && IsIdentifierChar(text[start - 1]))
        {
            start--;
        }
        return start;
    }

    /// <summary>The name at an offset of the editor's text, or empty where there is none.</summary>
    public string NameAt(int offset) => NameAt(Editor.Document.Snapshot, offset);

    /// <summary>The name at an offset of a text, or empty where there is none.</summary>
    public static string NameAt(TextSnapshot text, int offset)
    {
        TextRange word = TextNavigation.WordAt(text, Math.Min(offset, text.Length));
        return word.Length > 0 && WordCharacters.IsWord(text[word.Start]) ? text.GetText(word) : string.Empty;
    }
}
