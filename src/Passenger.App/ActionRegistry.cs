using Avalonia.Controls;
using Avalonia.Input;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A window's actions, each added once by the feature it belongs to, and the keymap that binds them: what every
/// list of actions reads (Find Action, the menus, Settings' keymap, an agent's ide_actions) and what every way of running
/// one goes through (its keys, a menu item, Find Action, ide_action). An action whose work is under way starts nothing
/// more, however it is asked for, and says what is under way.</summary>
public sealed class ActionRegistry(Func<ActionContext> context, Func<Keymap> keymap, ActionWork work)
{
    private readonly Dictionary<string, IdeAction> byId = new(StringComparer.Ordinal);
    private IReadOnlyList<IdeAction>? sorted;

    /// <summary>The language <see cref="sorted"/> was put in order in, as its titles say.</summary>
    private UiLanguage? sortedIn;

    /// <summary>Each action as Find Action matches it, in <see cref="All"/>'s order: its names and group said once in the
    /// language in force and folded (<see cref="WordsMatch"/>), as <see cref="All"/> is sorted, never again at each key.</summary>
    private Searched[] searched = [];

    /// <summary>An action's names (its title as the person reads it and in English, then its other names), the names of
    /// what it shows in both, and its group in both, folded as Find Action matches them, the title as the person reads it
    /// first.</summary>
    private sealed record Searched(IdeAction Action, string[] Names, string[] Shows, string Group, string GroupEnglish, int TitleLength)
    {
        public static Searched Of(IdeAction action)
        {
            string title = action.Title.Shown;
            return new(action, [WordsMatch.Folded(title), WordsMatch.Folded(action.Title.English), .. action.Words.Select(WordsMatch.Folded)],
                [.. action.Shows.SelectMany(shown => (string[])[WordsMatch.Folded(shown.Shown), WordsMatch.Folded(shown.English)])],
                WordsMatch.Folded(action.Group.Shown), WordsMatch.Folded(action.Group.English), title.Length);
        }
    }

    /// <summary>Why an action can't run now whatever it says itself, asked first; null for nothing against it.</summary>
    public Func<IdeAction, Words?> Refuses { get; set; } = _ => null;

    private IdeAction Refusable(IdeAction action) => action with { WhyNot = context => Refuses(action) ?? action.WhyNot(context) };

    /// <summary>Adds an action; an id added twice is a mistake in the code, never a choice between two.</summary>
    [VerbatimWords("a call made wrongly, which only a bug reaches and a bug report reads")]
    public void Add(IdeAction action)
    {
        if (!byId.TryAdd(action.Id, Refusable(action)))
        {
            throw new InvalidOperationException($"The action {action.Id} is added twice");
        }
        sorted = null;
    }

    /// <summary>An action added already, put in place of by what <paramref name="over"/> makes of it: one acting first on
    /// what a tool window chose, else as it did (a class diagram's type or member, then the editor's refactoring).</summary>
    public void Over(string id, Func<IdeAction, IdeAction> over)
    {
        byId[id] = Refusable(over(byId[id]));
        sorted = null;
    }

    /// <summary>The action of an id, or of an id it had before (<see cref="AppActions.Formerly"/>).</summary>
    public IdeAction? this[string id] => byId.GetValueOrDefault(AppActions.Now(id));

    /// <summary>What the window's actions are doing that takes a while.</summary>
    public ActionWork Work => work;

    /// <summary>An action about to run, however it was asked for, with where it runs: Local History names what a
    /// refactoring writes by it, and Find Usages' results take the keys only where they still are.</summary>
    public event EventHandler<(IdeAction Action, ActionContext Context)>? Running;

    /// <summary>Every action, in the order Find Action lists them before anything is typed: by group, then title, as the
    /// language in force says and orders them (<see cref="Collation"/>).</summary>
    public IReadOnlyList<IdeAction> All
    {
        get
        {
            if (sorted is null || sortedIn != UiLanguage.InForce)
            {
                sortedIn = UiLanguage.InForce;
                StringComparer order = Collation.Shown;
                sorted = InMenuOrder([.. byId.Values.OrderBy(a => a.Group.Shown, order).ThenBy(a => a.Title.Shown, order)]);
                searched = [.. sorted.Select(Searched.Of)];
            }
            return sorted;
        }
    }

