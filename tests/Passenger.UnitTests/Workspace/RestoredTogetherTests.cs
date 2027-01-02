using System.Text.Json;
using System.Xml.Linq;
using Passenger.Core;

namespace Passenger.UnitTests.Workspace;

/// <summary>What restores the projects a solution's own restore passes over, and the SDK it is restored with.</summary>
public sealed class RestoredTogetherTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(Directory.CreateTempSubdirectory("together-").FullName);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private string Solution => Path.Combine(folder, "Work", "Shop.sln");

    private string PathOf(params string[] projects)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Solution)!);
        return RestoredTogether.PathOf(Solution, projects, Path.Combine(folder, "Temp"), File.WriteAllText);
    }

    [Fact]
    public void One_project_is_restored_by_itself_and_several_by_one_file_that_names_each()
    {
        Assert.Equal("/a/A.csproj", PathOf("/a/A.csproj"));
        string together = PathOf("/a/A.csproj", "/b;c/$(B).csproj");
        Assert.True(RestoredTogether.IsOne(together) && !RestoredTogether.IsOne("/a/build.proj"), together);
        Assert.Equal("/a/A.csproj;/b%3Bc/%24%28B%29.csproj", XDocument.Load(together).Descendants("RestoreGraphProjectInput").Single().Value);
        Assert.Equal(together, PathOf("/a/A.csproj", "/b;c/$(B).csproj"));
    }

    [Fact]
    public void It_is_restored_with_the_sdk_the_solutions_folder_asks_for()
    {
        string asked = Path.Combine(folder, "global.json"), beside = Path.Combine(Path.GetDirectoryName(PathOf("/a/A.csproj", "/b/B.csproj"))!, "global.json");
        Assert.False(File.Exists(beside));
        File.WriteAllText(asked, "{ \"sdk\": { \"version\": \"10.0.100\" } } // ours");
        PathOf("/a/A.csproj", "/b/B.csproj");
        Assert.Equal(File.ReadAllText(asked), File.ReadAllText(beside));
        File.WriteAllText(asked, "{ \"sdk\": { \"paths\": [ \".dotnet\", \"$host$\" ] } }");
        PathOf("/a/A.csproj", "/b/B.csproj");
        using (JsonDocument read = JsonDocument.Parse(File.ReadAllText(beside)))
        {
            Assert.Equal([Path.Combine(folder, ".dotnet"), "$host$"], read.RootElement.GetProperty("sdk").GetProperty("paths").EnumerateArray().Select(p => p.GetString()));
        }
        File.Delete(asked);
        PathOf("/a/A.csproj", "/b/B.csproj");
        Assert.False(File.Exists(beside), "A global.json taken away still chose the SDK");
    }
}
