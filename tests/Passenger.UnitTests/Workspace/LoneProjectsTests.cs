using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>What a project with no solution opens as: a C#, Visual Basic, F# or database one by its own file or by
/// the folder it lies alone in, several as their folder's.</summary>
public sealed class LoneProjectsTests : IDisposable
{
    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    public void Dispose() => Directory.Delete(root, recursive: true);

    private string Project(string path)
    {
        string full = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
        return full;
    }

    [Fact]
    public void A_project_of_any_of_NETs_languages_or_a_databases_opens_by_itself_and_by_its_folder() => Cases.Each<string>([".csproj", ".vbproj", ".fsproj", ".sqlproj"], extension =>
    {
        string project = Project(Path.Combine("lone" + extension, "Till" + extension));
        string folder = Path.GetDirectoryName(project)!;
        Assert.True(WorkspaceModel.Opens(project), $"{extension} opens as text");
        foreach (WorkspaceModel? read in (WorkspaceModel?[])[WorkspaceModel.Read(folder), WorkspaceModel.Read(folder, project), WorkspaceModel.ReadSolution(folder)])
        {
            Assert.Equal((project, "Till"), (read?.ProjectFile, read?.Name));
            Assert.Equal([project], read!.Projects.Select(p => p.Path));
        }
    });

    [Fact]
    public void Projects_of_two_languages_in_a_folder_are_the_folders_and_each_opens_by_name()
    {
        string[] projects = [Project("Shop.csproj"), Project("Till.vbproj")];
        WorkspaceModel read = WorkspaceModel.Read(root);
        Assert.Null(read.ProjectFile);
        Assert.Equal(projects, read.Projects.Select(p => p.Path).Order(StringComparer.Ordinal));
        Assert.Equal(projects[1], WorkspaceModel.Read(root, projects[1]).ProjectFile);
    }

    /// <summary>Upgrade Projects to a Newer .NET reads C# alone, so a Visual Basic project of the old format is none it takes.</summary>
    [Fact]
    public void Only_a_C_sharp_project_of_the_old_format_is_one_to_upgrade() => Cases.Each<(string File, bool Taken)>([("Shop.csproj", true), ("Till.vbproj", false), ("Sums.fsproj", false)], row =>
    {
        string file = Path.Combine(root, row.File);
        Assert.Equal(row.Taken, (ProjectModel.Unevaluated(file) with { Evaluated = new EvaluatedProject { Path = file, IsClassic = true } }).IsClassic);
    });

    [Fact]
    public void Another_kind_of_project_opens_as_text() => Cases.Each<string>(["Build.proj", "Web.esproj"], file => Assert.False(WorkspaceModel.Opens(Path.Combine(root, file))));
}
