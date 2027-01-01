using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.UnitTests.State;

/// <summary>How a document in a folder's .passenger keeps its paths (<see cref="KeptPaths"/>): what its type marks as one, at or
/// below the top, written from it and read back whole, and every text read back as it was typed: one beginning "./" of itself,
/// and a command line that begins with a path below the top.</summary>
public sealed class KeptPathsTests
{
    private static readonly string Top = PathNames.Canonical(Path.Combine(Path.GetTempPath(), "passenger-unit-shop"));

    private static string At(params string[] names) => Path.Combine([Top, .. names]);

    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

    private sealed record Kept
    {
        public int Version { get; init; }

        [KeptPath]
        public List<string> RecentFiles { get; init; } = [];

        [KeptPath]
        public Dictionary<string, string> TargetFrameworks { get; init; } = [];

        [KeptPath(Values = true)]
        public Dictionary<string, string> Startups { get; init; } = [];

        public List<Run> Runs { get; init; } = [];

        [KeptPath(As = typeof(Run))]
        public Dictionary<string, JsonNode?> Edits { get; init; } = [];

        [KeptPath]
        public string? Repository { get; init; }
    }

    private sealed record Run([property: KeptPath] string Project, string Arguments)
    {
        public Dictionary<string, string> Environment { get; init; } = [];
    }

    /// <summary>What a person may type that begins with a path below the top, or as one written from it does.</summary>
    private static readonly string[] Lines =
    [
        At("seed.json") + " --url http://localhost:5000", At("in.csv") + " /out:report.txt", At("a") + "/../b --x ./y", At("plain.json"), Top, At("double") + "//slash",
        "./run.sh --top ././x", "././x", "relative/path.cs", "http://localhost:5000", "",
    ];

    [Fact]
    public void A_folders_document_keeps_its_paths_from_the_top_and_reads_every_text_back_as_it_was() => Cases.All(
        ("paths below the top are written from it in forward slashes", Paths_below_the_top_are_written_from_it_in_forward_slashes),
        ("every text and member name reads back as it was", Every_text_and_member_name_reads_back_as_it_was),
        ("a text that is no path is written as it was typed", A_text_that_is_no_path_is_written_as_it_was_typed),
        ("what another version keeps reads back as it was", What_another_version_keeps_reads_back_as_it_was));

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
        Kept document = new()
        {
            Version = 3,
            RecentFiles = [At("Shop.cs"), At("src", "App", "App.csproj"), Path.Combine(Path.GetTempPath(), "elsewhere.cs"), .. Lines],
            TargetFrameworks = new() { [At("src", "App", "App.csproj")] = "net11.0" },
            Startups = new() { [At("src", "Data", "Data.csproj")] = At("src", "App", "App.csproj") },
            Repository = Top,
        };
        JsonObject written = Written(document);
        Assert.Equal(["./src/App/App.csproj"], Names(written["targetFrameworks"]));
        Assert.Equal("""{"./src/Data/Data.csproj":"./src/App/App.csproj"}""", written["startups"]!.ToJsonString());
        Assert.Equal("./.", written["repository"]!.GetValue<string>());
        Assert.Equal("./Shop.cs", written["recentFiles"]![0]!.GetValue<string>());
        ReadsBack(document, written);
    }

    /// <summary>A run's arguments and its variables, its own and an edit's, beginning with a path below the top: kept as typed, in the
    /// file too, so that no system reads them as a path of its own.</summary>
    private void A_text_that_is_no_path_is_written_as_it_was_typed()
    {
        foreach (string line in Lines)
        {
            Run run = new(At("src", "App", "App.csproj"), line) { Environment = new() { ["SEED"] = line } };
            Kept document = new() { Runs = [run], Edits = new() { ["App"] = JsonSerializer.SerializeToNode(run, Options) } };
            JsonObject written = Written(document);
            string kept = line.StartsWith("./", StringComparison.Ordinal) ? "./" + line : line;
            foreach (JsonNode one in new[] { written["runs"]![0]!, written["edits"]!["App"]! })
            {
                Assert.Equal("./src/App/App.csproj", one["project"]!.GetValue<string>());
                Assert.Equal(kept, one["arguments"]!.GetValue<string>());
                Assert.Equal(kept, one["environment"]!["SEED"]!.GetValue<string>());
            }
            ReadsBack(document, written);
        }
    }

    /// <summary>A member this version does not know may hold paths or texts: each reads back as it was, a path from the top.</summary>
    private void What_another_version_keeps_reads_back_as_it_was()
    {
        KeptPaths kept = new(Top);
        JsonObject document = new()
        {
            ["later"] = new JsonObject { [At("Shop.cs")] = new JsonArray([.. Lines.Select(l => (JsonNode)JsonValue.Create(l))]), ["count"] = 12, ["on"] = true, ["none"] = null },
        };
        JsonObject written = kept.ToDisk((JsonObject)document.DeepClone(), typeof(Kept), Options);
        Assert.Equal(["./Shop.cs", "count", "on", "none"], Names(written["later"]));
        JsonObject read = kept.FromDisk(written);
        Assert.True(JsonNode.DeepEquals(document, read), $"The document read back differs from the one written:\n{document.ToJsonString()}\n{read.ToJsonString()}");
    }

    private static string[] Names(JsonNode? node) => [.. ((JsonObject)node!).Select(m => m.Key)];

    private static JsonObject Written(Kept document) => new KeptPaths(Top).ToDisk((JsonObject)JsonSerializer.SerializeToNode(document, Options)!, typeof(Kept), Options);

    private static void ReadsBack(Kept document, JsonObject written)
    {
        JsonNode was = JsonSerializer.SerializeToNode(document, Options)!;
        JsonObject read = new KeptPaths(Top).FromDisk(written);
        Assert.True(JsonNode.DeepEquals(was, read), $"The document read back differs from the one written:\n{was.ToJsonString()}\n{read.ToJsonString()}");
    }
}
