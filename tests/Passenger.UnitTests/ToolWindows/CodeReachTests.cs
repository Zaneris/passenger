using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Passenger.Roslyn.Extension;
using Passenger.TestTables;

namespace Passenger.UnitTests.ToolWindows;

/// <summary>Who reaches a member or a change, over a solution of three projects in memory (Roslyn's own workspace): callers
/// level by level, through an interface and a base, a constructor and a property, and the tests by whatever way up.</summary>
public sealed class CodeReachTests
{
    private const string Till = "/shop/Till/Till.csproj";

    private const string TillCode = """
        namespace Shop.Till;

        public interface IPrice
        {
            int Of(string what);
        }

        public class Price : IPrice
        {
            private readonly int rate;

            public Price(int rate) => this.rate = rate;

            public int Of(string what) => Rounded(what.Length * rate);

            internal static int Rounded(int pence) => pence - (pence % 5);

            public int this[int at] => Rounded(at);
        }
        """;

    private const string SaleCode = """
        using Shop.Till;

        namespace Shop.Sales;

        public class Sale(IPrice price)
        {
            public int Total { get; private set; }

            public void Add(string what)
            {
                Total += price.Of(what);
                Total += price.Of("bag");
            }

            public void AddAll(string[] all)
            {
                foreach (string what in all)
                {
                    Add(what);
                }
            }
        }

        public static class Made
        {
            public static Price Cheap() => new(1);

            public static int First(Price price) => price[0];
        }
        """;

    private const string TestCode = """
        using Shop.Sales;
        using Shop.Till;

        namespace Shop.Tests;

        public class FactAttribute : System.Attribute
        {
        }

        public class SaleTests
        {
            private readonly Sale sale = new(Made.Cheap());

            [Fact]
            public void All_are_added() => sale.AddAll(["a"]);

            [Fact]
            public void The_first_is_rounded() => Helped();

            private static void Helped() => Made.First(Made.Cheap());

            [Fact]
            public void Nothing_of_it()
            {
            }
        }
        """;

    [Fact]
    public Task What_reaches_a_member_is_found_level_by_level_with_the_tests_that_do() => Cases.AllAsync(
        ("a member's callers come nearest first, a call of the interface's it implements among them, each with where and how often", () => ReachesAsync(
            Place("Till/Till.cs", TillCode, "Rounded(int"), levels: 2,
            ["1 Price.Of(string) Till.cs:14 x1", "1 Price.this[int] Till.cs:18 x1", "2 Sale.Add(string) Sale.cs:11 x2", "2 Made.First(Price) Sale.cs:28 x1"],
            ["SaleTests.All_are_added() by Sale.AddAll(string[]), Sale.Add(string), Price.Of(string), Price.Rounded(int)",
                "SaleTests.The_first_is_rounded() by SaleTests.Helped(), Made.First(Price), Price.this[int], Price.Rounded(int)"])),
        ("a constructor's are found where it is called unnamed, and a field that makes one is run by every test of its type", () => ReachesAsync(
            Place("Till/Till.cs", TillCode, "Price(int rate)"), levels: 1,
            ["1 Made.Cheap() Sale.cs:26 x1"],
            ["SaleTests.The_first_is_rounded() by SaleTests.Helped(), Made.Cheap(), Price.Price(int)", "SaleTests.sale by Made.Cheap(), Price.Price(int)",
                "SaleTests.All_are_added() by SaleTests.sale, Made.Cheap(), Price.Price(int)"])),
        ("callers asked for with no tests are climbed only so many levels, which is all that was asked", async () =>
        {
            ReachFound found = await FoundAsync(new ReachAsked(Place("Till/Till.cs", TillCode, "Rounded(int"), [], 2, [], 60, new Dictionary<string, string>()));
            Assert.Equal(["Price.Of(string)", "Price.this[int]", "Sale.Add(string)", "Made.First(Price)"], found.Callers.Select(c => c.Name));
            Assert.Null(found.Whole);
        }),
        ("tests are looked for no farther than the level that has enough, and that it stopped there is told", async () =>
        {
            PathPlace rounded = Place("Till/Till.cs", TillCode, "Rounded(int");
            ReachFound found = await FoundAsync(new ReachAsked(rounded, [], 1, ["Fact"], 60, new Dictionary<string, string>(), Enough: 1));
            Assert.Equal((4, false), (found.Whole, found.Timed));
            Assert.Equal(2, found.Tests.Count);
        }),
        ("one whose time is up says how many levels are whole", async () =>
        {
            ReachFound found = await FoundAsync(new ReachAsked(Place("Till/Till.cs", TillCode, "Rounded(int"), [], 2, ["Fact"], 0, new Dictionary<string, string>()));
            Assert.Equal((0, true), (found.Whole, found.Timed));
        }),
        ("what two projects compile is reached through either, a project of the same assembly's name too, and told once", LinkedAsync),
        ("lines changed are the members they are in, and lines gone between two members are their type's", () => ChangesAsync()),
        ("what a member calls is told in the order of its code", CallsAsync),
        ("a test that comes by one who hands it on to run later says by whom, and one that comes by a call says none", HandedAsync));

