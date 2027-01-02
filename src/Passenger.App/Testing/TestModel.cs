using System.Buffers;
using Passenger.Core;

namespace Passenger.App.Testing;

/// <summary>Where a test or a group of them stands.</summary>
public enum TestState
{
    NotRun,
    Running,
    Passed,
    Failed,
    Skipped,
}

/// <summary>A test as the IDE knows it, whoever found it: the code (a method with a test attribute) or a runner's
/// discovery, which finds each of a theory's data rows too. Its id is its project and full name, and a data row's name,
/// so the same test found again, or found by the other, is the same test and a run's results land where the code put
/// it. A runner's tests carry the target framework they were built for, which the id leaves out.</summary>
public sealed record TestItem(string Project, string FullyQualifiedName, string DisplayName)
{
    /// <summary>The target framework of the assembly a runner found it in; null for a test found in the code.</summary>
    public string? Framework { get; init; }

    /// <summary>A data row's name as the tree shows it under its method ("Doubles(value: 1, twice: 2)"); null for a
    /// test that is its method.</summary>
    public string? Row { get; init; }

    public string? Path { get; init; }

    /// <summary>The file declaring a test its <see cref="Path"/> inherits, whose lines a failure's are; null for a test declared
    /// where it is.</summary>
    public string? DeclaredIn { get; init; }

    /// <summary>The line its name is on, from one; zero when unknown.</summary>
    public int Line { get; init; }

    /// <summary>Whether its <see cref="Line"/> counts the file's lines as its compiler does (a runner's, read from the test's
    /// PDB, or a <c>#line</c> directive's), where a break only the compiler counts moves it, rather than as the editor does.</summary>
    public bool Compiled { get; init; }

    /// <summary>Its traits, categories included, as name and value.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Traits { get; init; } = [];

    /// <summary>The names a test found in the code gives its cases (NUnit's TestName), which a runner names them by in
    /// place of the method's.</summary>
    public IReadOnlyList<string> Cases { get; init; } = [];

    /// <summary>Whether its code marks it explicit (xUnit's Explicit = true, NUnit's and TUnit's [Explicit]), which its
    /// framework runs only when asked for alone or with other explicit tests; false for a runner's test.</summary>
    public bool Explicit { get; init; }

    /// <summary>The method it is or runs: its full name without the arguments NUnit names a case or a fixture's
    /// instance by.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Method => MethodOf(FullyQualifiedName);

    /// <summary>The id of the method it is or belongs to, which a test found in the code has as its own.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string MethodId => $"{Project}::{Method}";

    [System.Text.Json.Serialization.JsonIgnore]
    public string Id => Row is null ? MethodId : $"{MethodId}::{Row}";

    /// <summary>Tests alike where the tree keeps them: by their id under the target framework they ran for. A map of
    /// thousands of tests is keyed by the tests themselves through it, holding no key of its own for each.</summary>
    internal static IEqualityComparer<TestItem> ById { get; } = new IdComparer();

    /// <summary>Whether a filter of tests' full names names a test rather than its group: where it is last found in the
    /// test's full name it reaches the test's own name, past its type's.</summary>
    public static bool FilterNames(string filter, string fullName)
    {
        int at = fullName.LastIndexOf(filter, StringComparison.OrdinalIgnoreCase);
        return filter.Length > 0 && at >= 0 && at + filter.Length > fullName.LastIndexOf('.') + 1;
    }

    /// <summary>"A.B.Class.Method(1, 2)" as "A.B.Class.Method", and a fixture's instance's "A.B.Fixture(1).Method" or
    /// "A.B.Fixture&lt;Int32&gt;.Method" as "A.B.Fixture.Method".</summary>
    public static string MethodOf(string fullyQualifiedName) =>
        fullyQualifiedName.AsSpan().IndexOfAny('(', '<') < 0 ? fullyQualifiedName
            : string.Create(Unargued(fullyQualifiedName, []), fullyQualifiedName, (into, name) => Unargued(name, into));

