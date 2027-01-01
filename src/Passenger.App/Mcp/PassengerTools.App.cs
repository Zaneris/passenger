using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Avalonia.Input;
using Avalonia.VisualTree;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.Godot;
using Passenger.App.LiveTree;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Inspector;

namespace Passenger.App.Mcp;

/// <summary>The Avalonia, WPF, WinUI, Windows Forms or MAUI app Passenger runs or debugs, as an agent tests it: its windows, pictures the app draws
/// of them, its visual tree, clicks, typing, keys and scrolling given as a person's are, and its failed bindings, all
/// through the Live Visual Tree's inspector (<see cref="LiveApp"/>), loaded into Passenger too for its own
/// windows.</summary>
public sealed partial class PassengerTools
{
    // McpHost's instructions say once what every app_ tool's app and window take; app_tree's description, the query's syntax.

    /// <summary>An app_ tool's work, on the UI thread as every tool's is, with no wait for the folder's projects: looking at
    /// an app that runs, or using it, asks nothing of them. What the app refuses names its elements by their words, masked.</summary>
    private Task<T> OnApp<T>(CancellationToken cancel, Func<Task<T>> work) => OnUi(cancel, async () =>
    {
        try
        {
            return await work();
        }
        catch (LiveAppException refused) when (!string.Equals(Masked(refused.Message), refused.Message, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(Masked(refused.Message), refused);
        }
    }, projects: false);

    /// <summary>How an app's words are masked in this call, the secrets known read once for all of them.</summary>
    private Func<string, string> Masking() => global::Passenger.App.Containers.ContainerSecrets.Masking(Session.Folder);

    /// <summary>An app's tree as an agent is told it (<see cref="AppSecrets.Told"/>): what every app_ tool reads.</summary>
    private async Task<ToldTree> ToldAsync(LiveApp live, IReadOnlyList<string> properties, Func<string, string> masking) =>
        AppSecrets.Told(await live.AgentTreeAsync(properties), masking);

    /// <summary>An app_ tool's app naming Passenger's own windows, every one of this process's.</summary>
    internal const string OwnWindows = "ide";

    /// <summary>How long a tool waits for an app launched a moment ago to show its UI.</summary>
    private static readonly TimeSpan AppUiLimit = TimeSpan.FromSeconds(60);

    [McpServerTool(Name = McpTools.AppScreenshot, Title = "A picture of the app", ReadOnly = true), Description(
        "A PNG of an app window (its popups drawn over it) as the app draws it, off-screen too (a Godot game's whole window, none of a headless one); or of " +
        "control's part of it, or an area (x, y, width, height in its units). At the window's scaling up to 1600 pixels a side, " +
        "or scale pixels a unit (8 at most). Its text maps its pixels to the window's units, which app_click takes.")]
    public Task<CallToolResult> AppScreenshot(
        string? app = null,
        string? window = null,
        string? control = null,
        double? scale = null,
        int? x = null, int? y = null, int? width = null, int? height = null,
        CancellationToken cancel = default) => OnApp(cancel, async () =>
    {
        bool part = x is not null || y is not null || width is not null || height is not null;
        if (await GameAnswerAsync(app, game => GamePictureAsync(game, control, part), play => ScenePictureAsync(play, control, part), cancel) is { } played)
        {
            return played;
        }
        LiveApp live = await InspectedAsync(app, cancel);
        Func<string, string> masking = Masking();
        ToldTree before = await ToldAsync(live, [], masking);
        (List<AppNode> nodes, AppNode chosenWindow) = TreeOf(live, before, window);
        AppNode shown = control is { Length: > 0 } query ? AppQuery.One(Within(nodes, window is null ? null : chosenWindow), query) : chosenWindow;
        Box? area = x is null && y is null && width is null && height is null ? null : new Box(x ?? 0, y ?? 0, width ?? 400, height ?? 300);
        if (scale is <= 0 or > 8)
        {
            throw new ArgumentException("scale is pixels a unit, more than 0 and at most 8");
        }
        // Looked for before the picture and after it, as what the app shows may change between.
        List<Box> secrets = await SecretsAsync(live, before, shown.Window, masking);
        Picture picture = await live.CaptureAsync(shown.Element.Id, scale, area);
        secrets.AddRange(await SecretsAsync(live, await ToldAsync(live, [], masking), shown.Window, masking));
        secrets.RemoveAll(place => place.X + place.Width <= picture.Area.X || place.Y + place.Height <= picture.Area.Y
            || place.X >= picture.Area.X + picture.Area.Width || place.Y >= picture.Area.Y + picture.Area.Height);
        byte[] png = await CoveredAsync(picture.Png, picture.Area.X, picture.Area.Y, picture.Scale, secrets);
        string what = shown.Parent is null ? Titled(shown.Window) : $"{AppQuery.Short(shown.Element)} in {Titled(shown.Window)}";
        string text = string.Create(CultureInfo.InvariantCulture,
            $"{what}: {picture.Width}x{picture.Height} pixels of the window's area {picture.Area.X:0.#},{picture.Area.Y:0.#} {picture.Area.Width:0.#}x{picture.Area.Height:0.#}, " +
            $"{picture.Scale:0.##} pixels a unit, so the pixel px,py is the window's point {picture.Area.X:0.#}+px/{picture.Scale:0.##}, {picture.Area.Y:0.#}+py/{picture.Scale:0.##}") + (secrets.Count > 0 ? PaintedOver : string.Empty);
        return new CallToolResult { Content = [ImageContentBlock.FromBytes(png, "image/png"), new TextContentBlock { Text = text }] };
    });

    /// <summary>What a picture's words add where a part of it is painted over.</summary>
    private const string PaintedOver = ". What is painted over in gray shows a secret";

    /// <summary>A picture with the places of its window that show a secret painted over, off the window's thread; as it is where
    /// there are none.</summary>
    private static Task<byte[]> CoveredAsync(byte[] png, double x, double y, double scale, IReadOnlyList<Box> places) =>
        places.Count == 0 ? Task.FromResult(png) : BackgroundWork.Run(() => AppSecrets.Cover(png, x, y, scale, places));

    /// <summary>Where a window shows a secret, in its units: its elements whose words are masked and, in Passenger's own, what
    /// its views draw themselves. Refused where a popup over it shows one, or a view of it can't say where, as nothing could
    /// be painted over.</summary>
    private async Task<List<Box>> SecretsAsync(LiveApp live, ToldTree told, Element pictured, Func<string, string> masking)
    {
        List<Box> places = [];
        HashSet<long>? over = null;
        foreach (AppNode node in AppSecrets.Shown(told))
        {
            if (node.Window.Id != pictured.Id)
            {
                over ??= PopupsOver(await live.WindowsAsync(), pictured.Id);
                if (!over.Contains(node.Window.Id))
                {
                    continue;
                }
            }
            places.Add(node.Window.Id == pictured.Id && node.Element.Bounds is { } box ? box : throw NoPlace(AppQuery.Short(node.Element)));
        }
        if (live.Plan is null)
        {
            places.AddRange(DrawnSecrets(told, pictured, masking));
        }
        return places;
    }

    /// <summary>The popups open over a window, and those over them, which its picture has drawn over it.</summary>
    private static HashSet<long> PopupsOver(IReadOnlyList<AppWindow> windows, long window)
    {
        HashSet<long> over = [window];
        while (windows.FirstOrDefault(w => w.Owner is { } owner && over.Contains(owner) && !over.Contains(w.Id)) is { } next)
        {
            over.Add(next.Id);
        }
        return over;
    }

    /// <summary>What the views of a window of Passenger's draw themselves of a secret (<see cref="AppSecrets.DrawnIn"/>); a
    /// window not found again among those open is refused where it holds such a view.</summary>
    private List<Box> DrawnSecrets(ToldTree told, Element pictured, Func<string, string> masking)
    {
        List<Avalonia.Controls.Window> open = [.. PassengerApp.Windows];
        for (int i = 0; i < open.Count; i++)
        {
            open.AddRange(open[i].OwnedWindows.Where(owned => !open.Contains(owned)));
        }
        List<Avalonia.Controls.Window> found = [.. open.Where(w => w.GetType().Name == pictured.Type && pictured.Bounds is { } box
            && Math.Abs(w.ClientSize.Width - box.Width) < 1 && Math.Abs(w.ClientSize.Height - box.Height) < 1)];
        if (found.Count > 0)
        {
            return [.. found.SelectMany(w => AppSecrets.DrawnIn(w, masking, ReadsIn))];
        }
        return AppQuery.Flatten(told.Tree).FirstOrDefault(node => node.Shows && node.Window.Id == pictured.Id && DrawsText.Contains(node.Element.Type)) is { } view
            ? throw NoPlace(AppQuery.Short(view.Element))
            : [];
    }

    /// <summary>The views of Passenger's that draw their text themselves, by the names the tree gives them.</summary>
    private static readonly IReadOnlySet<string> DrawsText =
        new HashSet<string>([nameof(CodeEditor), nameof(global::Passenger.Terminal.TerminalView), nameof(global::Passenger.App.Tables.CellGrid), nameof(LongMarkdownText)], StringComparer.Ordinal);

    /// <summary>Whether an editor shows a file the agent may read, whose text its other tools give as it is.</summary>
    private bool ReadsIn(CodeEditor editor) =>
        editor.FindAncestorOfType<EditorGroup>()?.Active?.FilePath is { } file && Reaches(PathNames.Canonical(file), changes: false);

    private static InvalidOperationException NoPlace(string view) =>
        new($"{view} shows a secret, or may, and where it is drawn in the picture isn't known, so there is no picture: {McpTools.AppTree} tells what is there, masked");

    [McpServerTool(Name = McpTools.AppTree, Title = "The app's visual tree", ReadOnly = true), Description(
        "The app (app: run, debug, profile, a debugged program's or AppHost service's name, or ide; by default the one running, waited " +
        "for as it starts), its framework and process, then its visual tree, a " +
        "level a line, a window's line with its [scaling] in pixels a unit, [active] and a popup's [owner]; depth 0 lists the " +
        "windows alone. Each element's type, #name, .classes, \"text\" it " +
        "shows, @id, box in its window's units (x,y widthxheight), and [hidden], [out of view], [disabled], [focused]; with " +
        "properties (IsEnabled, Grid.Row), their values ({Name=value}). A template's parts are left out (what they hold comes " +
        "up a level) unless templates is true, and what a hidden element holds is counted unless hidden is true. control " +
        "starts the tree at an element, depth levels deep; filter lists only the elements a query finds, each with where it " +
        "is. Every window, unless one is named.")]
    public Task<string> AppTree(
        string? app = null,
        string? window = null,
        string? control = null,
        string? filter = null,
        int? depth = null,
        IReadOnlyList<string>? properties = null,
        bool templates = false,
        bool hidden = false,
        CancellationToken cancel = default) => OnApp(cancel, async () =>
    {
        GodotGame? game = await GameAsync(app, cancel);
        Unity.UnityPlayMode? play = game is null ? UnityPlayOf(app) : null;
        LiveApp? live = game is null && play is null ? await InspectedAsync(app, cancel) : null;
        AppTree tree;
        string? unplaced = null;
        IReadOnlyList<AppWindow> windows = [];
        if (game is not null)
        {
            (tree, unplaced, _) = await GameTreeAsync(game, properties ?? []);
            windows = await GameWindowsAsync(game);
        }
        else if (play is not null)
        {
            tree = await play.TreeAsync();
        }
        else
        {
            tree = await live!.AgentTreeAsync(properties ?? []);
            windows = await live.WindowsAsync();
        }
        tree = AppSecrets.Told(tree, Masking()).Tree;
        string name = game?.Name ?? play?.Name ?? live!.Name;
        string framework = game?.Framework ?? play?.Framework ?? live!.Framework;
        int? process = game?.ProcessId ?? play?.ProcessId ?? live!.ProcessId;
        string heading = process is int id ? string.Create(CultureInfo.InvariantCulture, $"{name} ({framework}, process {id})") : $"{name} ({framework})";
        List<AppNode> nodes = AppQuery.Flatten(tree);
        if (nodes.Count == 0)
        {
            return $"{heading} has no window open";
        }
        AppNode? named = window is not { Length: > 0 } ? null
            : game is not null ? await GameWindowAsync(game, nodes, window) : Window(nodes, window, name, own: live is { Plan: null });
        List<AppNode> scope = named is null ? nodes : Within(nodes, named);
        List<AppNode> roots = control is { Length: > 0 } query ? [AppQuery.One(scope, query)] : named is not null ? [named] : [.. scope.Where(n => n.Parent is null)];
        if (filter is { Length: > 0 } wanted)
        {
            List<AppNode> under = roots.Count == 1 && roots[0].Parent is not null ? Within(scope, roots[0]) : scope;
            List<AppNode> found = AppQuery.Find(under, wanted, templates);
            if (found.Count == 0)
            {
                return $"Nothing in {name} matches {wanted}";
            }
            return string.Join('\n', found.Take(AppQuery.MostLines).Select(AppQuery.Where))
                + (found.Count > AppQuery.MostLines ? string.Create(CultureInfo.InvariantCulture, $"\n... and {found.Count - AppQuery.MostLines} more") : string.Empty);
        }
        // A game's nodes without where they are drawn say why.
        return $"{heading}\n" + AppQuery.Write(roots, depth, templates, hidden, windows) + (unplaced is null ? string.Empty : $"\n(Where its nodes are drawn is unknown: {unplaced})");
    });

    [McpServerTool(Name = McpTools.AppDetails, Title = "An element's properties and styles", ReadOnly = true), Description(
        "One element (control): its type, classes and " +
        "pseudo-classes, XAML place (or why none), templated parent and layout; each property not at its default (every one with defaults) " +
        "whose name contains properties, with its " +
        "value, type, source (Local, Style, Theme, Template, Inherited...) and what that is with its place; and every style that " +
        "could apply, whether it does and why not, and whether each setter wins, is overridden (by what) or is inactive. " +
        "In a Godot game, members instead reads the members its " +
        "scripts' code declares (private fields too) as its hints show them, in each node control finds (Enemy: every node running Enemy's script).")]
    public Task<object> AppDetails(
        string control,
        string? app = null,
        string? window = null,
        string? properties = null,
        bool defaults = false,
        bool members = false,
        CancellationToken cancel = default) => OnApp<object>(cancel, async () =>
    {
        if (await GameAsync(app, cancel) is { } game)
        {
            return members ? await GameMembersAsync(game, control, window) : await GameDetailsAsync(game, control, window, properties);
        }
        if (!members && UnityPlayOf(app) is { } play)
        {
            return await SceneDetailsAsync(play, control, window, properties);
        }
        if (members)
        {
            throw new ArgumentException("members reads a Godot game's script members: in an Avalonia, WPF, WinUI or Windows Forms app, debug_evaluate reads an object's fields where it stops");
        }
        LiveApp live = await InspectedAsync(app, cancel);
        (List<AppNode> nodes, AppNode chosenWindow) = await TreeOf(live, window, cancel);
        AppNode element = AppQuery.One(Within(nodes, window is null ? null : chosenWindow), control);
        ElementDetails details = AppPlaces.InEditor(await live.DetailsAsync(element.Element.Id), Editors);
        string typed = properties?.Trim() ?? string.Empty;
        BreakpointStore breakpoints = Session.Debug.Breakpoints;
        DebugSession? debugged = Session.Debug.SessionOf(live);
        LayoutInfo layout = details.Layout;
        Func<string, string> masking = Masking();
        return new AppElementDetails(
            AppQuery.Short(element.Element),
            details.Type,
            details.FullType,
            details.Name,
            details.Classes,
            details.PseudoClasses,
            details.Source is { } source ? Placed(source) : null,
            details.Source is null ? details.NoSource?.English : null,
            details.TemplatedParent,
            new AppLayout(Boxed(layout.Bounds), layout.InWindow is { } inWindow ? Boxed(inWindow) : null,
                string.Create(CultureInfo.InvariantCulture, $"{layout.DesiredWidth:0.##}x{layout.DesiredHeight:0.##}"),
                Sides(layout.Margin), layout.Border is { } border ? Sides(border) : null, layout.Padding is { } padding ? Sides(padding) : null,
                $"{layout.HorizontalAlignment}, {layout.VerticalAlignment}"),
            [.. details.Properties
                .Where(p => (defaults || p.Source.Key != ValueSources.Default) && (typed.Length == 0 || p.Name.Contains(typed, StringComparison.OrdinalIgnoreCase)))
                .Select(p => new AppProperty(p.Name, AppSecrets.Value(p.Name, p.Value, masking), p.Type, p.Source.English, p.Detail?.English, p.Place is { } at ? Placed(at) : null,
                    debugged is not null && breakpoints.FindProperty(debugged, details.Id, p.Name) is not null ? true : null))],
            [.. details.Styles.Select(s => new AppStyle(s.Selector, s.Kind.English, s.Origin.English, s.Place is { } at ? Placed(at) : null, s.Applies, s.WhyNot?.English,
                [.. s.Setters.Select(setter => new AppSetter(setter.Property, AppSecrets.Value(setter.Property, setter.Value, masking), setter.State, AppPlaces.OverriddenBy(setter)?.English,
                    setter.Place is { } placed ? Placed(placed) : null))]))]);

        static string Boxed(Box box) => string.Create(CultureInfo.InvariantCulture, $"{box.X:0.##},{box.Y:0.##} {box.Width:0.##}x{box.Height:0.##}");

        static string Sides(Edges edges) => string.Create(CultureInfo.InvariantCulture, $"{edges.Left:0.##},{edges.Top:0.##},{edges.Right:0.##},{edges.Bottom:0.##}");
    });

    /// <summary>A place in the app's XAML as every other tool gives one: the folder's path, the line (none for a root the build
    /// recorded by its file alone) and the column, the editor's (<see cref="AppPlaces"/>).</summary>
    private string Placed(SourcePlace place)
    {
        string file = Relative(PathNames.Canonical(place.File));
        return place.Line > 0 ? string.Create(CultureInfo.InvariantCulture, $"{file}:{place.Line}:{place.Column}") : file;
    }

    [McpServerTool(Name = McpTools.AppClick, Title = "Click in the app", Destructive = true), Description(
        "Clicks as a mouse would (button left, right or middle; count 2 a double click, 0 only rests the pointer, saying " +
        "the tip or card that opens): at control's centre (or x,y from its top left), or x,y in the window, " +
        "neither bringing it forward nor moving the real pointer, holding modifiers. One hidden, disabled, " +
        "out of view or covered is refused, saying which. Says what took the click, what it shows now and what has the focus.")]
    public Task<string> AppClick(
        string? app = null,
        string? control = null,
        double? x = null,
        double? y = null,
        string? window = null,
        string button = "left",
        int count = 1,
        IReadOnlyList<string>? modifiers = null,
        CancellationToken cancel = default) => OnApp(cancel, async () =>
    {
        return await GameAnswerAsync(app, game => GameClickAsync(game, control, x, y, window, button, count, modifiers),
                play => SceneClickAsync(play, control, x, y, window, button, count, modifiers, cancel), cancel)
            ?? (count <= 0 ? await RestAsync(app, control, window, (x, y), modifiers, cancel) : null)
            ?? await SentAsync(app, control, window, new InputAction(InputKinds.Click) { Button = button, Count = count }, Clicked(button, count),
                (element, done) => $"{Clicked(button, count)} {Aimed(element, done)}{Took(element, done, "click")}{Said(done)}", cancel, (x, y), modifiers);
    });

    /// <summary>How long the pointer rests before an answer says nothing opened: past a tip's delay, an editor's hover card's
    /// and what a language server takes to fill one.</summary>
    private static readonly TimeSpan RestLimit = TimeSpan.FromSeconds(3);

    /// <summary>The most of what opened under the pointer an answer says.</summary>
    private const int MostOpened = 1500;

    /// <summary>The pointer left to rest in an app: where, and the words of what opened there, a tip, a card or a menu, by the
    /// elements the app has made since; else that nothing did.</summary>
    private async Task<string> RestAsync(string? app, string? control, string? window, (double? X, double? Y) at, IReadOnlyList<string>? modifiers, CancellationToken cancel)
    {
        LiveApp live = await InspectedAsync(app, cancel);
        Func<string, string> masking = Masking();
        HashSet<long> before = [.. AppQuery.Flatten((await ToldAsync(live, [], masking)).Tree).Select(node => node.Element.Id)];
        (AppNode? element, InputDone? sent, string? paused) = await SendToAsync(app, control, window, new InputAction(InputKinds.Click) { Count = 0 }, cancel, at, modifiers);
        if (sent is not { } done)
        {
            return $"Rested the pointer on {Named(element)}, and {paused}";
        }
        string opened = string.Empty;
        long began = Stopwatch.GetTimestamp();
        while (opened.Length == 0 && Stopwatch.GetElapsedTime(began) < RestLimit)
        {
            await Task.Delay(100, cancel);
            opened = Opened(AppQuery.Flatten((await ToldAsync(live, [], masking)).Tree), before);
        }
        return $"The pointer rests on {Aimed(element, done)}{Took(element, done, "pointer")}"
            + (opened.Length > 0 ? $"; what opened says \"{opened}\"" : string.Create(CultureInfo.InvariantCulture, $"; nothing opened within {RestLimit.TotalSeconds:0} s"));
    }

    /// <summary>The words shown by elements an app made since it had those of <paramref name="before"/>, each once.</summary>
    private static string Opened(IEnumerable<AppNode> nodes, HashSet<long> before) =>
        TextCuts.To(string.Join('\n', nodes.Where(node => node.Element is { Visible: true, Text.Length: > 0 } made && !before.Contains(made.Id))
            .Select(node => node.Element.Text!.Trim()).Where(text => text.Length > 0).Distinct()), MostOpened);

    /// <summary>What a click of an app's control did, in words: "Clicked", "Double-clicked", "Right-clicked"; none, the
    /// pointer's rest.</summary>
    private static string Clicked(string button, int count) => count switch
    {
        <= 0 => "Rested the pointer on",
        2 => "Double-clicked",
        >= 3 => "Triple-clicked",
        _ => button == "left" ? "Clicked" : $"{char.ToUpperInvariant(button[0])}{button[1..]}-clicked",
    };

    [McpServerTool(Name = McpTools.AppType, Title = "Type into the app", Destructive = true), Description(
        "Types text as a keyboard would, a key at a time (a newline Enter, a tab Tab): into control, given the focus first (a " +
        "text box at its end), else into what has the focus; with replace, Select All first. Says what it shows now. With app " +
        "ide, Passenger's editor types at the caret open put it at, leaving the file unsaved. With property, sets that property " +
        "of a Godot game's node (control) to text, as the Live Visual Tree's are typed.")]
    public Task<string> AppType(
        string text,
        string? app = null,
        string? control = null,
        bool replace = false,
        string? window = null,
        string? property = null,
        CancellationToken cancel = default) => OnApp(cancel, async () =>
    {
        GodotGame? game = await GameAsync(app, cancel);
        if (property is { Length: > 0 } named)
        {
            return game is not null ? await GameSetAsync(game, control, window, named, text)
                : UnityPlayOf(app) is { } play ? await SceneSetAsync(play, control, window, named, text)
                : throw new ArgumentException("property sets a property of a game's node as it runs (a Godot game's, a Unity Editor's Play mode's): an Avalonia, WPF, WinUI or Windows Forms app's control is typed into instead");
        }
        if (game is not null)
        {
            return await GameTypeAsync(game, text, control, replace, window);
        }
        if (UnityPlayOf(app) is { } playing)
        {
            return await SceneTypeAsync(playing, text, control, replace, cancel);
        }
        return await SentAsync(app, control, window, new InputAction(InputKinds.Type) { Text = text, Replace = replace }, "Typed into",
            (_, done) => $"Typed {Plural.Of(text.Length, "character")} into {done.TargetName ?? "the window, nothing having the focus"}{Said(done)}", cancel);
    });

    [McpServerTool(Name = McpTools.AppKey, Title = "Press keys in the app", Destructive = true), Description(
        "Presses keys as a keyboard would, chords split by spaces, a chord's keys joined by + (\"Enter\", \"Tab Tab Space\", " +
        "\"ctrl+A Delete\", \"primary+S\"), into control, given the focus first, else what has it. Keys by Avalonia's names, " +
        "which WPF shares (Escape, Back, PageDown, F5, A, D1 or 1), or as a US keyboard types them (/, ?); modifiers ctrl, " +
        "shift, alt, cmd (meta), primary (the command key of the app's system: Cmd on macOS and iOS, Ctrl elsewhere). Key " +
        "bindings and commands run; a printable key nothing takes types its character.")]
    public Task<string> AppKey(
        string keys,
        string? app = null,
        string? control = null,
        string? window = null,
        CancellationToken cancel = default) => OnApp(cancel, async () =>
    {
        if (app == OwnWindows && !Beside && keys.Trim().Equals("Escape", StringComparison.OrdinalIgnoreCase) && DialogOpen() is Settings.SettingsDialog open)
        {
            // Settings takes no agent's input, but nobody else is here to close it.
            open.Close();
            return "Closed Settings, changing nothing";
        }
        return await GameAnswerAsync(app, game => GameKeyAsync(game, keys, control, window), play => SceneKeyAsync(play, keys, control, cancel), cancel)
            ?? await SentAsync(app, control, window, new InputAction(InputKinds.Key) { Keys = [.. Chords(keys).Select(c => c.Chord)] }, $"Pressed {keys.Trim()} in",
                (_, done) => $"Pressed {keys.Trim()} in {done.TargetName ?? "the window, nothing having the focus"}{Said(done)}", cancel);
    });

    [McpServerTool(Name = McpTools.AppScroll, Title = "Scroll in the app", Destructive = true), Description(
        "Turns the mouse wheel over control's centre or at x,y in the window, as a person scrolls: dy notches down, dx right, " +
        "negative up or left (3 down by default), holding modifiers. Says where the scroll viewer under it " +
        "is now.")]
    public Task<string> AppScroll(
        string? app = null,
        string? control = null,
        double? dy = null,
        double? dx = null,
        double? x = null,
        double? y = null,
        string? window = null,
        IReadOnlyList<string>? modifiers = null,
        CancellationToken cancel = default) => OnApp(cancel, async () =>
    {
        double down = dy ?? (dx is null ? 3 : 0);
        double across = dx ?? 0;
        return await GameAnswerAsync(app, game => GameScrollAsync(game, control, down, across, x, y, window, modifiers),
                play => SceneScrollAsync(play, control, down, across, x, y, window, modifiers, cancel), cancel)
            ?? await SentAsync(app, control, window, new InputAction(InputKinds.Scroll) { DeltaX = across, DeltaY = down }, "Scrolled over",
                (element, done) => Scrolled(element, done, down, across, "scroll viewer"), cancel, (x, y), modifiers);
    });

    /// <summary>A tool's answer where the app is a game as it runs: a Godot game's through Passenger's helper in it
    /// (<paramref name="godot"/>), a Unity Editor's Play mode's through its scene (<paramref name="unity"/>); null for any
    /// other app, which its inspector answers.</summary>
    private async Task<T?> GameAnswerAsync<T>(string? app, Func<GodotGame, Task<T>> godot, Func<Unity.UnityPlayMode, Task<T>> unity, CancellationToken cancel)
        where T : class
    {
        if (await GameAsync(app, cancel) is { } game)
        {
            return await godot(game);
        }
        return UnityPlayOf(app) is { } play ? await unity(play) : null;
    }

    /// <summary>An input sent to an app's control, or its window (<see cref="SendToAsync"/>): what it did, as
    /// <paramref name="said"/> says it, else what <paramref name="did"/> to the element before the app paused, and why.</summary>
    private async Task<string> SentAsync(string? app, string? control, string? window, InputAction action, string did, Func<AppNode?, InputDone, string> said,
        CancellationToken cancel, (double? X, double? Y)? at = null, IReadOnlyList<string>? modifiers = null)
    {
        (AppNode? element, InputDone? sent, string? paused) = await SendToAsync(app, control, window, action, cancel, at, modifiers);
        return sent is { } done ? said(element, done) : $"{did} {Named(element)}, and {paused}";
    }

    /// <summary>An input sent to an app's control, or its window, as <see cref="Target"/> finds it (at a point of it where
    /// one is given, <paramref name="at"/>), <paramref name="action"/> given that window and element, the point and the
    /// modifiers held through it: the element, and what the input did, else why it waits.</summary>
    private async Task<(AppNode? Element, InputDone? Sent, string? Paused)> SendToAsync(string? app, string? control, string? window, InputAction action,
        CancellationToken cancel, (double? X, double? Y)? at = null, IReadOnlyList<string>? modifiers = null)
    {
        (LiveApp live, AppNode? element, AppNode target) = await Target(app, control, window, needsPoint: at is not null, at?.X, at?.Y, cancel);
        (InputDone? sent, string? paused) = await SendAsync(live, action with
        {
            Window = target.Window.Id,
            Element = element?.Element.Id,
            X = at?.X,
            Y = at?.Y,
            Modifiers = Modifiers(modifiers),
        }, cancel);
        return (element, sent, paused);
    }

    /// <summary>A scroll's answer: how far it turned the wheel over what, and what it scrolled, else that no
    /// <paramref name="scroller"/> (the toolkit's name) holds the place.</summary>
    private static string Scrolled(AppNode? element, InputDone done, double down, double across, string scroller)
    {
        string turned = Plural.Listed([.. ((string[])[Notches(down, "down", "up"), Notches(across, "right", "left")]).Where(n => n.Length > 0)]);
        string scrolled = $"Scrolled {turned} over {Aimed(element, done)}{Took(element, done, "wheel")}";
        return done.Shows is { } where ? $"{scrolled}: {where}" : $"{scrolled}, which no {scroller} holds";
    }

    /// <summary>Wheel notches in words: "3 notches down", "1 notch left"; none for none.</summary>
    private static string Notches(double notches, string ahead, string back) => notches == 0
        ? string.Empty
        : string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(notches):0.#} {Plural.Noun(Math.Abs(notches), "notch", "notches")} {(notches < 0 ? back : ahead)}");

    [McpServerTool(Name = McpTools.AppBindingErrors, Title = "The app's failed bindings", ReadOnly = true), Description(
        "The failed bindings of the apps Run and Debug started last and an AppHost's services (or app's), each once: control, property, path, the " +
        "framework's message (with the nearest members when the source lacks the one named), XAML place and count. An ended " +
        "app's stay until the next of its kind starts; past an app's first 1000, a last entry of level Untold counts the rest.")]
    public Task<IReadOnlyList<AppBindingError>> AppBindingErrors(string? app = null, CancellationToken cancel = default) => OnApp<IReadOnlyList<AppBindingError>>(cancel, async () =>
    {
        IEnumerable<LiveApp> apps = app switch
        {
            null => Session.InspectedApps,
            "run" => [RunApp() ?? throw new InvalidOperationException("Run has started no Avalonia, WPF, WinUI, Windows Forms or MAUI app in this folder")],
            "debug" => [DebugApp() ?? throw new InvalidOperationException("Debug has started no Avalonia, WPF, WinUI, Windows Forms or MAUI app in this folder")],
            OwnWindows => [LiveApp.Own()],
            _ => [NamedApp(app)],
        };
        List<LiveApp> chosen = [.. apps];
        if (chosen.Count == 0)
        {
            throw new InvalidOperationException(Session.Game is { } game ? $"{game.Name} is a Godot game, which has no bindings: app_tree and app_details read its nodes"
                : "No Avalonia, WPF, WinUI, Windows Forms or MAUI app has been run or debugged in this folder; run or debug_start one");
        }
        Dictionary<string, Task<BindingErrors.FailureFile>> files = new(StringComparer.Ordinal);
        List<AppBindingError> errors = [];
        foreach (LiveApp live in chosen)
        {
            string which = Session.Inspecting.FirstOrDefault(a => a.App == live) is { } inspected ? AppName(inspected) : OwnWindows;
            foreach (BindingFailure failure in live.Bindings)
            {
                Passenger.App.Run.Problem problem = (await Builds.PlacedAsync(live, failure, files)).Problem;
                errors.Add(new AppBindingError(which, failure.Level, failure.Control, failure.Property, failure.Path, Masked(BindingErrors.Message(failure).English),
                    problem.Path is { } file ? string.Create(CultureInfo.InvariantCulture, $"{Relative(file)}:{problem.Position.Line + 1}:{problem.Position.Column + 1}") : null, failure.Count, failure.Nearest));
            }
            errors.AddRange(live.Untold.Bindings == 0 ? [] : BindingErrors.Untold(live).Take(1).Select(untold =>
                new AppBindingError(which, "Untold", string.Empty, string.Empty, string.Empty, $"{untold.Said.English}: {untold.Why.English}", null, live.Untold.Bindings, [])));
        }
        return errors;
    });

    /// <summary>The app a tool acts on, once its UI is up: the one named, or the one running of those the folder inspects
    /// (<see cref="ProjectSession.Inspecting"/>), refusing in words that say what to do when none is, two are, it is paused,
    /// refused by the inspector, or ended.</summary>
    private async Task<LiveApp> InspectedAsync(string? app, CancellationToken cancel)
    {
        LiveApp chosen = app switch
        {
            null => Running(),
            "run" => RunApp() ?? throw new InvalidOperationException(Runs(RunningKind.Run)
                ? $"What Run started is not {Inspectable}, or Hot Reload runs it"
                : "Run has started no Avalonia, WPF, WinUI, Windows Forms or MAUI app; run starts one"),
            "debug" => DebugApp() ?? throw new InvalidOperationException(Runs(RunningKind.Debug)
                ? $"What is being debugged is not {Inspectable}"
                : "Debug has started no Avalonia, WPF, WinUI, Windows Forms or MAUI app; debug_start starts one"),
            OwnWindows => LiveApp.Own(),
            _ => NamedApp(app),
        };
        if (Session.Debug.SessionOf(chosen) is { State: DebugState.Paused })
        {
            throw new InvalidOperationException($"{chosen.Name} is paused in the debugger, and its UI answers nothing until it runs: debug_continue");
        }
        await When(() => chosen.State != LiveAppState.Waiting, AppUiLimit, cancel, On(h => chosen.StateChanged += h, h => chosen.StateChanged -= h));
        if (chosen is { State: LiveAppState.Connected, Device: not null })
        {
            await ViewShownAsync(chosen, cancel);
        }
        return chosen.State switch
        {
            LiveAppState.Connected => chosen,
            LiveAppState.Waiting => throw new TimeoutException($"{chosen.Name} has not shown its UI in {Durations.Said(AppUiLimit)}"),
            LiveAppState.Refused => throw new InvalidOperationException(chosen.Problem?.English ?? $"{chosen.Name} cannot be inspected"),
            _ => throw new InvalidOperationException($"{chosen.Name} has ended"),
        };
    }

    /// <summary>An app on a device says hello as its Application starts, before its activity makes the view it shows: waited
    /// for, within the limit, until it has a top level, its tree asked again each time it says its controls changed.</summary>
    private async Task ViewShownAsync(LiveApp live, CancellationToken cancel)
    {
        if ((await live.WindowsAsync()).Count > 0)
        {
            return;
        }
        int changes = 0;
        void Changed(object? sender, EventArgs e) => changes++;
        live.TreeChanged += Changed;
        try
        {
            Deadline until = Deadline.In(AppUiLimit);
            // Asking for the tree is what has the app say when its controls next change.
            while (live.State == LiveAppState.Connected && (await live.TreeAsync()).Roots.Count == 0)
            {
                int seen = changes;
                await When(() => changes != seen || live.State != LiveAppState.Connected, until.Left, cancel,
                    On(h => live.TreeChanged += h, h => live.TreeChanged -= h), On(h => live.StateChanged += h, h => live.StateChanged -= h));
                if (changes == seen && live.State == LiveAppState.Connected)
                {
                    throw new TimeoutException($"{live.Name} has not shown its UI in {Durations.Said(AppUiLimit)}");
                }
            }
        }
        finally
        {
            live.TreeChanged -= Changed;
        }
    }

    /// <summary>Whether the folder runs a program of that kind now (<see cref="ProjectSession.Running"/>).</summary>
    private bool Runs(RunningKind kind) => Session.Running.Any(p => p.Kind == kind);

    /// <summary>Whether an app is the one named run: Run's own, not a part of a run of several, which has its project's name.</summary>
    private bool IsRuns(InspectedApp app) => app.App == Session.RunApp;

    /// <summary>The app Run started last, inspected; null when it started none.</summary>
    private LiveApp? RunApp() => Session.Inspecting.FirstOrDefault(a => a.Kind == RunningKind.Run)?.App;

    /// <summary>The app Debug started that a tool means by debug: the chosen Debug tab's while it is debugged (a stop chooses
    /// its tab), else the only one debugged, else the chosen tab's, ended; null when no tab has one.</summary>
    private LiveApp? DebugApp()
    {
        List<InspectedApp> apps = [.. Session.Inspecting.Where(a => a.Tab is not null)];
        return apps.FirstOrDefault(a => a.Tab is { IsLive: true } tab && tab == Session.Debug.Chosen)?.App
            ?? (apps.Where(a => a.Tab is { IsLive: true }).ToList() is [var only] ? only.App : null)
            ?? Session.LiveApp;
    }

    /// <summary>The app a name gives: a Debug tab's (debug_state's sessions), else another the folder inspects by the name
    /// an answer gives it (profile, an AppHost's service), refusing a name none has or a program that is not an inspected app.</summary>
    private LiveApp NamedApp(string name)
    {
        ToolWindows.DebugTab? tab = Session.Debug.Tabs.FirstOrDefault(t => t.Name == name)
            ?? Session.Debug.Tabs.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (tab is not null)
        {
            return tab.App ?? throw new InvalidOperationException($"{tab.Name} is debugged, and is not {Inspectable}");
        }
        IReadOnlyList<InspectedApp> others = [.. Session.Inspecting.Where(a => a.Tab is null && !IsRuns(a))];
        return (others.FirstOrDefault(a => a.Name == name) ?? others.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))?.App
            ?? throw new ArgumentException($"No app '{name}': name run, debug, ide or an app the folder runs{Listed()}");

        string Listed() => Session.Inspecting.Where(a => !IsRuns(a)).Select(a => a.Tab?.Name ?? a.Name)
            .Concat(Session.Games.Select(g => g.Name)).Distinct().ToList() is { Count: > 0 } names
            ? $" ({string.Join(", ", names)})"
            : string.Empty;
    }

