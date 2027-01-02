using Avalonia.Media;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Xaml.Metadata;

namespace Passenger.App.CSharp;

/// <summary>A language's answers to the editor's commands in the file shown: what typing opens, completion, the hover
/// card, Go to Declaration, Find Usages, Rename and Reformat Code. Each answers for the files that are its own and
/// passes (false, or null) on any other, or where it leaves the answer to the next on the ladder
/// (<see cref="LanguageAssists"/>).</summary>
internal abstract class LanguageAssist
{
    protected static readonly Task<bool> Passed = Task.FromResult(false);

    protected static readonly Task<bool> Answered = Task.FromResult(true);

    protected static readonly Task<Declared?> NotDeclared = Task.FromResult<Declared?>(null);

    protected static readonly Task<Action?> NowhereToGo = Task.FromResult<Action?>(null);

    /// <summary>Opens completion or Parameter Info for what was just typed in the file shown, as its language has it.</summary>
    public virtual bool Typed(string text) => false;

    /// <summary>Whether the language writes more once a key has typed <paramref name="typed"/> at the one caret of the file
    /// shown, asked before it is typed (<see cref="Passenger.Editor.CodeEditor.FormatsTyped"/>).</summary>
    public virtual bool FormatsTyped(string typed) => false;

    /// <summary>Enter that opened no block at the one caret of the file shown, where the language writes what goes on from it,
    /// joined to Enter's step of Undo (<see cref="Passenger.Editor.CodeEditor.LineBroken"/>).</summary>
    public virtual void FormatLineBreak()
    {
    }

    /// <summary>The completion list at the caret.</summary>
    public virtual Task<bool> CompleteAsync(string? trigger, bool incomplete) => Passed;

    /// <summary>What a list worked out over a wait answers where the person went on meanwhile, null where it may be shown:
    /// let go of or another file shown, it opens nothing; typed on, it is made again for the text as it stands now, as no
    /// later letter of a name asks for one.</summary>
    protected async Task<bool?> OvertakenAsync(AssistContext context, OpenDocument shown, TextSnapshot asked, CancellationTokenSource cancel, string? trigger, bool incomplete)
    {
        if (cancel.IsCancellationRequested || context.Editors.Active != shown)
        {
            return true;
        }
        return shown.Text.Snapshot != asked ? await CompleteAsync(trigger, incomplete) : null;
    }

    /// <summary>One of the language's own items (<see cref="CodeCompletion.Completion.Own"/>) put in place of what was
    /// typed from <paramref name="start"/>.</summary>
    public virtual void Commit(CompletionItem item, int start)
    {
    }

    /// <summary>A chosen item's words written over the stretch it completes, from <paramref name="start"/> to
    /// <paramref name="end"/>, the caret after them.</summary>
    protected static void WriteOver(AssistContext context, string written, int start, int end) =>
        context.Editor.ApplyEdits([new TextEdit(start, Math.Max(0, end - start), written)], SelectionSet.Single(start + written.Length));

    /// <summary>A chosen item written over what it replaces, a snippet expanded there (<see cref="WriteOver(AssistContext, string, int, int)"/>,
    /// the caret after it also where nothing had been typed), and the list asked for again where the item says so.</summary>
    protected static void WriteOver(AssistContext context, CodeCompletion completion, TextRange replaced, string insert, bool snippet, bool reopen)
    {
        if (snippet)
        {
            context.Editor.InsertSnippet(replaced, Snippet.FromProtocol(insert));
        }
        else
        {
            WriteOver(context, insert, replaced.Start, replaced.End);
        }
        if (reopen)
        {
            IdeErrors.Observe(completion.Start(null));
        }
    }

    /// <summary>The list opened where a key typed one of the language's own triggers (<paramref name="trigger"/>) or a name's
    /// first character at the caret; the last character typed.</summary>
    protected static char OpenOnName(AssistContext context, CodeCompletion completion, string text, bool trigger)
    {
        char last = text[^1];
        if (trigger || context.StartsName(last, context.Caret))
        {
            IdeErrors.Observe(completion.Start(null));
        }
        return last;
    }

    /// <summary>What the card beside the list says of one of the language's own items; null for none.</summary>
    public virtual Words? Describe(CompletionItem item) => null;

    /// <summary>The card beside the list of one of the language's own items, added to <paramref name="card"/>: its words
    /// (<see cref="Describe(CompletionItem)"/>) unless the language says more; false for none.</summary>
    public virtual bool Describe(CompletionItem item, IHoverCard card)
    {
        if (Describe(item) is not { IsEmpty: false } words)
        {
            return false;
        }
        card.AddText(words);
        return true;
    }