    /// <summary>The data row a runner's name for a test or a result says it is, as the tree names it: a fixture's
    /// instance's class and method ("Fixture(1).Method(2)"), else its display name less its type's ("Doubles(value: 1)"
    /// for xUnit, "Doubles(1)" for NUnit, "Doubles (1)" for MSTest); null for a test that is its method, whose name is the
    /// method's or has no arguments.</summary>
    public static string? RowOf(string fullyQualifiedName, string displayName)
    {
        if (Instance(fullyQualifiedName, displayName) is { } instance)
        {
            return instance;
        }
        string method = MethodOf(fullyQualifiedName);
        int dot = method.LastIndexOf('.');
        string shown = Shown(method, displayName);
        return shown == method[(dot + 1)..] || shown == method || (!shown.Contains('(', StringComparison.Ordinal) && method.Length == fullyQualifiedName.Length) ? null : shown;
    }

    /// <summary>A display name less the type its method's full name begins with ("Doubles(value: 1)" of
    /// "A.B.Class.Doubles(value: 1)"): a data row's name as the tree shows it.</summary>
    public static string Shown(string method, string displayName)
    {
        int dot = method.LastIndexOf('.');
        return dot > 0 && displayName.StartsWith(method[..(dot + 1)], StringComparison.Ordinal) ? displayName[(dot + 1)..] : displayName;
    }

    /// <summary>A test as runners name it, in the class of the fixture running it and its display name its own ("A.B.F(1).Sums"
    /// or "A.B.Derived.Sums" shown "Sums"), where NUnit's runner (from adapter 6.4) locates it by the class declaring its
    /// method and writes the fixture's class before its display name, from the namespace of the class declaring it or whole
    /// from another ("A.B.F.Sums" shown "F(1).Sums" of "A.B.F(1).Sums", "A.B.Base.Sums" shown "Derived.Sums" of
    /// "A.B.Derived.Sums"), the fixtures its other tests say (<see cref="Fixtures"/>) placing a case named otherwise.</summary>
    public static (string FullName, string DisplayName) Instanced(string runnerName, string fullName, string displayName, IReadOnlySet<string>? fixtures = null)
    {
        (int type, int named) = LastDots(fullName);
        int dot = Declared(runnerName, fullName, named) is null ? Fixture(runnerName, fullName, displayName, type, named, fixtures, guess: true) : -1;
        return dot <= 0 ? (fullName, displayName) : (string.Concat(runnerName.AsSpan(0, dot), fullName.AsSpan(named)), runnerName[(dot + 1)..]);
    }

    /// <summary>The classes of the fixtures running a runner's tests where a test's names leave no doubt of its fixture: a test
    /// of the class declaring it, of an instance of that class, or named by its method; by which <see cref="Instanced"/>
    /// places a case of one of them named otherwise.</summary>
    public static IReadOnlySet<string> Fixtures(IEnumerable<(string RunnerName, string FullName, string DisplayName)> tests)
    {
        HashSet<string> fixtures = new(StringComparer.Ordinal);
        HashSet<string>.AlternateLookup<ReadOnlySpan<char>> known = fixtures.GetAlternateLookup<ReadOnlySpan<char>>();
        foreach ((string runnerName, string fullName, string displayName) in tests)
        {
            (int type, int named) = LastDots(fullName);
            int end = Declared(runnerName, fullName, named) switch
            {
                true => named,
                false => -1,
                null => Fixture(runnerName, fullName, displayName, type, named, null, guess: false),
            };
            if (end > 0 && !known.Contains(runnerName.AsSpan(0, end)))
            {
                fixtures.Add(runnerName[..end]);
            }
        }
        return fixtures;
    }

