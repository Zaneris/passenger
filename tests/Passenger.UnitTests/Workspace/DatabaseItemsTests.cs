using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>The item a file made in a database project needs: SQL is built, whatever else the project holds, by the SDK's
/// wildcard unless the project or a file above it turns that off; every other file goes in by name alone.</summary>
public class DatabaseItemsTests
{
    private const string Folder = "/work/Shop";
    private const string Sdk = "<Project Sdk=\"Microsoft.Build.Sql/2.3.0\">\n</Project>\n";

    [Theory]
    [InlineData("the SDK's wildcard on", Sdk, null, "Tables/A.sql", null)]
    [InlineData("the wildcard off in a file above", Sdk, "false", "Tables/A.sql", MSBuildNames.Build)]
    [InlineData("the wildcard off, not yet evaluated so", "<Project>\n<Sdk Name=\"Microsoft.Build.Sql\" Version=\"2.3.0\" />\n<PropertyGroup><EnableDefaultSqlItems>False</EnableDefaultSqlItems></PropertyGroup>\n</Project>\n", null, "Tables/A.sql", MSBuildNames.Build)]
    [InlineData("no SDK, as SQL Server Data Tools wrote one", "<Project>\n</Project>\n", null, "Tables/A.sql", MSBuildNames.Build)]
    [InlineData("a file of another kind", Sdk, null, "README.md", MSBuildNames.None)]
    [InlineData("the renames' log", Sdk, null, "Shop.refactorlog", MSBuildNames.RefactorLog)]
    public void A_file_is_given_the_item_it_needs(string project, string text, string? defaults, string file, string? type)
    {
        const string path = Folder + "/Shop.sqlproj";
        ProjectModel shop = ProjectModel.From(path, new EvaluatedProject
        {
            Path = path,
            OutputType = "Database",
            TargetFrameworks = ["netstandard2.1"],
            // More scripts than SQL built, which must not make the next one a script.
            Items = [new(MSBuildNames.PreDeploy, $"{Folder}/Scripts/Before.sql"), new(MSBuildNames.PostDeploy, $"{Folder}/Scripts/After.sql"), new(MSBuildNames.Build, $"{Folder}/Tables/B.sql")],
            Properties = defaults is null ? new Dictionary<string, EvaluatedProperty>() : new Dictionary<string, EvaluatedProperty> { [CarriedProperties.EnableDefaultSqlItems] = new(defaults, false) },
        });
        IReadOnlyList<AddedItem> needed = ExistingItems.Needed(shop, text, [$"{Folder}/{file}"], new Dictionary<string, string>());
        Assert.True(needed.SingleOrDefault()?.Type == type, $"In a project with {project}, {file} is given [{string.Join(", ", needed.Select(n => n.Type))}], not {type ?? "nothing"}");
    }
}