    /// <summary>The colour badge of one of the language's own items; null for none.</summary>
    public virtual IBrush? Swatch(CompletionItem item) => null;

    /// <summary>What the hover card says of an offset of a file, added to <paramref name="card"/>, the window's and an
    /// agent's alike; an abandoned one throws <see cref="OperationCanceledException"/>, so the card is not shown.</summary>
    public virtual Task<bool> HoverAsync(IHoverCard card, OpenDocument document, int offset, CancellationToken cancel) => Passed;

    /// <summary>The language's own fixes at an offset of a file, Passenger's that need no server, from its reading of the file
    /// as it holds it now (<see cref="ReadyAsync"/> brings that up to the text); none by default.</summary>
    public virtual IReadOnlyList<EditorFix> Fixes(OpenDocument document, int offset) => [];

    /// <summary>Brings the language's reading of a file up to its text as it stands, before its fixes are asked for.</summary>
    public virtual Task ReadyAsync(OpenDocument document) => Task.CompletedTask;

    /// <summary>Go to Declaration from an offset of the file shown: what goes there, or says why it can't, null where the
    /// language passes. Finding it neither moves nor says anything, as the text may move on first and the ask be let go of
    /// (<see cref="LanguageAssists.DefinitionAsync"/>).</summary>
    public virtual Task<Action?> DefinitionAsync(int offset) => NowhereToGo;

    /// <summary>Where Go to Declaration goes from an offset of a file, as <see cref="DefinitionAsync"/> goes from the file
    /// shown, for an agent; it answers for the same files, and passes (null) where that passes.</summary>
    public virtual Task<Declared?> DeclaredAsync(OpenDocument document, int offset) => NotDeclared;

    /// <summary>Go to Declaration from an offset of the file shown, to where <see cref="DeclaredAsync"/> leads. A file is the
    /// language's where <paramref name="owns"/> says so, the status bar saying so where it leads nowhere; with no
    /// <paramref name="owns"/>, only where it leads somewhere, else passed on (null).</summary>
    protected async Task<Action?> GoToDeclarationAsync(AssistContext context, CodeNavigation navigation, int offset, Func<OpenDocument, bool>? owns = null)
    {
        if (context.Editors.Active is not { } shown || owns?.Invoke(shown) == false)
        {
            return null;
        }
        if (await DeclaredAsync(shown, offset) is { } declared)
        {
            return () => navigation.Go(declared, offset, onItself: true);
        }
        return owns is null ? null : () => context.Say(Refusals.NoDeclaration);
    }

    /// <summary>Find Usages from an offset, or Show Usages' popup there (<paramref name="inPopup"/>).</summary>
    public virtual Task<bool> UsagesAsync(int offset, bool inPopup) => Passed;

    /// <summary>Rename at the caret: its box, or why not.</summary>
    public virtual bool Rename(int caret) => false;

    /// <summary>A file laid out for Reformat Code or Code Cleanup (<paramref name="what"/>), the window's and an agent's alike,
    /// only <paramref name="within"/> when given.</summary>
    public virtual Task<CodeActions.Reformatted?> FormatAsync(OpenDocument document, TextRange? within, Words what) =>
        Task.FromResult<CodeActions.Reformatted?>(null);
}

/// <summary>A language whose files name the folder's C# in their markup (a Web Forms page's, an MVC view's).</summary>
internal interface INamesCode
{
    /// <summary>What a file names at a place, where its name starts there and where the folder's C# declares it, or the file's own; null for what neither does.</summary>
    Task<(string Name, int Start, SourcePlace Declared)?> NamedAtAsync(OpenDocument document, int offset);

    /// <summary>A file's C# as its text stands; null before the server has loaded.</summary>
    Task<ServedCode?> CodeAsync(OpenDocument document);

    /// <summary>Where such a file imports a namespace, and what is written there, the line's break left to who writes it.</summary>
    (int At, string Line) ImportOf(string text, string name);
}

