using Avalonia.Controls;
using Avalonia.VisualTree;
using Passenger.App.CSharp;
using Passenger.App.DependencyMap;
using Passenger.App.Editors;
using Passenger.App.Run;
using Passenger.App.Showing;
using Passenger.App.Vcs;
using Passenger.App.WinForms;
using Passenger.App.Workspace;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App;

/// <summary>A file's picture drawn apart from what the window shows (<see cref="ShownViews"/>), for an agent that names the
/// file: the same drawing whoever's window it is, and nothing of the window's moves, no tab opened or chosen, no caret, no
/// scroll, no pane.</summary>
public partial class MainWindow
{
    private readonly ShownViews apart = new();

    private IReadOnlyList<ShownKind>? shownKinds;

    /// <summary>The kinds of file drawn, each by its names, but a form, whose files only their text tells apart.</summary>
    private IReadOnlyList<ShownKind> ShownKinds => shownKinds ??=
    [
        new(XamlService.IsXaml, DrawPageAsync) { Themed = true, Sized = true, Spoken = true },
        new(EditorArea.IsSvg, async (path, how, cancel) =>
        {
            string text = await TextDrawnAsync(path, cancel);
            return await BackgroundWork.Run(() => ShownDrawing.OfSvg(path, text, how), cancel);
        }) { Themed = true },
        new(path => AssetPreview.KindOf(path) == AssetKind.Image, (path, how, cancel) => BackgroundWork.Run(() => ShownDrawing.OfImage(path, how), cancel)) { Themed = true },
        new(path => AssetPreview.KindOf(path) == AssetKind.Font, ShownFont.DrawAsync) { Themed = true, Sized = true },
        new(path => Languages.Language.ForPath(path) is { } language && (language == Languages.Language.Markdown || language == Languages.Language.Mermaid),
            async (path, how, cancel) => await ShownMarkdown.DrawAsync(path, await TextDrawnAsync(path, cancel), Editors.Root(), how, cancel)) { Themed = true, Sized = true },
        new(path => Languages.Language.ForPath(path) == Languages.Language.Html, DrawHtmlAsync) { Themed = true, Sized = true, Spoken = true },
        new(ShownScene.Is, async (path, _, cancel) =>
        {
            string text = await TextDrawnAsync(path, cancel);
            return await BackgroundWork.Run(() => ShownScene.OfText(path, text), cancel);
        }),
        new(ClassDiagramFile.Is, DrawClassesAsync) { Themed = true, AsksCode = true },
        new(Passenger.Workspace.WorkspaceModel.IsSolution, DrawProjectsAsync) { Themed = true, AsksCode = true },
    ];

    /// <summary>A kind of file drawn, and which of the ways to draw one it takes.</summary>
    private sealed record ShownKind(Func<string, bool> Takes, Func<string, ShownAs, CancellationToken, Task<ShownPicture>> Draw)
    {
        /// <summary>Light or dark as asked.</summary>
        public bool Themed { get; init; }

        /// <summary>At another size than its own.</summary>
        public bool Sized { get; init; }

        /// <summary>In a language asked.</summary>
        public bool Spoken { get; init; }

        /// <summary>Whether it asks the C# server of the code, which is waited for first.</summary>
        public bool AsksCode { get; init; }
    }

    /// <summary>Whether a file's picture is worked out from the solution's code, so its server must have loaded.</summary>
    internal bool DrawnFromCode(string path) => ShownKinds.FirstOrDefault(k => k.Takes(path)) is { AsksCode: true };

    /// <summary>A file's picture as its text stands (<see cref="ShownKinds"/>), a Windows Forms form's by any of its files;
    /// refused where nothing draws the file, or not in the way asked.</summary>
    internal async Task<ShownPicture> DrawApartAsync(string path, ShownAs how, CancellationToken cancel)
    {
        UiThread.Check();
        ShownPicture shown;
        if (ShownKinds.FirstOrDefault(k => k.Takes(path)) is { } kind)
        {
            string[] refused = how.Beyond(kind.Themed, kind.Sized, kind.Spoken);
            if (refused.Length > 0)
            {
                throw NotSo(Path.GetFileName(path), refused);
            }
            shown = await kind.Draw(path, how, cancel);
        }
        else
        {
            shown = await DrawFormAsync(path, how, cancel);
        }
        return shown with { Unsaved = shown.Unsaved || Editors.Find(shown.File) is { IsModified: true } };
    }