    /// <summary>How an answer names a Debug tab's app: debug, or with several debugged its tab's name.</summary>
    private string AppName(ToolWindows.DebugTab tab) => Session.Debug.Apps.Skip(1).Any() ? tab.Name : "debug";

    /// <summary>How an answer names an inspected app, as app takes it back.</summary>
    private string AppName(InspectedApp app) => app.Tab is { } tab ? AppName(tab) : app.Name;

    /// <summary>The app running of those the folder inspects, when it is one; with several debugged, the chosen Debug tab's
    /// stands for Debug's.</summary>
    private LiveApp Running()
    {
        List<InspectedApp> live = [.. Session.Inspecting.Where(a => a.App.State is LiveAppState.Waiting or LiveAppState.Connected)];
        if (live.FirstOrDefault(a => a.Tab is { } tab && tab == Session.Debug.Chosen) is { } chosen)
        {
            live.RemoveAll(a => a.Tab is not null && a != chosen);
        }
        return live switch
        {
            [InspectedApp only] => only.App,
            [] => throw new InvalidOperationException(WhyNoneRuns()),
            _ => throw new ArgumentException($"{Plural.Listed([.. live.Select(a => $"{a.App.Name} ({AppName(a)})")])} are running: name one with app"),
        };
    }

    /// <summary>Why no app is there to inspect. The app of a program still winding down has ended once its inspector has
    /// gone, though its runner has not yet heard the process end (on Windows the socket closes first).</summary>
    private string WhyNoneRuns()
    {
        IReadOnlyList<InspectedApp> apps = Session.Inspecting;
        if (apps.FirstOrDefault(a => a.App.State == LiveAppState.Refused) is { } refused)
        {
            return refused.App.Problem?.English ?? $"{refused.App.Name} cannot be inspected";
        }
        IReadOnlyList<RunningProgram> running = Session.Running;
        if (running.Select(p => p.App).FirstOrDefault(a => a is { State: LiveAppState.Ended }) is { } launched)
        {
            return Ended(launched);
        }
        if (running.Count > 0)
        {
            return $"What is running is not {Inspectable}, or Hot Reload runs it";
        }
        return (apps.FirstOrDefault() is { } ended
            ? ended.Tab?.Session is { State: not DebugState.Ended } ? Refusals.InspectorGone(ended.App.Name) : ToAgent(Ended(ended.App))
            : ToAgent("No Avalonia, WPF, WinUI, Windows Forms or MAUI app or Godot game is running: run or debug_start one (Avalonia 12, Windows Forms, WPF or WinUI on Windows, MAUI on Android, an iOS simulator or Mac Catalyst, a Godot 4 game in C# or GDScript), or name app ide for Passenger's own windows")).English;

        static string Ended(LiveApp app) => $"{app.Name} has ended: run or debug_start starts it again, or name app ide for Passenger's own windows";
    }

