using System.Text.Json.Nodes;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.UnitTests.State;

/// <summary>How a document in a folder's .passenger keeps its paths (<see cref="KeptPaths"/>): every text and member name
/// at or below the top written from it and read back whole, whatever else a document holds read back as it was, a text
/// beginning "./" of itself among it.</summary>
public sealed class KeptPathsTests
{
    private static readonly string Top = PathNames.Canonical(Path.Combine(Path.GetTempPath(), "passenger-unit-shop"));

    private static string At(params string[] names) => Path.Combine([Top, .. names]);

    [Fact]
    public void A_folders_document_keeps_its_paths_from_the_top_and_reads_every_text_back_as_it_was() => Cases.All(
        ("paths below the top are written from it in forward slashes", Paths_below_the_top_are_written_from_it_in_forward_slashes),
        ("every text and member name reads back as it was", Every_text_and_member_name_reads_back_as_it_was));

    private void Paths_below_the_top_are_written_from_it_in_forward_slashes()
    {
        KeptPaths kept = new(Top);
        Assert.Equal("./src/App/Program.cs", kept.Written(At("src", "App", "Program.cs")));
        Assert.Equal("./.", kept.Written(Top));
        string beside = Path.Combine(Path.GetTempPath(), "passenger-unit-shop2", "Program.cs");
        Assert.True(kept.Written(beside) == beside, $"A path beside the top, its name beginning alike, was written as {kept.Written(beside)}, so moving the folder would carry it");
        Assert.True(kept.Written("./run.sh") == "././run.sh", $"An argument beginning ./ was written as {kept.Written("./run.sh")}, so it would read back as a path below the top");
    }

    private void Every_text_and_member_name_reads_back_as_it_was()
    {
        KeptPaths kept = new(Top);
        JsonObject document = new()
        {
            ["version"] = 3,
            ["recentFiles"] = new JsonArray(At("Shop.cs"), At("src", "App", "App.csproj"), Path.Combine(Path.GetTempPath(), "elsewhere.cs")),
            ["targetFrameworks"] = new JsonObject { [At("src", "App", "App.csproj")] = "net11.0" },
            ["arguments"] = "./run.sh --top ././x",
            ["repository"] = Top,
            ["plain"] = "relative/path.cs",
            ["count"] = 12,
            ["on"] = true,
            ["none"] = null,
        };
        JsonObject written = kept.ToDisk((JsonObject)document.DeepClone());
        Assert.True(written["targetFrameworks"] is JsonObject frameworks && frameworks.ContainsKey("./src/App/App.csproj"),
            $"A member named by a path below the top was written as {written["targetFrameworks"]?.ToJsonString()}");
        Assert.DoesNotContain(Top, written.ToJsonString(), StringComparison.Ordinal);
        JsonObject read = kept.FromDisk(written);
        Assert.True(JsonNode.DeepEquals(document, read), $"The document read back differs from the one written:\n{document.ToJsonString()}\n{read.ToJsonString()}");
    }
}