    /// <summary>A window's constructor makes actions of a lambda and of a method named, and calls one that it hands on as well.</summary>
    private static async Task HandedAsync()
    {
        const string Code = """
            using System;

            public class Window
            {
                public Window() { Listed(); Called(); }

                private void Listed() { Add(() => Gone()); Add(Moved); }

                private void Called() { Add(() => Shown()); Shown(); }

                private void Add(Action action) => Kept = action;

                public Action? Kept { get; set; }

                private void Gone() { }

                private void Moved() { }

                private void Shown() { }
            }

            public class WindowTests
            {
                [Fact]
                public void Opens() => new Window();
            }

            public class FactAttribute : Attribute;
            """;
        using AdhocWorkspace workspace = new();
        DependencyMapTests.Add(workspace, "Till", Till, [], ("Window.cs", Code));
        foreach ((string member, string? by) in ((string, string?)[])[("Gone() {", "Window.Listed()"), ("Moved() {", "Window.Listed()"), ("Shown() {", null)])
        {
            ReachFound found = await FoundAsync(workspace.CurrentSolution, new ReachAsked(Place("Till/Window.cs", Code, member), [], 1, ["Fact"], 60, new Dictionary<string, string>()));
            Assert.Equal(("WindowTests.Opens()", by), (Assert.Single(found.Tests).Name, found.Tests[0].By));
        }
    }

    private static async Task ReachesAsync(PathPlace of, int levels, string[] callers, string[] tests)
    {
        ReachFound found = await FoundAsync(new ReachAsked(of, [], levels, ["Fact"], 60, new Dictionary<string, string>()));
        Assert.Equal(callers, found.Callers.Select(c => $"{c.Level} {c.Name} {Path.GetFileName(c.Path)}:{c.Use!.Line + 1} x{c.Times}"));
        Assert.Equal(tests.Order(StringComparer.Ordinal), found.Tests.Select(t => $"{t.Name} by {string.Join(", ", t.Through!)}").Order(StringComparer.Ordinal));
        Assert.True(found.Whole is null, $"A climb of a few members stopped after {found.Whole} levels");
    }

    /// <summary>The till's file linked into another project, which alone calls and tests it, and that one's twin by name.</summary>
    private static async Task LinkedAsync()
    {
        const string Called = "public class Kiosk\n{\n    public int Shown() => Shop.Till.Price.Rounded(7);\n}\n\npublic class KioskTests\n{\n    [Fact]\n    public void Shows() => new Kiosk().Shown();\n}\n\npublic class FactAttribute : System.Attribute\n{\n}\n";
        using AdhocWorkspace workspace = new();
        DependencyMapTests.Add(workspace, "Till", Till, [], ("Till.cs", TillCode));
        foreach (string place in (string[])["Kiosk", "Second"])
        {
            ProjectId kiosk = DependencyMapTests.Add(workspace, "Kiosk", $"/shop/{place}/Kiosk.csproj", [], ($"{place}.cs", Called));
            workspace.AddDocument(DocumentInfo.Create(DocumentId.CreateNewId(kiosk), "Till.cs", filePath: Named("Till/Till.cs"),
                loader: TextLoader.From(TextAndVersion.Create(SourceText.From(TillCode), VersionStamp.Create()))));
        }
        int line = PlaceIn(TillCode, "Rounded(int").Line;
        foreach (ReachAsked asked in (ReachAsked[])
        [
            new(Place("Till/Till.cs", TillCode, "Rounded(int"), [], 1, ["Fact"], 60, new Dictionary<string, string>()),
            new(null, [new LinesTouched(Named("Till/Till.cs"), line, line)], 1, ["Fact"], 60, new Dictionary<string, string>()),
        ])
        {
            ReachFound found = await FoundAsync(workspace.CurrentSolution, asked);
            Assert.Equal(["Price.Rounded(int)"], found.From.Select(f => f.Name));
            Assert.Equal(["Price.Of(string)", "Price.this[int]"], found.Callers.Where(c => c.Path == Named("Till/Till.cs")).Select(c => c.Name));
            Assert.Equal(["Kiosk.cs", "Second.cs"], found.Callers.Where(c => c.Name == "Kiosk.Shown()").Select(c => Path.GetFileName(c.Path)));
            Assert.Equal(["Kiosk.cs", "Second.cs"], found.Tests.Select(t => Path.GetFileName(t.Path)));
        }
    }