    /// <summary>What Passenger inspects, as a refusal says it.</summary>
    private const string Inspectable = "an app Passenger inspects (an Avalonia 12 app, Avalonia.Controls.dll beside it, a WPF app on Windows, or a MAUI app on Android)";

    /// <summary>The app's tree, flattened, and the window named (else the app's first, or for Passenger's own the window this
    /// agent works in).</summary>
    private async Task<(List<AppNode> Nodes, AppNode Window)> TreeOf(LiveApp live, string? window, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        return TreeOf(live, await ToldAsync(live, [], Masking()), window);
    }

    private (List<AppNode> Nodes, AppNode Window) TreeOf(LiveApp live, ToldTree told, string? window)
    {
        List<AppNode> nodes = AppQuery.Flatten(told.Tree);
        if (nodes.Count == 0)
        {
            throw new InvalidOperationException($"{live.Name} has no window open");
        }
        return (nodes, Window(nodes, window, live.Name, own: live.Plan is null));
    }

    /// <summary>The window of an app's tree named, else its first; for Passenger's own (<paramref name="own"/>) the window
    /// the agent works in.</summary>
    private AppNode Window(List<AppNode> nodes, string? named, string app, bool own)
    {
        List<AppNode> windows = [.. nodes.Where(n => n.Parent is null)];
        if (named is not { Length: > 0 })
        {
            // Passenger's own: the window the agent works in, whose title is its own.
            return own && windows.FirstOrDefault(w => w.Element.Text == window.Title) is { } mine ? mine : windows[0];
        }
        return WindowNamed(windows, named, app);
    }

