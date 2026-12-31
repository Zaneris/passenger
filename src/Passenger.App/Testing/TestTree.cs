using System.Buffers;
using System.Globalization;
using Avalonia;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.Testing;

public enum TestNodeKind
{
    Project,

    /// <summary>One of a multi-targeted project's target frameworks, under its project.</summary>
    Framework,
    Namespace,
    Class,
    Method,

    /// <summary>One of a theory's data rows (or NUnit's cases), found by a runner or made by its run.</summary>
    Row,

    /// <summary>A folder of a project's files that a test's file is in, as the File System grouping nests them.</summary>
    Folder,

    /// <summary>A category or trait the tests under it have.</summary>
    Category,

    /// <summary>How long the tests under it took, by grade.</summary>
    Duration,
}

/// <summary>Where a test is written: its file, and its line from one counted as the editor counts the file's lines or, where
/// <see cref="Compiled"/>, as its compiler does (a runner's, read from the test's PDB, or a <c>#line</c> directive's), which
/// a break only the compiler counts moves (a U+2028 in C#, a lone '\r' in a .feature file): Go to Source, the gutter's run
/// marks and an agent take it as the editor's line (<see cref="EditorLine"/>).</summary>
public readonly record struct TestLine(string Path, int Line, bool Compiled)
{
    /// <summary>Its line from one as the editor counts it, through the file's lines as its compiler counts them where they
    /// are not the editor's (<see cref="CSharp.ServerPlaces.Compiled"/>, null where they are or it can't be read).</summary>
    public int EditorLine(Lsp.ServerLines? compiled) => Compiled && compiled is not null && Line > 0 ? compiled.EditorLineOf(Line - 1) + 1 : Line;

    /// <summary>Where a test as found says it is; null for none, or one that names no file.</summary>
    public static TestLine? Of(TestItem? test) => test is { Path: { } path } ? new TestLine(path, test.Line, test.Compiled) : null;
}

/// <summary>A row of the Unit Tests window: a group (a project, a target framework, a folder, a namespace, a category or a
/// duration), a class, a test method or one of its data rows. A group's state is its methods' (failed over running over
/// not run over passed), its duration their sum, both kept up to date by each method's change rather than summed again;
/// a method's state is all its results', a data row's its own. A test under two categories is a method row under each,
/// both given every result.</summary>
public sealed class TestNode : Observable, ITreeRow
{
    private readonly List<TestOutcome> results = [];

    /// <summary>A group's methods by state, or a method's results by state, indexed by <see cref="TestState"/>.</summary>
    private readonly int[] counts = new int[5];
    private TestState state;
    private long ticks;
    private bool isExpanded;
    private bool codeChanged;
    private int shownTests;

    /// <summary>How many outcomes the method's run is waiting for.</summary>
    private int expected;

    public TestNode(TestNodeKind kind, string name, TestNode? parent)
    {
        Kind = kind;
        Name = name;
        Said = Words.Verbatim(name);
        Parent = parent;
        Depth = parent is null ? 0 : parent.Depth + 1;
        isExpanded = kind is not (TestNodeKind.Method or TestNodeKind.Row);
    }

    /// <summary>A test the window counts and filters: a data row, or a method with none.</summary>
    internal bool IsLeaf => Kind == TestNodeKind.Row || (Kind == TestNodeKind.Method && Children.Count == 0);

    public TestNodeKind Kind { get; }
    public string Name { get; }

    /// <summary>The words its row says: its name, or the words of a group Passenger names (a grade of time, the tests with no
    /// category), whose name stays the one it is known by.</summary>
    public Words Said { get; internal set; }
    public TestNode? Parent { get; private set; }
    public List<TestNode> Children { get; } = [];
    public int Depth { get; private set; }
    public Thickness Indent => ListRow.Indent(Depth);

    /// <summary>A class's, method's or data row's test, whatever groups it is under: by it the same row is found again
    /// when the grouping changes, keeping its results and whether it is open.</summary>
    internal TestIdentity? Identity { get; set; }

    /// <summary>Where the tree has it, by which a load finds it again: under its parent, its kind, its name and what tells
    /// it apart where its name does not (a project's file, a class's identity).</summary>
    internal TestPlace Place => new(Parent, Kind, Name, Kind == TestNodeKind.Project ? Project : null, Identity);

    /// <summary>A method's target framework when its project is built for several, which its full name does not say.</summary>
    public string? Framework { get; internal set; }

    /// <summary>The project file of a method's tests.</summary>
    public string? ProjectPath => FromCode?.Project ?? Items.FirstOrDefault()?.Project;

    /// <summary>A method's tests as a runner found them, which a run runs: the method, or each of its data rows; none
    /// until a runner has looked.</summary>
    public List<TestItem> Items { get; } = [];

    /// <summary>A method as its code declares it now: where it is, while it is typed.</summary>
    public TestItem? FromCode { get; internal set; }

    /// <summary>The files and lines its tests are written at, each counted as it was found (<see cref="TestLine"/>): its
    /// code's where the code says (a Reqnroll scenario's .feature line, from its code-behind's <c>#line</c> directive), and
    /// the runner's in other files, whose source information for a method of mapped code names its file but not reliably
    /// its line.</summary>
    public IEnumerable<TestLine> Places
    {
        get
        {
            string? coded = FromCode is { Path: { } path, Line: > 0 } ? path : null;
            if (coded is not null)
            {
                yield return TestLine.Of(FromCode!)!.Value;
            }
            foreach (TestItem item in Items)
            {
                if (item is { Path: { } at, Line: > 0 } && (coded is null || !PathNames.Same(at, coded)))
                {
                    yield return TestLine.Of(item)!.Value;
                }
            }
        }
    }

    /// <summary>A data row's test; null for a row its method's run made.</summary>
    public TestItem? Item { get; internal set; }

    /// <summary>A project row's project file, as its tests' <see cref="TestItem.Project"/> names it.</summary>
    public string? Project { get; internal set; }

    /// <summary>Taken out of the tree by a load: the method was renamed or removed.</summary>
    public bool Gone { get; private set; }

    /// <summary>The results of a method's last run, one per test or data row; a data row's own.</summary>
    public IReadOnlyList<TestOutcome> Results => results;

    /// <summary>A method's full name, Namespace.Class.Method, nested types after a '+'.</summary>
    public string? FullName => FromCode?.Method ?? Items.FirstOrDefault()?.Method ?? Item?.Method;

    /// <summary>Where it is, counted as it was found (<see cref="TestLine"/>): a data row the runner found no file for is
    /// where its method is, a group where its first test that says is; null where nothing says.</summary>
    public TestLine? Written => TestLine.Of(Located) ?? (Kind == TestNodeKind.Row ? TestLine.Of(Parent?.Located) : Children.Select(c => c.Written).FirstOrDefault(w => w is not null));

    /// <summary>The file it is in (<see cref="Written"/>).</summary>
    public string? Path => Written?.Path;

    /// <summary>The line it is on, from one, as <see cref="Written"/> counts it; zero where nothing says.</summary>
    public int Line => Written?.Line ?? 0;

    public TestState State
    {
        get => state;
        private set
        {
            TestState was = state;
            if (Set(ref state, value) && Kind == TestNodeKind.Method)
            {
                for (TestNode? group = Parent; group is not null; group = group.Parent)
                {
                    group.Shift(was, value);
                }
            }
        }
    }

    public TimeSpan Duration => TimeSpan.FromTicks(ticks);

    public bool IsExpanded
    {
        get => isExpanded;
        internal set => Set(ref isExpanded, value);
    }

    public bool HasChildren => Children.Count > 0;

    bool ITreeRow.Expands => HasChildren;

    /// <summary>How many of the tests under it the tree's outcomes, search and session let through, as the outcomes' filters
    /// count them: each data row, else each method, a test under two categories once.</summary>
    public int ShownTests
    {
        get => shownTests;
        internal set => Set(ref shownTests, value);
    }