    /// <summary>Actions as listed, but those that keep their menu's order (<see cref="IdeAction.KeepsMenuOrder"/>) put in
    /// it, each run of a menu's in the places its actions took.</summary>
    private static IdeAction[] InMenuOrder(IdeAction[] listed)
    {
        IEnumerable<IGrouping<(string Path, int Group), int>> runs = Enumerable.Range(0, listed.Length)
            .Where(at => listed[at] is { KeepsMenuOrder: true, Menus.Count: > 0 })
            .GroupBy(at => (listed[at].Menus[0].Path, listed[at].Menus[0].Group));
        foreach (IGrouping<(string Path, int Group), int> run in runs)
        {
            int[] places = [.. run];
            IdeAction[] ordered = [.. places.Select(at => listed[at]).OrderBy(a => a.Menus[0].Order)];
            for (int i = 0; i < places.Length; i++)
            {
                listed[places[i]] = ordered[i];
            }
        }
        return listed;
    }

    /// <summary>The window's keymap, the person's shortcuts over the platform's.</summary>
    public Keymap Keymap => keymap();

    /// <summary>Where an action asked for now runs: what the window shows and what has its keys.</summary>
    public ActionContext Context() => context();

    /// <summary>An action's first shortcut as menus and tips show it ("⌘K, W"), or null with none.</summary>
    public Words? Shortcut(string id) => KeyWords.Of(Keymap, KeysOf(id));

    /// <summary>An action's first shortcut and its first mouse shortcut beside it, as Find Action and the menus show them
    /// ("F12, ⌘Click"), or null with neither.</summary>
    public Words? ShortcutsShown(string id) => Joined(Shortcut(id), Keymap.MouseShortcutsFor(KeysOf(id)) is { Count: > 0 } mouse ? KeyWords.Of(mouse[0]) : null);

    private static Words? Joined(Words? keys, Words? mouse) => keys is null ? mouse : mouse is null ? keys : Words.Joined(", ", keys, mouse);

    /// <summary>An action's one-keystroke shortcut as a menu shows it; none for a chord, which a menu cannot show.</summary>
    public KeyGesture? Gesture(string id) => GestureOf(Keymap, KeysOf(id));

    private static KeyGesture? GestureOf(Keymap keymap, string action) =>
        keymap.ShortcutsFor(action).FirstOrDefault(s => s.Second is null) is { } shortcut ? new KeyGesture(shortcut.First.Key, shortcut.First.Modifiers) : null;

    /// <summary>An action's one-keystroke shortcut as macOS's menu bar takes it, a key equivalent: none on the keypad, since
    /// Avalonia gives the bar a keypad key as its character alone, which the main keys' / or - would press too.</summary>
    public KeyGesture? MenuBarGesture(string id) =>
        Keymap.ShortcutsFor(KeysOf(id)).FirstOrDefault(s => s.Second is null && !s.First.IsOnKeypad) is { } shortcut
            ? new KeyGesture(shortcut.First.Key, shortcut.First.Modifiers) : null;

    /// <summary>An action's shortcut in a menu item's column of keys, whoever builds the menu: its one keystroke as the
    /// item's gesture, a chord as its text. The gesture is shown, not bound: the window's keymap runs the keys.</summary>
    public void ShowKeys(MenuItem item, string id) => ShowKeys(item, Keymap, KeysOf(id));

    /// <summary>As <see cref="ShowKeys(MenuItem, string)"/>, the keys <paramref name="keymap"/> gives <paramref name="action"/>,
    /// for a menu made away from a window's registry (a list's, a diff's Settings).</summary>
    public static void ShowKeys(MenuItem item, Keymap keymap, string action)
    {
        item.InputGesture = GestureOf(keymap, action);
        Words? keys = item.InputGesture is { } gesture ? KeyWords.Of(gesture.Key, gesture.KeyModifiers)
            : keymap.ShortcutsFor(action).FirstOrDefault() is { Second: not null } chord ? KeyWords.Of(chord) : null;
        Words? mouse = keymap.MouseShortcutsFor(action) is { Count: > 0 } gestures ? KeyWords.Of(gestures[0]) : null;
        if ((item.InputGesture is null && keys is not null) || mouse is not null)
        {
            ShowText(item, Joined(keys, mouse)!);
        }
    }

