using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using Passenger.App.LiveTree;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.ToolWindows;

/// <summary>Which of Problems' tabs: the current file's, the solution's (with solution-wide analysis on), the projects'
/// load problems (Toolset, Environment), the last build's, the bindings that failed in the Avalonia apps run and debugged
/// last, and the rest below.</summary>
public enum ProblemsTab
{
    File,
    Solution,
    Toolset,
    Build,
    Bindings,

    /// <summary>The edits the last Hot Reload could not apply, or warned of, each at its line.</summary>
    HotReload,

    /// <summary>The container engine's problems (no CLI, not running, Windows containers, no Compose v2), then what it
    /// finds in the open Dockerfiles and compose files, by file.</summary>
    Containers,

    /// <summary>The errors and warnings the Godot game launched last raised as it ran, by file.</summary>
    Godot,

    /// <summary>The breakpoints the programs debugged will not stop at, each at its line with why and how to put it right.</summary>
    Breakpoints,

    /// <summary>The places the rule Run Inspection by Name ran last reports, by file, under what it ran.</summary>
    Inspection,

    /// <summary>What a look at upgrading the solution from .NET Framework left for a person, by project and file.</summary>
    Upgrade,

    /// <summary>What won't work once an app is published with native AOT, by project and file, as last built.</summary>
    Aot,
}

/// <summary>A row of Problems: a group (a project or a file, with its count, open or closed) or a problem, at its depth. A
/// problem of the current file moves with its text as it is typed, and its row with it, redrawing only where it is. What
/// it says is kept as Words, said in the language in force where it is read.</summary>
public sealed class ProblemRow(int depth, Words said, Words? detail, Problem? problem, ProblemGroup? group = null, int count = 0, bool open = true)
    : Observable, ITreeRow
{
    private bool opened = open;

    public int Depth { get; } = depth;

    /// <summary>The group the row heads, whose rows it opens and closes; null for a problem's row or one of words alone.</summary>
    public ProblemGroup? Group { get; } = group;

    /// <summary>The file its problem is in, or whose problems it groups; null for one of no file, and a project's group.</summary>
    public string? File => Problem?.Path ?? (Group is { File: true, Key.Length: > 0 } ? Group.Key : null);

    /// <summary>How many problems a group's row counts, open or closed.</summary>
    internal int Count { get; private set; } = count;

    public bool Expands => Group is not null;

    public bool IsExpanded => Group is not null && opened;

    /// <summary>What the row says: a problem's message, a group's name, what a run came to.</summary>
    public Words Said { get; private set; } = said;

    /// <summary>Says a file's name anew, as another of its name comes beside it.</summary>
    internal void Rename(Words named)
    {
        if (Said != named)
        {
            Said = named;
            Raise(nameof(Label));
        }
    }

    /// <summary>What the row says in the language in force.</summary>
    public string Label => Said.Shown;

    /// <summary>What it says after: a group's count, a problem's place.</summary>
    public Words? DetailSaid { get; private set; } = detail;

    /// <summary>What it says after, in the language in force.</summary>
    public string? Detail => DetailSaid?.Shown;

    public Problem? Problem { get; private set; } = problem;

    /// <summary>Takes the place an edit moved its problem to.</summary>
    internal void MoveTo(Problem moved)
    {
        bool elsewhere = Problem?.Position != moved.Position;
        Problem = moved;
        if (elsewhere)
        {
            DetailSaid = Words.Verbatim(moved.Where);
            Raise(nameof(Detail));
        }
    }

    /// <summary>Whether a row made again is this one: the same problem, or the same group, at the same depth, whatever its
    /// detail says now and whether it is open.</summary>
    internal bool IsSame(ProblemRow made) => Depth == made.Depth && Said == made.Said && Problem == made.Problem && Group == made.Group;

    /// <summary>Takes what the row made again says after it (a group's count) and whether it is open, as this row stays
    /// listed in its place.</summary>
    internal void Retell(ProblemRow made)
    {
        Recounted(made.Count, made.DetailSaid);
        if (opened != made.opened)
        {
            opened = made.opened;
            Raise(nameof(IsExpanded));
        }
    }

    /// <summary>Takes a group's count, and the detail that says it.</summary>
    internal void Recounted(int count, Words? detail)
    {
        Count = count;
        if (DetailSaid != detail)
        {
            DetailSaid = detail;
            Raise(nameof(Detail));
        }
    }
}

/// <summary>A group Problems lists its rows under: a project's (the problems of no project's among them), or a file's, by
/// its path; a group of each tab opens and closes apart.</summary>
public sealed record ProblemGroup(bool File, string Key);

/// <summary>What the Problems window lists, kept whether or not its view is built: the current file's problems as they
/// are typed, the whole solution's with solution-wide analysis on (by project, then file), the warnings and errors the
/// projects loaded with (Toolset, Environment, by project), the last build's apart from them, the bindings that failed in
/// a running Avalonia app (by XAML file, each once with its control, property, path and count), Hot Reload's edits, the
/// container engine's problems and the breakpoints the programs debugged will not stop at, each a tab with its count, the
/// shown tab's rows and the one chosen. Builds, servers, bindings, containers and the debugger write here;
/// <see cref="ProblemsView"/> shows it once the window is first shown.</summary>
public sealed class ProblemsModel
{
    private readonly ProblemRows rows = [];
    private IReadOnlyList<Problem> file = [];

    /// <summary>The solution's problems by file, each file's in order; null with solution-wide analysis off.</summary>
    private Dictionary<string, Problem[]>? solution;

    /// <summary>The solution's problems in order, made when first asked for after a change.</summary>
    private IReadOnlyList<Problem>? solutionOrdered;
    private int solutionCount;
    private int solutionErrors;

    /// <summary>How many of the solution's problems the filter shows.</summary>
    private int solutionShown;
    private IReadOnlyList<Problem> toolset = [];
    private IReadOnlyList<BindingProblem> bindings = [];
    private IReadOnlyList<(Words Said, Words Why)> bindingsUntold = [];
    private IReadOnlyList<Problem>? hotReload;
    private Words hotReloadSaid = Words.Verbatim(string.Empty);
    private IReadOnlyList<Problem> containers = [];
    private IReadOnlyList<Problem> containerFiles = [];

    /// <summary>The places the rule run by name last reports, and what that run came to; null before one.</summary>
    private IReadOnlyList<Problem>? inspection;
    private IReadOnlyList<Problem> upgrade = [];

    /// <summary>What native AOT can't do in the apps looked through; null before one was.</summary>
    private IReadOnlyList<Problem>? aot;
    private Words inspectionSaid = Words.Verbatim(string.Empty);

    /// <summary>What the Godot game launched last has raised, those not yet shown among them (<see cref="RaiseGodot"/>).</summary>
    private readonly List<Problem> godotRaised = [];

    /// <summary>How many of them the Godot tab's rows were made with.</summary>
    private int godotListed;

    /// <summary>Whether a Godot game was launched, whose tab is there from then on.</summary>
    private bool godotBegan;
    private Debounce? godotShowing;

    /// <summary>How long a game's errors wait to be shown together: one that errs every frame would otherwise copy and order
    /// every error before it on each.</summary>
    private static readonly TimeSpan GodotTogether = TimeSpan.FromMilliseconds(200);

    /// <summary>The breakpoints the programs debugged will not stop at.</summary>
    private IReadOnlyList<Problem> breakpoints = [];
    private string? fileName;
    private ProblemRow? chosen;