    /// <summary>The methods under this row, or the method itself; none under a data row.</summary>
    public IEnumerable<TestNode> Methods => Kind switch
    {
        TestNodeKind.Method => [this],
        TestNodeKind.Row => [],
        _ => Children.SelectMany(c => c.Methods),
    };

    /// <summary>When the earlier session's run its results are kept from began, while every one of them is; null once any is
    /// this session's, or it has none.</summary>
    public DateTimeOffset? EarlierRun
    {
        get
        {
            DateTimeOffset? latest = null;
            foreach (TestOutcome result in results)
            {
                if (result.Earlier is not { } ran)
                {
                    return null;
                }
                latest = latest is { } was && was > ran ? was : ran;
            }
            return latest;
        }
    }

    /// <summary>A method's code when it last ran, as its file read then (<see cref="DeclaredTest.Code"/>); null where the
    /// code was not read.</summary>
    internal ulong? RanCode { get; set; }

    /// <summary>A method showing a run's results, this session's or an earlier one's, whose code has changed since that run,
    /// or a row of one.</summary>
    public bool CodeChanged
    {
        get => codeChanged || (Kind == TestNodeKind.Row && Parent?.codeChanged == true);
        internal set
        {
            if (Set(ref codeChanged, value))
            {
                Raise(nameof(Details));
                foreach (TestNode row in Children)
                {
                    row.Raise(nameof(CodeChanged));
                    row.Raise(nameof(Details));
                }
            }
        }
    }

    /// <summary>What the details pane shows: each result's outcome, message, stack, output and the files it carries, after
    /// what they stand for where it is not the test as it is (<see cref="Standing"/>).</summary>
    public string Details => Standing is { } words
        ? $"{words.Shown}\n\n{DetailsOf(results, language: UiLanguage.InForce)}"
        : DetailsOf(results, language: UiLanguage.InForce);

    /// <summary>What a method's results say over them where they are not of the test as it is: when an earlier session's
    /// run began, or that its code has changed since this session's run; null for neither.</summary>
    public Words? Standing => EarlierRun is { } ran ? EarlierWords(ran, CodeChanged)
        : CodeChanged && results.Count > 0 ? TestingWords.ChangedSince
        : null;

    /// <summary>What results kept from an earlier session's run say over them: when that run began, and whether the
    /// test's code has changed since.</summary>
    public static Words EarlierWords(DateTimeOffset ran, bool changed)
    {
        Words at = Moments.Words(ran);
        return changed ? TestingWords.EarlierRunChanged(at) : TestingWords.EarlierRun(at);
    }

    /// <summary>Results as the details pane shows them, each output whole, or with <paramref name="outputTail"/> only its last
    /// lines, at most that many, and a note of what was left out.</summary>
    public static string DetailsOf(IReadOnlyList<TestOutcome> results, int? outputTail = null, UiLanguage? language = null) =>
        string.Join("\n\n", results.Select(r => DetailOf(r, results.Count > 1, outputTail, language ?? UiLanguage.English)));

    /// <summary>How many of a method's failed results an agent's answer writes out.</summary>
    public const int MostFailuresWritten = 10;

    /// <summary>A method's results as an agent's answer gives them: a lone result as <see cref="DetailsOf"/> writes it but for
    /// a row's name, which says which of the method's cases failed, else its failed rows so written, at most
    /// <see cref="MostFailuresWritten"/>, and the rest counted by how they ended ("2,999 other rows passed").</summary>
    public static string FailuresOf(IReadOnlyList<TestOutcome> results, int outputTail)
    {
        if (results is [{ } lone])
        {
            return DetailOf(lone, named: lone.Row is not null, outputTail, UiLanguage.English);
        }
        List<TestOutcome> failed = [.. results.Where(r => r.State == TestState.Failed)];
        int left = Math.Max(0, failed.Count - MostFailuresWritten);
        int Ended(TestState state) => results.Count(r => r.State == state);
        string[] counted = [.. new[]
        {
            left > 0 ? $"{Numbers.Said(left)} more {Plural.Noun(left, "row")} failed" : null,
            Ended(TestState.Passed) is > 0 and int passed ? $"{Numbers.Said(passed)} other {Plural.Noun(passed, "row")} passed" : null,
            Ended(TestState.Skipped) is > 0 and int skipped ? $"{Numbers.Said(skipped)} skipped" : null,
            Ended(TestState.NotRun) is > 0 and int notRun ? $"{Numbers.Said(notRun)} not run" : null,
            Ended(TestState.Running) is > 0 and int running ? $"{Numbers.Said(running)} still running" : null,
        }.OfType<string>()];
        IEnumerable<string> written = failed.Take(MostFailuresWritten).Select(r => DetailOf(r, named: true, outputTail, UiLanguage.English));
        string rest = string.Join(", ", counted) + (left > 0 ? ": the Unit Tests window shows each" : string.Empty);
        return string.Join("\n\n", counted.Length == 0 ? written : written.Append(rest));
    }

    /// <summary>A result as the details pane shows it in <paramref name="language"/>, after its row's name where
    /// <paramref name="named"/>.</summary>
    private static string DetailOf(TestOutcome result, bool named, int? outputTail, UiLanguage language)
    {
        string state = result.State.ToString();
        string header = (named ? TestingWords.ResultNamedState(ResultName(result), state) : TestingWords.ResultState(state)).In(language);
        string? attachments = result.Attachments.Count > 0
            ? TestingWords.ResultAttachments(string.Join('\n', result.Attachments.Select(a => $"  {a.Name}: {a.Path}"))).In(language) : null;
        string? output = result.Output?.TrimEnd() is { } written
            ? TestingWords.ResultOutput(outputTail is { } tail ? Tail(written, tail) : result.OutputLeftOut > 0 ? TestingWords.EarlierLeftOut(result.OutputLeftOut, written).In(language) : written).In(language)
            : null;
        string? stack = result.StackTrace is { } trace && result.StackTraceLeftOut > 0 ? TestingWords.MoreLeftOut(trace, result.StackTraceLeftOut).In(language) : result.StackTrace;
        return string.Join('\n', new[] { header, result.Said?.In(language) ?? result.Message, stack, output, attachments }.Where(t => !string.IsNullOrWhiteSpace(t)));
    }

    /// <summary>An output's last lines, at most a number of them and about 80 characters each (a longer last line's end),
    /// after a note of how much came before them.</summary>
    private static Words Tail(string output, int lines)
    {
        int most = lines * 80;
        int start = output.Length;
        for (int kept = 0; kept < lines && start > 0; kept++)
        {
            // Where the line before the one kept last starts, the output's last line first.
            int from = TextNavigation.LineStart(output, start == output.Length ? start : start - 1);
            if (output.Length - from > most)
            {
                break;
            }
            start = from;
        }
        if (start == output.Length)
        {
            start = Math.Max(0, output.Length - most);
        }
        if (start == 0)
        {
            return output;
        }
        int left = output.AsSpan(0, start).Count('\n') + (output[start - 1] == '\n' ? 0 : 1);
        return TestingWords.OutputLeftOut(left, start, output[start..]);
    }

    /// <summary>The pictures its results carry, the frames of a failing headless test's windows among them, in its results'
    /// order, each with the result it is of.</summary>
    public IReadOnlyList<(TestOutcome Result, TestAttachment Frame)> Frames =>
        [.. results.SelectMany(r => r.Attachments.Where(a => a.IsPicture).Select(a => (r, a)))];

    /// <summary>A result's name among a method's several: its data row's.</summary>
    internal static string ResultName(TestOutcome result) => result.Row ?? result.DisplayName ?? result.Test.DisplayName;

    /// <summary>Where the code or a runner says it is: the code's, which follows typing, over the last build's.</summary>
    private TestItem? Located => FromCode ?? Item ?? Items.FirstOrDefault(i => i.Path is not null);