    /// <summary>Whether a runner's name is of a test of the class its location names (<paramref name="named"/> the dot
    /// before the method's name), that class's own; false for a location naming no class alone; null for another's.</summary>
    private static bool? Declared(string runnerName, string fullName, int named) =>
        named <= 0 || fullName.AsSpan(0, named).IndexOfAny('(', '<') >= 0 ? false
            : runnerName.Length > named && runnerName[named] == '.' && runnerName.AsSpan().StartsWith(fullName.AsSpan(0, named), StringComparison.Ordinal) ? true
            : null;

    /// <summary>The dot ending the class of the fixture running a test of another class's method in a runner's name of it, as
    /// NUnit's runner names one ("A.B.Derived" of "A.B.Derived.Two.Is.Two"): past an instance of the class declaring the
    /// method, else before a last name that is the method's, else past one of the <paramref name="fixtures"/>; else, as no
    /// name says where a case's own begins, a <paramref name="guess"/>: past a class directly in the declaring class's
    /// namespace where the name is under it, else before its last name; -1 for none.</summary>
    private static int Fixture(string runnerName, string fullName, string displayName, int type, int named, IReadOnlySet<string>? fixtures, bool guess)
    {
        int space = runnerName.AsSpan().StartsWith(fullName.AsSpan(0, type + 1), StringComparison.Ordinal) ? type + 1 : -1;
        if (!displayName.AsSpan().SequenceEqual(runnerName.AsSpan(Math.Max(space, 0))))
        {
            return -1;
        }
        if (runnerName.Length > named && runnerName[named] is '(' or '<' && runnerName.AsSpan().StartsWith(fullName.AsSpan(0, named), StringComparison.Ordinal))
        {
            return Within(DotAfter(runnerName, named), runnerName);
        }
        int last = LastDots(runnerName).Method;
        ReadOnlySpan<char> method = fullName.AsSpan(named + 1);
        ReadOnlySpan<char> lastName = runnerName.AsSpan(last + 1);
        if (last > 0 && lastName.StartsWith(method, StringComparison.Ordinal) && Unargued(lastName, []) == method.Length)
        {
            return Within(last, runnerName);
        }
        for (int at = fixtures is null ? -1 : DotAfter(runnerName, 0); at > 0; at = DotAfter(runnerName, at + 1))
        {
            if (fixtures!.Contains(runnerName[..at]))
            {
                return Within(at, runnerName);
            }
        }
        return !guess ? -1 : Within(space < 0 ? last : DotAfter(runnerName, space), runnerName);
    }

    /// <summary>A dot found in a runner's name where a name follows it; -1 for none.</summary>
    private static int Within(int dot, string runnerName) => dot > 0 && dot < runnerName.Length - 1 ? dot : -1;

    /// <summary>The first dot of a name outside its argument lists from a place in it on; -1 for none.</summary>
    private static int DotAfter(ReadOnlySpan<char> name, int from)
    {
        (int Depth, char Quote) inside = default;
        for (int at = from; at < name.Length; at++)
        {
            if (Outside(name, ref at, ref inside) && name[at] == '.')
            {
                return at;
            }
        }
        return -1;
    }

    /// <summary>A test its framework names in place of its method (NUnit's SetName and TestName) as a row of that method: the
    /// method's full name in the class the runner names ("A.B.Sums" of "A.B.Two.Plus" shown "Two.Plus", of method Sums;
    /// "A.B.F(1).Sums" of "A.B.F(1).Two" shown "Two"), and the row; null for a test named by its method, or by a name that
    /// is no class's and the display name's. A name given may hold dots: only the display name says where it begins, but
    /// where it is the full name itself.</summary>
    public static (string Name, string Row)? NamedCase(string runnerName, string displayName, string method)
    {
        int end = runnerName == displayName ? LastDots(runnerName).Method
            : runnerName.EndsWith(displayName, StringComparison.Ordinal) ? runnerName.Length - displayName.Length - 1 : -1;
        if (end <= 0 || runnerName[end] != '.')
        {
            return null;
        }
        string name = string.Concat(runnerName.AsSpan(0, end + 1), method);
        return SameMethod(name, runnerName) ? null : (name, RowOf(name, displayName) ?? Shown(MethodOf(name), displayName));
    }

