using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.UnitTests.Unity;

/// <summary>Unity as Passenger reads it from its files alone: a running program told as Unity's editor on its project or a
/// player by the executable's layout, and a project by its version file.</summary>
public sealed class UnityTests : IDisposable
{
    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public Task Unity_is_read_from_its_files_alone() => Cases.AllApartAsync<UnityTests>(
        ("A program is told as Unitys editor on its project or a player by its executables layout", test => test.A_program_is_told_as_Unitys_editor_on_its_project_or_a_player_by_its_executables_layout()),
        ("A project is found by its version file from any folder in it and its editor version read", test => test.A_project_is_found_by_its_version_file_from_any_folder_in_it_and_its_editor_version_read()));

    private Task A_program_is_told_as_Unitys_editor_on_its_project_or_a_player_by_its_executables_layout()
    {
        string project = Path.Combine(root, "Games", "Probe");
        string editor = Executable(OperatingSystem.IsMacOS() ? "Hub/7000.0.0a22/Unity.app/Contents/MacOS/Unity" : "Hub/7000.0.0a22/Editor/Unity");
        if (!OperatingSystem.IsMacOS())
        {
            Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(editor)!, "Data"));
        }
        string bundle = Executable("Builds/Probe.app/Contents/MacOS/Probe");
        Executable("Builds/Probe.app/Contents/Frameworks/UnityPlayer.dylib");
        string beside = Executable("Builds/Windows/Probe.exe");
        Executable("Builds/Windows/UnityPlayer.dll");
        string bare = Executable("Tools/Unity/Unity");
        Cases.Each<(string Path, string[] Words, UnityProgram? Told)>(
        [
            (editor, ["-batchmode", "-projectPath", project], new UnityProgram(UnityProgramKind.Editor, "Probe", project)),
            (editor, ["-projectpath", project + Path.DirectorySeparatorChar, "-useHub"], new UnityProgram(UnityProgramKind.Editor, "Probe", project + Path.DirectorySeparatorChar)),
            (editor, ["-batchmode"], new UnityProgram(UnityProgramKind.Editor, UnityPrograms.EditorExecutable, null)),
            (bundle, [], new UnityProgram(UnityProgramKind.Player, "Probe", null)),
            (beside, [], new UnityProgram(UnityProgramKind.Player, "Probe", null)),
            (bare, ["-projectPath", project], null),
        ], row =>
        {
            UnityProgram? told = UnityPrograms.Of(row.Path, [row.Path, .. row.Words]);
            Assert.True(told == row.Told, $"{row.Path} {string.Join(' ', row.Words)} was told as {told?.ToString() ?? "no Unity program"}, not "
                + $"{row.Told?.ToString() ?? "none"}, so Attach to Process names it wrongly and its user code is misjudged");
        }, row => $"{PathNames.Relative(root, row.Path)} {string.Join(' ', row.Words)}");
        return Task.CompletedTask;
    }

    private Task A_project_is_found_by_its_version_file_from_any_folder_in_it_and_its_editor_version_read()
    {
        string project = Path.Combine(root, "Probe");
        Directory.CreateDirectory(Path.Combine(project, "Assets", "Scripts"));
        Directory.CreateDirectory(Path.Combine(project, "ProjectSettings"));
        File.WriteAllText(Path.Combine(project, UnityProject.VersionFile), "m_EditorVersion: 7000.0.0a22\r\nm_EditorVersionWithRevision: 7000.0.0a22 (dbac4d68c4de)\r\n");
        Directory.CreateDirectory(Path.Combine(root, "Elsewhere"));

        Assert.True(UnityProject.Of(Path.Combine(project, "Assets", "Scripts")) is { } found && PathNames.Same(found, project),
            $"A folder of {project}'s Assets was found in {UnityProject.Of(Path.Combine(project, "Assets", "Scripts")) ?? "no Unity project"}");
        Assert.True(UnityProject.Of(Path.Combine(root, "Elsewhere")) is null, "A folder of no Unity project was found in one");
        Assert.True(UnityProject.EditorVersion(project) == "7000.0.0a22", $"{project}'s editor version read as {UnityProject.EditorVersion(project) ?? "none"}, not 7000.0.0a22");
        Assert.True(UnityProject.OwnFolders(project).SequenceEqual([Path.Combine(project, "Assets"), Path.Combine(project, "Packages")]),
            $"{project}'s own folders are {string.Join(", ", UnityProject.OwnFolders(project))}, not its Assets and Packages, so Just My Code takes others' code");
        return Task.CompletedTask;
    }

    /// <summary>An empty file at a path below the test's folder, its folders made: a program's executable or library.</summary>
    private string Executable(string relative)
    {
        string path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Empty);
        return path;
    }
}