    private static async Task ChangesAsync()
    {
        int line = PlaceIn(TillCode, "Rounded(int").Line;
        ReachFound inside = await FoundAsync(new ReachAsked(null, [new LinesTouched(Named("Till/Till.cs"), line, line)], 1, ["Fact"], 60, new Dictionary<string, string>()));
        Assert.Equal(["Price.Rounded(int)"], inside.From.Select(f => f.Name));
        Assert.Equal(2, inside.Tests.Count);
        ReachFound between = await FoundAsync(new ReachAsked(null, [new LinesTouched(Named("Till/Till.cs"), line, line + 1, Gone: true)], 1, ["Fact"], 60, new Dictionary<string, string>()));
        Assert.Equal(["Price"], between.From.Select(f => f.Name));
        Assert.Contains(between.Callers, c => c.Name == "Made.Cheap()");
    }

    private static async Task CallsAsync()
    {
        ReachFound found = await FoundAsync(new ReachAsked(Place("Sales/Sale.cs", SaleCode, "Add(string"), [], 1, [], 60, new Dictionary<string, string>()));
        Assert.Equal(["Sale.Total", "IPrice.Of(string)"], found.Calls.Select(c => c.Name));
        Assert.Empty(found.Tests);
    }

    private static async Task<ReachFound> FoundAsync(ReachAsked asked)
    {
        using AdhocWorkspace workspace = new();
        ProjectId till = DependencyMapTests.Add(workspace, "Till", Till, [], ("Till.cs", TillCode));
        ProjectId sales = DependencyMapTests.Add(workspace, "Sales", "/shop/Sales/Sales.csproj", [new ProjectReference(till)], ("Sale.cs", SaleCode));
        DependencyMapTests.Add(workspace, "Tests", "/shop/Tests/Tests.csproj", [new ProjectReference(till), new ProjectReference(sales)], ("SaleTests.cs", TestCode));
        return await FoundAsync(workspace.CurrentSolution, asked);
    }

    private static Task<ReachFound> FoundAsync(Solution solution, ReachAsked asked) => DependencyMap.ReachAsync(solution, asked, new HashSet<ProjectId>(),
        static async (document, cancel) => new Held((await document.GetTextAsync(cancel)).ToString()), TestContext.Current.CancellationToken);

    /// <summary>A document's names as an index holds them, read from its text.</summary>
    private sealed class Held(string text) : INamesHeld
    {
        public bool MayHold(string name) => Regex.IsMatch(text, $@"\b{Regex.Escape(name)}\b");

        public bool Makes => text.Contains("new(", StringComparison.Ordinal);

        public bool Indexes => Regex.IsMatch(text, @"\w\[");
    }

    private static PathPlace Place(string file, string code, string at) => new(Named(file), PlaceIn(code, at));

    /// <summary>A file as the system writes its path, as a document of the solution's has it.</summary>
    private static string Named(string file) => Path.GetFullPath("/shop/" + file)[(Path.GetPathRoot(Path.GetFullPath("/"))!.Length - 1)..];

    private static Place PlaceIn(string code, string at)
    {
        int offset = code.IndexOf(at, StringComparison.Ordinal);
        string before = code[..offset];
        return new Place(before.Count(c => c == '\n'), offset - (before.LastIndexOf('\n') + 1));
    }
}