    /// <summary>The action whose keys run this one: another's where it shares them (<see cref="IdeAction.KeysOf"/>), else its own.</summary>
    private string KeysOf(string id) => byId.GetValueOrDefault(id)?.KeysOf?.Invoke() ?? id;

    /// <summary>A chord or a mouse shortcut in an item's shortcut column ("⌘E, C", "F12, ⌘Click"): a KeyGesture holds one
    /// keystroke, so the text Fluent's item draws its gesture with is given them. macOS's menu bar gets neither, since a
    /// key equivalent there would take the chord's first key before the window could wait for its second, and holds no
    /// gesture of the mouse.</summary>
    private static void ShowText(MenuItem item, Words shown) => item.TemplateApplied += (_, e) =>
    {
        if (e.NameScope.Find<TextBlock>("PART_InputGestureText") is { } keys)
        {
            ShownWords.Set(keys, TextBlock.TextProperty, shown);
        }
    };

    /// <summary>The actions whose title, group, id or other names have every word typed, those whose title or other name
    /// starts with the query first: the title as the person reads it and in English, so an action is found by either, each
    /// matched ignoring case and accents (<see cref="WordsMatch"/>).</summary>
    public IReadOnlyList<IdeAction> Find(string query)
    {
        string[] words = WordsMatch.Folded(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return All;
        }
        string typed = string.Join(' ', words);
        _ = All;
        // What an action is named ranks before what it shows (a tool window's tabs), which ranks before its group's words.
        return InMenuOrder([.. searched
            .Where(a => words.All(w => a.Names.Any(n => WordsMatch.Holds(n, w)) || a.Shows.Any(n => WordsMatch.Holds(n, w))
                || WordsMatch.Holds(a.Group, w) || WordsMatch.Holds(a.GroupEnglish, w) || a.Action.Id.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(a => a.Names.Any(n => WordsMatch.Begins(n, typed)) ? 0 : a.Names.Any(n => words.All(w => WordsMatch.Holds(n, w))) ? 1
                : a.Shows.Any(n => WordsMatch.Begins(n, typed)) ? 2 : a.Shows.Any(n => words.All(w => WordsMatch.Holds(n, w))) ? 3 : 4)
            .ThenBy(a => a.TitleLength)
            .Select(a => a.Action)]);
    }

    /// <summary>Null when the action can run in this context, else why not: no action has the id, its work is under way
    /// already and takes no second asking (<see cref="Working.TakesAgain"/>), or what it needs is not there.</summary>
    public Words? WhyNot(string id, ActionContext context) =>
        !byId.TryGetValue(AppActions.Now(id), out IdeAction? action) ? Refusals.NoActionCalled(id)
        : work.Of(action.WorkId) is { } under && (under.Id != action.Id || under.TakesAgain?.Invoke() != true) ? ActionWork.Busy(under)
        : action.WhyNot(context);

    /// <summary>Runs an action where it is asked for now; null once it has run, else why it could not.</summary>
    public Words? Run(string id) => Run(id, Context());

    /// <summary>Runs an action an agent asks for (ide_action) where it is asked for now, without the person's keys or a
    /// window brought forward (<see cref="ActionContext.ByAgent"/>), and refused where it would open a popup or dialog
    /// (<see cref="AgentAsks.Act"/>); null once it has run, else why it could not.</summary>
    public Words? RunForAgent(string id) => Run(id, Context().ForAgent());

    /// <summary>Runs an action in a context made before something else took the keys (a menu, a popup); null once it has
    /// run, else why it could not.</summary>
    public Words? Run(string id, ActionContext context)
    {
        if (WhyNot(id, context) is { } why)
        {
            return why;
        }
        IdeAction action = byId[AppActions.Now(id)];
        Running?.Invoke(this, (action, context));
        string? within = work.Asked;
        work.Asked = action.Id;
        try
        {
            if (context.ByAgent)
            {
                return AgentAsks.Act(() => action.Run(context));
            }
            action.Run(context);
            return null;
        }
        finally
        {
            work.Asked = within;
        }
    }
}