    /// <summary>A file's text as it is drawn: an open one's with its unsaved changes, else the disk's.</summary>
    private async Task<string> TextDrawnAsync(string path, CancellationToken cancel)
    {
        OpenTexts texts = Editors.Texts();
        return await BackgroundWork.Run(() => texts.Text(path), cancel) ?? throw new FileNotFoundException(null, path);
    }

    private async Task<ShownPicture> DrawPageAsync(string path, ShownAs how, CancellationToken cancel)
    {
        (OpenDocument document, IDisposable hold) = Editors.Lend(path);
        if (session.Xaml.For(document) is not { IsLibrary: false } xaml)
        {
            hold.Dispose();
            throw new RefusedException(XamlWords.PreviewsFor);
        }
        bool taken = false;
        try
        {
            return await apart.DrawAsync((document, how), () =>
            {
                taken = true;
                return (new ShownPage(document, xaml, how, ProgramsRunning), hold);
            }, cancel);
        }
        finally
        {
            if (!taken)
            {
                hold.Dispose();
            }
        }
    }

    /// <summary>A page drawn by the Chromium browser Settings names, else the first found here; by its text alone where there is none.</summary>
    private async Task<ShownPicture> DrawHtmlAsync(string path, ShownAs how, CancellationToken cancel)
    {
        PageBrowser? chosen = PageBrowsers.Of(settings.Browser);
        ChromiumFound? browser = await BackgroundWork.Run(() => PageBrowsers.Named(chosen?.Line) is ({ } program, _) named && !ChromiumBrowsers.NotChromium(program)
            ? ChromiumBrowsers.Find(named) : ChromiumBrowsers.Find(null), cancel);
        if (browser is null)
        {
            string html = await TextDrawnAsync(path, cancel);
            string why = ChromiumBrowsers.NoneFound(chosen?.Line, PageBrowsers.SettingPlace).English;
            return await BackgroundWork.Run(() => ShownHtml.OfText(path, html, why), cancel);
        }
        (OpenDocument document, IDisposable hold) = Editors.Lend(path);
        bool taken = false;
        try
        {
            return await apart.DrawAsync((document, how), () =>
            {
                taken = true;
                return (new ShownHtml(path, () => document.Text.Snapshot.ToString(), () => Editors.LeftOutUnder(Path.GetDirectoryName(path)!), browser, how), hold);
            }, cancel);
        }
        finally
        {
            if (!taken)
            {
                hold.Dispose();
            }
        }
    }

    private async Task<ShownPicture> DrawFormAsync(string path, ShownAs how, CancellationToken cancel)
    {
        FormFiles files = await FormAtAsync(path, cancel) ?? throw NotDrawn(Path.GetFileName(path));
        if (how.Dark is not null || how.Size is not null)
        {
            throw new ArgumentException($"{Path.GetFileName(files.Code)} is a form, drawn in its own size and colors: its code sets both");
        }
        return await apart.DrawAsync((files, how), () => (FormApart(files, how), Nothing.ToHold), cancel);
    }

    /// <summary>A Windows Forms form changed as its designer changes it, by any of its files, all as one command of Undo, and
    /// then drawn (<see cref="ShownForm.ChangeAsync"/>); the person's own design of it follows as any change of its code.</summary>
    internal async Task<ShownPicture> ChangeFormAsync(string path, IReadOnlyList<FormChange> changes, ShownAs how, List<string> said, CancellationToken cancel)
    {
        UiThread.Check();
        FormFiles files = await FormAtAsync(path, cancel) ?? throw NotDesigned(Path.GetFileName(path));
        ShownPicture shown = await apart.UseAsync((files, how), () => (FormApart(files, how), Nothing.ToHold),
            (view, ending) => ((ShownForm)view).ChangeAsync(changes, come => Assist.ApplyFileChangesAsync(FormWords.EditForm(Words.Verbatim(Path.GetFileNameWithoutExtension(files.Code))), come), said, ending), cancel);
        IdeErrors.Observe(XamlWrittenAsync([files.Designer]));
        return shown with { Unsaved = Editors.Find(shown.File) is { IsModified: true } };
    }

    private ShownForm FormApart(FormFiles files, ShownAs how)
    {
        DraftTexts draft = new(path => Editors.TextOf(path));
        return new ShownForm(DesignOver(files, looks: true, draft.Of), draft, how, file => Editors.Find(file) is { IsModified: true });
    }

    private async Task<FormFiles?> FormAtAsync(string path, CancellationToken cancel)
    {
        OpenTexts texts = Editors.Texts();
        return await BackgroundWork.Run(() => FormFiles.Of(path, texts.Text), cancel);
    }