/// <summary>The languages' own answers, asked in one order by every command: an address written in a comment or a string, an .http file's routes, an
/// .editorconfig's keys, a .gitattributes' attributes, a .gitignore's paths, an MSBuild file's,
/// XAML's, a compose file's, a settings file's configuration, a page's stylesheets' classes, a Web Forms page's directives and controls, a GDScript's own reading
/// while Godot's server has not started, an AppHost of another language's resource names, a web language's, a Godot shader's, a Unity shader's, a Godot scene's, a .feature file's (and a C# step
/// definition's steps), a Unity asset's, a SQL file's, a migration's tables, then C#'s, Razor's and any file left; the first that answers is the command's.</summary>
internal sealed class LanguageAssists(EditorArea editors, LinkAssist links, HttpAssist http, EditorConfigAssist editorConfig, GitAttributesAssist gitAttributes, GitIgnoreAssist gitIgnore, MSBuildAssist msbuild, XamlAssist xaml, ComposeAssist compose, SettingsAssist settings,
    CssClassAssist classes, PageAssist pages, ViewAssist views, GDScriptAssist gdscript, AppHostAssist appHosts, WebAssist web, GodotShaderAssist shaders, ShaderLabAssist shaderLab, GodotAssist godot, GherkinAssist gherkin, UnityAssetAssist unity, SqlAssist sql,
    MigrationAssist migrations, CSharpAssist csharp)
{
    private readonly IReadOnlyList<LanguageAssist> ladder = [links, http, editorConfig, gitAttributes, gitIgnore, msbuild, xaml, compose, settings, classes, pages, views, gdscript, appHosts, web, shaders,
        shaderLab, godot, gherkin, unity, sql, migrations, csharp];

    public AppHostAssist AppHosts => appHosts;

    public SqlAssist Sql => sql;

    public GherkinAssist Gherkin => gherkin;

    public CssClassAssist Classes => classes;

    public PageAssist Pages => pages;

    public ViewAssist Views => views;

    /// <summary>The language that names the folder's C# in a file's markup; null for any other file's.</summary>
    public INamesCode? NamesCode(OpenDocument document) => WebForms.PageChecks.IsPage(document) ? pages : WebForms.ViewChecks.IsView(document) ? views : null;

    public GodotShaderAssist Shaders => shaders;

    public ShaderLabAssist ShaderLab => shaderLab;

    public GodotAssist Godot => godot;

    public GDScriptAssist GDScript => gdscript;

    public HttpAssist Http => http;

    public EditorConfigAssist EditorConfig => editorConfig;

    public GitAttributesAssist GitAttributes => gitAttributes;

    public GitIgnoreAssist GitIgnore => gitIgnore;

    public MSBuildAssist MSBuild => msbuild;

    public XamlAssist Xaml => xaml;

    /// <summary>Where Passenger finds the C# symbol at an offset of a C# file used beside the places its server found
    /// (<paramref name="served"/>): where XAML or a Web Forms page names it, a Godot game's scenes and other names for it, less those the
    /// server found too (a Godot member's uses by its other names hold those of the generated one), and a Unity project's
    /// assets. <paramref name="reading"/> is told as a project's XAML is read, by work a person waits on.</summary>
    public async Task<IReadOnlyList<LspLocation>> UsedBesideServerAsync(OpenDocument document, LspDocument lsp, int offset, IReadOnlyList<LspLocation> served,
        Action<Words>? reading = null)
    {
        using ChangeTracker waited = new(document.Text);
        return [.. await xaml.CodeUsesAsync(document, lsp, offset, reading), .. DocumentUris.Besides(await csharp.GodotUsesAsync(document, lsp, waited.MapOffset(offset)), served),
            .. await csharp.UnityUsesAsync(document, lsp, waited.MapOffset(offset)),
            .. pages.MayUseCodeOf(document) ? await pages.CodeUsesAsync(await lsp.SymbolAtAsync(waited.MapOffset(offset))) : []];
    }

    /// <summary>Every use there is to find of the symbol at a place held on, its declarations among them: the places its server
    /// finds, those beside them (<see cref="UsedBesideServerAsync"/>) and the steps a step definition binds.</summary>
    public async Task<IReadOnlyList<LspLocation>> UsesAsync(LspDocument lsp, AskedPlace asked, Action<Words>? reading = null)
    {
        IReadOnlyList<LspLocation> served = await lsp.ReferencesAsync(asked.Offset);
        return [.. served, .. await UsedBesideServerAsync(asked.Document, lsp, asked.Offset, served, reading), .. await gherkin.AgentBoundStepsAsync(asked.Document, asked.Offset)];
    }

    /// <summary>Whether a C# file's symbols may be used where its server can't see (<see cref="UsedBesideServerAsync"/>): in
    /// XAML a project using it may hold, in a Godot game, in a Unity project's assets, or in a Web Forms page.</summary>
    public bool MayBeUsedBesideServer(OpenDocument document) => xaml.MayUseCodeOf(document) || csharp.InGodotGame(document) || csharp.InUnityProject(document)
        || pages.MayUseCodeOf(document);

    /// <summary><see cref="MayBeUsedBesideServer"/> once the folders of the projects using the file are walked, where none was
    /// yet, so no file of projects holding no XAML is.</summary>
    public async Task<bool> IsUsedBesideServerAsync(OpenDocument document) =>
        csharp.InGodotGame(document) || csharp.InUnityProject(document) || pages.MayUseCodeOf(document) || await xaml.HoldsXamlUsingAsync(document);

    public ComposeAssist Compose => compose;

    public SettingsAssist Settings => settings;

    public WebAssist Web => web;

    public CSharpAssist CSharp => csharp;

    /// <summary>Whether any language writes more once a key has typed this at the one caret (<see cref="LanguageAssist.FormatsTyped"/>).</summary>
    public bool FormatsTyped(string typed) => ladder.Any(language => language.FormatsTyped(typed));

    /// <summary>Each language's writing after Enter that opened no block (<see cref="LanguageAssist.FormatLineBreak"/>).</summary>
    public void FormatLineBreak()
    {
        foreach (LanguageAssist language in ladder)
        {
            language.FormatLineBreak();
        }
    }

    public void Typed(string text)
    {
        foreach (LanguageAssist language in ladder)
        {
            if (language.Typed(text))
            {
                return;
            }
        }
    }

    public async Task CompleteAsync(string? trigger, bool incomplete)
    {
        foreach (LanguageAssist language in ladder)
        {
            if (await language.CompleteAsync(trigger, incomplete))
            {
                return;
            }
        }
    }

    /// <summary>Every language's own fixes at an offset of a file, in the ladder's order: what Show Fixes and Refactorings and an
    /// agent's code_fixes both list after the window's other fixes.</summary>
    public IReadOnlyList<EditorFix> Fixes(OpenDocument document, int offset) => [.. ladder.SelectMany(l => l.Fixes(document, offset))];

    /// <summary>Every language's reading of a file brought up to its text, so its fixes stand on what it says now.</summary>
    public async Task ReadyAsync(OpenDocument document)
    {
        foreach (LanguageAssist language in ladder)
        {
            await language.ReadyAsync(document);
        }
    }

    /// <summary>The first language's answer of a place in a file; null where none has one, or once the text has moved on:
    /// the place is no longer there, so what still finds one is let go of and no language after it is asked.</summary>
    private Task<T?> FirstAsync<T>(OpenDocument document, Func<LanguageAssist, Task<T?>> ask) where T : class => AssistContext.AsAskedAsync(document, async () =>
    {
        TextSnapshot asked = document.Text.Snapshot;
        foreach (LanguageAssist language in ladder)
        {
            if (await ask(language) is { } answer)
            {
                return answer;
            }
            if (document.Text.Snapshot != asked)
            {
                break;
            }
        }
        return null;
    });

    public Task HoverAsync(IHoverCard card, OpenDocument document, int offset, CancellationToken cancel) =>
        FirstAsync(document, async language => await language.HoverAsync(card, document, offset, cancel) ? language : null);

    /// <summary>Go to Declaration from an offset of the file shown, which ends with nothing gone to or said once its text
    /// moves on, or another file is shown, before a language's answer comes.</summary>
    public async Task DefinitionAsync(int offset)
    {
        if (editors.Active is { } shown && await FirstAsync(shown, language => language.DefinitionAsync(offset)) is { } go && editors.Active == shown)
        {
            go();
        }
    }

    /// <summary>Whether a language's Go to Declaration leads somewhere from an offset of a file, a place or a page, a link's
    /// own leading aside; a server's failure leads nowhere.</summary>
    public async Task<bool> DeclaresAsync(OpenDocument document, int offset)
    {
        try
        {
            return sql.DeclarationAt(document, offset) is not null
                || await DeclaredAsync(document, offset) is { Places.Count: > 0 } or { Page: not null };
        }
        catch (LanguageServerFailed)
        {
            return false;
        }
    }

    /// <summary>Where Go to Declaration goes from an offset of a file, for an agent; null where no language answers, or the
    /// text moves on first.</summary>
    public Task<Declared?> DeclaredAsync(OpenDocument document, int offset) => FirstAsync(document, language => language.DeclaredAsync(document, offset));

    /// <summary>Find Usages from an offset of the file shown, or Show Usages' popup: each language asked of the name wherever
    /// what is typed meanwhile moves it, and none after another file is shown.</summary>
    public async Task UsagesAsync(int offset, bool inPopup)
    {
        if (editors.Active is not { } shown)
        {
            return;
        }
        using ChangeTracker asked = new(shown.Text);
        foreach (LanguageAssist language in ladder)
        {
            if (await language.UsagesAsync(asked.MapOffset(offset), inPopup) || editors.Active != shown)
            {
                return;
            }
        }
    }

    public void Rename(int caret)
    {
        foreach (LanguageAssist language in ladder)
        {
            if (language.Rename(caret))
            {
                return;
            }
        }
    }

    /// <summary>A file laid out by its language's own formatter for Reformat Code or Code Cleanup (<paramref name="what"/>); null
    /// where none formats it, for its language server.</summary>
    public async Task<CodeActions.Reformatted?> FormatAsync(OpenDocument document, TextRange? within, Words what)
    {
        using ChangeTracker asked = new(document.Text);
        foreach (LanguageAssist language in ladder)
        {
            if (await language.FormatAsync(document, asked.MapRange(within), what) is { } done)
            {
                return done;
            }
        }
        return null;
    }
}