    /// <summary>A test of a fixture's instance, its class named with the arguments or type arguments it was made with, as
    /// its class from its full name and its method from its display name, which alone holds a case's arguments on the
    /// Testing Platform ("Fixture(1).Method(2)" of "A.B.Fixture(1).Method" shown "Method(2)", or shown so already); null for
    /// any other.</summary>
    private static string? Instance(string fullyQualifiedName, string displayName)
    {
        (int type, int method) = LastDots(fullyQualifiedName);
        if (method <= 0 || fullyQualifiedName.AsSpan(type + 1, method - type - 1).IndexOfAny('(', '<') < 0)
        {
            return null;
        }
        ReadOnlySpan<char> instance = fullyQualifiedName.AsSpan(type + 1, method - type);
        return displayName.AsSpan().StartsWith(fullyQualifiedName.AsSpan(0, method + 1), StringComparison.Ordinal)
            ? displayName[(type + 1)..]
            : displayName.AsSpan().StartsWith(instance, StringComparison.Ordinal) ? displayName : string.Concat(instance, displayName);
    }

    /// <summary>The last two dots of a name outside its argument lists, those before a type's and a method's names; -1 for one
    /// it lacks.</summary>
    private static (int Type, int Method) LastDots(ReadOnlySpan<char> name)
    {
        int type = -1;
        int method = -1;
        (int Depth, char Quote) inside = default;
        for (int at = 0; at < name.Length; at++)
        {
            if (Outside(name, ref at, ref inside) && name[at] == '.')
            {
                (type, method) = (method, at);
            }
        }
        return (type, method);
    }

    /// <summary>The longest method name compared on the stack; a longer one is written into a rented array.</summary>
    private const int OnStack = 256;

    /// <summary>Whether two runners' names are of one <see cref="Method"/>, never made a string.</summary>
    private static bool SameMethod(string x, string y)
    {
        if (x.AsSpan().IndexOfAny('(', '<') < 0 && y.AsSpan().IndexOfAny('(', '<') < 0)
        {
            return string.Equals(x, y, StringComparison.Ordinal);
        }
        int length = Unargued(x, []);
        if (Unargued(y, []) != length)
        {
            return false;
        }
        char[]? rented = null;
        Span<char> both = length <= OnStack ? stackalloc char[2 * OnStack] : (rented = ArrayPool<char>.Shared.Rent(2 * length));
        _ = Unargued(x, both[..length]);
        _ = Unargued(y, both.Slice(length, length));
        bool same = both[..length].SequenceEqual(both.Slice(length, length));
        if (rented is not null)
        {
            ArrayPool<char>.Shared.Return(rented);
        }
        return same;
    }

    /// <summary>The hash of a runner's name's <see cref="Method"/>, never made a string.</summary>
    private static int MethodHash(string name)
    {
        if (name.AsSpan().IndexOfAny('(', '<') < 0)
        {
            return string.GetHashCode(name.AsSpan());
        }
        int length = Unargued(name, []);
        char[]? rented = null;
        Span<char> into = length <= OnStack ? stackalloc char[OnStack] : (rented = ArrayPool<char>.Shared.Rent(length));
        _ = Unargued(name, into[..length]);
        int hash = string.GetHashCode(into[..length]);
        if (rented is not null)
        {
            ArrayPool<char>.Shared.Return(rented);
        }
        return hash;
    }

