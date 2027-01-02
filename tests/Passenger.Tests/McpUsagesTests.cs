using Avalonia.Headless.XUnit;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>What an agent is told of who uses code beyond its uses (code_usages): callers several levels up in one answer, all
/// a symbol reaches with the tests that do, the same of what is not committed, and the tools it took the place of answered by
/// their names with its own.</summary>
public sealed class McpUsagesTests : McpRig
{
    private const string Price = """
        namespace Shop;

        public interface IPrice
        {
            int Of(string what);
        }

        public class Price : IPrice
        {
            public int Of(string what) => Rounded(what.Length * 7);

            internal static int Rounded(int pence) => pence - (pence % 5);
        }

        public class Sale(IPrice price)
        {
            public int Total { get; private set; }

            public void Add(string what) => Total += price.Of(what);

            public void AddAll(string[] all)
            {
                foreach (string what in all)
                {
                    Add(what);
                }
            }
        }
        """;

    private const string Checks = """
        using Shop;

        namespace Checks;

        [System.AttributeUsage(System.AttributeTargets.Method)]
        public sealed class FactAttribute : System.Attribute;

        public class SaleChecks
        {
            [Fact]
            public void All_are_added() => new Sale(new Price()).AddAll(["bag"]);

            [Fact]
            public void Nothing_of_it()
            {
            }
        }
        """;