    /// <summary>A method or row about to run: its results go, and it is running until as many outcomes as it runs tests
    /// have come. A method run in part, <paramref name="running"/> naming the tests it runs (some of its data rows), keeps
    /// its results of its other tests.</summary>
    internal void Begin(int tests, IReadOnlySet<TestItem>? running = null)
    {
        if (running is null)
        {
            results.Clear();
        }
        else
        {
            HashSet<TestItem> its = new(Items, TestItem.ById);
            results.RemoveAll(r => running.Contains(r.Test) || !its.Contains(r.Test));
        }
        Array.Clear(counts);
        long kept = 0;
        foreach (TestOutcome result in results)
        {
            counts[(int)result.State]++;
            kept += result.Duration.Ticks;
        }
        AddTicks(kept - ticks);
        expected = results.Count + tests;
        CodeChanged = false;
        State = TestState.Running;
        Raise(nameof(Details));
    }

    internal void Add(TestOutcome outcome)
    {
        int told = outcome.Again ? results.FindLastIndex(r => TestItem.ById.Equals(r.Test, outcome.Test) && r.Row == outcome.Row) : -1;
        if (told >= 0)
        {
            counts[(int)results[told].State]--;
            AddTicks(-results[told].Duration.Ticks);
            results[told] = outcome;
        }
        else
        {
            results.Add(outcome);
        }
        counts[(int)outcome.State]++;
        AddTicks(outcome.Duration.Ticks);
        State = Combine(counts, running: results.Count < expected);
        Raise(nameof(Details));
    }

    /// <summary>A method or row still running when its run ended was never run, as is a test of a method's that told
    /// nothing: it goes back to not run, unless what did come says otherwise.</summary>
    internal void End()
    {
        if (State == TestState.Running)
        {
            int[] ended = [.. counts];
            ended[(int)TestState.NotRun] += Math.Max(0, expected - results.Count);
            State = Combine(ended, running: false);
        }
    }

    internal void Leave() => Gone = true;

    internal void RaiseShape() => Raise(nameof(HasChildren));

    /// <summary>Moves it under another row, as a regrouping does.</summary>
    internal void Reparent(TestNode? parent)
    {
        Parent = parent;
        int depth = parent is null ? 0 : parent.Depth + 1;
        if (depth != Depth)
        {
            Depth = depth;
            Raise(nameof(Depth));
        }
    }

    /// <summary>Takes another row's results as its own: the same test shown again under another group.</summary>
    internal void CopyFrom(TestNode source)
    {
        results.Clear();
        results.AddRange(source.results);
        Array.Copy(source.counts, counts, counts.Length);
        expected = source.expected;
        RanCode = source.RanCode;
        CodeChanged = source.codeChanged;
        AddTicks(source.ticks - ticks);
        // Not through State, whose change a method's groups take: they are counted once the tree is made.
        if (state != source.state)
        {
            state = source.state;
            Raise(nameof(State));
        }
        Raise(nameof(Details));
    }

    /// <summary>A group's counts and duration made again from its methods, once, when the tree is loaded (a method found
    /// again may have more or fewer tests).</summary>
    internal void Recount()
    {
        if (Kind is TestNodeKind.Method or TestNodeKind.Row)
        {
            return;
        }
        Array.Clear(counts);
        long sum = 0;
        foreach (TestNode child in Children)
        {
            child.Recount();
            sum += child.ticks;
            if (child.Kind == TestNodeKind.Method)
            {
                counts[(int)child.state]++;
            }
            else
            {
                for (int each = 0; each < counts.Length; each++)
                {
                    counts[each] += child.counts[each];
                }
            }
        }
        if (sum != ticks)
        {
            ticks = sum;
            Raise(nameof(Duration));
        }
        State = Combine(counts, running: false);
    }

    /// <summary>One of the group's methods went from one state to another.</summary>
    private void Shift(TestState from, TestState to)
    {
        counts[(int)from]--;
        counts[(int)to]++;
        State = Combine(counts, running: false);
    }

    /// <summary>A method's time is its groups' too; a data row's is already its method's.</summary>
    private void AddTicks(long delta)
    {
        if (delta == 0)
        {
            return;
        }
        for (TestNode? node = this; node is not null; node = Kind == TestNodeKind.Row ? null : node.Parent)
        {
            node.ticks += delta;
            node.Raise(nameof(Duration));
        }
    }

    /// <summary>Failed over running over not run over passed; skipped only when all were.</summary>
    private static TestState Combine(int[] counts, bool running) =>
        counts[(int)TestState.Failed] > 0 ? TestState.Failed
        : running || counts[(int)TestState.Running] > 0 ? TestState.Running
        : counts[(int)TestState.NotRun] > 0 ? TestState.NotRun
        : counts[(int)TestState.Passed] > 0 ? TestState.Passed
        : counts[(int)TestState.Skipped] > 0 ? TestState.Skipped
        : TestState.NotRun;
}

/// <summary>The tests a runner found in one of a project's assemblies, built for one target framework.</summary>
public sealed record TestSource(string Framework, IReadOnlyList<TestItem> Tests);

/// <summary>A test project's tests: those its code declares, and those a runner found in each of its assemblies. The same
/// parts make an equal value, which the tree takes for a project unchanged.</summary>
public sealed record ProjectTests(string Project, string Name, CodeTests Code, IReadOnlyList<TestSource> Discovered)
{
    /// <summary>The one target framework the project file names, which groups its tests by target framework before a
    /// runner has found them in its assembly; null when it names several or one MSBuild has to work out.</summary>
    public string? DeclaredFramework { get; init; }
}

/// <summary>The Unit Tests window's tree: the tests grouped (by project and namespace unless another grouping is
/// chosen), then by class, method and data row, flattened to the rows that are open and pass the outcomes and search
/// chosen, so a virtualizing list draws only what is on screen. The code's tests and a runner's merge on their method's
/// id, so a run's results land on the rows the code showed, and a test the code declares stays whatever a run reported;
/// a regrouping moves each row, its results and whether it is open with it.</summary>
public sealed class TestTree
{
    /// <summary>The projects' tests the tree was last made from, and the grouping it was made with.</summary>
    private IReadOnlyList<ProjectTests> inputs = [];
    private IReadOnlyList<TestGroupLevel> builtWith = TestGroupings.Default;

    /// <summary>The rows that show each test a runner found, by its id: its data row's, else its method's, under each
    /// group it is in.</summary>
    private Dictionary<TestItem, List<TestNode>> byKey = new(TestItem.ById);

    /// <summary>The methods shown from the code's tests, by the file the code declares them in: those a move of lines moves.</summary>
    private Dictionary<string, List<TestNode>> byFile = new(StringComparer.Ordinal);

    /// <summary>The methods and rows the run under way began, by identity, which its end ends wherever they are by then.</summary>
    private HashSet<TestIdentity> running = [];

    /// <summary>An earlier session's results of each method by its identity (<see cref="Keep"/>), until it runs.</summary>
    private Dictionary<string, KeptRun> kept = new(StringComparer.Ordinal);

    /// <summary>The identities kept of a multi-targeted project's methods, one for each framework, by the identity the
    /// method has without one.</summary>
    private Dictionary<string, List<string>> keptUnframed = new(StringComparer.Ordinal);

    /// <summary>The methods showing an earlier session's results, whose code is looked at again as their files are read.</summary>
    private readonly HashSet<TestNode> fromEarlier = new(ReferenceEqualityComparer.Instance);

    /// <summary>The methods this session has run, whose code is looked at again as their files are read too.</summary>
    private readonly HashSet<TestNode> ranHere = new(ReferenceEqualityComparer.Instance);

    /// <summary>A method's code as its file reads now (<see cref="TestFinder.CodeOf"/>); null where it is not known.</summary>
    public Func<TestNode, ulong?>? CodeOf { get; set; }

    private HashSet<TestState> outcomes = [];
    private Words emptyText = Words.Verbatim(string.Empty);
    private readonly List<TestSession> sessions = [];

    /// <summary>The session shown; null while every test is.</summary>
    private TestSession? shown;

    /// <summary>The session last shown, which Append to Session and Run Current Session take while every test is shown.</summary>
    private TestSession? lastShown;

    public TreeRows<TestNode> Rows { get; } = [];

    /// <summary>Tests were found, or a run began or ended: what shows their state follows.</summary>
    public event EventHandler? Updated;

