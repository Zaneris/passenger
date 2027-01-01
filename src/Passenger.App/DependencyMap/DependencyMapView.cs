using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Roslyn.Extension;

namespace Passenger.App.DependencyMap;

/// <summary>A row of the map's tree: a node shown, at its level.</summary>
public sealed class MapRow(MapNode node) : ITreeRow
{
    public MapNode Node { get; } = node;

    public int Depth => Node.Level;

    public bool Expands => Node.Expands;

    public bool IsExpanded => Node.IsOpen;
}

/// <summary>A row of the chosen node's edges (<see cref="MapGraph.Crossing"/>): an edge leaving it (what it uses) or coming
/// into it (what uses it), from or to a node below it while it is open.</summary>
public sealed record MapEdgeRow(MapEdge Edge, bool Out, MapNode Chosen, bool Broken = false)
{
    /// <summary>The node at the other end.</summary>
    public MapNode Other => Out ? Edge.To : Edge.From;

    /// <summary>The row's words: which way, the other end, the node below the chosen one it is of where it is, whether it
    /// breaks the layer rules, and the uses by kind.</summary>
    public Words Words
    {
        get
        {
            MapNode own = Out ? Edge.From : Edge.To;
            Words other = Core.Words.Verbatim(Other.Name);
            string broken = Broken ? "true" : "false";
            Words kinds = MapPicture.KindsOf(Edge);
            return own == Chosen ? (Out ? MapWords.EdgeUses(other, broken, kinds) : MapWords.EdgeUsedBy(other, broken, kinds))
                : Out ? MapWords.EdgeOfUses(Core.Words.Verbatim(own.Name), other, broken, kinds) : MapWords.EdgeOfUsedBy(Core.Words.Verbatim(own.Name), other, broken, kinds);
        }
    }
}

