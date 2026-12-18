using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Tags;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;

namespace Passenger.UnitTests.Lsp;

/// <summary>A completion answer read once from its bytes, in either of the protocol's shapes, its items given what the
/// list's defaults say of them, so a list Roslyn's server sends with its range and data said once reads as the same list
/// sent whole.</summary>
public class CompletionAnswerTests
{
    private const string Uri = "file:///work/src/Program.cs";

    [Fact]
    public void A_completion_answer_reads_once_as_the_same_list_sent_whole_its_items_given_the_lists_defaults() => Cases.All(
        ("a list with its range format and data said once reads as the same list sent whole", A_list_with_its_range_format_and_data_said_once_reads_as_the_same_list_sent_whole),
        ("each item reads how well it fits from the runs beside the list and never sends it back", Each_item_reads_how_well_it_fits_from_the_runs_beside_the_list_and_never_sends_it_back),
        ("an overloaded method's item names the same kind whichever overload its tags are of", An_overloaded_methods_item_names_the_same_kind_whichever_overload_its_tags_are_of),
        ("an answer of items alone or of nothing reads as the protocol says", An_answer_of_items_alone_or_of_nothing_reads_as_the_protocol_says));

    private void A_list_with_its_range_format_and_data_said_once_reads_as_the_same_list_sent_whole()
    {
        string range = """{"start":{"line":4,"character":8},"end":{"line":4,"character":10}}""";
        string data = $$$"""{"ResultId":3,"TextDocument":{"uri":"{{{Uri}}}"}}""";
        string whole = $$$"""
            {"isIncomplete":true,"itemDefaults":{"commitCharacters":[".",";"]},"items":[
              {"label":"StringBuilder","kind":7,"sortText":"0001","insertTextFormat":1,"textEdit":{"range":{{{range}}},"newText":"StringBuilder"},"data":{{{data}}}},
              {"label":"Stream","kind":7,"sortText":"0002","insertTextFormat":1,"textEdit":{"range":{{{range}}},"newText":"Stream"},"data":{{{data}}}},
              {"label":"override …","kind":2,"insertTextFormat":1,"textEdit":{"range":{{{range}}},"newText":"override "},"data":{{{data}}}},
              {"label":"Other","kind":5,"insertTextFormat":2,"textEdit":{"range":{"start":{"line":4,"character":0},"end":{"line":4,"character":10}},"newText":"Other"},"data":{"ResultId":4}}
            ]}
            """;
        string defaults = $$$"""
            {"isIncomplete":true,"itemDefaults":{"commitCharacters":[".",";"],"editRange":{{{range}}},"insertTextFormat":1,"data":{{{data}}}},"items":[
              {"label":"StringBuilder","kind":7,"sortText":"0001"},
              {"label":"Stream","kind":7,"sortText":"0002"},
              {"label":"override …","kind":2,"textEditText":"override "},
              {"label":"Other","kind":5,"insertTextFormat":2,"textEdit":{"range":{"start":{"line":4,"character":0},"end":{"line":4,"character":10}},"newText":"Other"},"data":{"ResultId":4}}
            ]}
            """;
        CompletionList sent = Read(whole);
        CompletionList said = Read(defaults);
        Assert.True(sent.IsIncomplete && said.IsIncomplete);
        Assert.Equal(sent.Items.Count, said.Items.Count);
        for (int i = 0; i < sent.Items.Count; i++)
        {
            CompletionItem a = sent.Items[i];
            CompletionItem b = said.Items[i];
            Assert.True(a.TextEdit == b.TextEdit, $"{a.Label}'s edit read as {b.TextEdit} from the list's defaults where the whole item says {a.TextEdit}: it would go in over another stretch");
            Assert.Equal(a.InsertTextFormat, b.InsertTextFormat);
            Assert.True(a.Data is { } sentData && b.Data is { } saidData && sentData.GetRawText().Replace(" ", "", StringComparison.Ordinal) == saidData.GetRawText().Replace(" ", "", StringComparison.Ordinal),
                $"{a.Label}'s data read as {b.Data} from the list's defaults where the whole item says {a.Data}: resolving it would find nothing");
        }
        Assert.Equal([".", ";"], said.ItemDefaults?.CommitCharacters);
    }

