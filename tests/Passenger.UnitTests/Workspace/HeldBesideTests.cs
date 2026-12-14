using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>The files projects hold that the open folder's walk passes over, which the Solution view's filter matches and Find
/// in Files searches beside the folder's own: one linked in from elsewhere or in a folder the walk never enters, each once,
/// never a folder, a shared project's or the system's own, nor one on a share, which no question of the disk may reach; in
/// a build's output only the code a build generates, in node_modules nothing.</summary>
public sealed class HeldBesideTests
{
    private static readonly string Root = Path.Join(Path.GetTempPath(), "held-beside", "Shop");

    private static readonly string Elsewhere = Path.Join(Path.GetTempPath(), "held-beside", "Ledger");

    [Fact]
    public void The_files_projects_hold_beside_the_folders_walk_are_those_it_passes_over() => Cases.All(
        ("a file linked in from outside the folder is beside it and one the walk lists is not", A_file_linked_in_from_outside_the_folder_is_beside_it_and_one_the_walk_lists_is_not),
        ("the files the walk lists cost as little among ten thousand as among ten", The_files_the_walk_lists_cost_as_little_among_ten_thousand_as_among_ten),
        ("a file in a folder the walk passes over is beside it and a hidden ones only past a projects walk", A_file_in_a_folder_the_walk_passes_over_is_beside_it_and_a_hidden_ones_only_past_a_projects_walk),
        ("a file on a share is never beside it however its project names it", A_file_on_a_share_is_never_beside_it_however_its_project_names_it),
        ("a folder a shared projects file and the systems own are never beside it and a file two projects hold is there once", A_folder_a_shared_projects_file_and_the_systems_own_are_never_beside_it_and_a_file_two_projects_hold_is_there_once),
        ("of what a project holds in a builds output only the code a build generates is beside it and in node modules nothing", Of_what_a_project_holds_in_a_builds_output_only_the_code_a_build_generates_is_beside_it_and_in_node_modules_nothing));

    private void A_file_linked_in_from_outside_the_folder_is_beside_it_and_one_the_walk_lists_is_not()
    {
        string linked = Path.Join(Elsewhere, "Book.cs");
        string second = Path.Join(Elsewhere, "Rate.cs");
        ProjectModel shop = Project(
            "Shop",
            new EvaluatedItem(MSBuildNames.Compile, Path.Join(Root, "Shop", "Order.cs")),
            new EvaluatedItem(MSBuildNames.Compile, linked, Link: "Ledger/Book.cs"),
            new EvaluatedItem(MSBuildNames.Compile, second, Link: "Ledger/Rate.cs"),
            new EvaluatedItem(MSBuildNames.None, Path.Join(Root, "docs", "guide.md"), Link: "guide.md"));
        Assert.Equal([linked, second], FolderWalk.HeldBeside([shop], Root));
    }

    /// <summary>Go to File asks for the files beside the walk as it opens: what it costs grows with those alone (#3064).</summary>
    private void The_files_the_walk_lists_cost_as_little_among_ten_thousand_as_among_ten()
    {
        long few = Allocated(10);
        long many = Allocated(10_000);
        Assert.True(many <= few, $"Files already in the walk allocated {few:N0} bytes for 10 files and {many:N0} for 10,000");

        static long Allocated(int count)
        {
            ProjectModel project = Project("Shop", [.. Enumerable.Range(0, count)
                .Select(i => new EvaluatedItem(MSBuildNames.Compile, Path.Join(Root, "Shop", $"Order{i}.cs")))]);
            long before = GC.GetAllocatedBytesForCurrentThread();
            IReadOnlyList<string> found = FolderWalk.HeldBeside([project], Root);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Empty(found);
            return allocated;
        }
    }

    private void A_file_in_a_folder_the_walk_passes_over_is_beside_it_and_a_hidden_ones_only_past_a_projects_walk()
    {
        string built = Path.Join(Root, "Shop", "obj", "Generated.cs");
        string hidden = Path.Join(Root, "Shop", ".config", "tools.json");
        ProjectModel shop = Project("Shop", new EvaluatedItem(MSBuildNames.Compile, built), new EvaluatedItem(MSBuildNames.None, hidden));
        Assert.Equal([built], FolderWalk.HeldBeside([shop], Root));
        Assert.Equal([built, hidden], FolderWalk.HeldBeside([shop], shop.Folder, built: true));
    }