/// <summary>The Dependency Map tab of Code Quality: how the solution's projects depend on each other, and, a level at a time as each is
/// opened, their namespaces, types and members, from the compiler's binding of the code (Passenger's extension). The
/// picture (<see cref="MapPicture"/>) and the tree beside it show the same nodes, open alike: a screen reader reads the
/// tree, and under it what the chosen node uses and what uses it. The filter narrows the tree by name, its menu choosing
/// the kinds of edge shown; Enter or a double click goes to a node's code. A class diagram (<see cref="MapDiagram"/>) is
/// shown in the map's place, its types, their compartments and members the tree's rows, until it is closed; what the person
/// changes of it (a type moved, a compartment folded) is asked of the window (<see cref="DiagramChangeRequested"/>), which
/// writes it to the diagram's text and shows the diagram read again from it.</summary>
public sealed class DependencyMapView : DockPanel
{
    private readonly MapGraph map = new();
    private readonly TreeRows<MapRow> rows = [];
    private readonly Dictionary<MapNode, MapRow> rowOf = [];
    private readonly TreeList tree;
    private readonly ListBox edgeList;
    private readonly TextBox filter = SearchBox.Finding(MapWords.FilterNodes);
    private readonly FilterMenu kinds;
    private readonly HashSet<string> hidden = new(StringComparer.Ordinal);
    private readonly EmptyState placeholder = new();
    private readonly EmptyState noneFits = new(MapWords.NoNodeFits) { IsVisible = false };
    private readonly TextBlock heading = new() { Classes = { StyleClasses.PaneTitle }, Margin = new Thickness(Gaps.Normal, Gaps.Small), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock diagramTitle = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Border diagramBar;
    private readonly Banner missing = new();

    /// <summary>The class diagram bar's buttons that may not act (on its chosen type, on its file), each greyed with why.</summary>
    private readonly List<(Button Button, string Action)> greyed = [];
    private IReadOnlyList<MapEdge> shown = [];

    /// <summary>The graph shown: the class diagram's while one is, else the map's.</summary>
    private MapGraph graph => Diagram?.Graph ?? map;

    /// <summary>Asks the code of a class diagram's types.</summary>
    private Func<IReadOnlyList<DiagramTypeAsked>, Task<DiagramFound>>? askTypes;

    /// <summary>Whether the code changed while a class diagram was shown, so the map's levels are read again as it closes.</summary>
    private bool mapStale;

    /// <summary>Asks a level of the map: the projects for null.</summary>
    private Func<string?, Task<DependenciesFound>>? ask;

    /// <summary>Every level open asked again once the code has rested (<see cref="CodeMoved"/>).</summary>
    private readonly Debounce following;

    public DependencyMapView()
    {
        following = new Debounce(Editors.TypingPauses.DependencyMap, RefreshAsync);
        Picture = new MapPicture();
        Picture.Chose += (_, node) => Choose(node, fromPicture: true);
        Picture.Toggled += (_, node) => Toggle(node);
        Picture.Opened += (_, node) => GoToRequested?.Invoke(this, node);
        TypedText.Hear(filter, ListRows);
        kinds = new FilterMenu(MapWords.KindsShown, () => [.. DependencyKinds.All.Select(kind => (Control)ListMenus.Toggle(MapWords.KindShown(kind), !hidden.Contains(kind), on =>
        {
            if (!on)
            {
                hidden.Add(kind);
            }
            else
            {
                hidden.Remove(kind);
            }
            kinds!.Narrowed = hidden.Count > 0;
            Redraw();
        }))]);
        kinds.Inside(filter);
        // A narrow window wraps the zoom's bar under the filter rather than over it.
        Children.Add(ToolBars.Top(ToolBars.Flow(
        [
            filter,
            ToolFlow.Spring(),
            .. ZoomBar.Parts(Picture),
            ToolButtons.Of(AppActions.DependencyMapReadAgain, IconKeys.Rerun, ActionTitles.DependencyMapReadAgain, action => ActionRequested?.Invoke(this, action)),
            ToolButtons.Of(AppActions.DependencyMapMermaid, IconKeys.Copy, ActionTitles.DependencyMapMermaid, action => ActionRequested?.Invoke(this, action)),
        ])));
        // A class diagram's own bar, under the map's while one is shown: its name and what changes it.
        Action<string> request = action => ActionRequested?.Invoke(this, action);
        foreach ((string action, string icon) in (ReadOnlySpan<(string, string)>)[(AppActions.DiagramAddBases, IconKeys.ArrowDown), (AppActions.DiagramAddDerived, IconKeys.ArrowUp),
            (AppActions.DiagramAddHeld, IconKeys.Add), (AppActions.DiagramRemove, IconKeys.Clear)])
        {
            greyed.Add((ToolButtons.Of(action, icon, TitleOf(action), request), action));
        }
        Button text = ToolButtons.Of(AppActions.DiagramText, IconKeys.DocumentText, ActionTitles.DiagramText, request);
        greyed.Add((text, AppActions.DiagramText));
        diagramBar = ToolBars.Top(ToolBars.Flow(
        [
            diagramTitle,
            ToolFlow.Spring(),
            .. greyed.Where(b => b.Button != text).Select(b => (Control)b.Button),
            ToolBars.Rule(),
            ToolButtons.Of(AppActions.DiagramSaveAs, IconKeys.Export, ActionTitles.DiagramSaveAs, request),
            text,
            ToolButtons.Of(AppActions.DiagramClose, IconKeys.Close, ActionTitles.DiagramClose, request),
        ]));
        diagramBar.IsVisible = false;
        Children.Add(diagramBar);
        Children.Add(missing);
        Picture.Moved += (_, moved) => Move(moved.Type, moved.X, moved.Y);

        tree = new TreeList { Classes = { StyleClasses.Tree }, ItemsSource = rows };
        ReusedRows.Use(tree, Row);
        tree.Reach = TreeReach.OneLevel;
        ListFilter.Over(filter, tree);
        TreeKeys.Attach<MapRow>(tree, row => Toggle(row.Node), row =>
        {
            GoToRequested?.Invoke(this, row.Node);
            return true;
        }, new ListActs
        {
            Copied = row => (row as MapRow)?.Node.Name,
            CopyTitle = SharedWords.CopyName,
            Remove = () =>
            {
                if (Diagram is not null)
                {
                    request(AppActions.DiagramRemove);
                }
            },
        });
        tree.SelectionChanged += (_, _) =>
        {
            if (tree.SelectedItem is MapRow row && row.Node != Chosen)
            {
                Choose(row.Node, fromPicture: false);
            }
        };
        ListMenus.Attach(tree, () => tree.SelectedItem is not MapRow chosen ? [] :
        [
            ListMenus.Source(() => GoToRequested?.Invoke(this, chosen.Node), chosen.Node.Given.Path is null ? Refusals.MapNodeUnplaced : null),
            .. Diagram is null
                ? (Control[])[ListMenus.Keyed(ActionTitles.ShowInClassDiagram, AppActions.ShowInClassDiagram, () => request(AppActions.ShowInClassDiagram), WhyNotShowInDiagram(chosen.Node))]
                : ActionItem is not { } item ? []
                : [
                    new Separator(),
                    .. DiagramActions.Select(id => id == AppActions.DiagramRemove ? ListMenus.OnKey(item(id), ListKeys.RemoveKey) : item(id)),
                    new Separator(),
                    .. DiagramRefactorings.Offered.Select(item),
                ],
        ]);
        edgeList = new ListBox { Classes = { StyleClasses.Tree } };
        ReusedRows.Use(edgeList, EdgeRow);
        ListKeys.Act(edgeList, new ListActs
        {
            Open = () =>
            {
                if (edgeList.SelectedItem is MapEdgeRow chosen)
                {
                    Choose(chosen.Other, fromPicture: false);
                }
            },
        });
        DockPanel side = new();
        DockPanel.SetDock(heading, Dock.Top);
        DockPanel edges = new() { Children = { heading, edgeList } };
        PaneSplit lists = new(new Panel { Children = { tree, noneFits } }, edges, "3*,1,2*");
        lists.SetPresentation(stack: true, onlySecond: false);
        side.Children.Add(lists);
        Panel drawn = new() { Children = { Picture, placeholder } };
        Children.Add(new PaneSplit(side, drawn, "2*,1,3*"));
        placeholder.Say(MapWords.ShowsOnceRead);
    }

    /// <summary>The actions a class diagram's type takes, in its row's menu.</summary>
    private static readonly string[] DiagramActions = [AppActions.DiagramAddBases, AppActions.DiagramAddDerived, AppActions.DiagramAddHeld, AppActions.DiagramRemove];

    private static Words TitleOf(string action) => action switch
    {
        AppActions.DiagramAddBases => ActionTitles.DiagramAddBases,
        AppActions.DiagramAddDerived => ActionTitles.DiagramAddDerived,
        AppActions.DiagramAddHeld => ActionTitles.DiagramAddHeld,
        _ => ActionTitles.DiagramRemove,
    };

    /// <summary>What the banner over a class diagram says of the types the code no longer declares; null where it says nothing.</summary>
    public string? MissingSaid => missing.Said;

    /// <summary>The class diagram shown in the map's place; none while the map is shown.</summary>
    public MapDiagram? Diagram { get; private set; }

    /// <summary>A change the person made to the class diagram shown (a type moved, a compartment folded), for the window to
    /// write to its text.</summary>
    public event EventHandler<DiagramChange>? DiagramChangeRequested;

    /// <summary>The class diagram's type a node is, or is in: the chosen one's for none.</summary>
    public MapNode? DiagramType(MapNode? node = null) => Diagram is not null && (node ?? Chosen) is { } at ? MapDiagram.TypeOf(at) : null;

    /// <summary>Why a class diagram's action can't run now; null where it can.</summary>
    public Words? WhyNotDiagram(string action)
    {
        if (Diagram is not { } diagram)
        {
            return Refusals.NoDiagramShown;
        }
        if (action is AppActions.DiagramSaveAs or AppActions.DiagramClose)
        {
            return null;
        }
        if (action == AppActions.DiagramText)
        {
            return diagram.Path is null ? Refusals.DiagramUnsaved : null;
        }
        if (DiagramType() is not { } type)
        {
            return Refusals.NoDiagramTypeChosen;
        }
        return action != AppActions.DiagramRemove && diagram.FoundOf(type) is null ? Refusals.DiagramTypeNotInCode : null;
    }

    /// <summary>Why a node of the map can't be shown in a class diagram: one that is no type nor in one.</summary>
    public static Words? WhyNotShowInDiagram(MapNode node) => TypeIdOf(node) is null ? MapWords.NoTypeHere : null;

    /// <summary>The id of the type a node of the map is or is in; none for a project or a namespace.</summary>
    public static string? TypeIdOf(MapNode node)
    {
        for (MapNode? at = node; at is not null; at = at.Parent)
        {
            if (DependencyIds.Read(at.Id) is { Level: 2 })
            {
                return at.Id;
            }
        }
        return null;
    }

    /// <summary>A class diagram shown in the map's place, its types asked of the code by <paramref name="asker"/> (the last
    /// given for none) unless the diagram shown before shows the same types, whose answer it takes, and fitted in the pane
    /// where it is another file's than the one shown; null once shown, else why its types could not be read.</summary>
    public async Task<Words?> ShowDiagramAsync(MapDiagram diagram, Func<IReadOnlyList<DiagramTypeAsked>, Task<DiagramFound>>? asker = null)
    {
        UiThread.Check();
        askTypes = asker ?? askTypes;
        bool another = Diagram?.Path is not { } was ? Diagram is null : diagram.Path is null || !PathNames.Same(was, diagram.Path);
        if (Diagram is { Read: true } before && before.Asked.SequenceEqual(diagram.Asked))
        {
            diagram.Take(before.Found);
        }
        Diagram = diagram;
        DiagramShown();
        Words? unread = diagram.Read ? null : await ReadDiagramAsync();
        if (another && Diagram == diagram)
        {
            Picture.FitWhenArranged();
        }
        return unread;
    }

    /// <summary>The class diagram's types asked of the code again, as it stands, the diagram drawn again only where the
    /// answer differs from the one it shows; null once read, else why not, said.</summary>
    public async Task<Words?> ReadDiagramAsync()
    {
        if (Diagram is not { } diagram || askTypes is null)
        {
            return null;
        }
        reading++;
        try
        {
            DiagramFound found = await askTypes(diagram.Asked);
            // Another diagram, or another text of this one, may have come while its types were asked.
            if (Diagram == diagram && !(diagram.Read && System.Text.Json.JsonSerializer.Serialize(found.Types) == System.Text.Json.JsonSerializer.Serialize(diagram.Found)))
            {
                diagram.Take(found.Types);
                DiagramShown();
            }
            return null;
        }
        catch (Exception failed) when (failed is Lsp.LanguageServerFailed or InvalidOperationException or TimeoutException)
        {
            Words why = MapWords.CouldNotRead(Core.Words.Verbatim(DiagramName(diagram)), failed is Lsp.LanguageServerFailed server ? server.Why : RefusedException.Of(failed));
            Failed?.Invoke(this, why);
            return why;
        }
        finally
        {
            reading--;
        }
    }

    /// <summary>The class diagram's file moved, with a folder it is in or by itself: the diagram is of it where it is now.</summary>
    public void MoveDiagram(string from, string to)
    {
        if (Diagram is { Path: { } path } diagram && PathNames.Moved(path, from, to) is var now && now != path)
        {
            diagram.Path = now;
            NameDiagram(diagram);
        }
    }

    /// <summary>The class diagram put away, the map shown in its place, read again where the code changed meanwhile.</summary>
    public void CloseDiagram()
    {
        if (Diagram is null)
        {
            return;
        }
        Diagram = null;
        diagramBar.IsVisible = false;
        missing.Say(null);
        if (map.HasRoots)
        {
            placeholder.IsVisible = false;
        }
        else
        {
            Say(MapWords.ShowsOnceRead);
        }
        Redraw();
        if (mapStale)
        {
            mapStale = false;
            IdeErrors.Observe(RefreshAsync());
        }
    }

    /// <summary>The diagram bar's buttons that may not act greyed as their actions are, each saying why.</summary>
    private void GreyActions()
    {
        foreach ((Button button, string action) in greyed)
        {
            ToolButtons.Grey(button, WhyNotDiagram(action));
        }
    }

    /// <summary>A class diagram's name: its file's, else a new one's.</summary>
    public static string DiagramName(MapDiagram diagram) => diagram.Path is { } path ? Path.GetFileName(path) : MapWords.NewDiagram.Shown;

    private void NameDiagram(MapDiagram diagram) => ShownWords.Set(diagramTitle, TextBlock.TextProperty, MapWords.DiagramHeading(Core.Words.Verbatim(DiagramName(diagram))));

    /// <summary>The class diagram shown again as it now stands: its bar, the types the code no longer declares, its picture
    /// and its rows.</summary>
    private void DiagramShown()
    {
        MapDiagram diagram = Diagram!;
        diagramBar.IsVisible = true;
        NameDiagram(diagram);
        IReadOnlyList<string> gone = diagram.Missing;
        missing.Say(gone.Count == 0 ? null : MapWords.TypesMissing(Core.Words.Verbatim(string.Join(", ", gone.Select(MapDiagram.Short))), gone.Count));
        if (diagram.File.Shapes.Count == 0)
        {
            Say(MapWords.DiagramEmpty);
        }
        else
        {
            placeholder.IsVisible = false;
        }
        Redraw();
        GreyActions();
    }

    /// <summary>A class diagram's type moved by hand to a place in the map's units, written in inches on Class Designer's
    /// quarter-inch grid, never above or left of the diagram's top left.</summary>
    private void Move(MapNode type, double x, double y)
    {
        if (Diagram?.ShapeOf(type) is not { } shape)
        {
            return;
        }
        DiagramChangeRequested?.Invoke(this, new DiagramChange.Move(shape.Name, Math.Max(0, ClassDiagramLayout.Inches(x - ClassDiagramLayout.Margin)),
            Math.Max(0, ClassDiagramLayout.Inches(y - ClassDiagramLayout.Margin))));
    }

    /// <summary>The picture of the map.</summary>
    public MapPicture Picture { get; }

    /// <summary>One of the window's actions asked by its bar's buttons.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>An item of a class diagram's rows' menu for one of the window's actions, as the window's menus show it (its
    /// title where the menu opens, its keys, greyed with why it cannot run), run on the node chosen; given by the window.</summary>
    public Func<string, MenuItem>? ActionItem { get; set; }

    /// <summary>Whether it has read a level of the code, which Read Dependency Map Again reads again.</summary>
    public bool HasRead => ask is not null;

    /// <summary>The tree of the nodes shown.</summary>
    public TreeList Tree => tree;

    /// <summary>The menu of the kinds of edge shown.</summary>
    public FilterMenu Kinds => kinds;

    /// <summary>The list of the chosen node's edges.</summary>
    public ListBox EdgeList => edgeList;

    /// <summary>A node whose code to go to.</summary>
    public event EventHandler<MapNode>? GoToRequested;

    /// <summary>A level could not be read, and why, for the status bar.</summary>
    public event EventHandler<Core.Words>? Failed;

    /// <summary>What the map shows: the class diagram's nodes while one is shown.</summary>
    public MapGraph Graph => graph;

    /// <summary>The edges shown, as the picture draws them.</summary>
    public IReadOnlyList<MapEdge> ShownEdges => shown;

    /// <summary>The folder's layer rules changed: the levels open are asked again, as the extension judges each edge by the
    /// rules it is asked with.</summary>
    public void RulesChanged()
    {
        if (map.HasRoots)
        {
            IdeErrors.Observe(RefreshAsync());
        }
    }

    private IReadOnlySet<MapEdge> broken = new HashSet<MapEdge>();

    /// <summary>The tree's rows.</summary>
    public IReadOnlyList<MapRow> Rows => rows;

    /// <summary>The chosen node's edges as listed under the tree.</summary>
    public IReadOnlyList<MapEdgeRow> EdgeRows => edgeList.ItemsSource as IReadOnlyList<MapEdgeRow> ?? [];

    /// <summary>The node chosen.</summary>
    public MapNode? Chosen { get; private set; }

    /// <summary>What the window says in place of the map; null while it shows one.</summary>
    public string? Said => placeholder.IsVisible ? placeholder.Text : null;

    /// <summary>Whether every level asked has come.</summary>
    public bool IsReading => reading > 0;

    private int reading;

    /// <summary>The map read by <paramref name="asker"/> as the code stands (each level open read again, as the extension
    /// keeps what an edit did not reach), then opened down to the node a path of ids names (none: the projects alone),
    /// which is chosen; null once shown, else why the projects could not be read, which it says in their place.</summary>
    public async Task<Words?> ShowAsync(Func<string?, Task<DependenciesFound>> asker, IReadOnlyList<string>? path = null)
    {
        UiThread.Check();
        ask = asker;
        CloseDiagram();
        if (map.HasRoots)
        {
            await RefreshAsync();
        }
        else if (await LevelAsync(null) is { } unread)
        {
            return unread;
        }
        MapNode? reached = null;
        foreach (string id in path ?? [])
        {
            if (graph[id] is not { } node)
            {
                break;
            }
            reached = node;
            if (id != path![^1] && !node.IsOpen)
            {
                await OpenAsync(node);
            }
        }
        Redraw();
        if (!fitted)
        {
            // Whole as it opens, in whatever room its pane has by the time it is laid out.
            fitted = true;
            Picture.FitWhenArranged();
        }
        if (reached is not null)
        {
            Choose(reached, fromPicture: false);
            Picture.Reveal(reached);
        }
        return null;
    }

    private bool fitted;

    /// <summary>Lets go of the map, and of a class diagram shown in its place: the folder they are of is left, and an answer
    /// still to come is passed over.</summary>
    public void LetGo()
    {
        following.Stop();
        (ask, askTypes) = (null, null);
        foreach (string level in asked.Keys.ToList())
        {
            asked[level]++;
        }
        answers.Clear();
        map.Clear();
        (mapStale, stale, fitted) = (false, false, false);
        CloseDiagram();
        Redraw();
        Say(MapWords.ShowsOnceRead);
    }

    /// <summary>Says why there is no map, in its place.</summary>
    public void Say(Words why)
    {
        placeholder.Say(why);
        placeholder.IsVisible = true;
    }

    /// <summary>Every level open read again, as the code stands now; a class diagram's types while one is shown.</summary>
    public async Task RefreshAsync()
    {
        if (Diagram is not null)
        {
            mapStale |= map.HasRoots;
            await ReadDiagramAsync();
            return;
        }
        if (ask is null)
        {
            return;
        }
        int was = taken;
        if (await LevelAsync(null) is not null)
        {
            return;
        }
        // Each level open asked again, the shallower first, as the nodes below are known again by their ids.
        foreach (MapNode node in map.ShownNodes().Where(n => n.IsOpen).ToList())
        {
            if (map[node.Id] is { IsOpen: true } still)
            {
                await LevelAsync(still);
            }
        }
        // A level that came back as it was is left as it stands: the picture is drawn again only where one changed.
        if (taken != was)
        {
            Redraw();
        }
    }

    /// <summary>The code changed: every level open asked again once it settles, if the map has been read, and while it is
    /// shown, else as it is shown next; the extension reads again only the documents the change reached.</summary>
    public void CodeMoved()
    {
        if (Diagram is null && (!map.HasRoots || ask is null))
        {
            return;
        }
        if (inSight)
        {
            following.Restart();
        }
        else
        {
            stale = true;
        }
    }

    /// <summary>Whether the map is in a window's tree, where a person may look at it.</summary>
    private bool inSight;

    /// <summary>Whether the code changed while the map was not shown.</summary>
    private bool stale;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        inSight = true;
        if (stale)
        {
            stale = false;
            following.Restart();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        inSight = false;
        if (following.IsWaiting)
        {
            following.Stop();
            stale = true;
        }
    }

    /// <summary>Each level's last answer as it came, by the node it was asked of (the empty string for the projects').</summary>
    private readonly Dictionary<string, string> answers = new(StringComparer.Ordinal);

    /// <summary>How many answers have been taken in that differed from the last of their level.</summary>
    private int taken;

    /// <summary>How many times each level has been asked, by its node's id, so an answer overtaken by a later asking is
    /// passed over.</summary>
    private readonly Dictionary<string, int> asked = new(StringComparer.Ordinal);

    /// <summary>A level asked and taken in where it differs from its last answer, under the node of its id as the map holds
    /// it when it comes, and only where no later asking of it is under way or came first; null once read, else why it could
    /// not be, said.</summary>
    private async Task<Words?> LevelAsync(MapNode? of)
    {
        reading++;
        string key = of?.Id ?? string.Empty;
        int asking = asked[key] = asked.GetValueOrDefault(key) + 1;
        try
        {
            DependenciesFound found = await ask!(of?.Id);
            if (asked[key] != asking)
            {
                return null;
            }
            // A refresh may have put another node of its id in its place, or taken it away, while it was asked.
            if (of is not null && (of = map[key]) is null)
            {
                return null;
            }
            string said = System.Text.Json.JsonSerializer.Serialize(found);
            if (answers.GetValueOrDefault(key) != said || (of is null ? !map.HasRoots : !map.HasLevel(of)))
            {
                answers[key] = said;
                map.Take(of, found);
                taken++;
            }
            placeholder.IsVisible = Diagram is { File.Shapes.Count: 0 };
            return null;
        }
        catch (Exception failed) when (failed is Lsp.LanguageServerFailed or InvalidOperationException or TimeoutException)
        {
            Words why = MapWords.CouldNotRead(of is null ? MapWords.TheProjects : Core.Words.Verbatim(of.Name),
                failed is Lsp.LanguageServerFailed server ? server.Why : RefusedException.Of(failed));
            if (!map.HasRoots && Diagram is null)
            {
                Say(why);
            }
            Failed?.Invoke(this, why);
            return why;
        }
        finally
        {
            reading--;
        }
    }

    /// <summary>Opens a node, its level asked the first time.</summary>
    public async Task OpenAsync(MapNode node)
    {
        if (node.IsOpen || !node.Expands)
        {
            return;
        }
        if (Diagram is not null)
        {
            Toggle(node);
            return;
        }
        if (!map.HasLevel(node) && await LevelAsync(node) is not null)
        {
            return;
        }
        if (map[node.Id] is not { } now || !map.HasLevel(now))
        {
            return;
        }
        map.SetOpen(now, open: true);
        Redraw();
    }

    public void Close(MapNode node)
    {
        if (!node.IsOpen)
        {
            return;
        }
        if (Diagram is not null)
        {
            Toggle(node);
            return;
        }
        map.SetOpen(node, open: false);
        Redraw();
    }

    /// <summary>Opens a node, or closes it, as its chevron does; a class diagram's type collapsed or expanded, or its
    /// compartment folded or unfolded, in its file.</summary>
    public void Toggle(MapNode node)
    {
        if (Diagram is { } diagram)
        {
            if (node.Expands && diagram.ShapeOf(node) is { } shape)
            {
                DiagramChangeRequested?.Invoke(this, node.Parent is null ? new DiagramChange.Collapse(shape.Name, node.IsOpen)
                    : new DiagramChange.Fold(shape.Name, node.Name, node.IsOpen));
            }
            return;
        }
        if (node.IsOpen)
        {
            Close(node);
        }
        else
        {
            IdeErrors.Observe(OpenAsync(node));
        }
    }

    /// <summary>The picture laid out and the tree listed again for what is open and the kinds shown.</summary>
    private void Redraw()
    {
        shown = graph.Shown(kind => !hidden.Contains(kind));
        broken = shown.Where(e => e.Broken).ToHashSet();
        if (Diagram is { } diagram)
        {
            Picture.ShowDiagram(diagram, shown);
        }
        else
        {
            Picture.Show(graph, shown, broken);
        }
        ListRows();
        if (Chosen is not { } chosen)
        {
            return;
        }
        // A node chosen that a refresh took away leaves the choice to the nearest node above it still there, else to none.
        MapNode? still = null;
        for (MapNode? at = chosen; at is not null && still is null; at = at.Parent)
        {
            still = graph[at.Id];
        }
        if (still is not null)
        {
            Choose(still, fromPicture: true);
            return;
        }
        Chosen = null;
        Picture.Chosen = null;
        tree.SelectedItem = null;
        ShownWords.Set(heading, TextBlock.TextProperty, Core.Words.Verbatim(string.Empty));
        edgeList.ItemsSource = (IReadOnlyList<MapEdgeRow>)[];
    }

    /// <summary>The tree's rows: the nodes shown, those the filter's words name and the nodes above them.</summary>
    private void ListRows()
    {
        TypedWords typed = TypedWords.Of(filter.Text);
        IReadOnlyList<MapNode> nodes = graph.ShownNodes();
        HashSet<MapNode>? kept = null;
        if (!typed.IsEmpty)
        {
            kept = [];
            foreach (MapNode node in nodes.Where(Named))
            {
                for (MapNode? up = node; up is not null && kept.Add(up); up = up.Parent)
                {
                }
            }
        }
        MapRow? was = tree.SelectedItem as MapRow;
        rows.Clear();
        foreach (MapNode node in nodes.Where(n => kept is null || kept.Contains(n)))
        {
            if (!rowOf.TryGetValue(node, out MapRow? row))
            {
                rowOf[node] = row = new MapRow(node);
            }
            rows.Add(row);
        }
        foreach (MapNode gone in rowOf.Keys.Where(n => graph[n.Id] != n).ToList())
        {
            rowOf.Remove(gone);
        }
        tree.SelectedItem = was is not null && rows.Contains(was) ? was : Chosen is { } chosen && rowOf.TryGetValue(chosen, out MapRow? now) ? now : null;
        tree.Retell();
        noneFits.IsVisible = !typed.IsEmpty && rows.Count == 0;

        // A node is found by its own name with those above it, so "shop order" finds Order in the project Shop.
        bool Named(MapNode node)
        {
            string name = MapWords.NameOf(node).Shown;
            TypedWords left = typed.HoldsAny(name) ? typed.Under(name) : typed;
            for (MapNode? up = left == typed ? null : node.Parent; up is not null && !left.IsEmpty; up = up.Parent)
            {
                left = left.Under(MapWords.NameOf(up).Shown);
            }
            return left.IsEmpty;
        }
    }

    /// <summary>A node chosen: ringed in the picture, its row chosen in the tree, and its edges listed.</summary>
    public void Choose(MapNode node, bool fromPicture)
    {
        Chosen = node;
        Picture.Chosen = node;
        GreyActions();
        if (!fromPicture)
        {
            Picture.Reveal(node);
        }
        if (rowOf.TryGetValue(node, out MapRow? row) && tree.SelectedItem != row)
        {
            tree.SelectedItem = row;
            tree.ScrollIntoView(row);
        }
        ShownWords.Set(heading, TextBlock.TextProperty, MapWords.Heading(MapWords.NameOf(node), MapWords.NodeKind(node.Kind)));
        (IReadOnlyList<MapEdge> leaving, IReadOnlyList<MapEdge> coming) = MapGraph.Crossing(node, shown);
        edgeList.ItemsSource = (IReadOnlyList<MapEdgeRow>)[.. leaving.Select(e => new MapEdgeRow(e, Out: true, node, e.Broken)).OrderBy(e => e.Edge.From != node).ThenBy(e => e.Other.Name, StringComparer.OrdinalIgnoreCase),
            .. coming.Select(e => new MapEdgeRow(e, Out: false, node, e.Broken)).OrderBy(e => e.Edge.To != node).ThenBy(e => e.Other.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The map's zoom keys, with the platform's command modifier, as every zoomed view takes them.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && ZoomBar.CommandFor(Picture, e) is { } zoom)
        {
            zoom();
            e.Handled = true;
        }
    }

    /// <summary>A node's row: its chevron, its name, and its kind with what it uses and what uses it.</summary>
    private Control Row()
    {
        RowExpander chevron = RowExpander.Of<MapRow>(row => Toggle(row.Node));
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock detail = ListRow.BesideText();
        SymbolBadge badge = SymbolBadge.Of();
        ShrinkingRow line = new() { Height = ListRow.Height, Children = { chevron, badge.Badge, name, detail } };
        return line.Showing<MapRow>(row =>
        {
            line.Margin = ListRow.Indent(row.Depth);
            chevron.Expands = row.Expands;
            chevron.IsOpen = row.IsExpanded;
            badge.Show(KindBadges.Of(row.Node.Kind));
            Words named = MapWords.NameOf(row.Node);
            ShownWords.Set(name, TextBlock.TextProperty, named);
            if (MapWords.DiagramTip(Diagram, row.Node) is { } tip)
            {
                ShownWords.Set(detail, TextBlock.TextProperty, Diagram!.MemberOf(row.Node) is { } member
                    ? MapWords.MemberTyped(Core.Words.Verbatim(member.Type ?? string.Empty), Core.Words.Verbatim(member.Access)) : MapWords.NotInCode);
                ShownWords.Set(line, ToolTip.TipProperty, tip);
                return;
            }
            (IReadOnlyList<MapEdge> uses, IReadOnlyList<MapEdge> used) = MapGraph.Crossing(row.Node, shown);
            ShownWords.Set(detail, TextBlock.TextProperty, MapWords.RowUses(uses.Count, used.Count));
            // Cut short where the pane is narrow, as a list's rows are, the whole row with its kind in words is its tip.
            ShownWords.Set(line, ToolTip.TipProperty, MapWords.RowTip(named, MapWords.RowDetail(MapWords.NodeKind(row.Node.Kind), uses.Count, used.Count)));
        });
    }

    private Control EdgeRow()
    {
        TextBlock words = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(Gaps.Normal, 0) };
        Border line = new() { Height = ListRow.Height, Child = words };
        return line.Showing<MapEdgeRow>(row =>
        {
            ShownWords.Set(words, TextBlock.TextProperty, row.Words);
            ShownWords.Set(line, ToolTip.TipProperty, row.Words);
        });
    }
}