    /// <summary>Results came in during a run, of which there may be thousands: worth following a moment later.</summary>
    public event EventHandler? ResultApplied;

    /// <summary>The grouping, the outcomes shown, the search, the sessions or the one shown changed.</summary>
    public event EventHandler? ViewChanged;

    /// <summary>The test sessions, in their tabs' order.</summary>
    public IReadOnlyList<TestSession> Sessions => sessions;

    /// <summary>The session the tree shows the tests of; null while it shows every test.</summary>
    public TestSession? Shown => shown;

    /// <summary>The session Append to Session adds to and Run Current Session runs: the one shown, else the one last shown.</summary>
    public TestSession? Current => shown ?? lastShown;

    /// <summary>The tree's top rows: its projects in the default grouping, else the first level's groups.</summary>
    public IReadOnlyList<TestNode> Roots { get; private set; } = [];

    /// <summary>Every test method once, in the tree's order, whatever it is grouped by.</summary>
    public IReadOnlyList<TestNode> Methods { get; private set; } = [];

    /// <summary>What the tests are grouped by above their classes, outermost first.</summary>
    public IReadOnlyList<TestGroupLevel> Grouping { get; private set; } = TestGroupings.Default;

    /// <summary>The outcomes whose tests are shown; every test is, while there are none.</summary>
    public IReadOnlySet<TestState> Outcomes => outcomes;

    /// <summary>What the tests shown have in their names, or the names of a row above them.</summary>
    public string Search { get; private set; } = string.Empty;

    /// <summary>The action the window offers beside <see cref="EmptyText"/>, with its title, set before it: none for most.</summary>
    public (string Action, Words Title)? EmptyOffer { get; set; }

