using System.Reflection;
using Passenger.App;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>A list to choose a project from is one everywhere: by name, two of one name told apart (<see cref="ListedProject"/>).</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed class ProjectListRulesTests
{
    /// <summary>Projects put in an order by some text of theirs outside <see cref="ListedProject"/>, and its label given a project
    /// by its bare name, fail here, but where what is ordered is no list to choose from: each such place is named with why.</summary>
    [Fact]
    public void Every_list_to_choose_a_project_from_is_made_in_one_place()
    {
        Dictionary<string, string> otherwise = new()
        {
            ["ExplorerTree.LoadSolution"] = "the Explorer's tree lists a solution's rows as a folder's",
            ["FolderPackages.StaleRestoredAsync"] = "the order projects are restored in",
            ["MainWindow.EnlistAsync"] = "the project an answer opens on",
            ["ProjectSession.ConfiguredCodeOf"] = "the order an app's programs are read in",
            ["RunConfiguration.Generate"] = "run configurations, in the order of their names",
            ["CheckRows.Of"] = "a check row's choice, listed by who made it",
            ["ProjectLabel.Show"] = "the label itself",
        };
        MethodInfo bare = typeof(ProjectLabel).GetMethod(nameof(ProjectLabel.Show), [typeof(ProjectModel), typeof(string), typeof(Words)])!;
        HashSet<string> found = [];
        foreach (Type type in typeof(ListedProject).Assembly.GetTypes().Where(t => BuiltCalls.Outermost(t) != typeof(ListedProject)))
        {
            foreach (MethodBase method in BuiltCalls.Declared(type).Where(m => BuiltCalls.Of(m).Any(c => c.Called.Equals(bare) || Orders(c.Called))))
            {
                found.Add(BuiltCalls.WrittenIn(method));
            }
        }
        Assert.Equal([], otherwise.Keys.Except(found).Order(StringComparer.Ordinal));
        string[] apart = [.. found.Except(otherwise.Keys).Order(StringComparer.Ordinal)];
        Assert.True(apart.Length == 0, $"These order or name projects by themselves, so one of a name reads as another and the same projects stand in another order than in the next list: "
            + $"list them through {nameof(ListedProject)}.{nameof(ListedProject.Of)}:\n{string.Join('\n', apart)}");
    }

    /// <summary>By name in the person's alphabet, each project once, two of one name told apart by where they lie, one alone by nothing.</summary>
    [Fact]
    public void Projects_are_listed_by_name_and_two_of_one_name_told_apart()
    {
        string root = Path.Combine(Path.GetTempPath(), "shop");
        ProjectModel At(params string[] path) => ProjectModel.Unevaluated(Path.Combine([root, .. path]));
        IReadOnlyList<ListedProject> listed = ListedProject.Of([At("web", "Web.csproj"), At("south", "Data", "Data.csproj"), At("api", "api.csproj"), At("north", "Data", "Data.csproj"), At("web", "Web.csproj")]);
        Assert.Equal(["api", "Data", "Data", "Web"], listed.Select(l => l.Project.Name));
        Assert.Equal([true, false, false, true], listed.Select(l => l.Apart is null));
        Assert.Equal(4, listed.Select(l => l.Named.English).Distinct().Count());
        Assert.Contains("north", listed[1].Apart, StringComparison.Ordinal);

        // In one folder, by their files' names.
        IReadOnlyList<ListedProject> beside = ListedProject.Of([At("Data.fsproj"), At("Data.csproj")]);
        Assert.Equal(["Data.csproj", "Data.fsproj"], beside.Select(l => l.Apart));
    }

    private static bool Orders(MethodBase called) => called is MethodInfo { IsGenericMethod: true, Name: nameof(Enumerable.OrderBy) or nameof(Enumerable.OrderByDescending) or nameof(Enumerable.ThenBy)
        or nameof(Enumerable.ThenByDescending) } ordering && ordering.DeclaringType == typeof(Enumerable) && ordering.GetGenericArguments() is [var of, var by] && of == typeof(ProjectModel) && by == typeof(string);
}