    private void Each_item_reads_how_well_it_fits_from_the_runs_beside_the_list_and_never_sends_it_back()
    {
        int[] priorities = [0, 0, 600, 600, 600, 0, int.MaxValue / 2, int.MinValue / 2, 0];
        int[] runs = Passenger.Roslyn.Extension.CompletionPriorities.Runs(priorities.Length, i => priorities[i])!;
        Assert.Equal([0, 2, 600, 3, 0, 1, int.MaxValue / 2, 1, int.MinValue / 2, 1, 0, 1], runs);
        Assert.Null(Passenger.Roslyn.Extension.CompletionPriorities.Runs(4, _ => 0));
        string items = string.Join(",", priorities.Select((_, i) => $$"""{"label":"Item{{i}}"}"""));
        CompletionList list = Read($$"""{"isIncomplete":false,"matchPriorities":[{{string.Join(",", runs)}}],"items":[{{items}}]}""");
        Assert.Equal(priorities, list.Items.Select(i => i.MatchPriority));
        Assert.DoesNotContain("600", JsonSerializer.Serialize(list.Items[2], Json.Options), StringComparison.Ordinal);

        // Runs that say more or fewer items than the list holds say nothing of any.
        CompletionList miscounted = Read($$"""{"isIncomplete":false,"matchPriorities":[600,2],"items":[{{items}}]}""");
        Assert.All(miscounted.Items, i => Assert.Equal(0, i.MatchPriority));
        Assert.All(Read($$"""{"isIncomplete":false,"items":[{{items}}]}""").Items, i => Assert.Equal(0, i.MatchPriority));
    }

    /// <summary>An item of a type's overloads, some declared as extension methods (JsonSerializer.Deserialize's), is a method
    /// whichever overload the server tagged it by, and one of extension methods alone is one in every order (#3098).</summary>
    private void An_overloaded_methods_item_names_the_same_kind_whichever_overload_its_tags_are_of()
    {
        const string Code = """
            public sealed class Element;

            public static class Serializer
            {
                public static T Deserialize<T>(string json) => default!;
                public static T Deserialize<T>(this Element element) => default!;
                public static T Read<T>(this Element element) => default!;
                public static T Read<T>(this string text) => default!;
            }
            """;
        CSharpCompilation compilation = CSharpCompilation.Create("Overloads", [CSharpSyntaxTree.ParseText(Code, cancellationToken: TestContext.Current.CancellationToken)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        INamedTypeSymbol serializer = compilation.GetTypeByMetadataName("Serializer")!;
        List<(string Label, CompletionKind Kind)> named = [];
        foreach ((string name, CompletionKind kind) in new[] { ("Deserialize", CompletionKind.AsListed), ("Read", CompletionKind.ExtensionMethod) })
        {
            ISymbol[] overloads = [.. serializer.GetMembers(name)];
            Assert.Equal(2, overloads.Length);
            // The server tags an item by one of its overloads, the first it lists: each of them first in turn.
            foreach (ISymbol[] order in new[] { overloads, [overloads[1], overloads[0]] })
            {
                string tag = order[0] is IMethodSymbol { IsExtensionMethod: true } ? WellKnownTags.ExtensionMethod : WellKnownTags.Method;
                CompletionKind said = CompletionItemNames.Of([tag, WellKnownTags.Public], null, order);
                Assert.True(said == kind, $"{name}<>'s item tagged by {order[0].ToDisplayString()} names {said}, where it names {kind} whichever overload it was tagged by: its badge would differ from run to run");
                named.Add((name, said));
            }
        }
        // Said beside the list, each item reads it as named.
        int[]? runs = CompletionKinds.Runs(named.Count, i => named[i].Kind);
        string items = string.Join(",", named.Select(n => $$"""{"label":"{{n.Label}}<>","kind":2}"""));
        CompletionList list = Read($$"""{"isIncomplete":false,"{{CompletionKinds.Member}}":[{{string.Join(",", runs ?? [])}}],"items":[{{items}}]}""");
        Assert.Equal(named.Select(n => n.Kind), list.Items.Select(i => i.Names));
    }

    private void An_answer_of_items_alone_or_of_nothing_reads_as_the_protocol_says()
    {
        CompletionList items = Read("""[{"label":"Main","kind":2}]""");
        Assert.False(items.IsIncomplete);
        Assert.Equal("Main", Assert.Single(items.Items).Label);
        Assert.Null(JsonSerializer.Deserialize<CompletionAnswer>("null", Json.Options));
    }

    private static CompletionList Read(string json) =>
        JsonSerializer.Deserialize<CompletionAnswer>(Encoding.UTF8.GetBytes(json), Json.Options)?.List ?? throw new InvalidOperationException("No list read");
}