    [VerbatimWords(ShownViews.AgentsWords)]
    private static InvalidOperationException NotDesigned(string name) =>
        new($"{name} is of no Windows Forms form, which alone is changed in a design: {Mcp.McpTools.CodeEdit} changes a page's text, and {Mcp.McpTools.UiShow} shows it");

    /// <summary>A .cd's types and their lines, as the code has them now.</summary>
    private async Task<ShownPicture> DrawClassesAsync(string path, ShownAs how, CancellationToken cancel)
    {
        MapDiagram diagram;
        try
        {
            diagram = new MapDiagram(path, await TextDrawnAsync(path, cancel));
        }
        catch (Exception unread) when (unread is System.Xml.XmlException or MalformedException)
        {
            return new ShownPicture(path) { Mistakes = [MapWords.DiagramUnread(Words.Verbatim(Path.GetFileName(path)), RefusedException.Of(unread)).English] };
        }
        diagram.Take((await DiagramTypesAsync(diagram.Asked).WaitAsync(cancel)).Types);
        return ShownGraph.OfClasses(diagram, how, LineOf);
    }

    /// <summary>The open solution's projects and what each uses.</summary>
    private async Task<ShownPicture> DrawProjectsAsync(string path, ShownAs how, CancellationToken cancel)
    {
        if (session.Solution?.Path is not { } open || !PathNames.Same(open, path))
        {
            throw NotOpen(Path.GetFileName(path));
        }
        if (session.CSharp is not { IsReady: true } csharp)
        {
            throw new RefusedException(session.WhyCSharpCannot(MapWords.TheDependencyMap));
        }
        return ShownGraph.OfProjects(path, await csharp.DependenciesAsync(null).WaitAsync(cancel), how, LineOf);
    }

    /// <summary>Every tool window's name, in English, as an agent names one.</summary>
    internal IReadOnlyList<string> ToolWindowNames => [.. Dock.Windows.Select(w => w.Title.English)];

    /// <summary>What an agent does instead to see a view that is no page of its own, where an action has its name (the debugger's Timeline):
    /// runs that action, or hears why it can't; null for no such view. A query's plan is told in words, by the database's own statement.</summary>
    /// <param name="persons">Whether the window is the person's, whose actions an agent runs beside them.</param>
    [VerbatimWords(ShownViews.AgentsWords)]
    internal string? Instead(string name, bool persons)
    {
        string asked = name.Trim();
        if (asked.EndsWith("plan", StringComparison.OrdinalIgnoreCase))
        {
            return $"A query's plan is in words: {Mcp.McpTools.DatabaseRead} answers the database's own EXPLAIN before the query (explain query plan select … in SQLite)";
        }
        if (Actions.All.FirstOrDefault(a => string.Equals(a.Title.English.TrimEnd('…'), asked, StringComparison.OrdinalIgnoreCase)) is not { } shows)
        {
            return null;
        }
        string title = shows.Title.English.TrimEnd('…');
        return shows.WhyNot(persons ? Actions.Context().ForAgent() : Actions.Context()) is { } why ? $"{title} can't be shown here now: {why.English}"
            : $"{Mcp.McpTools.IdeAction} {shows.Id} shows {title}, and {Mcp.McpTools.UiShow} with app ide then the window it stands in";
    }

    /// <summary>A file's changes since the last commit, side by side as its diff shows them, unsaved ones too.</summary>
    /// <param name="masking">What a text is told as, a secret in it hidden.</param>
    /// <param name="readable">Whether an editor's text is a file's the agent reads as it is.</param>
    [VerbatimWords(ShownViews.AgentsWords)]
    internal async Task<ShownPicture> DrawDiffAsync(string path, string named, ShownAs how, Func<string, string> masking, Func<CodeEditor, bool> readable, CancellationToken cancel)
    {
        UiThread.Check();
        string title = $"{named}'s changes since the last commit";
        if (how.Beyond(themed: true, sized: true, spoken: false) is { Length: > 0 } refused)
        {
            throw NotSo(title, refused);
        }
        VcsController vcs = session.VcsFor(path);
        if (!await session.IsFollowedAsync(path))
        {
            throw new RefusedException(VcsWords.NotInRepository(named));
        }
        await vcs.KnownHeadAsync(path);
        if (await vcs.BinaryChangeAsync(path) is { } binary)
        {
            throw new RefusedException(binary.Said(named));
        }
        string? head = await vcs.HeadTextAsync(path);
        OpenTexts texts = Editors.Texts();
        string? mine = await BackgroundWork.Run(() => texts.Text(path), cancel);
        if (head == mine)
        {
            throw new InvalidOperationException(head is null ? $"No file is at {named}, nor was one in the last commit" : $"{named} has no changes since the last commit");
        }
        TextDocument now = new(mine ?? string.Empty);
        MergeSide? noFile = head is null ? MergeSide.Left : mine is null ? MergeSide.Right : null;
        int before = BackgroundWork.Pending;
        DiffView view = Diffs.ForFile(Words.Verbatim(named), await ComparedAsync(head ?? string.Empty, now.Snapshot), now, null, (Words.Verbatim("HEAD"), VcsWords.YourVersion), path, path, (null, null), noFile);
        using UnseenRoot seen = new(view, how);
        seen.Lay(how.Size is { } size ? new Avalonia.Size(size.Width, size.Height) : new Avalonia.Size(1400, 700));
        bool loaded = await seen.LoadedAsync(before, cancel);
        ShownPicture picture = ShownControls.Of(seen, title, masking, readable);
        return loaded ? picture : picture with { Notes = [StillRead] };
    }