    /// <summary>The one of an app's windows a query names, else an error listing them.</summary>
    private static AppNode WindowNamed(List<AppNode> windows, string named, string app) => AppQuery.Find(windows, named).FirstOrDefault()
        ?? throw new ArgumentException($"No window of {app} is {named}: {string.Join("; ", windows.Select(w => Titled(w.Element)))}");

    /// <summary>A window's elements, the window first.</summary>
    private static List<AppNode> Within(List<AppNode> nodes, AppNode? root) =>
        root is null ? nodes : [.. nodes.Where(n => n == root || n.IsInside(root))];

    /// <summary>What an input acts on: its app, the element named (null for a point, or for whatever has the focus) and the
    /// node whose window it is in.</summary>
    private async Task<(LiveApp Live, AppNode? Element, AppNode Window)> Target(string? app, string? control, string? window, bool needsPoint,
        double? x, double? y, CancellationToken cancel)
    {
        LiveApp live = await InspectedAsync(app, cancel);
        (List<AppNode> nodes, AppNode chosen) = await TreeOf(live, window, cancel);
        if (control is { Length: > 0 } query)
        {
            AppNode element = AppQuery.One(Within(nodes, window is null ? null : chosen), query);
            return (live, element, element);
        }
        if (needsPoint && (x is null || y is null))
        {
            throw new ArgumentException("Name a control, or give x and y in the window");
        }
        return (live, null, chosen);
    }

