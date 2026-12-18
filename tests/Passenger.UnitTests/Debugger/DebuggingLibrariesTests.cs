using Passenger.Core;
using Passenger.Debugger;

namespace Passenger.UnitTests.Debugger;

/// <summary>A runtime whose own debugging library the system's loader refuses is said in Passenger's words with the
/// library and the loader's reason, never as dbgshim's debug component missing (#3250).</summary>
public sealed class DebuggingLibrariesTests : IDisposable
{
    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void A_debugging_library_the_loader_refuses_is_named_with_the_loaders_reason() => Cases.All(
        ("a DBI cut short is named with what the loader said of it", () =>
        {
            string dbi = Path.Join(root, DebuggingLibraries.Names[0]);
            File.WriteAllText(dbi, "not a library\n");
            Words? said = DebuggingLibraries.Refused(root);
            Assert.True(said is { } words && words.English.StartsWith($"The runtime's debugging library {dbi} won't load: ", StringComparison.Ordinal)
                && words.English.EndsWith(". A .NET built by Microsoft can be debugged.", StringComparison.Ordinal)
                && words.English.Length > $"The runtime's debugging library {dbi} won't load: . A .NET built by Microsoft can be debugged.".Length
                && !words.English.Contains($"{dbi}: ", StringComparison.Ordinal),
                $"A DBI the loader refuses was said as \"{said?.English}\", not by its path once with the loader's reason");
        }),
        ("a folder whose libraries are missing says nothing of its own, leaving dbgshim's words", () =>
        {
            string empty = Path.Join(root, "empty");
            Directory.CreateDirectory(empty);
            Assert.True(DebuggingLibraries.Refused(empty) is null, "A runtime folder with no debugging library was said to hold one the loader refuses");
        }));
}