    /// <summary>The length of a runner's name less its argument lists ("(1, \"a)\")", "&lt;Int32&gt;"), wherever they are,
    /// that much written into <paramref name="into"/> as far as it holds; a list never closed takes the rest of the name.</summary>
    private static int Unargued(ReadOnlySpan<char> name, Span<char> into)
    {
        int written = 0;
        (int Depth, char Quote) inside = default;
        for (int at = 0; at < name.Length; at++)
        {
            if (Outside(name, ref at, ref inside))
            {
                if (written < into.Length)
                {
                    into[written] = name[at];
                }
                written++;
            }
        }
        return written;
    }

    /// <summary>Whether a name's character is outside its argument lists, counting the lists and quoted words it goes into
    /// and out of; an escaped character in quotes is passed over with its backslash.</summary>
    private static bool Outside(ReadOnlySpan<char> name, ref int at, ref (int Depth, char Quote) inside)
    {
        char c = name[at];
        if (inside.Quote != '\0')
        {
            if (c == '\\')
            {
                at++;
            }
            else if (c == inside.Quote)
            {
                inside.Quote = '\0';
            }
            return false;
        }
        if (c is '(' or '<')
        {
            inside.Depth++;
            return false;
        }
        if (inside.Depth == 0)
        {
            return true;
        }
        if (c is ')' or '>')
        {
            inside.Depth--;
        }
        else if (c is '"' or '\'')
        {
            inside.Quote = c;
        }
        return false;
    }

    private sealed class IdComparer : IEqualityComparer<TestItem>
    {
        public bool Equals(TestItem? x, TestItem? y) => ReferenceEquals(x, y) || (x is not null && y is not null
            && string.Equals(x.Framework, y.Framework, StringComparison.Ordinal) && string.Equals(x.Row, y.Row, StringComparison.Ordinal)
            && string.Equals(x.Project, y.Project, StringComparison.Ordinal) && SameMethod(x.FullyQualifiedName, y.FullyQualifiedName));

        // The project is left out: tests of one name in two projects are few, and a path is long.
        public int GetHashCode(TestItem test) => HashCode.Combine(test.Framework, test.Row, MethodHash(test.FullyQualifiedName));
    }
}

/// <summary>A test project's tests as its code declares them, and the methods each of its files declares, by which a
/// test a runner found in a file and since removed from it is known to be gone.</summary>
public sealed record CodeTests(IReadOnlyList<TestItem> Tests, IReadOnlyDictionary<string, IReadOnlySet<string>> MethodsByFile)
{
    public static readonly CodeTests None = new([], new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal));
}

/// <summary>The lines a project's code declares its tests on, taken for a worker as a runner looks through what was built
/// of it, while they are the build's: the test a line of a file is in, for a runner that names it otherwise and says nothing
/// more of it than the line. Lines are those of <see cref="TestItem.Line"/>.</summary>
public sealed class DeclaredLines
{
    private readonly IReadOnlyDictionary<string, IReadOnlySet<string>> methods;
    private readonly Lazy<Dictionary<string, TestItem[]>> files;

    /// <summary>The code as told now: a move of lines replaces its tests in place, so they are copied here.</summary>
    public DeclaredLines(CodeTests code)
    {
        TestItem[] tests = [.. code.Tests];
        methods = code.MethodsByFile;
        files = new(() => tests.Where(t => t.Path is not null).GroupBy(t => t.Path!, StringComparer.Ordinal)
            .ToDictionary(file => file.Key, file => file.OrderBy(t => t.Line).ToArray(), StringComparer.Ordinal));
    }

    /// <summary>Whether the code declares no test at all.</summary>
    public bool None => files.Value.Count == 0;

    /// <summary>The name of the test method a runner's line of a file is in, the last declared at or above it, for a test
    /// whose name is of no method the file declares; null for one whose name is, or a line above every test of the file.</summary>
    public string? MethodAt(string path, int line, string fullyQualifiedName)
    {
        string method = TestItem.MethodOf(fullyQualifiedName);
        if (!methods.TryGetValue(path, out IReadOnlySet<string>? declared) || declared.Contains(method[(method.LastIndexOf('.') + 1)..])
            || !files.Value.TryGetValue(path, out TestItem[]? tests))
        {
            return null;
        }
        int after = Sorted.FirstAfter<TestItem, int>(tests, static t => t.Line, line);
        return after == 0 ? null : tests[after - 1].DisplayName;
    }
}

