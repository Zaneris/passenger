using Passenger.Core;

namespace Passenger.App;

/// <summary>One entry of a menu: an action (titled as it is registered), a submenu, a separator, or a submenu the window
/// lists as it opens (View's Tool Windows, File's Recent Solutions), or such a list in its menu's own place (Window's open
/// solution windows).</summary>
public sealed record MenuEntry(string? Action, string? Title = null, IReadOnlyList<MenuEntry>? Items = null)
{
    public bool IsSeparator => Action is null && Items is null && Title is null;

    /// <summary>A submenu of what the window has as it opens, named by its title.</summary>
    public bool IsListed => Action is null && Items is null && Title is not null;

    /// <summary>A list whose items stand in its menu itself rather than in a submenu (the open solution windows at the
    /// Window menu's end, the kinds of file at Add's top).</summary>
    public bool Inline { get; init; }
}

/// <summary>The main menu: File, Edit, View, Navigate, Code, Refactor, Build, Run, Tests, Tools, Git, Window and Help,
/// each made of the actions that name a place in it (<see cref="IdeAction.Menus"/>), in their order, a separator
/// between each run of them. On macOS it is the menu bar (with Settings and Quit in the application menu, as there);
/// elsewhere a menu behind the toolbar's button.</summary>
public static class MainMenu
{
    public const string ToolWindows = "Tool Windows";
    public const string RecentSolutions = "Recent Solutions";

    /// <summary>The Run menu's Avalonia renderer debug overlays, each a toggle.</summary>
    public const string AvaloniaOverlays = "Avalonia Debug Overlays";

    /// <summary>The Window menu's list of the solution windows open.</summary>
    public const string OpenSolutionWindows = "Open Solution Windows";

    /// <summary>The top of the Explorer's Add, in Add itself: the common kinds of file made where its row is.</summary>
    public const string NewKinds = "New";

    /// <summary>The Explorer's Target Framework on a project's row: the frameworks of the project to choose from.</summary>
    public const string TargetFrameworks = "Target Framework";

    /// <summary>The menus, in their order.</summary>
    public static IReadOnlyList<string> Titles { get; } = ["File", "Edit", "View", "Navigate", "Code", Refactor, "Build", "Run", "Tests", "Tools", "Git", "Window", "Help"];

    /// <summary>The submenus the window lists as each opens.</summary>
    private static readonly string[] Listed = [ToolWindows, RecentSolutions, OpenSolutionWindows];

    /// <summary>The lists whose items stand in their menu's own place.</summary>
    private static readonly string[] Inlined = [OpenSolutionWindows];

    /// <summary>The submenus, each where its parent lists it.</summary>
    private static readonly MenuPlace[] Submenus =
    [
        new("View/" + ToolWindows, 0, 0),
        new("View/Active Editor", 5, 0),
        new("View/Appearance", 5, 1),
        new("File/" + RecentSolutions, 0, 3),
        new("File/Line Separators", 2, 1),
        new("File/Local History", 2, 3),
        new("Edit/Find", 3, 0),
        new("Navigate/Bookmarks", 4, 0),
        new("Run/" + AvaloniaOverlays, 3, 1),
        new("Tools/Database", 0, 7),
        new("Tools/Migrations", 0, 9),
        new("Code/Code Completion", 0, 0),
        new("Code/Folding", 3, 0),
        new("Code/Folding/Expand to Level", 0, 3),
        new("Code/Folding/Expand All to Level", 0, 4),
        new("Window/Layout Settings", 0, 0),
        new("Window/Editor Tabs", 1, 0),
        new("Window/" + OpenSolutionWindows, 5, 0),
    ];

    private static readonly MenuEntry Separator = new(null);

    /// <summary>The menu of the refactorings, which the editor's menu and Refactor This list too.</summary>
    public const string Refactor = "Refactor";

    /// <summary>The menus the actions make.</summary>
    public static IReadOnlyList<MenuEntry> Build(IEnumerable<IdeAction> actions)
    {
        List<(MenuPlace Place, string Id)> placed = Placed(actions);
        return [.. Titles.Select(title => Menu(title, placed))];
    }

    /// <summary>One of the menus the actions make, by its title.</summary>
    public static MenuEntry Of(IEnumerable<IdeAction> actions, string title) => Menu(title, Placed(actions));

    /// <summary>The actions a menu holds, its submenus' among them, in its order.</summary>
    private static IEnumerable<string> ActionsIn(MenuEntry menu) => menu.Action is { } id ? [id] : (menu.Items ?? []).SelectMany(ActionsIn);

    /// <summary>The actions of the menu titled <paramref name="title"/> that can run where they were asked for, in its order,
    /// but the one asking for them: what a menu's quick list (VCS Operations, Unit Test Operations) and Refactor This offer
    /// of it.</summary>
    public static IEnumerable<string> RunnableIn(ActionRegistry registry, string title, ActionContext context, [IdentifierOf(typeof(AppActions))] string asking) =>
        ActionsIn(Of(registry.All, title)).Where(id => id != asking && registry.WhyNot(id, context) is null);