    [Fact]
    public async Task What_reaches_code_is_told_in_one_answer_for_a_symbol_and_for_what_is_not_committed()
    {
        string folder = await ReachedFolderAsync();
        await using McpClient client = await Start(["--mcp", folder]);
        string price = Path.Combine("Shop", "Price.cs"), checks = Path.Combine("Checks", "SaleChecks.cs");

        // Each level after the one below, a call of the interface's among them, as the compiler binds it to either.
        string[] callers = Lines(await Asked(new() { ["symbol"] = "Price.Rounded", ["direction"] = "callers", ["levels"] = 3 }));
        Assert.Equal([$"1 Price.Of(string) {price}:10", $"2 Sale.Add(string) {price}:19 > Price.Of(string)", $"3 Sale.AddAll(string[]) {price}:25 > Sale.Add(string)"],
            callers.Where(line => char.IsDigit(line[0])));

        string[] reach = Lines(await Asked(new() { ["symbol"] = "Price.Rounded", ["direction"] = "reach" }));
        Assert.StartsWith($"Price.Rounded(int) {price}:12", reach[0], StringComparison.Ordinal);
        Assert.Contains(reach, line => line.StartsWith("12 ", StringComparison.Ordinal) && line.Contains("pence % 5", StringComparison.Ordinal));
        string test = Assert.Single(reach, line => line.Contains("SaleChecks.", StringComparison.Ordinal));
        // Its way is told down to a caller listed above it.
        Assert.Equal($"SaleChecks.All_are_added {checks}:11 > Sale.AddAll(string[])", test);

        // Nothing changed, then a body: the member it is in, and the test that reaches it.
        Assert.DoesNotContain("SaleChecks", string.Join('\n', Lines(await Asked(new() { ["changes"] = true }))), StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(folder, price), Price.Replace("pence % 5", "pence % 10", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(folder, "Notes.md"), "# Prices\n");
        string[] changed = [];
        Assert.True(await Waiting.UntilAsync(async () => (changed = Lines(await Asked(new() { ["changes"] = true }))).Contains($"Price.Rounded(int) {price}:12"), TimeSpan.FromMinutes(1), Cancel,
            TimeSpan.FromMilliseconds(200)), $"A changed body is told as: {string.Join('\n', changed)}");
        Assert.Contains(changed, line => line.StartsWith("SaleChecks.All_are_added ", StringComparison.Ordinal));
        Assert.DoesNotContain(changed, line => line.Contains("Nothing_of_it", StringComparison.Ordinal));
        Assert.Contains(changed, line => line.Contains("Notes.md", StringComparison.Ordinal));

        // Tests that only make a till, which hands the price on as an action, are one line, not one each as if they ran it.
        File.WriteAllText(Path.Combine(folder, Path.GetDirectoryName(checks)!, "TillChecks.cs"), $$"""
            using System;
            using Shop;

            namespace Checks;

            public class Till
            {
                public Till() => Rings = () => new Price().Of("till");

                public Action Rings { get; }
            }

            public class TillChecks
            {
            {{string.Concat(Enumerable.Range(1, 7).Select(i => $"    [Fact] public void Opens_{i}() => new Till();\n"))}}
            }
            """);
        string[] handed = [];
        Assert.True(await Waiting.UntilAsync(async () => (handed = Lines(await Asked(new() { ["symbol"] = "Price.Of", ["direction"] = "reach" }))).Any(line => line.Contains("TillChecks.Opens_1", StringComparison.Ordinal)),
            TimeSpan.FromMinutes(1), Cancel, TimeSpan.FromMilliseconds(200)), $"Tests of a till that hands the price on are told as: {string.Join('\n', handed)}");
        string crowd = Assert.Single(handed, line => line.Contains("TillChecks.Opens_", StringComparison.Ordinal));
        Assert.True(crowd.StartsWith("7 ", StringComparison.Ordinal) && crowd.Contains("Till.Till()", StringComparison.Ordinal) && handed.Any(line => line.StartsWith("SaleChecks.All_are_added ", StringComparison.Ordinal)),
            $"Seven tests by one hand-over, and one that calls, are told as: {string.Join('\n', handed)}");

        foreach ((string, object?)[] wrong in ((string, object?)[][])[[("symbol", "Price.Rounded"), ("changes", true)], [("symbol", "Price.Rounded"), ("levels", 3)], [("symbol", "Price.Rounded"), ("direction", "callers"), ("levels", 90)]])
        {
            CallToolResult refused = await Result(client, McpTools.CodeUsages, wrong.ToDictionary(w => w.Item1, w => w.Item2));
            Assert.True(refused.IsError == true, $"{string.Join(", ", wrong)} is answered: {Text(refused)}");
        }

        // A file named without its folder is told where it is, and safe_delete of a whole file what does it.
        CallToolResult bare = await Result(client, McpTools.CodeRead, new() { ["path"] = "Price.cs" }), whole = await Result(client, McpTools.CodeRefactor, new() { ["kind"] = "safe_delete", ["path"] = price });
        Assert.True(bare.IsError == true && Text(bare).Contains(price, StringComparison.Ordinal), $"A file named without its folder is answered: {Text(bare)}");
        Assert.True(whole.IsError == true && Text(whole).Contains(McpTools.HistoryRevert, StringComparison.Ordinal), $"safe_delete of a file is answered: {Text(whole)}");

        // An agent that learned the names before is told the one that does their work.
        foreach (string former in McpTools.Former.Keys)
        {
            CallToolResult named = await client.CallToolAsync(former, new Dictionary<string, object?> { ["symbol"] = "Price.Rounded" }, cancellationToken: Cancel);
            Assert.True(named.IsError == true && Text(named).Contains(McpTools.Former[former].Tool, StringComparison.Ordinal), $"{former} is answered: {Text(named)}");
        }

        async Task<CallToolResult> Asked(Dictionary<string, object?> asked)
        {
            CallToolResult found = await Result(client, McpTools.CodeUsages, asked);
            Assert.True(found.IsError != true, $"{string.Join(", ", asked)} was refused: {Text(found)}");
            return found;
        }

        static string[] Lines(CallToolResult found) => Text(found).Split('\n');
    }

    /// <summary>A shop and its checks, committed.</summary>
    private static async Task<string> ReachedFolderAsync()
    {
        string folder = PathNames.Canonical(TestFolders.Create("reach-"));
        TestFolders.Write(folder, "Shop/Shop.csproj", TestProjects.Library());
        TestFolders.Write(folder, "Shop/Price.cs", Price);
        TestFolders.Write(folder, "Checks/Checks.csproj", TestProjects.Library().With("  <ItemGroup>\n    <ProjectReference Include=\"../Shop/Shop.csproj\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Checks/SaleChecks.cs", Checks);
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Checks/Checks.csproj\" />\n  <Project Path=\"Shop/Shop.csproj\" />\n</Solution>\n");
        TestFolders.Write(folder, ".gitignore", "bin/\nobj/\n");
        await Restore.RunAsync(Path.Combine(folder, "Shop.slnx"));
        await TestGit.InitAsync(folder);
        return folder;
    }

    /// <summary>A member a person is editing, not saved: what is changed is what its editor holds, where the file on the disk is as
    /// the last commit has it, and an edit taken back is no change (#4299).</summary>
    [AvaloniaFact]
    public void A_change_that_no_save_has_written_yet_is_told_of_with_the_tests_that_reach_it()
    {
        string folder = Ui.Await(Waiting.Apart(ReachedFolderAsync), "the shop made and restored", Restore.Limit + TestFolders.Spare);
        string price = Path.Combine("Shop", "Price.cs"), full = Path.Combine(folder, price);
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.OpenFile(full);
            Ui.Settle();
            PassengerTools agent = new(window);
            string[] Changed() => ((string)Ui.Await(agent.CodeUsages(changes: true), "an agent's look at what is changed", TimeSpan.FromMinutes(2))).Split('\n');
            Assert.DoesNotContain(Changed(), line => line.Contains("Price.Rounded", StringComparison.Ordinal));
            Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
            string was = editor.Document.Snapshot.ToString();
            editor.ApplyEdits([new Passenger.Text.TextEdit(was.IndexOf("pence % 5", StringComparison.Ordinal) + "pence % ".Length, 1, "10")]);
            Ui.Settle();
            string[] changed = Changed();
            Assert.True(window.EditorArea.Active!.IsModified && File.ReadAllText(full) == was, "The edit was saved, so this shows nothing of one that is not");
            Assert.True(changed.Contains($"Price.Rounded(int) {price}:12") && changed.Any(line => line.StartsWith("SaleChecks.All_are_added ", StringComparison.Ordinal)),
                $"A body changed in its editor alone is told as:\n{string.Join('\n', changed)}");
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Ui.Settle();
            Assert.DoesNotContain(Changed(), line => line.Contains("Price.Rounded", StringComparison.Ordinal));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A test in a nested class, one a class inherits from a generic one that runs none itself, and one its class's
    /// field reaches for.</summary>
    private const string Kinds = """
        using Shop;
        using Xunit;

        namespace Checks;

        public class Kinds
        {
            public class Nested
            {
                [Fact]
                public void A_nested_one_reaches() => Assert.Equal(5, new Price().Of("a"));
            }

            public class Made
            {
                private readonly int had = new Price().Of("a");

                [Fact]
                public void One_whose_class_reaches() => Assert.Equal(5, had);
            }
        }

        public abstract class Shared<T>
        {
            [Fact]
            public void An_inherited_one_reaches() => Assert.Equal(5, new Price().Of("a"));
        }

        public class OfText : Shared<string>;
        """;

    /// <summary>Every test an answer names is one the tests' tools find by that name; and what changed in another repository of
    /// the folder or in a submodule is followed, a project that did not load told of.</summary>
    [Fact]
    public async Task Every_test_named_is_found_by_its_name_and_no_repository_or_project_is_passed_over_unsaid()
    {
        string kit = TestFolders.Create("reach-kit-");
        TestFolders.Write(kit, "Kit.csproj", TestProjects.Library());
        TestFolders.Write(kit, "Kit.cs", "public class Kit\n{\n    public int Size() => 1;\n}\n");
        TestFolders.Write(kit, ".gitignore", "bin/\nobj/\n");
        await TestGit.InitAsync(kit);
        string folder = TestFolders.Create("reach-all-");
        string shop = "  <ItemGroup>\n    <ProjectReference Include=\"../Shop/Shop.csproj\" />\n  </ItemGroup>\n";
        TestFolders.Write(folder, "Shop/Shop.csproj", TestProjects.Library());
        TestFolders.Write(folder, "Shop/Price.cs", Price);
        TestFolders.Write(folder, "Checks/Checks.csproj", TestProjects.Library().With(shop + $"  <ItemGroup>\n    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n"
            + $"    <PackageReference Include=\"xunit\" Version=\"{TestPackages.XunitTwo}\" />\n    <PackageReference Include=\"xunit.runner.visualstudio\" Version=\"{TestPackages.XunitTwoRunner}\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Checks/Kinds.cs", Kinds);
        TestFolders.Write(folder, "Broken/Broken.csproj", TestProjects.Library().With(shop));
        TestFolders.Write(folder, "Side/Side.csproj", TestProjects.Library());
        TestFolders.Write(folder, "Side/Tally.cs", "public class Tally\n{\n    public int Count() => 1;\n}\n");
        TestFolders.Write(folder, "Side/.gitignore", "bin/\nobj/\n");
        TestFolders.Write(folder, "All.slnx", "<Solution>\n" + string.Concat(((string[])["Shop/Shop", "Checks/Checks", "Broken/Broken", "Side/Side", "libs/Kit/Kit"])
            .Select(project => $"  <Project Path=\"{project}.csproj\" />\n")) + "</Solution>\n");
        TestFolders.Write(folder, ".gitignore", "bin/\nobj/\nSide/\n");
        await TestGit.InitAsync(folder);
        await TestGit.RunAsync(folder, "-c", "protocol.file.allow=always", "submodule", "add", "-q", kit.Replace('\\', '/'), "libs/Kit");
        await TestGit.RunAsync(folder, "commit", "-q", "-m", "Kit");
        await TestGit.InitAsync(Path.Combine(folder, "Side"));
        await Restore.RunAsync(Path.Combine(folder, "All.slnx"));
        // It uses the shop, and its file can no longer be read.
        TestFolders.Write(folder, "Broken/Broken.csproj", TestProjects.Library().With(shop).Replace("</Project>", "</Project", StringComparison.Ordinal));
        await TestGit.RunAsync(folder, "commit", "-qam", "Broken");
        await using McpClient client = await Start(["--mcp", folder]);

        string reach = await Asked(new() { ["symbol"] = "Price.Rounded", ["direction"] = "reach" });
        string[] named = [.. reach.Split('\n').SkipWhile(line => !line.StartsWith("Tests that", StringComparison.Ordinal)).Skip(1)
            .Where(line => line.Contains($" {Path.Combine("Checks", "Kinds.cs")}:", StringComparison.Ordinal))
            .Select(line => line.Split($" {Path.Combine("Checks", "Kinds.cs")}:")[0])];
        Assert.Equal(["Kinds+Made.One_whose_class_reaches", "Kinds+Nested.A_nested_one_reaches", "OfText.An_inherited_one_reaches", "every test of Kinds+Made (by its field)"],
            named.Order(StringComparer.Ordinal));
        // Each is one test here, whose class the runner makes.
        foreach (string filter in named.Select(name => name.Replace("every test of ", string.Empty, StringComparison.Ordinal).Split(" (by")[0]))
        {
            string ran = (await Call(client, McpTools.TestRun, new() { ["filter"] = filter })).GetProperty("summary").GetString()!;
            Assert.True(ran.StartsWith("Tests passed: 1", StringComparison.Ordinal), $"test_run given {filter} came to: {ran}");
        }
        Assert.True(reach.Contains("Broken", StringComparison.Ordinal), $"Nothing says that a project that may use it can't be read: {reach}");

        // Changed in another repository alone, then in a submodule too.
        TestFolders.Write(folder, "Side/Tally.cs", "public class Tally\n{\n    public int Count() => 2;\n}\n");
        await Changed(new() { ["changes"] = true }, "Tally.Count()");
        TestFolders.Write(folder, "libs/Kit/Kit.cs", "public class Kit\n{\n    public int Size() => 2;\n}\n");
        string both = await Changed(new() { ["changes"] = true }, "Kit.Size()");
        Assert.Contains("Tally.Count()", both, StringComparison.Ordinal);
        Assert.Contains("Broken", both, StringComparison.Ordinal);
        foreach ((string within, string has, string hasNot) in ((string, string, string)[])[("Side", "Tally.Count()", "Kit.Size()"), (Path.Combine("libs", "Kit", "Kit.cs"), "Kit.Size()", "Tally.Count()")])
        {
            Assert.DoesNotContain(hasNot, await Changed(new() { ["changes"] = true, ["within"] = within }, has), StringComparison.Ordinal);
        }

        async Task<string> Asked(Dictionary<string, object?> asked)
        {
            CallToolResult found = await Result(client, McpTools.CodeUsages, asked);
            Assert.True(found.IsError != true, $"{string.Join(", ", asked)} was refused: {Text(found)}");
            return Text(found);
        }

        async Task<string> Changed(Dictionary<string, object?> asked, string member)
        {
            string answer = string.Empty;
            Assert.True(await Waiting.UntilAsync(async () => (answer = await Asked(asked)).Contains(member, StringComparison.Ordinal), TimeSpan.FromMinutes(1), Cancel, TimeSpan.FromMilliseconds(200)),
                $"{member}, changed, is not told of: {answer}");
            return answer;
        }
    }
}