/// <summary>How a test, or one of its data rows, ran, as its runner reports it.</summary>
public sealed record TestOutcome(TestItem Test, TestState State, TimeSpan Duration)
{
    /// <summary>The result's own name, which for a theory whose rows the runner makes as it runs names the row.</summary>
    public string? DisplayName { get; init; }

    /// <summary>Why it ended as it did, as its runner wrote it; where Passenger said why (<see cref="Said"/>), their English.</summary>
    public string? Message
    {
        get => field ?? Said?.English;
        init;
    }

    /// <summary>Why it ended as it did, in each reader's language, where Passenger reads it for itself: its own words (a test
    /// Godot ended as it ran, one left unrun), around the runner's as written where they say more.</summary>
    public Words? Said { get; init; }

    /// <summary>Where it failed: its stack as the runner wrote it, a frame Passenger writes for a runner (GUT's) in .NET's form.</summary>
    [VerbatimWords("a failure's stack as its runner and .NET write it, in English in every language")]
    public string? StackTrace { get; init; }

    /// <summary>What the test wrote.</summary>
    public string? Output { get; init; }

    /// <summary>How many characters of its stack trace, at its end, and of its output, at its start, are left out: those of
    /// a result kept from an earlier session past its bounds (<see cref="TestResultsState.Bounded"/>).</summary>
    public int StackTraceLeftOut { get; init; }

    public int OutputLeftOut { get; init; }

    /// <summary>The files its result carries: what the test attached (xunit's AddAttachment, MSTest's AddResultFile, NUnit's
    /// AddTestAttachment), and the frames of a failing headless test's windows (<see cref="TestFrames"/>).</summary>
    public IReadOnlyList<TestAttachment> Attachments { get; init; } = [];

    /// <summary>When the run it is kept from began, a run of an earlier session (<see cref="TestResultsState"/>); null for
    /// a result of this one's.</summary>
    public DateTimeOffset? Earlier { get; init; }

    /// <summary>Whether it takes the place of the outcome told before in the run for its test and row: a runner that tells
    /// each test's end as it comes tells its details once the run has ended.</summary>
    public bool Again { get; init; }

    /// <summary>The row this result is of, the test's own or one its run made; null for the method itself.</summary>
    public string? Row => Test.Row ?? (DisplayName is { } shown ? TestItem.RowOf(Test.FullyQualifiedName, shown) : null);
}

/// <summary>A file a test's result carries, by the name the test gave it, where its runner wrote it.</summary>
public sealed record TestAttachment(string Name, string Path)
{
    /// <summary>A picture the Unit Tests window shows as a frame of the result (a PNG of a window, as a rule).</summary>
    public bool IsPicture => PictureFiles.Is(Path);

    /// <summary>An attachment as a runner names it: a file URI or a path.</summary>
    public static TestAttachment Of(string name, string uriOrPath)
    {
        // Only a written URI is read as one: a path with % or # in it is a path.
        string path = uriOrPath.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(uriOrPath, UriKind.Absolute, out Uri? uri) ? uri.LocalPath : uriOrPath;
        return new TestAttachment(name.Length > 0 ? name : System.IO.Path.GetFileName(path), path);
    }
}

/// <summary>Why a test a run asked for told no result, as the run's end accounts for it (<see cref="RunSummary.Accounted"/>).</summary>
public enum NotRunCause
{
    /// <summary>Stop ended the run first.</summary>
    Stopped,

    /// <summary>The run broke off first, as where a test host ended early.</summary>
    BrokenOff,

    /// <summary>Its project, as built for its framework, told no result for any test asked of it.</summary>
    ProjectGaveNone,

