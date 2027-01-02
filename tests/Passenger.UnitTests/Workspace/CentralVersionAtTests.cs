using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>A central version moved in the one element an evaluation names by its line (<see cref="ProjectEdits.WithCentralVersionAt"/>),
/// where a file gives a package several: every other element and character as it was, and nothing where none is there.</summary>
public sealed class CentralVersionAtTests
{
    private const string Id = "Passenger.Sample";

    private const string Props = "<Project>\r\n  <ItemGroup Condition=\"'$(TargetFramework)' == 'net10.0'\">\r\n    <PackageVersion Include=\"Passenger.Sample\" Version=\"10.0.0\" />\r\n"
        + "  </ItemGroup>\r\n  <ItemGroup>\r\n    <PackageVersion Include=\"Passenger.Sample\">\r\n      <Version>11.0.0</Version>\r\n    </PackageVersion>\r\n"
        + "    <PackageVersion Update=\"passenger.sample\" Version=\"12.0.0\" />\r\n  </ItemGroup>\r\n</Project>\r\n";

    [Fact]
    public void A_version_is_read_and_written_in_the_one_element_at_its_line() => Cases.Each<(int line, string? held)>(
    [
        (3, "10.0.0"),
        (6, "11.0.0"),
        (9, "12.0.0"),
        (2, null),
        (7, null),
    ], row =>
    {
        Assert.Equal(row.held, ProjectEdits.CentralVersionAt(Props, Id, row.line));
        Assert.Equal(row.held is null ? null : Props.Replace(row.held, "13.0.0", StringComparison.Ordinal), ProjectEdits.WithCentralVersionAt(Props, Id, row.line, "13.0.0"));
        Assert.Null(ProjectEdits.CentralVersionAt(Props, "Passenger.Other", row.line));
    });
}