/// <summary>What a hover card is given, part by part: the window's card shows each, an agent reads them as text.</summary>
internal interface IHoverCard
{
    /// <summary>Code, as written, coloured as its language is in the editor; plain for none. Words in it are the person's
    /// language on the window's card and English on an agent's.</summary>
    void AddCode(Words code, Languages.Language? language = null);

    /// <summary>Words, the person's language on the window's card and English on an agent's.</summary>
    void AddText(Words text);

    /// <summary>What a language server says of a place.</summary>
    void AddHover(Hover hover, bool csharp = false);

    /// <summary>Whether the card says a symbol's whole documentation (<see cref="Hover.Documentation"/>): Quick
    /// Documentation's at the caret, an agent's code_symbol; a hover says less.</summary>
    bool Whole => false;

    /// <summary>A file the code names, previewed: by its words where it cannot be shown.</summary>
    void AddPreview(FilePreview preview) => AddText(preview.Words);

    /// <summary>A chart and what goes with it (its legend), drawn where the card is drawn and passed over where it is words.</summary>
    void AddChart(Avalonia.Controls.Control chart)
    {
    }
}

/// <summary>What a file a path in the code names is: a picture, a sound, a scene.</summary>
internal enum PreviewKind
{
    Picture,
    Sound,
    Scene,
}