    /// <summary>Its project told results for other tests asked of it, none for this one.</summary>
    GaveNone,
}

/// <summary>How a run ended: how long its tests took, and whether it was stopped or broke off.</summary>
public sealed record RunSummary(TimeSpan Elapsed, bool Canceled, bool Aborted, Words? Error)
{
    /// <summary>Every outcome of the run, which the run's end holds to whatever order they were told in.</summary>
    public IReadOnlyList<TestOutcome> Outcomes { get; init; } = [];

    /// <summary>How many of <see cref="Outcomes"/>, at their end, are of tests asked that told no result, each not run
    /// saying why (<see cref="Accounted"/>).</summary>
    public int Unanswered { get; init; }

    /// <summary>Why tests asked told no result, as one says it of them all: each project that gave none for some, and the
    /// explicit tests; null where every test asked told one.</summary>
    public Words? UnansweredWhy { get; init; }

    /// <summary>This run and the next as one: their times added, stopped or broken off if either was, every outcome.</summary>
    public RunSummary And(RunSummary next) => new(Elapsed + next.Elapsed, Canceled || next.Canceled, Aborted || next.Aborted, Error ?? next.Error)
    {
        Outcomes = [.. Outcomes, .. next.Outcomes],
    };

    /// <summary>The outcomes of tests a run left out, each not run saying why: explicit tests a run of a group took in, none
    /// of them named (an explicit test runs only where the choice names it), and <paramref name="unexplicit"/>, tests not
    /// explicit of projects whose explicit option runs explicit tests alone (<see cref="ExplicitTests.Only"/>).</summary>
    public static IReadOnlyList<TestOutcome> LeftOut(IReadOnlyList<TestItem> tests, IReadOnlyList<TestItem>? unexplicit = null) =>
        [.. tests.Select(t => new TestOutcome(t, TestState.NotRun, TimeSpan.Zero) { Said = TestingWords.ExplicitNotRun }),
            .. (unexplicit ?? []).Select(t => new TestOutcome(t, TestState.NotRun, TimeSpan.Zero) { Said = TestingWords.ExplicitOnlyNotRun })];