    /// <summary>Why nothing checked the File tab's file, and nothing loaded the projects Toolset would list (<see
    /// cref="ShowUnchecked"/>); null where each was.</summary>
    private Words? fileUnchecked;
    private Words? toolsetUnchecked;

    /// <summary>The tab the rows were made for, whose rows a refresh keeps where it makes them again alike.</summary>
    private ProblemsTab? rowsOf;

    /// <summary>The groups closed, by the tab they were closed in: closed through every refresh while the window lasts.</summary>
    private readonly HashSet<(ProblemsTab Tab, ProblemGroup Group)> closed = [];

    public ProblemsModel() => Refresh();

    /// <summary>A problem's fixes asked for (Alt+Enter on it): the editor goes there and offers them.</summary>
    public event EventHandler<Problem>? FixRequested;

    /// <summary>A problem chosen to go to.</summary>
    public event EventHandler<Problem>? Chosen;

    /// <summary>A problem's link clicked: the advisory or page its message names, for the browser.</summary>
    public event EventHandler<Uri>? LinkClicked;

    /// <summary>The tabs' titles, which shows, or the empty list's words changed.</summary>
    internal event EventHandler? TabsChanged;

    /// <summary>Another row chosen (none when null), or the one chosen to be scrolled to (true).</summary>
    internal event EventHandler<bool>? ChosenRowChanged;

    /// <summary>The last build's problems.</summary>
    public ObservableCollection<Problem> Problems { get; } = [];

    /// <summary>The current file's problems.</summary>
    public IReadOnlyList<Problem> FileProblems => file;

    /// <summary>The solution's problems, or null with solution-wide analysis off.</summary>
    public IReadOnlyList<Problem>? SolutionProblems => solution is null ? null : solutionOrdered ??= Ordered(solution.Values.SelectMany(p => p));

    /// <summary>Whether the solution's problems are listed: solution-wide analysis is on.</summary>
    public bool ListsSolution => solution is not null;

    /// <summary>How many of the solution's problems are errors.</summary>
    public int SolutionErrors => solutionErrors;

    /// <summary>How many problems the Solution tab lists, as its title counts them.</summary>
    public int SolutionCount => solutionCount;

    /// <summary>The warnings and errors the projects loaded with.</summary>
    public IReadOnlyList<Problem> ToolsetProblems => toolset;

    /// <summary>The bindings that failed in the apps run and debugged last, each once.</summary>
    public IReadOnlyList<BindingProblem> BindingProblems => bindings;

    /// <summary>The edits the last Hot Reload could not apply or warned of; null before one in this window.</summary>
    public IReadOnlyList<Problem>? HotReloadProblems => hotReload;

    /// <summary>The rows of the tab shown.</summary>
    public IReadOnlyList<ProblemRow> Rows => rows;

    /// <summary>The rows of the tab shown, for the view's list.</summary>
    internal ObservableCollection<ProblemRow> ShownRows => rows;

    /// <summary>What the list says when the tab shown has no rows.</summary>
    internal Words EmptyText { get; private set; } = Words.Verbatim(string.Empty);

    /// <summary>The row chosen, if one is: the view's list follows it and it follows the list.</summary>
    internal ProblemRow? ChosenRow
    {
        get => chosen;
        set
        {
            if (chosen != value)
            {
                chosen = value;
                ChosenRowChanged?.Invoke(this, false);
            }
        }
    }

    /// <summary>The problem row chosen, if one is.</summary>
    public Problem? Selected => chosen?.Problem;

    /// <summary>What every tab shows of its problems: the severities left on and the text they hold; its rows, the counts
    /// on the tabs and the empty list's words follow it.</summary>
    public ProblemFilter Filter
    {
        get;
        set
        {
            if (value == field)
            {
                return;
            }
            field = value;
            FollowFilter();
            solutionShown = CountShown(solution?.Values.SelectMany(p => p) ?? [], solutionCount);
            Refresh();
        }
    } = ProblemFilter.Default;

    /// <summary>The groups closed as the filter's text was first set, closed again (and only they) once it is cleared.</summary>
    private HashSet<(ProblemsTab Tab, ProblemGroup Group)>? closedBefore;

    /// <summary>The filter's text opens the closed groups of every tab that hold a problem it matches, as the Explorer's
    /// filter opens the folders holding its matches, and once cleared closes again those closed before it was set.</summary>
    private void FollowFilter()
    {
        if (Filter.Text.Length == 0)
        {
            if (closedBefore is { } before)
            {
                closed.Clear();
                closed.UnionWith(before);
                closedBefore = null;
            }
            return;
        }
        closedBefore ??= [.. closed];
        if (closed.Count == 0)
        {
            return;
        }
        foreach (ProblemsTab tab in Enum.GetValues<ProblemsTab>())
        {
            foreach (Problem problem in ProblemsOf(tab).Where(Filter.Passes))
            {
                foreach (ProblemGroup group in GroupsOf(tab, problem))
                {
                    closed.Remove((tab, group));
                }
            }
        }
    }

    /// <summary>How many of these problems the filter shows, of <paramref name="all"/> of them.</summary>
    private int CountShown(IEnumerable<Problem> problems, int all) => Filter.IsNone ? all : problems.Count(Filter.Passes);

    /// <summary>The problems the filter shows, in their order.</summary>
    private Problem[] Passing(Problem[] problems) => Filter.IsNone ? problems : Array.FindAll(problems, Filter.Passes);

    /// <summary>A tab's problems, every one, as their lists keep them.</summary>
    private IEnumerable<Problem> ProblemsOf(ProblemsTab tab) => tab switch
    {
        ProblemsTab.File => file,
        ProblemsTab.Solution => solution?.Values.SelectMany(p => p) ?? [],
        ProblemsTab.Toolset => toolset,
        ProblemsTab.Bindings => bindings.Select(b => b.Problem),
        ProblemsTab.HotReload => hotReload ?? [],
        ProblemsTab.Containers => containers.Concat(containerFiles),
        ProblemsTab.Godot => godotRaised,
        ProblemsTab.Breakpoints => breakpoints,
        ProblemsTab.Inspection => inspection ?? [],
        ProblemsTab.Upgrade => upgrade,
        ProblemsTab.Aot => aot ?? [],
        _ => Problems,
    };

    /// <summary>How many of the shown tab's problems of each severity hold the filter's text, as its severities' toggles
    /// count them.</summary>
    internal (int Errors, int Warnings, int Messages) SeverityCounts()
    {
        int errors = 0;
        int warnings = 0;
        int messages = 0;
        foreach (Problem problem in ProblemsOf(Shown))
        {
            if (!Filter.Holds(problem))
            {
                continue;
            }
            switch (problem.Severity)
            {
                case ProblemSeverity.Error:
                    errors++;
                    break;
                case ProblemSeverity.Warning:
                    warnings++;
                    break;
                default:
                    messages++;
                    break;
            }
        }
        return (errors, warnings, messages);
    }

    /// <summary>What the last Hot Reload came to (its words, and its edits by file at their lines), in the Hot Reload tab,
    /// shown when it has problems.</summary>
    public void ShowHotReload(Words said, IReadOnlyList<Problem> problems)
    {
        hotReload = Ordered(problems);
        hotReloadSaid = said;
        if (problems.Count > 0)
        {
            Shown = ProblemsTab.HotReload;
            return;
        }
        Refresh();
    }