    private void A_file_on_a_share_is_never_beside_it_however_its_project_names_it()
    {
        string shared = "//server/share/Common.cs";
        Assert.False(FoundPaths.Askable(shared), "The share's path is one the disk may be asked of, so the case holds nothing");
        ProjectModel shop = Project("Shop", new EvaluatedItem(MSBuildNames.Compile, shared, Link: "Common.cs"));
        Assert.Empty(FolderWalk.HeldBeside([shop], Root));
    }

    private void A_folder_a_shared_projects_file_and_the_systems_own_are_never_beside_it_and_a_file_two_projects_hold_is_there_once()
    {
        string both = Path.Join(Elsewhere, "Rates.cs");
        ProjectModel shop = Project("Shop", new EvaluatedItem(MSBuildNames.Folder, Path.Join(Elsewhere, "Empty")),
            new EvaluatedItem(MSBuildNames.Compile, Path.Join(Elsewhere, "Shared", "Tax.cs"), Shared: Path.Join(Elsewhere, "Shared", "Shared.projitems")),
            new EvaluatedItem(MSBuildNames.None, Path.Join(Elsewhere, ".DS_Store")), new EvaluatedItem(MSBuildNames.Compile, both, Link: "Rates.cs"));
        ProjectModel till = Project("Till", new EvaluatedItem(MSBuildNames.Compile, both, Link: "Rates.cs"));
        Assert.Equal([both], FolderWalk.HeldBeside([shop, till], Root));
    }

    private void Of_what_a_project_holds_in_a_builds_output_only_the_code_a_build_generates_is_beside_it_and_in_node_modules_nothing()
    {
        // Code a build step wrote that Shop compiles, a generator's emitted files it shows, and generated code linked in from elsewhere.
        string version = Path.Join(Root, "Shop", "obj", "Debug", "Version.g.cs");
        string emitted = Path.Join(Root, "Shop", "obj", "generated", "Kit", "Shop.Kit.g.cs");
        string strings = Path.Join(Root, "Shop", "obj", "Strings.Designer.vb");
        string shared = Path.Join(Elsewhere, "Shared", "obj", "Shared.g.cs");
        ProjectModel shop = Project("Shop", new EvaluatedItem(MSBuildNames.Compile, version), new EvaluatedItem(MSBuildNames.None, emitted), new EvaluatedItem(MSBuildNames.None, strings),
            new EvaluatedItem(MSBuildNames.Compile, shared, Link: "Shared.g.cs"),
            // What else a build leaves, a stale obj's or a copy in bin, whatever the item.
            new EvaluatedItem(MSBuildNames.None, Path.Join(Root, "Shop", "obj", "project.assets.json")), new EvaluatedItem(MSBuildNames.Content, Path.Join(Root, "Shop", "bin", "Debug", "appsettings.json")),
            new EvaluatedItem(MSBuildNames.EmbeddedResource, Path.Join(Elsewhere, "Shared", "bin", "Shared.resources")),
            // A node package's files, which a plain project's None takes in, its own code compiled, or a link to another folder's.
            new EvaluatedItem(MSBuildNames.None, Path.Join(Root, "Shop", "node_modules", "kit", "index.js")), new EvaluatedItem(MSBuildNames.Compile, Path.Join(Root, "Shop", "node_modules", "kit", "Interop.cs")),
            new EvaluatedItem(MSBuildNames.Content, Path.Join(Elsewhere, "web", "node_modules", "kit", "kit.css"), Link: "wwwroot/kit.css"));
        Assert.Equal([version, emitted, strings, shared], FolderWalk.HeldBeside([shop], Root));
        Assert.Equal([version, emitted, strings, shared], FolderWalk.HeldBeside([shop], shop.Folder, built: true));
    }

    /// <summary>A project in a folder of its own under the open folder, evaluated as holding <paramref name="items"/>.</summary>
    private static ProjectModel Project(string name, params EvaluatedItem[] items)
    {
        string path = Path.Join(Root, name, $"{name}.csproj");
        return ProjectModel.From(path, new EvaluatedProject { Path = path, OutputType = "Library", TargetFrameworks = ["net11.0"], Items = items });
    }
}