    private static List<Modifier>? Modifiers(IReadOnlyList<string>? names) => names is null ? null : [.. names.Select(ModifierNamed)];

    /// <summary>A modifier as an agent names it, a word of the keymap's or primary (the app's command key), or an error
    /// naming those there are.</summary>
    private static Modifier ModifierNamed(string name) => name.Trim() switch
    {
        string word when word.Equals("primary", StringComparison.OrdinalIgnoreCase) || word.Equals("cmdorctrl", StringComparison.OrdinalIgnoreCase)
            => Modifier.Primary,
        string word => Keystroke.ModifierOf(word) switch
        {
            KeyModifiers.Control => Modifier.Control,
            KeyModifiers.Shift => Modifier.Shift,
            KeyModifiers.Alt => Modifier.Alt,
            KeyModifiers.Meta => Modifier.Meta,
            _ => throw new ArgumentException($"No modifier '{name}': there are ctrl, shift, alt, cmd (meta) and primary"),
        },
    };

    /// <summary>Chords as an agent writes them ("ctrl+shift+S Enter", "ctrl+/"), each one's modifiers before its key, which
    /// is read as every key written as text is (<see cref="Keystroke.Parse"/>): by its name, or as the character a US keyboard
    /// types, with the Shift that takes.</summary>
    private static List<Pressed> Chords(string keys)
    {
        List<Pressed> chords = [];
        foreach (string written in keys.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] parts = Keystroke.JoinedParts(written);
            List<Modifier> held = [.. parts[..^1].Select(ModifierNamed)];
            Keystroke key = KeyNamed(parts[^1]);
            held.AddRange(HeldWith(key.Modifiers));
            // Primary is Ctrl or Cmd wherever the app runs, either typing nothing.
            KeyModifiers holding = held.Aggregate(KeyModifiers.None, (all, one) => all | one switch
            {
                Modifier.Shift => KeyModifiers.Shift,
                Modifier.Alt => KeyModifiers.Alt,
                Modifier.Meta => KeyModifiers.Meta,
                _ => KeyModifiers.Control,
            });
            chords.Add(new Pressed(key.Key, [.. held.Distinct()], new Keystroke(key.Key, holding).Types));
        }
        return chords.Count > 0 ? chords : throw new ArgumentException("Name the keys to press");
    }

    /// <summary>A chord's key, or an error naming the ways a key is written.</summary>
    private static Keystroke KeyNamed(string written)
    {
        try
        {
            return Keystroke.Parse(written);
        }
        catch (FormatException)
        {
            throw new ArgumentException($"No key '{written}': keys are Avalonia's names (Enter, Escape, Back, Delete, Left, PageDown, F5, A, 1) or the character a US keyboard types (/, ?, [)");
        }
    }

    /// <summary>The modifiers a key read alone holds: Shift for a character typed with it, a modifier's own for its key.</summary>
    private static IEnumerable<Modifier> HeldWith(KeyModifiers modifiers) => KeyModifiersHeld.Where(m => modifiers.HasFlag(m.Of)).Select(m => m.Held);

    /// <summary>Each of Avalonia's modifiers as the inspectors' wire holds it.</summary>
    private static readonly (KeyModifiers Of, Modifier Held)[] KeyModifiersHeld =
        [(KeyModifiers.Control, Modifier.Control), (KeyModifiers.Shift, Modifier.Shift), (KeyModifiers.Alt, Modifier.Alt), (KeyModifiers.Meta, Modifier.Meta)];

    /// <summary>A chord as an agent wrote it: its key, the modifiers held with it (primary as written, read where the input is
    /// given) and the text it types (<see cref="Keystroke.Types"/>).</summary>
    private sealed record Pressed(Key Key, IReadOnlyList<Modifier> Held, string? Text)
    {
        public Chord Chord => new(Key.ToString(), Held) { Text = Text };
    }

    private static string Id(long id) => "@" + id.ToString(CultureInfo.InvariantCulture);

    /// <summary>A window as an answer names it: its type, @id and title.</summary>
    private static string Titled(Element window) => window.Text is { Length: > 0 } title ? $"{AppQuery.Short(window)} \"{title}\"" : AppQuery.Short(window);

    /// <summary>Input into the app, and what it did; or, when it ran the debugged app into a breakpoint, where that paused it,
    /// said at once rather than the answer waited out, which the app's paused UI gives only once it runs again.</summary>
    private async Task<(InputDone? Done, string? Paused)> SendAsync(LiveApp live, InputAction input, CancellationToken cancel)
    {
        if (Session.Debug.SessionOf(live) is not { } debugged)
        {
            return (Told(await live.InputAsync(input)), null);
        }
        using CancellationTokenSource giveUp = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        Task<InputDone> sent = live.InputAsync(input, giveUp.Token);
        return await PausedByAsync(debugged, sent, giveUp, LiveApp.AnswerLimit, cancel) is { } paused ? (null, paused) : (Told(await sent), null);
    }

    /// <summary>What an input did as an agent is told it, the words of what it names and shows masked.</summary>
    private InputDone Told(InputDone done)
    {
        Func<string, string> masking = Masking();
        return done with
        {
            TargetName = done.TargetName is { } target ? masking(target) : null,
            Shows = done.Shows is { } shows ? TextCuts.To(masking(shows), AppSecrets.LongestShown, "...") : null,
            Focused = done.Focused is { } focused ? masking(focused) : null,
        };
    }

    /// <summary>Where input <paramref name="sent"/> to a debugged program ran it into a breakpoint before its answer, that
    /// answer given up on (<paramref name="giveUp"/>) and where it paused said; null where the answer came, or the program runs.</summary>
    private async Task<string?> PausedByAsync(DebugSession debugged, Task sent, CancellationTokenSource giveUp, TimeSpan limit, CancellationToken cancel)
    {
        await When(() => sent.IsCompleted || debugged.State == DebugState.Paused, limit, cancel, Ends(sent), StateOf(debugged));
        if (sent.IsCompleted || debugged.State != DebugState.Paused)
        {
            return null;
        }
        giveUp.Cancel();
        try
        {
            await sent;
        }
        catch (OperationCanceledException)
        {
            // Given up on: its answer comes once the program runs again, to no one.
        }
        // Its stop chooses its tab, whose stop the debugger reads, in as long as the adapter takes to answer what it asks.
        await StopReadAsync(debugged, cancel);
        (string? reason, string? location) = await StoppedAtAsync(debugged);
        return $"that paused the program{(reason is { } why ? $" ({why})" : string.Empty)}{(location is { } at ? $" at {at}" : string.Empty)} before it was done: "
            + "debug_state shows where, debug_continue lets it go on";
    }

    /// <summary>The element an input went to as the agent named it, or the window.</summary>
    private static string Named(AppNode? element) => element is null ? "the window" : AppQuery.Short(element.Element);

    private static string Aimed(AppNode? element, InputDone done)
    {
        string at = done.X is double x && done.Y is double y ? string.Create(CultureInfo.InvariantCulture, $" at {x:0.#},{y:0.#}") : string.Empty;
        return element is null ? $"window {Id(done.Window)}{at}" : $"{AppQuery.Short(element.Element)}{at} in window {Id(done.Window)}";
    }

    /// <summary>What took a pointer's input, when it is not the element named: what is at a point, or an element behind it.</summary>
    private static string Took(AppNode? element, InputDone done, string what) =>
        done.TargetName is { } name && done.Target != element?.Element.Id ? $"; the {what} went to {name}" : string.Empty;

    private static string Said(InputDone done) =>
        (done.Shows is { } shows ? $"; it shows \"{shows}\"" : string.Empty) + (done.Focused is { } focused ? $"; {focused} has the focus" : "; nothing has the focus");
}

