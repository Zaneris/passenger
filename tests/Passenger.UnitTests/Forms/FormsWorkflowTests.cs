using Passenger.App.Conversion;

namespace Passenger.UnitTests.Forms;

/// <summary>The GitHub workflow Passenger writes for a Windows Forms app, and the one its guide shows.</summary>
public sealed class FormsWorkflowTests
{
    [Fact]
    public void The_guide_shows_the_workflow_passenger_writes()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Passenger.slnx")))
        {
            root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("the tests are not below the repository");
        }
        const string Fence = "```yaml\n";
        string guide = File.ReadAllText(Path.Combine(root, "docs", "windows-forms.md")), shown = guide[(guide.IndexOf(Fence, StringComparison.Ordinal) + Fence.Length)..];
        Assert.Equal(shown[..shown.IndexOf("```", StringComparison.Ordinal)], FormsWorkflow.Text(In("shop", ".github", "workflows", "build.yml"), In("shop", "App", "App.csproj"), solution: null, ["11.0"]));
    }

    [Fact]
    public void A_name_with_a_space_is_one_word_and_a_solution_is_tested_by_its_own_name()
    {
        string text = FormsWorkflow.Text(In("shop", ".github", "workflows", "build.yml"), In("shop", "src", "My Till", "My Till.csproj"), In("shop", "Shop.sln"), ["10.0", "11.0"]);
        Assert.Contains("          dotnet-version: |\n            10.0.x\n            11.0.x\n      - run", text, StringComparison.Ordinal);
        Assert.Contains("- run: dotnet test Shop.sln\n", text, StringComparison.Ordinal);
        Assert.Contains("dotnet publish \"src/My Till/My Till.csproj\" -c", text, StringComparison.Ordinal);
        Assert.DoesNotContain("tar -czf My Till", text, StringComparison.Ordinal);
    }

    private static string In(params string[] names) => Path.Combine([Path.GetTempPath(), .. names]);
}