    /// <summary>The tool window a name says, as its action or its title has it (<c>git</c>, <c>DB Deck</c>), and the page named after
    /// it (<c>debug timeline</c>); null for none.</summary>
    internal (Docking.ToolWindow Window, string? Page)? ToolWindowNamed(string name)
    {
        string asked = name.Trim();
        if ((Dock.Windows.FirstOrDefault(w => string.Equals(w.Id, asked, StringComparison.OrdinalIgnoreCase))
            ?? Dock.Windows.FirstOrDefault(w => w.Title.English is var title && (string.Equals(title, asked, StringComparison.OrdinalIgnoreCase)
                || title.StartsWith(asked + " ", StringComparison.OrdinalIgnoreCase)))) is { } whole)
        {
            return (whole, null);
        }
        // The longest name first, as one may begin as another does.
        (Docking.ToolWindow Window, string Named) paged = Dock.Windows.SelectMany(w => new[] { w.Id, w.Title.English }.Select(n => (Window: w, Named: n)))
            .Where(n => asked.StartsWith(n.Named + " ", StringComparison.OrdinalIgnoreCase)).OrderByDescending(n => n.Named.Length).FirstOrDefault();
        return paged.Window is null ? null : (paged.Window, asked[paged.Named.Length..].Trim());
    }

    /// <summary>A tool window as it stands, or at a <paramref name="page"/> named: drawn in its place where it is shown, else apart for the
    /// look, in which it reads what it shows but comes to no stripe and moves nothing the person arranged.</summary>
    /// <param name="persons">Whether the window is the person's, where a page on their screen isn't turned.</param>
    /// <param name="masking">What a text is told as, a secret in it hidden.</param>
    /// <param name="readable">Whether an editor's text is a file's the agent reads as it is.</param>
    [VerbatimWords(ShownViews.AgentsWords)]
    internal async Task<ShownPicture> DrawToolWindowAsync(Docking.ToolWindow shown, string? page, bool persons, ShownAs how, Func<string, string> masking, Func<CodeEditor, bool> readable, CancellationToken cancel)
    {
        UiThread.Check();
        if (shown.Unserved is { } unserved)
        {
            throw new RefusedException(unserved);
        }
        string title = $"{shown.Title.English}, a tool window";
        if (how.Beyond(themed: true, sized: true, spoken: false) is { Length: > 0 } refused)
        {
            throw NotSo(title, refused);
        }
        using IDisposable turned = page is null ? Nothing.ToHold : ShownPages.Turned(shown, page, stays: persons && InPlace(shown) is not null, named => Instead(named, persons));
        title = page is null ? title : $"{shown.Title.English}'s page {page}";
        if (InPlace(shown) is { } place)
        {
            bool read = page is null || await MetricsReadAsync(place, cancel);
            return ShownControls.Of(place, title, how.Scale, masking, readable) with { Notes = [.. (string[])(how.Dark is null && how.Size is null ? [] : ["It shows in Passenger's window, so it is drawn as it stands there: neither theme nor size changes it"]), .. read ? [] : (string[])[StillRead]] };
        }
        if (shown.Id == ToolWindowIds.Terminal && terminal?.ActiveTab is null)
        {
            // Seen for the first time it would start a shell.
            throw NothingRun();
        }
        int before = BackgroundWork.Pending;
        ContentControl body = new();
        ContentControl tools = new();
        DockPanel.SetDock(tools, Avalonia.Controls.Dock.Top);
        // Its pane takes both from any holder as the person opens it meanwhile.
        ContentControl? was = shown.Content.Parent as ContentControl;
        ContentControl? toolsWas = shown.HeaderTools?.Parent as ContentControl;
        Take(was, body, shown.Content);
        Take(toolsWas, tools, shown.HeaderTools);
        bool loaded;
        ShownPicture picture;
        try
        {
            using UnseenRoot seen = new(new DockPanel { Children = { tools, body } }, how, TokenKeys.Panel);
            shown.IsLookedAt = true;
            seen.Lay(how.Size is { } size ? new Avalonia.Size(size.Width, size.Height) : shown.Anchor is Docking.ToolAnchor.BottomLeft or Docking.ToolAnchor.BottomRight ? new Avalonia.Size(1100, 420) : new Avalonia.Size(440, 760));
            loaded = await seen.LoadedAsync(before, cancel) && await MetricsReadAsync(shown.Content, cancel);
            if (InPlace(shown) is { } come)
            {
                return ShownControls.Of(come, title, how.Scale, masking, readable);
            }
            picture = ShownControls.Of(seen, title, masking, readable);
        }
        finally
        {
            shown.IsLookedAt = false;
            Take(body, was, shown.Content);
            Take(tools, toolsWas, shown.HeaderTools);
        }
        return loaded ? picture : picture with { Notes = [StillRead] };

        // Put back only where it still is: opened by the person meanwhile, its pane has it.
        static void Take(ContentControl? from, ContentControl? to, Control? view)
        {
            if (view is null || view.Parent != from)
            {
                return;
            }
            if (from is not null)
            {
                from.Content = null;
            }
            if (to is not null)
            {
                to.Content = view;
            }
        }
    }