/// <summary>A failed binding as an agent reads it: the app (run, debug or, with several debugged, its Debug tab's name, an
/// AppHost service's name, or ide), Avalonia's level, the control, its property and the binding's path, the message, its place in the XAML
/// (path:line:column), how many times, and the nearest members.</summary>
public sealed record AppBindingError(string App, string Level, string Control, string Property, string Path, string Message, string? Place, int Count,
    IReadOnlyList<string> Nearest);

/// <summary>An element as app_details reads it, as the Live Visual Tree's details show it: what it is, where its XAML is (path:line:column)
/// or why none (a Godot node's script), the template it is a part of, its layout (none for a Godot node), its properties with their
/// sources (a Godot node's, their categories) and its styles with why each applies or not.</summary>
public sealed record AppElementDetails(string Element, string Type, string FullType, string? Name, IReadOnlyList<string> Classes, IReadOnlyList<string> PseudoClasses,
    string? Xaml, string? NoXaml, string? TemplatedParent, AppLayout? Layout, IReadOnlyList<AppProperty> Properties, IReadOnlyList<AppStyle> Styles)
{
    /// <summary>What reading a Godot node ran of its script; null for none.</summary>
    public string? Ran { get; init; }
}

/// <summary>A Godot game's script members as app_details' members reads them: for each node read, the node, its script
/// (its file and class) and each member its code declares that the node holds, by its line, with its value as the code's
/// hints say it.</summary>
public sealed record AppScriptMembers(string App, IReadOnlyList<AppNodeMembers> Nodes);