    /// <summary>Each place in a menu two entries name, actions or submenus, with what names it: none where every entry has
    /// a place of its own, so a menu's order is its places' and never the order its actions were registered in.</summary>
    public static IReadOnlyList<(MenuPlace Place, IReadOnlyList<string> Named)> SharedPlaces(IEnumerable<IdeAction> actions) =>
        [.. Placed(actions).Concat(Submenus.Select(s => (Place: s with { Path = s.Path[..Math.Max(0, s.Path.LastIndexOf('/'))] }, Id: s.Path)))
            .GroupBy(p => (p.Place.Path, p.Place.Group, p.Place.Order))
            .Where(g => g.Count() > 1)
            .Select(g => (g.First().Place, (IReadOnlyList<string>)[.. g.Select(p => p.Id)]))];

    private static List<(MenuPlace Place, string Id)> Placed(IEnumerable<IdeAction> actions) => [.. actions.SelectMany(a => a.Menus.Select(place => (place, a.Id)))];

    private static MenuEntry Menu(string path, List<(MenuPlace Place, string Id)> placed)
    {
        IEnumerable<(int Group, int Order, MenuEntry Entry)> actions = placed.Where(p => p.Place.Path == path)
            .Select(p => (p.Place.Group, p.Place.Order, new MenuEntry(p.Id)));
        IEnumerable<(int Group, int Order, MenuEntry Entry)> submenus = Submenus.Where(s => s.Path[..Math.Max(0, s.Path.LastIndexOf('/'))] == path)
            .Select(s => (s.Group, s.Order, Listed.Contains(Name(s.Path)) ? new MenuEntry(null, Name(s.Path)) { Inline = Inlined.Contains(Name(s.Path)) } : Menu(s.Path, placed)));
        List<MenuEntry> items = [];
        int? group = null;
        foreach ((int Group, int Order, MenuEntry Entry) item in actions.Concat(submenus).OrderBy(i => i.Group).ThenBy(i => i.Order))
        {
            // A list in its menu's place brings its own separator, there only while it lists something.
            if (group is { } before && before != item.Group && !item.Entry.Inline)
            {
                items.Add(Separator);
            }
            items.Add(item.Entry);
            group = item.Group;
        }
        return new MenuEntry(null, Name(path), items);
    }

    private static string Name(string path) => path[(path.LastIndexOf('/') + 1)..];

    /// <summary>An item of the main menu as a message sends a person to it, by its menu's path as the actions' places name
    /// it ("View/Active Editor") and its own title, without the "…" that says it asks more: View | Active Editor | Reset
    /// Font Size, Run | Edit Configurations.</summary>
    public static Words PlaceOf(string path, Words item) =>
        PlacePath.Of(TitleOf(path.Split('/')[0]), [.. path.Split('/').Skip(1).Select(TitleOf), item.TrimmedEnd('…')]);

    /// <summary>A menu's or submenu's name, as <see cref="MenuEntry.Title"/> and the actions' places name it, in the words
    /// the person reads (MenuTitles).</summary>
    public static Words TitleOf(string name) => name switch
    {
        "File" => MenuTitles.File,
        "Edit" => MenuTitles.Edit,
        "View" => MenuTitles.View,
        "Navigate" => MenuTitles.Navigate,
        "Code" => MenuTitles.Code,
        "Refactor" => MenuTitles.Refactor,
        "Build" => MenuTitles.Build,
        "Run" => MenuTitles.Run,
        "Tests" => MenuTitles.Tests,
        "Tools" => MenuTitles.Tools,
        "Git" => MenuTitles.Git,
        "Window" => MenuTitles.Window,
        "Help" => MenuTitles.Help,
        "Tool Windows" => MenuTitles.ToolWindows,
        "Active Editor" => MenuTitles.ActiveEditor,
        "Appearance" => MenuTitles.Appearance,
        "Recent Solutions" => MenuTitles.RecentSolutions,
        "Line Separators" => MenuTitles.LineSeparators,
        "Local History" => MenuTitles.LocalHistory,
        "Find" => MenuTitles.Find,
        "Bookmarks" => MenuTitles.Bookmarks,
        "Avalonia Debug Overlays" => MenuTitles.AvaloniaDebugOverlays,
        "Migrations" => MenuTitles.Migrations,
        "Database" => MenuTitles.Database,
        "Code Completion" => MenuTitles.CodeCompletion,
        "Folding" => MenuTitles.Folding,
        "Expand to Level" => MenuTitles.ExpandToLevel,
        "Expand All to Level" => MenuTitles.ExpandAllToLevel,
        "Layout Settings" => MenuTitles.LayoutSettings,
        "Editor Tabs" => MenuTitles.EditorTabs,
        "Open Solution Windows" => MenuTitles.OpenSolutionWindows,
        "Go To" => MenuTitles.GoTo,
        "Add" => MenuTitles.Add,
        "Open In" => MenuTitles.OpenIn,
        TargetFrameworks => ActionTitles.TargetFramework,
        _ => throw new System.Diagnostics.UnreachableException($"The menu {name} has no words"),
    };
}