/// <summary>A file a path in the code names, as its card previews it: the file, the name the code gives it, what it is,
/// its words (the name, what it is, a scene's top nodes), and a scene's top nodes, its root's first, as its words name each,
/// with how many more it holds.</summary>
internal sealed record FilePreview(string File, string Named, PreviewKind Kind, Words Words, IReadOnlyList<Words> Nodes)
{
    public int More { get; init; }
}

/// <summary>Where Go to Declaration goes, the window's and an agent's alike: its places as a language server names them,
/// each with the words its choice shows (<see cref="Names"/>, none for one shown by its line of code); else a page that
/// declares it (an image's registry page), or the words for there being none.</summary>
internal sealed record Declared(IReadOnlyList<LspLocation> Places, Words None)
{
    /// <summary>The words each place's choice shows, in order; null where each is shown by its line of code.</summary>
    public IReadOnlyList<Words?>? Names { get; init; }

    /// <summary>What the places to choose from are called.</summary>
    public Words Title { get; init; } = AssistWords.Declarations;

    /// <summary>A page that declares it in place of a file, which <see cref="None"/> names.</summary>
    public Uri? Page { get; init; }

    /// <summary>What to tell the person of places that are not quite what was asked for; null where they are.</summary>
    public Words? Note { get; init; }

    /// <summary>Places in the editor's lines, as a language server names them (<see cref="ServerPlaces.ServerPositionOf"/>).</summary>
    public static IReadOnlyList<LspLocation> Served(IEnumerable<(string Path, TextPosition Position)> places, Func<string, TextSnapshot?> texts) =>
        [.. places.Select(p =>
        {
            LspPosition at = ServerPlaces.ServerPositionOf(texts(p.Path), p.Position);
            return new LspLocation(DocumentUris.FromPath(p.Path), new LspRange(at, at));
        })];
}