    /// <summary>What a look says of a view that had not loaded all it shows.</summary>
    private const string StillRead = "Something in it was still being read";

    /// <summary>Waits for a program's first metrics where a view shows them, as they are read only while they are seen; false where none
    /// came in time.</summary>
    private static async Task<bool> MetricsReadAsync(Control view, CancellationToken cancel)
    {
        Deadline limit = Deadline.In(Waits.Of(TimeSpan.FromSeconds(15)));
        while (true)
        {
            // A page just turned to is in the tree only once laid out.
            await UiThread.InvokeAsync(view.UpdateLayout, Avalonia.Threading.DispatcherPriority.Background);
            if (!view.GetVisualDescendants().OfType<Telemetry.MetricsPane>().Any(pane => pane.IsEffectivelyVisible && pane.IsWaiting))
            {
                return true;
            }
            if (limit.Passed)
            {
                return false;
            }
            await Task.Delay(TimeSpan.FromMilliseconds(100), cancel);
        }
    }

    /// <summary>What shows a tool window on the person's screen, its header with it; null while nothing does.</summary>
    private static Control? InPlace(Docking.ToolWindow shown) =>
        shown is { IsShown: true, Made: { } view } && view.IsEffectivelyVisible && TopLevel.GetTopLevel(view) is Window ? view.FindAncestorOfType<Docking.ToolPane>() ?? view : null;

    [VerbatimWords(ShownViews.AgentsWords)]
    private static InvalidOperationException NothingRun() => new("The terminal has no tab open, and showing it would start a shell: terminal_run runs a command");

    /// <summary>The line, from 1, of a place the server gave in a file.</summary>
    private int LineOf(string file, Roslyn.Extension.Place at) => ServerPlaces.PositionOf(Editors, file, new LspPosition(at.Line, at.Character)).Line + 1;

    [VerbatimWords(ShownViews.AgentsWords)]
    internal static ArgumentException NotSo(string name, IReadOnlyList<string> refused) => new($"{name} can't be drawn so: no {string.Join(", no ", refused)} can be asked of it");

    [VerbatimWords(ShownViews.AgentsWords)]
    private static InvalidOperationException NotOpen(string name) => new($"{name} is not the solution open here, and the picture is of the open one's projects: open opens it");

    [VerbatimWords(ShownViews.AgentsWords)]
    private static InvalidOperationException NotDrawn(string name) => new($"{name} is no kind of file that is drawn: a XAML page, a Windows Forms form, HTML, Markdown, Mermaid, an SVG, an image, a font, a class diagram, a database file and the solution are");

    /// <summary>What holds no file open: a form's are read as they stand each time it is drawn.</summary>
    private sealed class Nothing : IDisposable
    {
        public static readonly Nothing ToHold = new();

        public void Dispose()
        {
        }
    }
}