    /// <summary>A tab's title, without its count.</summary>
    public static Words TitleOf(ProblemsTab tab) => tab switch
    {
        ProblemsTab.File => ToolWindowWords.FileTab,
        ProblemsTab.Solution => ToolWindowWords.SolutionTab,
        ProblemsTab.Toolset => ToolWindowWords.ToolsetTab,
        ProblemsTab.Bindings => ToolWindowWords.BindingsTab,
        ProblemsTab.HotReload => ToolWindowWords.HotReloadTab,
        ProblemsTab.Containers => ToolWindowWords.ContainersTab,
        ProblemsTab.Godot => ToolWindowWords.GodotTab,
        ProblemsTab.Breakpoints => ToolWindowWords.BreakpointsTab,
        ProblemsTab.Inspection => ToolWindowWords.InspectionTab,
        ProblemsTab.Upgrade => ToolWindowWords.UpgradeTab,
        ProblemsTab.Aot => ToolWindowWords.AotTab,
        _ => ToolWindowWords.BuildTab,
    };

    /// <summary>A tab's title with its count, as its button says it.</summary>
    internal Words TitleWithCount(ProblemsTab tab)
    {
        (Words title, int count) = tab switch
        {
            ProblemsTab.File => (fileName is null ? TitleOf(ProblemsTab.File) : ToolWindowWords.FileTabOf(fileName), file.Count),
            ProblemsTab.Solution => (TitleOf(tab), solutionCount),
            ProblemsTab.Toolset => (TitleOf(tab), toolset.Count),
            ProblemsTab.Bindings => (TitleOf(tab), bindings.Count),
            ProblemsTab.HotReload => (TitleOf(tab), hotReload?.Count ?? 0),
            ProblemsTab.Containers => (TitleOf(tab), containers.Count + containerFiles.Count),
            ProblemsTab.Godot => (TitleOf(tab), godotRaised.Count),
            ProblemsTab.Breakpoints => (TitleOf(tab), breakpoints.Count),
            ProblemsTab.Inspection => (TitleOf(tab), inspection?.Count ?? 0),
            ProblemsTab.Upgrade => (TitleOf(tab), upgrade.Count),
            ProblemsTab.Aot => (TitleOf(tab), aot?.Count ?? 0),
            _ => (TitleOf(tab), Problems.Count),
        };
        // A filter counts what it shows.
        count = tab == ProblemsTab.Solution ? solutionShown : CountShown(ProblemsOf(tab), count);
        return count == 0 ? title : ToolWindowWords.TabCounted(title, count);
    }

    /// <summary>Whether a tab's button shows: the Solution tab with solution-wide analysis on, Hot Reload's after one, the
    /// Containers tab while it has problems or is shown, Godot's once a Godot game was launched, Inspection's once a rule ran,
    /// Upgrade's while it has something left to see to, Native AOT's once an app for it was looked through.</summary>
    internal bool HasTab(ProblemsTab tab) => tab switch
    {
        ProblemsTab.Solution => solution is not null,
        ProblemsTab.HotReload => hotReload is not null,
        ProblemsTab.Containers => containers.Count + containerFiles.Count > 0 || Shown == ProblemsTab.Containers,
        ProblemsTab.Godot => godotBegan,
        ProblemsTab.Breakpoints => breakpoints.Count > 0 || Shown == ProblemsTab.Breakpoints,
        ProblemsTab.Inspection => inspection is not null,
        ProblemsTab.Upgrade => upgrade.Count > 0 || Shown == ProblemsTab.Upgrade,
        ProblemsTab.Aot => aot is not null || Shown == ProblemsTab.Aot,
        _ => true,
    };

    /// <summary>Why a problem of the tab shown has no fixes to offer, null where it has: none in Toolset, and a failed
    /// binding's are the nearest members of its source's type, when it has any.</summary>
    internal Words? WhyNotFix(Problem problem) =>
        problem.Path is null ? Refusals.ProblemNamesNoFile
        : Shown == ProblemsTab.Toolset && !problem.Fixable ? Refusals.ToolsetUnfixed
        : Shown == ProblemsTab.Upgrade ? Refusals.UpgradeUnfixed
        : Shown == ProblemsTab.Bindings && !bindings.Any(b => b.Problem == problem && b.Failure.Nearest.Count > 0) ? Refusals.BindingUnfixed
        : null;

    /// <summary>A problem gone to, as a double-click, Enter or Go to does.</summary>
    internal void GoTo(Problem problem) => Chosen?.Invoke(this, problem);

    /// <summary>A problem's fixes asked for, from its row's menu.</summary>
    internal void Fix(Problem problem) => FixRequested?.Invoke(this, problem);

    /// <summary>A problem's link opened, from its row.</summary>
    internal void Open(Uri link) => LinkClicked?.Invoke(this, link);

    /// <summary>A tab shown, the first of its problems <paramref name="which"/> picks chosen and scrolled to, as the status
    /// bar's link to it goes there; a filter that hides it is taken away.</summary>
    public void Reveal(ProblemsTab tab, Func<Problem, bool>? which = null)
    {
        Shown = tab;
        if (which is not null && !rows.Any(r => r.Problem is { } shown && which(shown)) && ProblemsOf(tab).Any(p => which(p)))
        {
            Filter = ProblemFilter.Default with { Messages = Filter.Messages || ProblemsOf(tab).Any(p => which(p) && p.Severity == ProblemSeverity.Message) };
        }
        if (which is not null && ProblemsOf(tab).FirstOrDefault(p => which(p) && Filter.Passes(p)) is { } wanted)
        {
            OpenTo(wanted);
        }
        if (which is not null && rows.FirstOrDefault(r => r.Problem is { } problem && which(problem)) is { } row)
        {
            chosen = row;
            ChosenRowChanged?.Invoke(this, true);
        }
    }

    /// <summary>The solution's errors the filter shows, in the Solution tab's order: by project, file, line and column.</summary>
    public IReadOnlyList<Problem> SolutionErrorsListed
    {
        get
        {
            Problem[] errors = [.. (SolutionProblems ?? []).Where(p => p.Severity == ProblemSeverity.Error && Filter.Passes(p))];
            Array.Sort(errors, ErrorOrder);
            return errors;
        }
    }

    /// <summary>The solution's error after a place (before it, going back), as the Solution tab lists them, wrapping at
    /// either end: from a file listing none, the first (or the last); null where none is listed.</summary>
    public Problem? SolutionErrorFrom(string? path, TextPosition at, bool forward)
    {
        IReadOnlyList<Problem> errors = SolutionErrorsListed;
        if (errors.Count == 0)
        {
            return null;
        }
        if (path is null || errors.FirstOrDefault(e => PathNames.Same(e.Path ?? string.Empty, path)) is not { } there)
        {
            return forward ? errors[0] : errors[^1];
        }
        Problem here = there with { Position = at };
        return forward ? errors.FirstOrDefault(e => ErrorOrder(e, here) > 0, errors[0]) : errors.LastOrDefault(e => ErrorOrder(e, here) < 0, errors[^1]);
    }

    /// <summary>Errors as the Solution tab lists them: by project, file, line and column.</summary>
    private static readonly Comparison<Problem> ErrorOrder = static (a, b) =>
    {
        int order = string.CompareOrdinal(GroupOf(a), GroupOf(b));
        order = order != 0 ? order : string.CompareOrdinal(a.Path ?? string.Empty, b.Path ?? string.Empty);
        return order != 0 ? order : a.Position.CompareTo(b.Position);
    };