    /// <summary>This run with the tests it left out (<see cref="LeftOut"/>), and each other test asked that told no
    /// result, told not run, saying why (<see cref="NotRunCause"/>). A project that told a result of a test not asked names
    /// its results otherwise than the tests asked (GUT's and GoDotTest's told beside them), so a test asked of it may have
    /// run under another name: its tests are left as told.</summary>
    public RunSummary Accounted(IReadOnlyList<TestItem> asked, IReadOnlyList<TestOutcome> leftOut)
    {
        HashSet<TestItem> askedOnce = new(asked, TestItem.ById);
        askedOnce.ExceptWith(leftOut.Select(o => o.Test));
        HashSet<TestItem> told = new(Outcomes.Select(o => o.Test), TestItem.ById);
        HashSet<(string, string?)> answering = [.. Outcomes.Select(o => (o.Test.Project, o.Test.Framework))];
        HashSet<(string, string?)> namingOtherwise = [.. Outcomes.Where(o => !askedOnce.Contains(o.Test)).Select(o => (o.Test.Project, o.Test.Framework))];
        List<TestOutcome> unanswered = [];
        Words? why = null;
        foreach (IGrouping<(string Project, string? Framework), TestItem> group in askedOnce.GroupBy(t => (t.Project, t.Framework)))
        {
            if (namingOtherwise.Contains(group.Key))
            {
                continue;
            }
            string project = System.IO.Path.GetFileNameWithoutExtension(group.Key.Project);
            string built = group.Key.Framework is { } framework ? $"{project} ({framework})" : project;
            bool none = !answering.Contains(group.Key);
            List<(TestItem Test, NotRunCause Cause)> its = [.. group.Where(t => !told.Contains(t)).Select(t => (t,
                Canceled ? NotRunCause.Stopped : Aborted ? NotRunCause.BrokenOff : none ? NotRunCause.ProjectGaveNone : NotRunCause.GaveNone))];
            int gaveNone = its.Count(t => t.Cause is NotRunCause.ProjectGaveNone or NotRunCause.GaveNone);
            Words? gaveNoneWhy = gaveNone == 0 ? null : none ? TestingWords.RanNone(built, gaveNone) : TestingWords.RanNoneOf(built, gaveNone, group.Count());
            foreach ((TestItem test, NotRunCause cause) in its)
            {
                Words said = cause switch
                {
                    NotRunCause.Stopped => TestingWords.StoppedBeforeIt,
                    NotRunCause.BrokenOff => Error is { } broken ? TestingWords.BrokeOffBeforeItWhy(broken) : TestingWords.BrokeOffBeforeIt,
                    NotRunCause.ProjectGaveNone => gaveNoneWhy!,
                    _ => TestingWords.NoResultForIt(built),
                };
                unanswered.Add(new TestOutcome(test, TestState.NotRun, TimeSpan.Zero) { Said = said });
            }
            if (gaveNoneWhy is not null)
            {
                why = why is null ? gaveNoneWhy : Clauses.Then(why, gaveNoneWhy);
            }
        }
        List<TestOutcome> explicitOut = [.. leftOut.Where(o => !TestingWords.ExplicitOnlyNotRun.Equals(o.Said))];
        List<TestOutcome> unexplicitOut = [.. leftOut.Where(o => TestingWords.ExplicitOnlyNotRun.Equals(o.Said))];
        foreach (Words leftWhy in new[] { explicitOut.Count == 0 ? null : TestingWords.ExplicitAsked(explicitOut.Count, NameOf(explicitOut[0].Test)),
            unexplicitOut.Count == 0 ? null : TestingWords.ExplicitOnlyAsked(unexplicitOut.Count, NameOf(unexplicitOut[0].Test)) }.OfType<Words>())
        {
            why = why is null ? leftWhy : Clauses.Then(why, leftWhy);
        }
        int added = leftOut.Count + unanswered.Count;
        return added == 0 ? this : this with { Outcomes = [.. Outcomes, .. leftOut, .. unanswered], Unanswered = Unanswered + added, UnansweredWhy = why };
    }

    /// <summary>A test as a run's tally names it: its data row's name, else its method's.</summary>
    private static string NameOf(TestItem test) => test.Row ?? test.Method[(test.Method.LastIndexOf('.') + 1)..];

    /// <summary>What the run came to: how many passed, failed, were skipped and were not run, of how many, in how long, stopped
    /// or broken off where it was, then why tests asked told no result (<see cref="Accounted"/>); one that ended with no
    /// result told for any test asked says no test ran, and why.</summary>
    public Words Tally()
    {
        if (Outcomes.Count == Unanswered && UnansweredWhy is { } none && !Canceled && !Aborted)
        {
            return TestingWords.NoTestRan(none);
        }
        int passed = Outcomes.Count(r => r.State == TestState.Passed);
        int failed = Outcomes.Count(r => r.State == TestState.Failed);
        int skipped = Outcomes.Count(r => r.State == TestState.Skipped);
        int notRun = Outcomes.Count(r => r.State == TestState.NotRun);
        Words tally = notRun == 0 ? TestingWords.Tally(skipped, passed, failed, Outcomes.Count, Durations.Words(Elapsed))
            : TestingWords.TallyNotRun(skipped, passed, failed, notRun, Outcomes.Count, Durations.Words(Elapsed));
        tally = Canceled ? TestingWords.TallyStopped(tally)
            : Aborted ? (Error is { } broken ? TestingWords.TallyBrokenOffWhy(tally, broken) : TestingWords.TallyBrokenOff(tally))
            : tally;
        return UnansweredWhy is { } why ? Clauses.Then(tally, why) : tally;
    }
}
