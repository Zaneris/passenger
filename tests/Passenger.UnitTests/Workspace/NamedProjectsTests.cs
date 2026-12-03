using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>A project named in words as a person names it: by its shown name, else its file's name with or without its
/// extension, letter case aside, the way that names any first; a name two projects answer to alike names both, so the asker
/// is refused rather than given one of them.</summary>
public class NamedProjectsTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "names");

    /// <summary>Kit builds the assembly Kit.Core, so the Solution view shows it as "Kit (Kit.Core)"; two Core projects build
    /// Core and Other.Core, and two Tool projects build A and B.</summary>
    private static readonly (string Path, string Shown)[] Projects =
    [
        (At("Kit", "Kit.csproj"), "Kit (Kit.Core)"),
        (At("Core", "Core.csproj"), "Core"),
        (At("Other", "Core.csproj"), "Core (Other.Core)"),
        (At("A", "Tool.csproj"), "Tool (A)"),
        (At("B", "Tool.csproj"), "Tool (B)"),
    ];

    [Fact]
    public void A_project_is_named_by_its_shown_name_else_its_files_name_and_an_ambiguous_name_names_each() => Cases.Each<(string Asked, string[] Named)>(
    [
        ("Kit", [At("Kit", "Kit.csproj")]),
        ("Kit.csproj", [At("Kit", "Kit.csproj")]),
        ("Kit (Kit.Core)", [At("Kit", "Kit.csproj")]),
        ("kit", [At("Kit", "Kit.csproj")]),
        ("Core", [At("Core", "Core.csproj")]),
        ("Core.csproj", [At("Core", "Core.csproj"), At("Other", "Core.csproj")]),
        ("Tool", [At("A", "Tool.csproj"), At("B", "Tool.csproj")]),
        ("Tool (B)", [At("B", "Tool.csproj")]),
        ("Kit.Core", []),
        ("Kit/Kit.csproj", []),
    ], row =>
    {
        IReadOnlyList<string> named = NamedProjects.Of(Projects, row.Asked);
        Assert.True(named.SequenceEqual(row.Named), $"\"{row.Asked}\" named [{string.Join(", ", named)}], where a person naming it so means "
            + $"[{string.Join(", ", row.Named)}]: a shown name first, then a file's name, several where they answer alike, and an assembly's or a path never");
    }, row => row.Asked);

    private static string At(string folder, string file) => Path.Combine(Root, folder, file);
}