/// <summary>A node's script members (<see cref="AppScriptMembers"/>).</summary>
public sealed record AppNodeMembers(string Node, string Script, string Class, IReadOnlyList<AppMemberValue> Members);

/// <summary>A script member's value in a node, as the code's hint says it, and the line it is declared on.</summary>
public sealed record AppMemberValue(string Name, int Line, string Value);

/// <summary>Where an element is laid out: its bounds in its parent and in its window (x,y wxh), its desired size, its margin, border and
/// padding (left,top,right,bottom; none when it has no such property) and its alignment.</summary>
public sealed record AppLayout(string Bounds, string? InWindow, string Desired, string Margin, string? Border, string? Padding, string Alignment);

/// <summary>A property's value and type, its source (<see cref="ValueSources"/>) and what that is, where it is written, and whether a
/// property breakpoint (Break When Value Changes) is on it.</summary>
public sealed record AppProperty(string Name, string Value, string Type, string Source, string? Detail, string? Place, bool? Breakpoint);

/// <summary>A style that could apply to an element: its selector, kind, origin and place, whether it applies and why not, its setters.</summary>
public sealed record AppStyle(string Selector, string Kind, string Origin, string? Place, bool Applies, string? WhyNot, IReadOnlyList<AppSetter> Setters);

/// <summary>A style's setter: the property and value, whether it wins, is overridden (by what) or inactive, and where it is written.</summary>
public sealed record AppSetter(string Property, string Value, string State, string? By, string? Place);
