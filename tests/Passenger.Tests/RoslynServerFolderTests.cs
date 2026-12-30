using Passenger.Lsp;

namespace Passenger.Tests;

/// <summary>The copy of Roslyn's server Passenger runs where it may not write beside its own: named by what the carried
/// server is, so an update never goes on with the copy of the one before.</summary>
public sealed class RoslynServerFolderTests : IDisposable
{
    private readonly string carried = TestFolders.Create("server-carried-");

    public void Dispose() => TestFolders.Delete(carried);

    /// <summary>As an update writes the server's assembly: at the length it had, and by a package that keeps no times.</summary>
    [Fact]
    public void A_server_whose_assembly_changed_takes_a_copy_of_its_own_though_its_length_and_time_are_the_same()
    {
        string assembly = Path.Combine(carried, RoslynServerFolder.Assembly);
        DateTime written = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        File.WriteAllBytes(assembly, [1, 2, 3, 4]);
        File.SetLastWriteTimeUtc(assembly, written);
        string before = RoslynServerFolder.Stamp(carried);

        Assert.Equal(before, RoslynServerFolder.Stamp(carried));
        File.WriteAllBytes(assembly, [1, 2, 3, 5]);
        File.SetLastWriteTimeUtc(assembly, written);

        Assert.True(before != RoslynServerFolder.Stamp(carried), $"The server written anew has the copy {before} of the one before, so an update would run that one");
    }
}
