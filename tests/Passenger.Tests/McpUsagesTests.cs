using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App.Mcp;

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
        string folder = TestFolders.Create("reach-");
        TestFolders.Write(folder, "Shop/Shop.csproj", TestProjects.Library());
        TestFolders.Write(folder, "Shop/Price.cs", Price);
        TestFolders.Write(folder, "Checks/Checks.csproj", TestProjects.Library().With("  <ItemGroup>\n    <ProjectReference Include=\"../Shop/Shop.csproj\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Checks/SaleChecks.cs", Checks);
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Checks/Checks.csproj\" />\n  <Project Path=\"Shop/Shop.csproj\" />\n</Solution>\n");
        TestFolders.Write(folder, ".gitignore", "bin/\nobj/\n");
        await Restore.RunAsync(Path.Combine(folder, "Shop.slnx"));
        await TestGit.InitAsync(folder);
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

        foreach ((string, object?)[] wrong in ((string, object?)[][])[[("symbol", "Price.Rounded"), ("changes", true)], [("symbol", "Price.Rounded"), ("levels", 3)], [("symbol", "Price.Rounded"), ("direction", "callers"), ("levels", 90)]])
        {
            CallToolResult refused = await Result(client, McpTools.CodeUsages, wrong.ToDictionary(w => w.Item1, w => w.Item2));
            Assert.True(refused.IsError == true, $"{string.Join(", ", wrong)} is answered: {Text(refused)}");
        }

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
}
