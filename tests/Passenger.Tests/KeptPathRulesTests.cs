using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using Passenger.App.Run;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>What a folder's .passenger keeps of its documents: the members that are paths say so, and a text a person typed reads
/// back as it was, whatever it begins with.</summary>
[Collection(Beside.Name)]
public sealed partial class KeptPathRulesTests
{
    /// <summary>Members named as a path is that hold none: a name, an id, or a place from the project's own folder.</summary>
    private static readonly HashSet<string> NoPaths = new(StringComparer.Ordinal) { "HeldFile.Path" };

    /// <summary>Members by the names their files have them by, as every kept document's are.</summary>
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

    /// <summary>A member of a document the .passenger keeps that is named as a path is, and not marked one, would be written whole,
    /// with the person's own folders in it, and lead nowhere in a clone.</summary>
    [Fact]
    public void Each_member_of_a_folders_documents_named_as_a_path_is_marked_one()
    {
        string store = File.ReadAllText(SourceFiles.CSharp().Single(f => f.Relative.EndsWith("Passenger.App/State/StateStore.cs", StringComparison.Ordinal)).Path);
        string[] arranged = [.. Arranged().Matches(store).Select(m => m.Groups[1].Value.Split('.')[^1]).Distinct(StringComparer.Ordinal)];
        Type[] documents = [.. typeof(StateStore).Assembly.GetTypes().Where(t => arranged.Contains(t.Name) && t.GetInterfaces().Any(i => i.Name == "IStateDocument`1"))];
        Assert.True(documents.Length == arranged.Length && arranged.Length > 8, $"StateStore keeps {string.Join(", ", arranged)} in a folder's .passenger, of which only {string.Join(", ", documents.Select(d => d.Name))} are found");
        SortedSet<string> unmarked = new(StringComparer.Ordinal);
        HashSet<Type> seen = [];
        foreach (Type document in documents)
        {
            Walk(document);
        }
        Assert.True(unmarked.Count == 0, $"Named as paths and not marked [KeptPath], so written whole into a folder's .passenger: {string.Join(", ", unmarked)}");

        void Walk(Type type)
        {
            if (type.IsGenericType || type.IsArray)
            {
                foreach (Type part in type.IsArray ? [type.GetElementType()!] : type.GetGenericArguments())
                {
                    Walk(part);
                }
                return;
            }
            if (type.IsEnum || type.Assembly.GetName().Name?.StartsWith("Passenger", StringComparison.Ordinal) != true || !seen.Add(type))
            {
                return;
            }
            foreach (PropertyInfo member in type.GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(p => p.CanWrite && p.GetCustomAttribute<JsonIgnoreAttribute>() is null))
            {
                if (PathLike().IsMatch(member.Name) && HoldsText(member.PropertyType) && member.GetCustomAttribute<KeptPathAttribute>() is null && !NoPaths.Contains($"{type.Name}.{member.Name}"))
                {
                    unmarked.Add($"{type.Name}.{member.Name}");
                }
                Walk(member.GetCustomAttribute<KeptPathAttribute>()?.As ?? member.PropertyType);
            }
        }
    }

    private static bool HoldsText(Type type) => type == typeof(string) || (type.IsGenericType && type.GetGenericArguments().Any(HoldsText));

    /// <summary>A run configuration's arguments that begin with a path below the top and go on with a URL, a switch or a .. read back
    /// as typed (#4000), in the person's own, a changed generated one and Run Anything's lines, its project from the top.</summary>
    [Fact]
    public void A_run_configurations_arguments_read_back_from_the_passenger_folder_as_typed()
    {
        string top = Path.TrimEndingDirectorySeparator(PathNames.Canonical(Path.GetTempPath()));
        string project = Path.Combine(top, "src", "App.csproj");
        foreach (string line in new[] { $"{Path.Combine(top, "seed.json")} --url http://localhost:5000", $"{Path.Combine(top, "in.csv")} /out:report.txt", $"{top}/../b.json ./c", "./run.sh" })
        {
            RunConfiguration run = new() { Name = "App", Project = project, Arguments = line, Environment = new() { ["SEED"] = line } };
            RunConfigurationsState state = new() { Configurations = [run], Edits = new() { ["App"] = new JsonObject { ["arguments"] = line, ["dockerfile"] = project } }, RecentCommands = [line] };
            JsonObject document = (JsonObject)JsonSerializer.SerializeToNode(state, Options)!;
            KeptPaths paths = new(top);
            JsonObject kept = paths.ToDisk((JsonObject)document.DeepClone(), typeof(RunConfigurationsState), Options);
            Assert.Equal("./src/App.csproj", kept["configurations"]![0]!["project"]!.GetValue<string>());
            Assert.Equal("./src/App.csproj", kept["edits"]!["App"]!["dockerfile"]!.GetValue<string>());
            Assert.True(JsonNode.DeepEquals(document, paths.FromDisk(kept)), $"The run configurations with \"{line}\" read back otherwise: {paths.FromDisk(kept).ToJsonString()}");
        }
    }

    [GeneratedRegex(@"(?:arranged|placed\?)\.Of<([\w.]+)>\(")]
    private static partial Regex Arranged();

    [GeneratedRegex("(Path|Paths|File|Files|Folder|Folders|Directory|Directories|Project|Projects|Repository|Dockerfile|Startups|Outputs)$")]
    private static partial Regex PathLike();
}
