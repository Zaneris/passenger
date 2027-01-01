using System.Text.RegularExpressions;

namespace Passenger.Tests;

/// <summary>What Passenger.Workspace asks of the disk: a path that a workspace's own file names goes through NamedPaths, which
/// knows where that may be asked. Every other ask there is of a path that came another way, counted here by file with which way,
/// so one more has to say where its path comes from.</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed partial class NamedPathsRulesTests
{
    private const string Listed = "a fixed name in a folder open or found by listing it",
        Given = "the file or folder that the person, or the IDE, works on",
        Evaluated = "what MSBuild made of a project, which only a folder trusted is asked",
        Machine = "a program or a folder of this machine's";

    private static readonly Dictionary<string, (int Asks, string Of)> Known = new(StringComparer.Ordinal)
    {
        ["AotCompiler.cs"] = (2, Evaluated),
        ["AotSites.cs"] = (3, Evaluated),
        ["AppSettingsFiles.cs"] = (2, Listed),
        ["AssemblyRedirects.cs"] = (1, Evaluated),
        ["BackingServices.cs"] = (1, Listed),
        ["CompanionFiles.cs"] = (5, Given),
        ["Conversion/ClassicProjects.cs"] = (4, Given),
        ["Conversion/ContainerImages.cs"] = (1, Listed),
        ["Conversion/ModernPackages.cs"] = (5, Machine),
        ["CustomTools/DataSetTool.cs"] = (3, Evaluated),
        ["CustomTools/TemplateTool.cs"] = (4, Evaluated),
        ["FirstFiles.cs"] = (6, Listed),
        ["FolderWalk.cs"] = (5, Listed),
        ["FolderWatching.cs"] = (1, Machine),
        ["Gherkin/ReqnrollConfig.cs"] = (1, Listed),
        ["GodotEngineClasses.cs"] = (1, Machine),
        ["GodotExports.cs"] = (2, Listed),
        ["GodotPlugins.cs"] = (4, Listed),
        ["GodotProject.cs"] = (10, Listed + ", and " + Evaluated),
        ["IgnoredFolders.cs"] = (4, Listed),
        ["NodeProjects.cs"] = (3, Listed),
        ["ProgramEdits.cs"] = (1, Given),
        ["ProgramProjects.cs"] = (2, Given),
        ["ProjectEdits.cs"] = (1, Given),
        ["ProjectHost.cs"] = (6, Machine),
        ["ProjectSettings.cs"] = (2, Evaluated),
        ["RunsFile.cs"] = (2, Listed),
        ["SharedProjects.cs"] = (3, Listed),
        ["SolutionEdits.cs"] = (4, Given),
        ["SolutionFilter.cs"] = (2, Given),
        ["SolutionLaunch.cs"] = (2, Listed),
        ["SolutionModel.cs"] = (12, Given + ", and " + Evaluated),
        ["UnityEditors.cs"] = (3, Machine),
        ["UnityHub.cs"] = (1, Machine),
        ["UnityNewProjects.cs"] = (4, Machine),
        ["UnityPlatforms.cs"] = (4, Machine),
        ["UnityProject.cs"] = (4, Listed),
        ["UnityScripts.cs"] = (8, Listed),
        ["UnityShaderNames.cs"] = (3, Listed),
        ["WebServing.cs"] = (2, Listed),
        ["WorkspaceModel.cs"] = (12, Listed),
        ["WrittenPipe.cs"] = (2, Machine),
        ["YarnPnp.cs"] = (7, "what the manifest places, which NamedPaths was asked of"),
    };

    [Fact]
    public void A_path_that_a_workspaces_file_names_is_asked_of_the_disk_only_through_NamedPaths()
    {
        const string Root = "src/Passenger.Workspace/";
        Dictionary<string, int> asks = SourceFiles.CSharp().Where(file => file.Relative.StartsWith(Root, StringComparison.Ordinal))
            .Select(file => (Name: file.Relative[Root.Length..], Asks: File.ReadLines(file.Path).Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)).Sum(line => Ask().Count(line))))
            .Where(file => file.Asks > 0).ToDictionary(file => file.Name, file => file.Asks, StringComparer.Ordinal);
        string[] moved = [.. asks.Keys.Union(Known.Keys).Where(name => asks.GetValueOrDefault(name) != Known.GetValueOrDefault(name).Asks).Order(StringComparer.Ordinal)
            .Select(name => $"{Root}{name} asks the disk {asks.GetValueOrDefault(name)} times, {Known.GetValueOrDefault(name).Asks} known{(Known.TryGetValue(name, out (int, string Of) known) ? $" ({known.Of})" : string.Empty)}")];
        Assert.True(moved.Length == 0, "A path read out of a file of the workspace's goes through NamedPaths, which asks the disk only where it may; where the path comes another way, "
            + $"count it here, saying which:\n{string.Join('\n', moved)}");
    }

    [GeneratedRegex(@"(?<![\w.])(?:System\.IO\.)?(?:File\.(?:Exists|Open\w*|Read\w*|GetLastWriteTime\w*|GetAttributes)|Directory\.(?:Exists|Enumerate\w*|GetFiles|GetDirectories|GetLastWriteTime\w*)"
        + @"|PathNames\.(?:Canonical|SameFile|Walked|FilesUnder|FoldersUnder)|new (?:FileInfo|DirectoryInfo|FileStream|StreamReader)(?=\()|FileText\.Load|Stamps\.File|SharedRead\.\w+)\b")]
    private static partial Regex Ask();
}