    /// <summary>What the window says while the tree has no rows: why there are none yet.</summary>
    public Words EmptyText
    {
        get => emptyText;
        set
        {
            if (!emptyText.Equals(value))
            {
                emptyText = value;
                EmptyTextChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public event EventHandler? EmptyTextChanged;

    /// <summary>The tree for the test projects' tests, made again only when they changed. A row with the same place and
    /// name is the same row, so what was open or closed stays so, a chosen row stays chosen, and a test keeps its last
    /// results until it runs again.</summary>
    public void Load(IReadOnlyList<ProjectTests> tests)
    {
        List<ProjectTests> projects = [.. tests.DistinctBy(p => p.Project, StringComparer.Ordinal)];
        if (!projects.SequenceEqual(inputs) || !builtWith.SequenceEqual(Grouping))
        {
            inputs = projects;
            Build();
        }
        ShowRows();
        Updated?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Groups the tests by these levels: each row moves with its results, and whether it is open, to where the
    /// levels put it.</summary>
    public void Group(IEnumerable<TestGroupLevel> levels)
    {
        IReadOnlyList<TestGroupLevel> ordered = TestGroupings.Ordered(levels);
        if (ordered.SequenceEqual(Grouping))
        {
            return;
        }
        Grouping = ordered;
        Build();
        ShowRows();
        Updated?.Invoke(this, EventArgs.Empty);
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Shows only the tests with these outcomes (all of them for none), the rows above them opened.</summary>
    public void ShowOutcomes(IEnumerable<TestState> shown)
    {
        HashSet<TestState> next = [.. shown];
        if (next.SetEquals(outcomes))
        {
            return;
        }
        outcomes = next;
        OpenPassing();
        ShowRows();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Shows only the tests whose names, or the names of a row above them, have this text in them, ignoring case;
    /// the rows above them are opened.</summary>
    public void SearchFor(string text)
    {
        string trimmed = text.Trim();
        if (trimmed == Search)
        {
            return;
        }
        Search = trimmed;
        OpenPassing();
        ShowRows();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>How many tests are in each state, indexed by <see cref="TestState"/>: each data row of a method that has
    /// them, else each method, counted once whatever it is grouped by; of the session shown alone.</summary>
    public int[] Counts()
    {
        int[] counts = new int[Enum.GetValues<TestState>().Length];
        foreach (TestNode method in Methods)
        {
            if (method.Children.Count == 0)
            {
                Count(method);
                continue;
            }
            foreach (TestNode row in method.Children)
            {
                Count(row);
            }
        }
        return counts;

        void Count(TestNode test)
        {
            if (shown is null || shown.Holds(test))
            {
                counts[(int)test.State]++;
            }
        }
    }

    /// <summary>A new session of these tests, under this name or, where another has it, the name with a number after it;
    /// shown at once.</summary>
    public TestSession NewSession(string name, IEnumerable<SessionTest> tests)
    {
        string unique = name;
        for (int number = 2; sessions.Any(s => s.Name == unique); number++)
        {
            unique = string.Create(CultureInfo.InvariantCulture, $"{name} ({number})");
        }
        TestSession made = new(unique, tests);
        sessions.Add(made);
        ShowSession(made);
        return made;
    }

    /// <summary>Renames a session, the name with a number after it where another has it; the name it took.</summary>
    public string Rename(TestSession session, string name)
    {
        string unique = name;
        for (int number = 2; sessions.Any(s => s != session && s.Name == unique); number++)
        {
            unique = string.Create(CultureInfo.InvariantCulture, $"{name} ({number})");
        }
        session.Name = unique;
        ViewChanged?.Invoke(this, EventArgs.Empty);
        return unique;
    }

    /// <summary>Adds these tests to a session; false where it held them all already.</summary>
    public bool AddTo(TestSession session, IEnumerable<SessionTest> tests) => Changed(session, session.Add(tests));

    /// <summary>Takes these tests out of a session; false where it held none of them.</summary>
    public bool TakeOut(TestSession session, IEnumerable<SessionTest> tests) => Changed(session, session.Remove(tests));

    private bool Changed(TestSession session, bool changed)
    {
        if (changed)
        {
            if (session == shown)
            {
                OpenPassing();
                ShowRows();
            }
            ViewChanged?.Invoke(this, EventArgs.Empty);
        }
        return changed;
    }

    /// <summary>Closes a session, the one beside it shown where it was, every test where it was the last.</summary>
    public void CloseSession(TestSession session)
    {
        int at = sessions.IndexOf(session);
        if (at < 0)
        {
            return;
        }
        sessions.RemoveAt(at);
        TestSession? beside = sessions.Count == 0 ? null : sessions[Math.Min(at, sessions.Count - 1)];
        if (lastShown == session)
        {
            lastShown = beside;
        }
        if (shown == session)
        {
            ShowSession(beside);
            return;
        }
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Shows a session's tests alone, or every test for none; one shown is the one Append and Run Current take.</summary>
    public void ShowSession(TestSession? session)
    {
        shown = session is not null && sessions.Contains(session) ? session : null;
        lastShown = shown ?? lastShown;
        OpenPassing();
        ShowRows();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The sessions as the folder kept them, the one it showed shown again.</summary>
    public void Restore(IEnumerable<TestSession> kept, string? showing)
    {
        sessions.Clear();
        sessions.AddRange(kept);
        lastShown = sessions.FirstOrDefault(s => s.Name == showing) ?? sessions.LastOrDefault();
        shown = sessions.FirstOrDefault(s => s.Name == showing);
        OpenPassing();
        ShowRows();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>What a run of a session runs: each method it holds whole, and the data rows it holds of the others.</summary>
    public List<TestNode> RunsOf(TestSession session, IEnumerable<TestNode> methods) => [.. methods.SelectMany(session.Runs).Distinct()];

    /// <summary>Opens every row that has rows under it.</summary>
    public void ExpandAll()
    {
        foreach (TestNode node in Every())
        {
            node.IsExpanded |= node.HasChildren;
        }
        ShowRows();
    }

    /// <summary>Closes every row, leaving the top ones.</summary>
    public void CollapseAll()
    {
        foreach (TestNode node in Every())
        {
            node.IsExpanded = false;
        }
        ShowRows();
    }

    /// <summary>The code's tests of a file moved to other lines, nothing else of them changed: each row showing one takes it
    /// on its new line (what Go to Source and the details read), the tree made again nowhere. The tests loaded hold them so
    /// already (<see cref="TestFinder.Moved"/>).</summary>
    public void Move(string path, IReadOnlyDictionary<TestItem, TestItem> moved)
    {
        if (!byFile.TryGetValue(path, out List<TestNode>? methods))
        {
            return;
        }
        foreach (TestNode method in methods)
        {
            if (method.FromCode is { } was && moved.TryGetValue(was, out TestItem? now))
            {
                method.FromCode = now;
            }
        }
    }

    /// <summary>The row a test is shown by: its data row's, else its method's (the first, when it is under two groups).</summary>
    public TestNode? Node(TestItem test) => byKey.TryGetValue(test, out List<TestNode>? nodes) ? nodes[0] : null;

    /// <summary>An earlier session's results, by method identity: each method that has none of its own takes its own, as an
    /// earlier run's, now or once the tree shows it, until it runs again. A method shown without its target framework
    /// (its project not yet built for several) takes those of every framework it ran for.</summary>
    public void Keep(IReadOnlyDictionary<string, KeptRun> runs)
    {
        kept = new(runs, StringComparer.Ordinal);
        keptUnframed = new(StringComparer.Ordinal);
        foreach (string identity in kept.Keys.Where(k => !k.StartsWith('|')))
        {
            string unframed = identity[identity.IndexOf('|')..];
            if (!keptUnframed.TryGetValue(unframed, out List<string>? framed))
            {
                keptUnframed[unframed] = framed = [];
            }
            framed.Add(identity);
        }
        bool reshaped = false;
        foreach (TestNode method in Methods)
        {
            reshaped |= TakeKept(method);
        }
        foreach (TestNode root in Roots)
        {
            root.Recount();
        }
        if (reshaped || outcomes.Count > 0)
        {
            ShowRows();
        }
        Updated?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Looks at the code of each method showing a run's results again: whether it has changed since.</summary>
    public void CheckCode()
    {
        foreach (TestNode method in fromEarlier.Concat(ranHere))
        {
            method.CodeChanged = method.RanCode is { } ran && CodeOf?.Invoke(method) is { } now && now != ran;
        }
    }

    /// <summary>A method with no results of its own takes what was kept of it; whether it made rows.</summary>
    private bool TakeKept(TestNode method)
    {
        if (method.Results.Count > 0 || method.Identity is not { } identity || running.Contains(identity))
        {
            return false;
        }
        List<KeptRun> runs = KeptOf(kept, identity, out KeptRun? own) is not null ? [own!]
            : KeptOf(keptUnframed, identity, out List<string>? framed) is not null ? [.. framed!.Select(kept.GetValueOrDefault).OfType<KeptRun>()]
            : [];
        if (runs.Count == 0 || method.ProjectPath is not { } project)
        {
            return false;
        }
        bool reshaped = false;
        foreach (KeptRun run in runs)
        {
            // Rows in their names' order, as a runner's are shown.
            foreach (KeptResult result in run.Results.OrderBy(r => r.Row, StringComparer.Ordinal))
            {
                TestOutcome outcome = result.Outcome(project, run.Ran);
                (outcome.Row is { } name ? MadeRow(method, name, ref reshaped) : null)?.Add(outcome);
                method.Add(outcome);
            }
        }
        method.RanCode = runs.Select(r => r.Code).Distinct().Count() == 1 ? runs[0].Code : null;
        fromEarlier.Add(method);
        method.CodeChanged = method.RanCode is { } ran && CodeOf?.Invoke(method) is { } now && now != ran;
        return reshaped;
    }

    /// <summary>The key a map by kept identities has a method's under, and what it holds there; null where it has none.
    /// The identity is looked for as it is written, never made a string: a load or a run of thousands of methods asks for
    /// each.</summary>
    private static string? KeptOf<T>(Dictionary<string, T> map, TestIdentity identity, out T? found)
        where T : class
    {
        found = null;
        if (map.Count == 0)
        {
            return null;
        }
        int length = identity.KeptLength;
        char[]? rented = null;
        Span<char> into = length <= TestIdentity.OnStack ? stackalloc char[TestIdentity.OnStack] : (rented = ArrayPool<char>.Shared.Rent(length));
        identity.WriteKept(into);
        string? keptAs = map.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(into[..length], out string? actual, out found) ? actual : null;
        if (rented is not null)
        {
            ArrayPool<char>.Shared.Return(rented);
        }
        return keptAs;
    }

    /// <summary>The tests about to run go to running, each method waiting for as many outcomes as it runs tests and
    /// keeping its results of the data rows the run leaves out; the rows a method's last run made wait to be made again.</summary>
    public void Begin(IReadOnlyList<TestItem> tests)
    {
        Dictionary<TestNode, HashSet<TestItem>> methods = new(ReferenceEqualityComparer.Instance);
        List<TestNode> rows = [];
        foreach (TestItem test in tests)
        {
            foreach (TestNode node in byKey.GetValueOrDefault(test) ?? [])
            {
                TestNode method = node.Kind == TestNodeKind.Row ? node.Parent! : node;
                if (!methods.TryGetValue(method, out HashSet<TestItem>? keys))
                {
                    methods[method] = keys = new(TestItem.ById);
                }
                keys.Add(test);
                rows.AddRange(node.Kind == TestNodeKind.Row ? [node] : node.Children.Where(c => c.Item is null));
            }
        }
        foreach ((TestNode method, HashSet<TestItem> keys) in methods)
        {
            method.Begin(keys.Count, keys.Count < method.Items.Count ? keys : null);
            // What it says from now on is this session's: an earlier one's no longer stands for it.
            if (method.Identity is { } identity)
            {
                if (KeptOf(kept, identity, out KeptRun? _) is { } own)
                {
                    kept.Remove(own);
                }
                _ = KeptOf(keptUnframed, identity, out List<string>? framed);
                foreach (string each in framed ?? [])
                {
                    kept.Remove(each);
                }
            }
            fromEarlier.Remove(method);
            ranHere.Add(method);
            method.RanCode = CodeOf?.Invoke(method);
        }
        foreach (TestNode row in rows)
        {
            row.Begin(1);
        }
        running = [.. methods.Keys.Concat(rows).Where(n => n.Identity is not null).Select(n => n.Identity!.Value)];
        if (outcomes.Count > 0)
        {
            ShowRows();
        }
        Updated?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Outcomes as they come, each changing its rows, its methods and the groups above them, nothing else. A
    /// result naming a data row its test does not have (a theory whose rows its run makes) is that row's, made now.</summary>
    public void Apply(IEnumerable<TestOutcome> outcomes)
    {
        bool any = false;
        bool reshaped = false;
        foreach (TestOutcome outcome in outcomes)
        {
            foreach (TestNode node in byKey.GetValueOrDefault(outcome.Test) ?? [])
            {
                TestNode method = node.Kind == TestNodeKind.Row ? node.Parent! : node;
                TestNode? row = node.Kind == TestNodeKind.Row ? node : outcome.Row is { } name ? MadeRow(method, name, ref reshaped) : null;
                row?.Add(outcome);
                method.Add(outcome);
                any = true;
            }
        }
        // Shown by outcome, a test that has one now may come or go.
        if (reshaped || (any && this.outcomes.Count > 0))
        {
            ShowRows();
        }
        if (any)
        {
            ResultApplied?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The run is over: what it began and never heard of goes back to not run, and a row a method's run made
    /// before and did not make again goes. Grouped by duration, each test moves to its time's group.</summary>
    public void End()
    {
        bool reshaped = false;
        foreach (TestNode node in Every().Where(n => n.Identity is { } identity && running.Contains(identity)).ToList())
        {
            if (node is { Kind: TestNodeKind.Row, Item: null, Results.Count: 0 } stale && stale.Parent is { Results.Count: > 0 } method)
            {
                method.Children.Remove(stale);
                stale.Leave();
                method.RaiseShape();
                reshaped = true;
            }
            node.End();
        }
        running = [];
        if (Grouping.Contains(TestGroupLevel.Duration))
        {
            Build();
            reshaped = true;
        }
        if (reshaped || outcomes.Count > 0)
        {
            ShowRows();
        }
        Updated?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Opens or closes a row: only its rows below come or go, so the rows chosen stay chosen.</summary>
    public void Toggle(TestNode node)
    {
        if (!node.HasChildren)
        {
            return;
        }
        node.IsExpanded = !node.IsExpanded;
        Rows.Follow(node, () => Visible(node, includeSelf: false, Passing()));
    }

    /// <summary>Opens the rows that hold a node, so it is one of the rows shown.</summary>
    public void Reveal(TestNode node)
    {
        Stack<TestNode> closed = new();
        for (TestNode? above = node.Parent; above is not null; above = above.Parent)
        {
            if (!above.IsExpanded)
            {
                closed.Push(above);
            }
        }
        while (closed.TryPop(out TestNode? opening))
        {
            Toggle(opening);
        }
    }

    /// <summary>Every row of the tree, shown or not.</summary>
    private IEnumerable<TestNode> Every() => Trees.DepthFirst(Roots, n => n.Children);

    private void ShowRows()
    {
        HashSet<TestNode>? passing = Passing();
        CountShown(passing);
        Rows.Show([.. Roots.SelectMany(r => Visible(r, includeSelf: true, passing))]);
    }

    /// <summary>Gives each row with tests under it how many of them <paramref name="passing"/> lets through (every one for
    /// null), a test under two categories counted once by the groups above them.</summary>
    private void CountShown(HashSet<TestNode>? passing)
    {
        HashSet<TestIdentity>? seen = Grouping.Contains(TestGroupLevel.Category) ? [] : null;
        Stack<TestNode>? left = seen is null ? null : new();
        foreach (TestNode root in Roots)
        {
            Count(root);
        }

        int Count(TestNode node)
        {
            if (node.IsLeaf)
            {
                return Passes(node) ? 1 : 0;
            }
            int sum = 0;
            foreach (TestNode child in node.Children)
            {
                sum += Count(child);
            }
            node.ShownTests = seen is not null && left is not null && node.Kind is TestNodeKind.Project or TestNodeKind.Framework or TestNodeKind.Folder or TestNodeKind.Namespace
                ? Distinct(node, seen, left)
                : sum;
            return sum;
        }

        // A group the categories are under: each test once, by its identity.
        int Distinct(TestNode group, HashSet<TestIdentity> tests, Stack<TestNode> under)
        {
            tests.Clear();
            int unknown = 0;
            under.Push(group);
            while (under.TryPop(out TestNode? node))
            {
                if (!node.IsLeaf)
                {
                    foreach (TestNode child in node.Children)
                    {
                        under.Push(child);
                    }
                }
                else if (Passes(node) && node.Identity is { } identity)
                {
                    tests.Add(identity);
                }
                else if (Passes(node))
                {
                    unknown++;
                }
            }
            return tests.Count + unknown;
        }

        bool Passes(TestNode test) => passing is null || passing.Contains(test);
    }

    /// <summary>The rows the outcomes and search chosen let through: each test of the session shown with one of the
    /// outcomes whose name and those of the rows above it hold each word, and every row above such a test; null while every
    /// row is.</summary>
    private HashSet<TestNode>? Passing()
    {
        if (outcomes.Count == 0 && Search.Length == 0 && shown is null)
        {
            return null;
        }
        HashSet<TestNode> passing = new(ReferenceEqualityComparer.Instance);
        TestSession? session = this.shown;
        foreach (TestNode root in Roots)
        {
            Walk(root, TypedWords.Of(Search));
        }
        return passing;

        bool Walk(TestNode node, TypedWords wanted)
        {
            TypedWords left = wanted.Under(node.Name);
            bool shown = false;
            if (node.IsLeaf)
            {
                shown = left.IsEmpty && (outcomes.Count == 0 || outcomes.Contains(node.State)) && (session is null || session.Holds(node));
            }
            else
            {
                foreach (TestNode child in node.Children)
                {
                    shown |= Walk(child, left);
                }
            }
            if (shown)
            {
                passing.Add(node);
            }
            return shown;
        }
    }

    /// <summary>Opens the rows above every test the outcomes and search chosen let through, as a filtered tree shows them.</summary>
    private void OpenPassing()
    {
        foreach (TestNode leaf in Passing()?.Where(n => n.IsLeaf) ?? [])
        {
            for (TestNode? above = leaf.Parent; above is not null && !above.IsExpanded; above = above.Parent)
            {
                above.IsExpanded = true;
            }
        }
    }

    /// <summary>The tree from the tests as last loaded, grouped by the levels chosen, the rows of the tree before taken
    /// again where they are the same: by their place, else (a class, method or data row moved by a regrouping) by their
    /// test. A test a runner found in a file whose code no longer declares its method was renamed or removed since the
    /// build, and is left out; one in a file the code was not read from (an inherited test's base, a test of an attribute
    /// the code's reading does not know) stays.</summary>
    private void Build()
    {
        builtWith = Grouping;
        Dictionary<TestPlace, TestNode> before = [];
        Dictionary<TestIdentity, TestNode> earlier = [];
        foreach (TestNode old in Every())
        {
            before[old.Place] = old;
            if (old.Identity is { } identity)
            {
                earlier.TryAdd(identity, old);
            }
        }
        List<Placed> placed = [];
        foreach (Entry entry in Entries())
        {
            foreach (List<Segment> path in Paths(entry, earlier))
            {
                placed.Add(new Placed(entry, path, Class(entry)));
            }
        }
        placed.Sort(Compare);

        Dictionary<TestPlace, TestNode> made = [];
        HashSet<TestNode> taken = new(ReferenceEqualityComparer.Instance);
        HashSet<TestNode> hadChildren = new(ReferenceEqualityComparer.Instance);
        Dictionary<TestNode, List<TestNode>> runRows = new(ReferenceEqualityComparer.Instance);
        Dictionary<TestIdentity, TestNode> first = [];
        List<(TestNode Copy, TestNode Of)> copies = [];
        Dictionary<TestItem, List<TestNode>> keyed = new(TestItem.ById);
        Dictionary<string, List<TestNode>> files = new(StringComparer.Ordinal);
        List<TestNode> roots = [];
        List<TestNode> methods = [];
        foreach ((Entry entry, List<Segment> path, (string Label, string Full) type) in placed)
        {
            TestNode? parent = null;
            foreach (Segment segment in path)
            {
                parent = Node(parent, segment.Kind, segment.Name, null, segment.Id, said: segment.Said);
            }
            TestNode @class = Node(parent, TestNodeKind.Class, type.Label, new TestIdentity(entry.IdentityFramework, entry.Project.Project, type.Full, OfClass: true));
            bool reused = false;
            TestNode method = Node(@class, TestNodeKind.Method, entry.Name, entry.Identity, reusing: _ => reused = true);
            method.Framework = entry.Several ? entry.Framework : null;
            method.FromCode = entry.FromCode;
            if (entry.FromCode?.Path is { } file)
            {
                if (!files.TryGetValue(file, out List<TestNode>? declared))
                {
                    files[file] = declared = [];
                }
                declared.Add(method);
            }
            if (first.TryAdd(entry.Identity, method))
            {
                methods.Add(method);
            }
            else if (!reused)
            {
                copies.Add((method, first[entry.Identity]));
            }
            foreach (TestItem test in entry.Items.OrderBy(t => t.Row ?? entry.Named.GetValueOrDefault(t), StringComparer.Ordinal))
            {
                method.Items.Add(test);
                TestNode shows = method;
                if ((test.Row ?? entry.Named.GetValueOrDefault(test)) is { } row)
                {
                    shows = Node(method, TestNodeKind.Row, row, entry.Identity with { Row = row });
                    shows.Item = test;
                }
                if (!keyed.TryGetValue(test, out List<TestNode>? nodes))
                {
                    keyed[test] = nodes = [];
                }
                nodes.Add(shows);
            }
        }
        // The rows a run made stay under their method until it runs again, unless a runner has found the row since.
        HashSet<TestNode> restored = new(ReferenceEqualityComparer.Instance);
        foreach ((TestNode method, List<TestNode> rows) in runRows)
        {
            foreach (TestNode row in rows.Where(r => r.Item is null && !method.Children.Contains(r)))
            {
                method.Children.Add(row);
                row.Reparent(method);
                restored.Add(row);
            }
        }
        // A method that has not run in this session shows what an earlier one's run left, until it runs.
        HashSet<TestNode> shown = new(methods, ReferenceEqualityComparer.Instance);
        fromEarlier.RemoveWhere(m => !shown.Contains(m));
        ranHere.RemoveWhere(m => !shown.Contains(m));
        foreach (TestNode method in methods)
        {
            TakeKept(method);
        }
        // A test shown again under another group has its results there too, and the rows its run made.
        foreach ((TestNode copy, TestNode of) in copies)
        {
            copy.CopyFrom(of);
            foreach (TestNode row in of.Children)
            {
                if (copy.Children.FirstOrDefault(c => c.Name == row.Name) is { } same)
                {
                    same.CopyFrom(row);
                }
                else
                {
                    TestNode copied = new(TestNodeKind.Row, row.Name, copy) { Identity = row.Identity };
                    copied.CopyFrom(row);
                    copy.Children.Add(copied);
                }
            }
        }
        foreach (TestNode left in before.Values.Where(n => !taken.Contains(n) && !restored.Contains(n)))
        {
            left.Leave();
        }
        foreach (TestNode node in made.Values.Where(n => n.HasChildren != hadChildren.Contains(n)))
        {
            node.RaiseShape();
        }
        foreach (TestNode root in roots)
        {
            root.Recount();
        }
        Roots = roots;
        Methods = methods;
        byKey = keyed;
        byFile = files;

        // The place's node: this build's, else the one before there, else the same test's elsewhere (emptied), else a new one.
        TestNode Node(TestNode? parent, TestNodeKind kind, string name, TestIdentity? identity, string? project = null, Action<TestNode>? reusing = null,
            Words? said = null)
        {
            TestPlace place = new(parent, kind, name, project, identity);
            if (made.TryGetValue(place, out TestNode? node))
            {
                return node;
            }
            node = before.TryGetValue(place, out TestNode? there) && Fits(there) ? there
                : identity is { } its && earlier.TryGetValue(its, out TestNode? elsewhere) && Fits(elsewhere) ? elsewhere
                : null;
            if (node is null)
            {
                node = new TestNode(kind, name, parent) { Identity = identity, Project = project };
            }
            else
            {
                taken.Add(node);
                reusing?.Invoke(node);
                if (node.HasChildren)
                {
                    hadChildren.Add(node);
                    if (kind == TestNodeKind.Method && node.Children.Any(c => c.Item is null))
                    {
                        runRows[node] = [.. node.Children.Where(c => c.Item is null)];
                    }
                }
                node.Reparent(parent);
            }
            node.Children.Clear();
            node.Items.Clear();
            node.FromCode = null;
            node.Item = null;
            node.Said = said ?? Words.Verbatim(name);
            made[place] = node;
            if (parent is null)
            {
                roots.Add(node);
            }
            else
            {
                parent.Children.Add(node);
            }
            return node;

            bool Fits(TestNode candidate) => !taken.Contains(candidate) && candidate.Kind == kind && candidate.Name == name;
        }
    }

    /// <summary>Each project's test methods, a multi-targeted project's once for each framework: the code's tests and the
    /// runner's merged on their method. A runner's test named by a case name the code gives a method (NUnit's TestName) is
    /// a row of that method, named as the runner shows it.</summary>
    private List<Entry> Entries()
    {
        List<Entry> entries = [];
        Dictionary<TestIdentity, Entry> byIdentity = [];
        Dictionary<string, int> frameworks = new(StringComparer.Ordinal);
        for (int order = 0; order < inputs.Count; order++)
        {
            ProjectTests project = inputs[order];
            Dictionary<string, TestItem> cases = new(StringComparer.Ordinal);
            foreach (TestItem declared in project.Code.Tests.Where(t => t.Cases.Count > 0))
            {
                string type = declared.Method[..(declared.Method.LastIndexOf('.') + 1)];
                foreach (string name in declared.Cases)
                {
                    cases.TryAdd(type + name, declared);
                }
            }
            bool several = project.Discovered.Count > 1;
            IEnumerable<(string? Framework, IReadOnlyList<TestItem> Found)> tops = several
                ? project.Discovered.Select(s => ((string?)s.Framework, s.Tests))
                : [(project.Discovered.Count == 1 ? project.Discovered[0].Framework : project.DeclaredFramework, project.Discovered.Count == 1 ? project.Discovered[0].Tests : [])];
            foreach ((string? framework, IReadOnlyList<TestItem> found) in tops)
            {
                if (framework is not null)
                {
                    frameworks.TryAdd(framework, frameworks.Count);
                }
                IEnumerable<TestItem> kept = found.Where(t => t.Path is null || !project.Code.MethodsByFile.TryGetValue(t.Path, out IReadOnlySet<string>? declared)
                    || declared.Contains(t.Method[(t.Method.LastIndexOf('.') + 1)..]) || cases.ContainsKey(t.Method));
                foreach (TestItem test in kept.Concat(project.Code.Tests))
                {
                    TestItem? named = test.Framework is not null && test.Row is null && cases.TryGetValue(test.Method, out TestItem? owner) ? owner : null;
                    string method = named?.Method ?? test.Method;
                    TestIdentity identity = new(several ? framework : null, project.Project, method);
                    if (!byIdentity.TryGetValue(identity, out Entry? entry))
                    {
                        entry = new Entry(project, order, framework, several, method, identity, entries.Count, frameworks);
                        byIdentity[identity] = entry;
                        entries.Add(entry);
                    }
                    if (test.Framework is null)
                    {
                        entry.FromCode ??= test;
                    }
                    else
                    {
                        entry.Items.Add(test);
                        if (named is not null)
                        {
                            entry.Named[test] = TestItem.Shown(test.Method, test.DisplayName);
                        }
                    }
                }
            }
        }
        return entries;
    }

    /// <summary>The groups a method is under, outermost first, one list for each place it is in: as many as its categories,
    /// grouped by them. Its framework, when its project has several, is under its project unless it is a level itself.</summary>
    private List<List<Segment>> Paths(Entry entry, Dictionary<TestIdentity, TestNode> earlier)
    {
        List<List<Segment>> paths = [[]];
        foreach (TestGroupLevel level in Grouping)
        {
            switch (level)
            {
                case TestGroupLevel.TargetFramework when entry.Framework is { } framework:
                    Add(new Segment(TestNodeKind.Framework, framework, entry.FrameworkRank));
                    break;
                case TestGroupLevel.Project:
                    Add(new Segment(TestNodeKind.Project, entry.Project.Name, entry.Order, entry.Project.Project));
                    if (entry.Several && !Grouping.Contains(TestGroupLevel.TargetFramework))
                    {
                        Add(new Segment(TestNodeKind.Framework, entry.Framework!, entry.FrameworkRank));
                    }
                    break;
                case TestGroupLevel.FileSystem:
                    foreach (string folder in Folders(entry))
                    {
                        Add(new Segment(TestNodeKind.Folder, folder, 0));
                    }
                    break;
                case TestGroupLevel.Namespace when Split(entry.Method).Namespace is { Length: > 0 } space:
                    Add(new Segment(TestNodeKind.Namespace, space, 0));
                    break;
                case TestGroupLevel.Category:
                    List<string> categories = [.. TestGroupings.Categories(entry.FromCode?.Traits ?? entry.Items.SelectMany(i => i.Traits)).Distinct(StringComparer.Ordinal)];
                    paths = categories.Count == 0
                        ? [.. paths.Select(p => (List<Segment>)[.. p, new Segment(TestNodeKind.Category, TestGroupings.Uncategorized, 1, Said: TestGroupings.UncategorizedSaid)])]
                        : [.. paths.SelectMany(p => categories.Select(c => (List<Segment>)[.. p, new Segment(TestNodeKind.Category, c, 0)]))];
                    break;
                case TestGroupLevel.Duration:
                    TestNode? ran = earlier.GetValueOrDefault(entry.Identity);
                    (string grade, Words said, int rank) = TestGroupings.Grade(ran is { Results.Count: > 0 } ? ran.Duration : (TimeSpan?)null);
                    Add(new Segment(TestNodeKind.Duration, grade, rank, Said: said));
                    break;
            }
        }
        return paths;

        void Add(Segment segment)
        {
            foreach (List<Segment> path in paths)
            {
                path.Add(segment);
            }
        }
    }

    /// <summary>The folders from a method's project to its file, as the File System grouping nests them.</summary>
    private static IEnumerable<string> Folders(Entry entry)
    {
        string? file = entry.FromCode?.Path ?? entry.Items.FirstOrDefault(i => i.Path is not null)?.Path;
        string root = Path.GetDirectoryName(entry.Project.Project)!;
        if (file is null || Path.GetDirectoryName(file) is not { } folder || !PathNames.IsUnder(folder, root))
        {
            return [];
        }
        return Path.GetRelativePath(root, folder).Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>A method's class as its row names it and its full name: the namespace a level above says it, else the
    /// name has it; a multi-targeted project's framework, when no level above says it, after it.</summary>
    private (string Label, string Full) Class(Entry entry)
    {
        (string space, string type, _) = Split(entry.Method);
        string full = space.Length == 0 ? type : $"{space}.{type}";
        string label = Grouping.Contains(TestGroupLevel.Namespace) ? type : full;
        bool frameworkAbove = Grouping.Contains(TestGroupLevel.TargetFramework) || Grouping.Contains(TestGroupLevel.Project);
        return (entry.Several && !frameworkAbove ? $"{label} ({entry.Framework})" : label, full);
    }

    /// <summary>Groups before what is not grouped there, each kind of group by its rank and then its name; then classes by
    /// name, a nested type after its outer type's methods ('/' sorts after '.', where '+' sorts before), and methods.</summary>
    private static int Compare(Placed a, Placed b)
    {
        for (int at = 0; at < Math.Min(a.Path.Count, b.Path.Count); at++)
        {
            (Segment x, Segment y) = (a.Path[at], b.Path[at]);
            int order = x.Kind != y.Kind ? ((int)x.Kind).CompareTo((int)y.Kind)
                : x.Rank != y.Rank ? x.Rank.CompareTo(y.Rank)
                : string.CompareOrdinal(x.Name, y.Name);
            if (order != 0)
            {
                return order;
            }
        }
        if (a.Path.Count != b.Path.Count)
        {
            return b.Path.Count.CompareTo(a.Path.Count);
        }
        int byClass = string.CompareOrdinal(a.Class.Label.Replace('+', '/'), b.Class.Label.Replace('+', '/'));
        int byName = byClass != 0 ? byClass : string.CompareOrdinal(a.Entry.Name, b.Entry.Name);
        return byName != 0 ? byName : a.Entry.Index.CompareTo(b.Entry.Index);
    }

    /// <summary>A row made by a method's run: the one made before by that name, else a new one, under the method.</summary>
    private static TestNode MadeRow(TestNode method, string name, ref bool reshaped)
    {
        foreach (TestNode child in method.Children)
        {
            if (child.Name == name)
            {
                return child;
            }
        }
        TestNode row = new(TestNodeKind.Row, name, method) { Identity = method.Identity is { } identity ? identity with { Row = name } : null };
        method.Children.Add(row);
        method.RaiseShape();
        // One more test the groups above it count, though its method is closed.
        reshaped = true;
        return row;
    }

    private static IEnumerable<TestNode> Visible(TestNode node, bool includeSelf, HashSet<TestNode>? passing)
    {
        if (passing is not null && !passing.Contains(node))
        {
            yield break;
        }
        if (includeSelf)
        {
            yield return node;
        }
        if (!node.IsExpanded)
        {
            yield break;
        }
        foreach (TestNode child in node.Children)
        {
            foreach (TestNode shown in Visible(child, includeSelf: true, passing))
            {
                yield return shown;
            }
        }
    }

    /// <summary>"A.B.Class.Method" as its namespace, class and method.</summary>
    internal static (string Namespace, string Class, string Method) Split(string method)
    {
        int last = method.LastIndexOf('.');
        if (last < 0)
        {
            return (string.Empty, string.Empty, method);
        }
        string type = method[..last];
        int owner = type.LastIndexOf('.');
        return owner < 0 ? (string.Empty, type, method[(last + 1)..]) : (type[..owner], type[(owner + 1)..], method[(last + 1)..]);
    }

    /// <summary>A test method of a project, under one of its target frameworks when it has several: what the code
    /// declares and what a runner found of it.</summary>
    private sealed class Entry(ProjectTests project, int order, string? framework, bool several, string method, TestIdentity identity, int index, Dictionary<string, int> frameworks)
    {
        public ProjectTests Project { get; } = project;

        /// <summary>The project's place among the test projects.</summary>
        public int Order { get; } = order;

        /// <summary>The target framework it was found under, or the one its project names; null when neither is known.</summary>
        public string? Framework { get; } = framework;

        /// <summary>Whether its project is built for several frameworks, each with its own tests.</summary>
        public bool Several { get; } = several;

        public string? IdentityFramework => Several ? Framework : null;

        public int FrameworkRank => Framework is null ? 0 : frameworks[Framework];

        public string Method { get; } = method;

        public string Name => Split(Method).Method;

        public TestIdentity Identity { get; } = identity;

        /// <summary>Its place among the methods as found, the last word in their order.</summary>
        public int Index { get; } = index;

        public TestItem? FromCode { get; set; }

        public List<TestItem> Items { get; } = [];

        /// <summary>The rows of its tests a runner names by a case name its code gives (<see cref="TestItem.Cases"/>).</summary>
        public Dictionary<TestItem, string> Named { get; } = new(ReferenceEqualityComparer.Instance);
    }

    /// <summary>A group a method is under: its kind, its name, its place among its kind's (a project's among the test
    /// projects), what tells it apart where its name does not (a project's file), and the words of a group Passenger names.</summary>
    private readonly record struct Segment(TestNodeKind Kind, [VerbatimWords("a test's or a group's name, a group's said by its words")] string Name, int Rank, string? Id = null, Words? Said = null);

    private sealed record Placed(Entry Entry, List<Segment> Path, (string Label, string Full) Class);
}

/// <summary>A class's, method's or data row's test as the tree knows it, whatever groups it is under: its project, its
/// target framework where the project is built for several, its full name and its data row's name. It holds the
/// project's own path and the test's own names, so thousands of rows copy none of them.</summary>
internal readonly record struct TestIdentity(string? Framework, string Project, string Name, string? Row = null, bool OfClass = false)
{
    /// <summary>The longest kept identity written on the stack; a longer one is written into a rented array.</summary>
    public const int OnStack = 512;

    /// <summary>A method's identity as the folder's state keeps its results by (<see cref="TestResultsState"/>).</summary>
    public string Kept => $"{Framework}|{Project}::{Name}";

    /// <summary>The length of its <see cref="Kept"/>.</summary>
    public int KeptLength => (Framework?.Length ?? 0) + 1 + Project.Length + 2 + Name.Length;

    /// <summary>Its <see cref="Kept"/> written into <paramref name="into"/>, which <see cref="KeptLength"/> fits.</summary>
    public void WriteKept(Span<char> into) => _ = into.TryWrite($"{Framework}|{Project}::{Name}", out _);
}

/// <summary>Where a row of the tree is, by which a load finds it again: its parent row, its kind, its name and what tells
/// it apart where its name does not (a project row's file, a class's, method's or data row's test).</summary>
internal readonly record struct TestPlace(TestNode? Parent, TestNodeKind Kind, string Name, string? Project, TestIdentity? Identity);