    /// <summary>A problem chosen and scrolled to where the tab shown lists it, as a step to it goes there.</summary>
    public void ChooseRow(Problem problem)
    {
        OpenTo(problem);
        if (rows.FirstOrDefault(r => r.Problem == problem) is { } row)
        {
            chosen = row;
            ChosenRowChanged?.Invoke(this, true);
        }
    }

    /// <summary>A group's row opened or closed in the tab shown, as a tree's row opens and closes, staying so through every
    /// refresh; a row chosen under a group closed gives the choice to the group's row.</summary>
    internal void Toggle(ProblemRow row)
    {
        if (row.Group is not { } group)
        {
            return;
        }
        bool closing = closed.Add((Shown, group));
        if (!closing)
        {
            closed.Remove((Shown, group));
        }
        bool chosenUnder = closing && chosen is not null && Holds(row, chosen);
        Refresh();
        if (chosenUnder && rows.Contains(row))
        {
            ChosenRow = row;
        }
    }

    /// <summary>Whether a row is listed under a group's row, at any depth.</summary>
    private bool Holds(ProblemRow group, ProblemRow row)
    {
        for (int at = rows.IndexOf(group) + 1; at > 0 && at < rows.Count && rows[at].Depth > group.Depth; at++)
        {
            if (rows[at] == row)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The groups of the tab shown that hold a problem opened, so its row is listed.</summary>
    private void OpenTo(Problem problem)
    {
        bool opened = false;
        foreach (ProblemGroup group in GroupsOf(Shown, problem))
        {
            opened |= closed.Remove((Shown, group));
        }
        if (opened)
        {
            Refresh();
        }
    }

    /// <summary>Every group of the tab shown opened, as Expand All asks.</summary>
    internal void ExpandAll()
    {
        if (closed.RemoveWhere(c => c.Tab == Shown) > 0)
        {
            Refresh();
        }
    }

    /// <summary>Every group of the tab shown closed, those at the top listed alone, as Collapse All asks: a row chosen under
    /// one gives its choice to that one.</summary>
    internal void CollapseAll()
    {
        int at = chosen is null ? -1 : rows.IndexOf(chosen);
        while (at > 0 && rows[at].Depth > 0)
        {
            at--;
        }
        ProblemRow? top = at >= 0 ? rows[at] : null;
        foreach (Problem problem in ProblemsOf(Shown))
        {
            foreach (ProblemGroup group in GroupsOf(Shown, problem))
            {
                closed.Add((Shown, group));
            }
        }
        Refresh();
        if (top is not null && rows.Contains(top))
        {
            ChosenRow = top;
        }
    }

    /// <summary>The groups a problem is listed under in a tab, the outermost first: a project's and its file's, Toolset's by
    /// project alone, Bindings' and Containers' by file alone; none in the File tab.</summary>
    private static IReadOnlyList<ProblemGroup> GroupsOf(ProblemsTab tab, Problem problem) => tab switch
    {
        ProblemsTab.File => [],
        ProblemsTab.Toolset => [new ProblemGroup(false, problem.Project ?? string.Empty)],
        ProblemsTab.Bindings or ProblemsTab.Containers => [new ProblemGroup(true, problem.Path ?? string.Empty)],
        _ => problem.Path is { Length: > 0 } path ? [new ProblemGroup(false, GroupOf(problem)), new ProblemGroup(true, path)] : [new ProblemGroup(false, GroupOf(problem))],
    };

    /// <summary>Whether a group of the tab shown is open: every one but those closed in it.</summary>
    private bool IsOpen(ProblemGroup group) => !closed.Contains((Shown, group));

    /// <summary>A group's row, open or closed as it was left in the tab shown, counting its problems.</summary>
    private ProblemRow GroupRow(int depth, Words said, ProblemGroup group, int count) => new(depth, said, Count(count), null, group, count, IsOpen(group));

    /// <summary>The tab shown.</summary>
    public ProblemsTab Shown
    {
        get;
        set
        {
            field = (value == ProblemsTab.Solution && solution is null) || (value == ProblemsTab.HotReload && hotReload is null)
                || (value == ProblemsTab.Inspection && inspection is null) ? ProblemsTab.File : value;
            Refresh();
        }
    }

    /// <summary>The last build's problems gone with their folder, the tab shown as it was.</summary>
    public void ForgetBuild()
    {
        Problems.Clear();
        Refresh();
    }

    /// <summary>The last build's problems, in the Build tab, shown.</summary>
    public void Show(IEnumerable<Problem> problems)
    {
        Problems.Clear();
        foreach (Problem problem in Ordered(problems))
        {
            Problems.Add(problem);
        }
        Shown = ProblemsTab.Build;
    }

    /// <summary>The current file's problems, as they are typed: the same problems moved by a key move their rows, which
    /// keep their place in the list, rather than every row being made again; another tab shown is left as it is but for
    /// the File tab's title.</summary>
    public void ShowFile(string? name, IReadOnlyList<Problem> problems)
    {
        Problem[] ordered = Ordered(problems);
        if (name == fileName && Moved(file, ordered))
        {
            file = ordered;
            if (Shown == ProblemsTab.File)
            {
                // A problem moved holds the same words, so the filter shows the same ones, row for row.
                int row = 0;
                foreach (Problem problem in ordered)
                {
                    if (Filter.Passes(problem))
                    {
                        rows[row++].MoveTo(problem);
                    }
                }
            }
            return;
        }
        fileName = name;
        file = ordered;
        if (Shown != ProblemsTab.File)
        {
            TabsChanged?.Invoke(this, EventArgs.Empty);
            return;
        }
        Refresh();
    }

    /// <summary>Whether two lists are the same problems, in order, some perhaps in another place.</summary>
    private static bool Moved(IReadOnlyList<Problem> before, IReadOnlyList<Problem> after)
    {
        if (before.Count != after.Count)
        {
            return false;
        }
        for (int i = 0; i < before.Count; i++)
        {
            if (!before[i].SaysWhat(after[i]))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Whether the analysis is in its first round, before which the solution having no problem listed says nothing of it.</summary>
    private bool solutionLooking;

    /// <summary>Says whether the solution is looked through for the first time still.</summary>
    public void LookThroughSolution(bool looking)
    {
        if (looking == solutionLooking)
        {
            return;
        }
        solutionLooking = looking;
        if (Shown == ProblemsTab.Solution && Rows.Count == 0)
        {
            Refresh();
        }
    }

    /// <summary>The solution's problems, or null to take the tab away when solution-wide analysis goes off.</summary>
    public void ShowSolution(IReadOnlyList<Problem>? problems)
    {
        solution = problems is null ? null : ByFile(problems);
        solutionOrdered = null;
        solutionCount = problems?.Count ?? 0;
        solutionErrors = problems?.Count(p => p.Severity == ProblemSeverity.Error) ?? 0;
        solutionShown = CountShown(problems ?? [], solutionCount);
        if (solution is null && Shown == ProblemsTab.Solution)
        {
            Shown = ProblemsTab.File;
            return;
        }
        Refresh();
    }

    /// <summary>One file's problems in the solution's, as the analysis or the file's own pull changed them: the Solution tab
    /// makes that file's rows again, or moves them when they are the same problems in other places, the rest left as they
    /// are, so a typing pause costs what it changed however many problems the solution has.</summary>
    public void ShowSolutionFile(string path, IReadOnlyList<Problem> problems)
    {
        if (solution is null)
        {
            return;
        }
        Problem[] fresh = Ordered(problems);
        Problem[] old = solution.GetValueOrDefault(path) ?? [];
        if (old.AsSpan().SequenceEqual(fresh))
        {
            return;
        }
        if (fresh.Length > 0)
        {
            solution[path] = fresh;
        }
        else
        {
            solution.Remove(path);
        }
        solutionOrdered = null;
        solutionCount += fresh.Length - old.Length;
        solutionErrors += fresh.Count(p => p.Severity == ProblemSeverity.Error) - old.Count(p => p.Severity == ProblemSeverity.Error);
        // The rows are those the filter shows.
        bool moved = old.Length > 0 && Moved(old, fresh);
        old = Passing(old);
        fresh = Passing(fresh);
        solutionShown += fresh.Length - old.Length;
        if (Shown != ProblemsTab.Solution)
        {
            TabsChanged?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (moved && old.Length > 0)
        {
            // The same problems in other places, as many: a closed group's count stands.
            if (FileRowOf(path) is int at and >= 0 && rows[at].IsExpanded)
            {
                for (int i = 0; i < fresh.Length; i++)
                {
                    rows[at + 1 + i].MoveTo(fresh[i]);
                }
            }
            return;
        }
        if (old.Length > 0)
        {
            RowsOut(path, ProjectOf(old[0]), old.Length);
        }
        if (fresh.Length > 0)
        {
            RowsIn(path, ProjectOf(fresh[0]), fresh);
        }
        Forget();
        TabsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The project a problem is listed under in the Solution tab.</summary>
    private static string ProjectOf(Problem problem) => problem.Project ?? SolutionGroup;

    /// <summary>The key of the group of problems of no project, said as <see cref="GroupWords"/> says it.</summary>
    private const string SolutionGroup = "Solution";

    /// <summary>A group's words: its project's name, or for problems of no project the solution's group.</summary>
    private static Words GroupWords(string group) => group == SolutionGroup ? ToolWindowWords.SolutionGroup : ProjectSession.ProjectGroup(group);

    /// <summary>Where a file's row is in the Solution tab; -1 where its project's row is closed, or it has none.</summary>
    private int FileRowOf(string path)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Group is { File: true } group && group.Key == path)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>The project's row in the Solution tab, or where it goes among the others, and whether it is there.</summary>
    private (int At, bool There) ProjectRow(string project)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i] is { Depth: 0, Group: { } group } && string.CompareOrdinal(group.Key, project) is int order and >= 0)
            {
                return (i, order == 0);
            }
        }
        return (rows.Count, false);
    }

    /// <summary>A file's row among its project's, or where it goes among them, and whether it is there.</summary>
    private (int At, bool There) FileRow(string path, int project)
    {
        int i = project + 1;
        for (; i < rows.Count && rows[i].Depth != 0; i++)
        {
            if (rows[i] is { Depth: 1, Group: { } group } && string.CompareOrdinal(group.Key, path) is int order and >= 0)
            {
                return (i, order == 0);
            }
        }
        return (i, false);
    }

    /// <summary>A file's <paramref name="count"/> problems taken out of the Solution tab: its rows where its project's are
    /// shown, and its project's row with them once it has none left.</summary>
    private void RowsOut(string path, string project, int count)
    {
        (int projectAt, bool listed) = ProjectRow(project);
        if (!listed)
        {
            return;
        }
        (int fileAt, bool there) = FileRow(path, projectAt);
        if (there)
        {
            int end = fileAt + 1;
            while (end < rows.Count && rows[end].Depth == 2)
            {
                end++;
            }
            rows.RemoveRange(fileAt, end - fileAt);
        }
        Recount(projectAt, -count);
    }

    /// <summary>A file's name among those listed under a project's row, those of its name there told apart from it too.</summary>
    private Words NamedBeside(string path, int projectAt)
    {
        string name = System.IO.Path.GetFileName(path);
        List<ProblemRow> alike = [];
        for (int at = projectAt + 1; at < rows.Count && rows[at].Depth > 0; at++)
        {
            if (rows[at] is { Depth: 1, Group: { File: true, Key: { } other } } && other != path && System.IO.Path.GetFileName(other.AsSpan()).Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                alike.Add(rows[at]);
            }
        }
        if (alike.Count == 0)
        {
            return Words.Verbatim(name);
        }
        IReadOnlyDictionary<string, string> apart = NamesApart.OfEach([path, .. alike.Select(r => r.Group!.Key)], null);
        foreach (ProblemRow row in alike)
        {
            row.Rename(Navigation.FilePlace.Name(row.Group!.Key, apart));
        }
        return Navigation.FilePlace.Name(path, apart);
    }

    /// <summary>A file's problems put in the Solution tab under its project's row, made for it if need be: its rows in their
    /// place where its project's are shown, its problems' where it is open itself.</summary>
    private void RowsIn(string path, string project, Problem[] problems)
    {
        (int projectAt, bool listed) = ProjectRow(project);
        if (!listed)
        {
            rows.Insert(projectAt, GroupRow(0, GroupWords(project), new ProblemGroup(false, project), 0));
        }
        if (rows[projectAt].IsExpanded)
        {
            (int fileAt, _) = FileRow(path, projectAt);
            ProblemRow file = GroupRow(1, NamedBeside(path, projectAt), new ProblemGroup(true, path), problems.Length);
            List<ProblemRow> made = new(problems.Length + 1) { file };
            foreach (Problem problem in file.IsExpanded ? problems : [])
            {
                made.Add(new ProblemRow(2, Told(problem), Words.Verbatim(problem.Where), problem));
            }
            rows.InsertRange(fileAt, made);
        }
        Recount(projectAt, problems.Length);
    }

    /// <summary>A project's row in the Solution tab made to count <paramref name="change"/> more of its files' problems, or
    /// taken out with none left.</summary>
    private void Recount(int projectAt, int change)
    {
        ProblemRow project = rows[projectAt];
        int count = project.Count + change;
        if (count <= 0)
        {
            rows.RemoveAt(projectAt);
        }
        else
        {
            project.Recounted(count, Count(count));
        }
    }

    /// <summary>The container engine's problems, in Containers, its tab there while it has any.</summary>
    public void ShowContainers(IReadOnlyList<Problem> problems)
    {
        containers = Ordered(problems);
        Refresh();
    }

    /// <summary>What the engine finds in the open Dockerfiles and compose files (BuildKit's checks, Compose's errors), by
    /// file in Containers after the engine's own.</summary>
    public void ShowContainerFiles(IReadOnlyList<Problem> problems)
    {
        containerFiles = Ordered(problems);
        Refresh();
    }

    /// <summary>What the Godot game raised since its tab's rows were made, put in after those of its file where that tab shows, the rest left as
    /// they are, so a moment of a game that errs every frame costs what it raised (#4173); the tabs' counts wherever.</summary>
    private void ListGodot()
    {
        if (Shown == ProblemsTab.Godot)
        {
            List<Problem> came = godotRaised.GetRange(godotListed, godotRaised.Count - godotListed);
            godotListed = godotRaised.Count;
            foreach (IGrouping<(string Project, string Path), Problem> file in came.Where(Filter.Passes).GroupBy(p => (GroupOf(p), p.Path ?? string.Empty)))
            {
                RowsAdded(file.Key.Path, file.Key.Project, [.. file]);
            }
            if (rows.Count == 0)
            {
                // Nothing the filter lets through: what the tab says in place of rows may have changed.
                Refresh();
                return;
            }
        }
        TabsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Problems put after those listed of their file, or, of no file, after their project's own.</summary>
    private void RowsAdded(string path, string project, Problem[] problems)
    {
        (int projectAt, bool listed) = ProjectRow(project);
        (int fileAt, bool there) = listed && path.Length > 0 ? FileRow(path, projectAt) : (projectAt, false);
        if (path.Length > 0 && !there)
        {
            RowsIn(path, project, problems);
            return;
        }
        if (!listed)
        {
            rows.Insert(projectAt, GroupRow(0, GroupWords(project), new ProblemGroup(false, project), 0));
        }
        ProblemRow under = rows[fileAt];
        if (under.IsExpanded)
        {
            int end = fileAt + 1;
            while (end < rows.Count && rows[end].Depth == under.Depth + 1 && rows[end].Group is null)
            {
                end++;
            }
            rows.InsertRange(end, [.. problems.Select(p => new ProblemRow(under.Depth + 1, Told(p), Words.Verbatim(p.Where), p))]);
        }
        if (there)
        {
            under.Recounted(under.Count + problems.Length, Count(under.Count + problems.Length));
        }
        Recount(projectAt, problems.Length);
    }

    /// <summary>The Godot game launched last begins: its tab shows, empty, and what it raises comes through <see cref="RaiseGodot"/>.</summary>
    public void BeginGodot()
    {
        godotShowing?.Stop();
        godotRaised.Clear();
        godotListed = 0;
        godotBegan = true;
        if (Shown == ProblemsTab.Godot)
        {
            Refresh();
        }
        else
        {
            TabsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>An error or warning the Godot game launched last raised, after those before it: shown with those that come
    /// within a moment of it (<see cref="GodotTogether"/>), all at once.</summary>
    public void RaiseGodot(Problem problem)
    {
        godotRaised.Add(problem);
        godotShowing ??= new Debounce(GodotTogether, () =>
        {
            ListGodot();
            return Task.CompletedTask;
        });
        if (!godotShowing.IsWaiting)
        {
            godotShowing.Restart();
        }
    }

    /// <summary>The breakpoints the programs debugged will not stop at (<see cref="Debugging.BreakpointStates.Problem"/>), each at
    /// its line, by file: the tab shows while there are any.</summary>
    public void ShowBreakpoints(IReadOnlyList<Problem> problems)
    {
        if (problems.SequenceEqual(breakpoints))
        {
            return;
        }
        breakpoints = Ordered(problems);
        Refresh();
    }

    /// <summary>The breakpoints the programs debugged will not stop at, as the Breakpoints tab lists them.</summary>
    public IReadOnlyList<Problem> BreakpointProblems => breakpoints;

    /// <summary>What a rule run by name reports, in the Inspection tab, shown, under what the run came to: the filter shows every
    /// severity it reports at, as the rule was asked for whatever severity it has.</summary>
    public void ShowInspection(Words said, IReadOnlyList<Problem> problems)
    {
        inspection = Ordered(problems);
        inspectionSaid = said;
        ProblemFilter showing = Filter with
        {
            Errors = Filter.Errors || problems.Any(p => p.Severity == ProblemSeverity.Error),
            Warnings = Filter.Warnings || problems.Any(p => p.Severity == ProblemSeverity.Warning),
            Messages = Filter.Messages || problems.Any(p => p.Severity is not (ProblemSeverity.Error or ProblemSeverity.Warning)),
        };
        if (showing != Filter)
        {
            Filter = showing;
        }
        Shown = ProblemsTab.Inspection;
    }

    /// <summary>What a look at upgrading left for a person, in the Upgrade tab, the tab shown as it was.</summary>
    public void ShowUpgrade(IReadOnlyList<Problem> problems)
    {
        upgrade = Ordered(problems);
        Refresh();
    }

    /// <summary>What native AOT can't do in the apps looked through, in the Native AOT tab, the tab shown as it was; null where
    /// none was.</summary>
    public void ShowAot(IReadOnlyList<Problem>? problems)
    {
        aot = problems is null ? null : Ordered(problems);
        Refresh();
    }

    /// <summary>What the Native AOT tab lists; null where no app was looked through.</summary>
    public IReadOnlyList<Problem>? AotProblems => aot;

    /// <summary>What the Upgrade tab lists.</summary>
    public IReadOnlyList<Problem> UpgradeProblems => upgrade;

    /// <summary>A row of the Upgrade tab the person has seen to, which leaves the list.</summary>
    public event EventHandler<Problem>? Done;

    internal void SeenTo(Problem problem) => Done?.Invoke(this, problem);

    /// <summary>The places the rule run by name last reports, in their order; null before one ran.</summary>
    public IReadOnlyList<Problem>? InspectionProblems => inspection;

    /// <summary>What the rule run by name last came to, as the Inspection tab's first row says it.</summary>
    public string InspectionSaid => inspectionSaid.Shown;

    /// <summary>The errors and warnings the Godot game launched last raised, in the order it raised them.</summary>
    public IReadOnlyList<Problem> GodotProblems => godotRaised;

    /// <summary>The container engine's problems, then those it finds in the open files.</summary>
    public IReadOnlyList<Problem> ContainerProblems => [.. containers, .. containerFiles];

    /// <summary>The projects' load problems, in Toolset, Environment.</summary>
    public void ShowToolset(IReadOnlyList<Problem> problems)
    {
        IReadOnlyList<Problem> ordered = Ordered(problems);
        // Each batch of evaluations landing asks again, mostly with the same problems: the list is drawn again only where they differ.
        if (!ordered.SequenceEqual(toolset))
        {
            toolset = ordered;
            Refresh();
        }
    }

    /// <summary>Why nothing checked the file shown (<paramref name="file"/>: no C# language server for a C# file) or loaded
    /// the projects (<paramref name="toolset"/>: the folder not trusted), which the File and Toolset tabs say while they list
    /// nothing, in place of saying there is nothing; null where each was.</summary>
    public void ShowUnchecked(Words? file, Words? toolset)
    {
        if (Equals(file, fileUnchecked) && Equals(toolset, toolsetUnchecked))
        {
            return;
        }
        fileUnchecked = file;
        toolsetUnchecked = toolset;
        if (Shown is ProblemsTab.File or ProblemsTab.Toolset)
        {
            Refresh();
        }
    }

    /// <summary>The failed bindings, in Bindings, as often as their counts change, with what the apps could not tell of theirs
    /// under them (<see cref="BindingErrors.Untold"/>): the row chosen stays chosen, and another tab shown is left as it is
    /// but for the count on Bindings' own.</summary>
    public void ShowBindings(IReadOnlyList<BindingProblem> problems, IReadOnlyList<(Words Said, Words Why)> untold)
    {
        bindings = [.. problems.OrderBy(b => b.Problem.Severity).ThenBy(b => b.Problem.Path, StringComparer.Ordinal)
            .ThenBy(b => b.Problem.Position.Line).ThenBy(b => b.Problem.Position.Column).ThenBy(b => b.Failure.Id)];
        bindingsUntold = untold;
        if (Shown != ProblemsTab.Bindings)
        {
            TabsChanged?.Invoke(this, EventArgs.Empty);
            return;
        }
        Problem? before = chosen?.Problem;
        Refresh();
        if (before is not null && rows.FirstOrDefault(r => r.Problem == before) is { } again)
        {
            ChosenRow = again;
        }
    }

    /// <summary>Problems by severity, file, line and column, those alike in the order they came, in one sort.</summary>
    private static Problem[] Ordered(IEnumerable<Problem> problems)
    {
        Problem[] listed = [.. problems];
        if (listed.Length < 2)
        {
            return listed;
        }
        (Problem Problem, int Came)[] keyed = new (Problem, int)[listed.Length];
        for (int i = 0; i < listed.Length; i++)
        {
            keyed[i] = (listed[i], i);
        }
        Array.Sort(keyed, ByPlace);
        for (int i = 0; i < keyed.Length; i++)
        {
            listed[i] = keyed[i].Problem;
        }
        return listed;
    }

    /// <summary>Problems by severity, file, line and column, then the order they came.</summary>
    private static readonly Comparison<(Problem Problem, int Came)> ByPlace = static (a, b) =>
    {
        int order = PlaceOrder(a.Problem, b.Problem);
        return order != 0 ? order : a.Came.CompareTo(b.Came);
    };

    /// <summary>The solution's problems by file, each file's in order.</summary>
    private static Dictionary<string, Problem[]> ByFile(IReadOnlyList<Problem> problems)
    {
        Dictionary<string, List<Problem>> found = new(Core.PathNames.Comparer);
        foreach (Problem problem in problems)
        {
            string path = problem.Path ?? string.Empty;
            if (!found.TryGetValue(path, out List<Problem>? listed))
            {
                found[path] = listed = [];
            }
            listed.Add(problem);
        }
        Dictionary<string, Problem[]> byFile = new(found.Count, Core.PathNames.Comparer);
        foreach ((string path, List<Problem> listed) in found)
        {
            byFile[path] = Ordered(listed);
        }
        return byFile;
    }

    /// <summary>The row chosen let go once it is no longer listed, as the list lets go of an item taken out of it.</summary>
    private void Forget()
    {
        if (chosen is not null && !rows.Contains(chosen))
        {
            ChosenRow = null;
        }
    }

    /// <summary>The shown tab's rows made again: another tab's replace them all, unchosen; the same tab's keep the rows
    /// they make alike, and the row chosen while it is one of them.</summary>
    private void Refresh()
    {
        List<ProblemRow> made = [];
        bool again = rowsOf == Shown;
        if (!again)
        {
            ChosenRow = null;
        }
        switch (Shown)
        {
            case ProblemsTab.File:
                FileRows(made, again);
                EmptyText = fileName is null ? Refusals.NoFile : fileUnchecked ?? ToolWindowWords.NoProblemsInFile;
                break;
            case ProblemsTab.Solution:
                Grouped(made, (SolutionProblems ?? []).Where(Filter.Passes));
                EmptyText = EmptyState.NoneSaid(ToolWindowWords.NoProblemsInSolution, null, solutionLooking ? ToolWindowWords.LookingForProblems : null);
                break;
            case ProblemsTab.Toolset:
                foreach (IGrouping<string, Problem> project in toolset.Where(Filter.Passes).GroupBy(p => p.Project ?? string.Empty).OrderBy(g => g.Key, StringComparer.Ordinal))
                {
                    ProblemRow projectRow = GroupRow(0, Words.Verbatim(project.Key), new ProblemGroup(false, project.Key), project.Count());
                    made.Add(projectRow);
                    foreach (Problem problem in projectRow.IsExpanded ? project : Enumerable.Empty<Problem>())
                    {
                        made.Add(new ProblemRow(1, Told(problem), Words.Verbatim(problem.Where), problem));
                    }
                }
                EmptyText = toolsetUnchecked ?? ToolWindowWords.ProjectsLoadedWell;
                break;
            case ProblemsTab.Bindings:
                IReadOnlyDictionary<string, string> bound = NamesApart.OfEach(bindings.Select(b => b.Problem.Path).OfType<string>(), null);
                foreach (IGrouping<string, BindingProblem> file in bindings.Where(b => Filter.Passes(b.Problem)).GroupBy(b => b.Problem.Path ?? string.Empty)
                    .OrderBy(g => g.Key.Length == 0).ThenBy(g => g.Key, StringComparer.Ordinal))
                {
                    ProblemRow fileRow = GroupRow(0, file.Key.Length > 0 ? Navigation.FilePlace.Name(file.Key, bound) : ToolWindowWords.NotFromXaml,
                        new ProblemGroup(true, file.Key), file.Count());
                    made.Add(fileRow);
                    foreach (BindingProblem binding in fileRow.IsExpanded ? file : Enumerable.Empty<BindingProblem>())
                    {
                        made.Add(new ProblemRow(1, Told(binding.Problem), Words.Verbatim(binding.Detail), binding.Problem));
                    }
                }
                foreach ((Words said, Words why) in bindingsUntold)
                {
                    made.Add(new ProblemRow(0, said, why, null));
                }
                EmptyText = ToolWindowWords.NoFailedBindings;
                break;
            case ProblemsTab.HotReload:
                made.Add(new ProblemRow(0, hotReloadSaid, null, null));
                Grouped(made, (hotReload ?? []).Where(Filter.Passes));
                EmptyText = ToolWindowWords.HotReloadAppliedAll;
                break;
            case ProblemsTab.Containers:
                foreach (Problem problem in containers.Where(Filter.Passes))
                {
                    made.Add(new ProblemRow(0, Told(problem), null, problem));
                }
                IReadOnlyDictionary<string, string> built = NamesApart.OfEach(containerFiles.Select(p => p.Path).OfType<string>(), null);
                foreach (IGrouping<string, Problem> path in containerFiles.Where(Filter.Passes).GroupBy(p => p.Path ?? string.Empty).OrderBy(g => g.Key, StringComparer.Ordinal))
                {
                    ProblemRow pathRow = GroupRow(0, Navigation.FilePlace.Name(path.Key, built), new ProblemGroup(true, path.Key), path.Count());
                    made.Add(pathRow);
                    foreach (Problem problem in pathRow.IsExpanded ? path : Enumerable.Empty<Problem>())
                    {
                        made.Add(new ProblemRow(1, Told(problem), Words.Verbatim(problem.Where), problem));
                    }
                }
                EmptyText = ToolWindowWords.EngineWell;
                break;
            case ProblemsTab.Godot:
                Grouped(made, godotRaised.Where(Filter.Passes));
                godotListed = godotRaised.Count;
                EmptyText = ToolWindowWords.GodotRaisedNothing;
                break;
            case ProblemsTab.Breakpoints:
                Grouped(made, breakpoints.Where(Filter.Passes));
                EmptyText = ToolWindowWords.BreakpointsBind;
                break;
            case ProblemsTab.Inspection:
                made.Add(new ProblemRow(0, inspectionSaid, null, null));
                Grouped(made, (inspection ?? []).Where(Filter.Passes));
                EmptyText = ToolWindowWords.RuleReportsNothing;
                break;
            case ProblemsTab.Upgrade:
                Grouped(made, upgrade.Where(Filter.Passes));
                EmptyText = ToolWindowWords.UpgradeLeftNothing;
                break;
            case ProblemsTab.Aot:
                Grouped(made, (aot ?? []).Where(Filter.Passes));
                EmptyText = ToolWindowWords.NoAotProblems;
                break;
            default:
                Grouped(made, Problems.Where(Filter.Passes));
                EmptyText = ToolWindowWords.NoBuildProblems;
                break;
        }
        // Why nothing checked what the tab would list is said over a filter hiding what something else found (a file's syntax).
        if (!Filter.IsNone && ProblemsOf(Shown).Any() && (Shown switch { ProblemsTab.File => fileUnchecked, ProblemsTab.Toolset => toolsetUnchecked, _ => null }) is null)
        {
            EmptyText = ToolWindowWords.NoProblemsMatch;
        }
        rowsOf = Shown;
        if (again)
        {
            rows.Become(made);
            Forget();
        }
        else
        {
            rows.ReplaceAll(made);
        }
        TabsChanged?.Invoke(this, EventArgs.Empty);
    }

    private static Words Count(int count) => ToolWindowWords.ProblemsCounted(count);

    /// <summary>A problem's words as its row says them: in each reader's language where Passenger's own check said it.</summary>
    private static Words Told(Problem problem) => problem.Worded ?? Words.Verbatim(problem.Message);

    /// <summary>The File tab's rows: the row listed already for a problem listed again (the same problem, as the file lists
    /// one it found again) kept, so a report that adds or takes away a few of thousands makes those rows alone. The rows
    /// and the problems are both in order of place (<see cref="ByPlace"/>), so they are read side by side.</summary>
    private void FileRows(List<ProblemRow> made, bool again)
    {
        int k = 0;
        foreach (Problem problem in file)
        {
            if (!Filter.Passes(problem))
            {
                continue;
            }
            while (again && k < rows.Count && rows[k].Problem is { } listed && PlaceOrder(listed, problem) < 0)
            {
                k++;
            }
            if (again && k < rows.Count && ReferenceEquals(rows[k].Problem, problem))
            {
                made.Add(rows[k++]);
            }
            else
            {
                made.Add(new ProblemRow(0, Told(problem), Words.Verbatim(problem.Where), problem));
            }
        }
    }

    /// <summary>Two problems by severity, file, line and column, as <see cref="ByPlace"/> orders them but for the order they came.</summary>
    private static int PlaceOrder(Problem one, Problem other)
    {
        int order = ((int)one.Severity).CompareTo((int)other.Severity);
        order = order != 0 ? order : string.CompareOrdinal(one.Path, other.Path);
        order = order != 0 ? order : one.Position.Line.CompareTo(other.Position.Line);
        return order != 0 ? order : one.Position.Column.CompareTo(other.Position.Column);
    }

    /// <summary>Problems under their projects and files, each group in its key's order and its problems as they came, the
    /// rows of a group closed left out.</summary>
    private void Grouped(List<ProblemRow> made, IEnumerable<Problem> problems)
    {
        (Problem Problem, int Came)[] keyed = [.. problems.Select(static (p, i) => (p, i))];
        Array.Sort(keyed, ByGroup);
        int at = 0;
        while (at < keyed.Length)
        {
            string project = GroupOf(keyed[at].Problem);
            int projectEnd = at;
            while (projectEnd < keyed.Length && GroupOf(keyed[projectEnd].Problem) == project)
            {
                projectEnd++;
            }
            IReadOnlyDictionary<string, string> apart = NamesApart.OfEach(keyed[at..projectEnd].Select(k => k.Problem.Path).OfType<string>().Distinct(StringComparer.Ordinal), null);
            ProblemRow group = GroupRow(0, GroupWords(project), new ProblemGroup(false, project), projectEnd - at);
            made.Add(group);
            while (at < projectEnd)
            {
                string path = keyed[at].Problem.Path ?? string.Empty;
                int pathEnd = at;
                while (pathEnd < projectEnd && (keyed[pathEnd].Problem.Path ?? string.Empty) == path)
                {
                    pathEnd++;
                }
                bool shown = group.IsExpanded;
                if (shown && path.Length > 0)
                {
                    ProblemRow file = GroupRow(1, Navigation.FilePlace.Name(path, apart), new ProblemGroup(true, path), pathEnd - at);
                    made.Add(file);
                    shown = file.IsExpanded;
                }
                for (; at < pathEnd; at++)
                {
                    Problem problem = keyed[at].Problem;
                    if (shown)
                    {
                        made.Add(new ProblemRow(path.Length > 0 ? 2 : 1, Told(problem), Words.Verbatim(problem.Where), problem));
                    }
                }
            }
        }
    }

    /// <summary>The project a problem is grouped under.</summary>
    private static string GroupOf(Problem problem) => problem.Project ?? SolutionGroup;

    /// <summary>Problems by project, then file, then the order they came.</summary>
    private static readonly Comparison<(Problem Problem, int Came)> ByGroup = static (a, b) =>
    {
        int order = string.CompareOrdinal(GroupOf(a.Problem), GroupOf(b.Problem));
        order = order != 0 ? order : string.CompareOrdinal(a.Problem.Path ?? string.Empty, b.Problem.Path ?? string.Empty);
        return order != 0 ? order : a.Came.CompareTo(b.Came);
    };
}

/// <summary>Problems' rows, a file's put in or taken out as one change, and a tab's made again as one, which the list
/// hears once rather than row by row.</summary>
internal sealed class ProblemRows : ObservableCollection<ProblemRow>
{
    private List<ProblemRow> All => (List<ProblemRow>)Items;

    public void InsertRange(int index, List<ProblemRow> added)
    {
        CheckReentrancy();
        All.InsertRange(index, added);
        Changed(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, added, index));
    }

    public void RemoveRange(int index, int count)
    {
        CheckReentrancy();
        List<ProblemRow> removed = All.GetRange(index, count);
        All.RemoveRange(index, count);
        Changed(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removed, index));
    }

    public void ReplaceAll(List<ProblemRow> made)
    {
        CheckReentrancy();
        All.Clear();
        All.AddRange(made);
        Changed(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    /// <summary>The rows made again: those the same at the start and the end are kept, each taking its new detail, and only
    /// the rows between are taken out and put in, so a report that changed nothing tells the list nothing and the list goes
    /// on showing each row kept where it was.</summary>
    public void Become(List<ProblemRow> made)
    {
        CheckReentrancy();
        int start = 0;
        while (start < Count && start < made.Count && All[start].IsSame(made[start]))
        {
            start++;
        }
        int end = 0;
        while (end < Count - start && end < made.Count - start && All[Count - 1 - end].IsSame(made[made.Count - 1 - end]))
        {
            end++;
        }
        int gone = Count - start - end;
        int come = made.Count - start - end;
        if (start + end == 0 && (gone > 0 || come > 0))
        {
            ReplaceAll(made);
            return;
        }
        for (int i = 0; i < start; i++)
        {
            All[i].Retell(made[i]);
        }
        for (int i = 1; i <= end; i++)
        {
            All[Count - i].Retell(made[made.Count - i]);
        }
        if (gone > 0)
        {
            RemoveRange(start, gone);
        }
        if (come > 0)
        {
            InsertRange(start, made.GetRange(start, come));
        }
    }

    private void Changed(NotifyCollectionChangedEventArgs change)
    {
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(change);
    }
}
