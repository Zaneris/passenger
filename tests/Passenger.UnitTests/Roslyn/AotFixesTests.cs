using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Passenger.Roslyn.Extension;
using Passenger.TestTables;

namespace Passenger.UnitTests.Roslyn;

/// <summary>What Show Fixes offers at a line of an app for native AOT that would build and then fail: the code it writes in
/// that line's place, the context it tells of the type, and nothing where no change would have the app do as it did.</summary>
public sealed class AotFixesTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private const string Project = "/shop/Shop.csproj";

    /// <summary>A call in <see cref="Code"/>'s method, what it becomes (null where nothing is offered), and the type a context
    /// is told of, by the context's name.</summary>
    private static readonly (string Written, string? Becomes, string Told)[] Json =
    [
        ("JsonSerializer.Serialize(ada)", "JsonSerializer.Serialize(ada, AppJsonContext.Default.Person)", "AppJsonContext: Person"),
        ("JsonSerializer.Deserialize<Person>(text)", "JsonSerializer.Deserialize(text, AppJsonContext.Default.Person)", "AppJsonContext: Person"),
        ("JsonSerializer.Serialize(new[] { ada })", "JsonSerializer.Serialize(new[] { ada }, AppJsonContext.Default.PersonArray)", "AppJsonContext: Person[]"),
        ("JsonSerializer.Deserialize<Dictionary<string, List<int?>>>(text)", "JsonSerializer.Deserialize(text, AppJsonContext.Default.DictionaryStringListNullableInt32)", "AppJsonContext: Dictionary<string, List<int?>>"),
        // No typeof takes a class that may be null as one, but as part of another type.
        ("JsonSerializer.Deserialize<Person?>(text)", "JsonSerializer.Deserialize(text, AppJsonContext.Default.Person)", "AppJsonContext: Person"),
        ("JsonSerializer.Deserialize<List<Person?>?>(text)", "JsonSerializer.Deserialize(text, AppJsonContext.Default.ListPerson)", "AppJsonContext: List<Person?>"),
        ("JsonSerializer.Deserialize<Person?[]?>(text)", "JsonSerializer.Deserialize(text, AppJsonContext.Default.PersonArray)", "AppJsonContext: Person?[]"),
        ("JsonSerializer.Serialize(ada, typeof(Person))", "JsonSerializer.Serialize(ada, typeof(Person), AppJsonContext.Default)", "AppJsonContext: Person"),
        ("JsonSerializer.Serialize(options: null, value: ada)", "JsonSerializer.Serialize(value: ada, jsonTypeInfo: AppJsonContext.Default.Person)", "AppJsonContext: Person"),
        ("JsonSerializer.SerializeAsync(held, ada, cancellationToken: default)", "JsonSerializer.SerializeAsync(held, ada, AppJsonContext.Default.Person, cancellationToken: default)", "AppJsonContext: Person"),
        ("JsonSerializer.SerializeAsync(held, ada, options: null, default)", "JsonSerializer.SerializeAsync(held, ada, AppJsonContext.Default.Person, default)", "AppJsonContext: Person"),
        ("element.Deserialize<Person>()", "element.Deserialize(AppJsonContext.Default.Person)", "AppJsonContext: Person"),
        // The web's own defaults, by which HttpClient reads: a name in another letter case is still taken.
        ("client.GetFromJsonAsync<Person>(\"x\", default(CancellationToken))", "client.GetFromJsonAsync(\"x\", AppWebJsonContext.Default.Person, default(CancellationToken))", "AppWebJsonContext: Person"),
        ("JsonContent.Create(ada, mediaType: null, options: null)", "JsonContent.Create(ada, AppWebJsonContext.Default.Person, mediaType: null)", "AppWebJsonContext: Person"),
        ("JsonSerializer.Serialize(ada, JsonSerializerOptions.Web)", "JsonSerializer.Serialize(ada, AppWebJsonContext.Default.Person)", "AppWebJsonContext: Person"),
        ("JsonSerializer.Serialize(ada, new JsonSerializerOptions(JsonSerializerDefaults.Web))", "JsonSerializer.Serialize(ada, AppWebJsonContext.Default.Person)", "AppWebJsonContext: Person"),
        // Options that set something keep it: they are asked for the type, and take it from the context.
        ("JsonSerializer.Serialize(ada, new JsonSerializerOptions { WriteIndented = true })", "JsonSerializer.Serialize(ada, new JsonSerializerOptions { WriteIndented = true, TypeInfoResolver = AppJsonContext.Default }.GetTypeInfo<Person>())", "AppJsonContext: Person"),
        ("JsonSerializer.Serialize(ada, Pretty)", "JsonSerializer.Serialize(ada, Pretty.GetTypeInfo<Person>())", "AppJsonContext: Person"),
        // Nothing would be told of these as the app is built, or their options can't be followed.
        ("JsonSerializer.Serialize<object>(ada)", null, ""),
        ("JsonSerializer.Serialize(new { ada.Name })", null, ""),
        ("JsonSerializer.Serialize(new Bag())", null, ""),
        ("JsonSerializer.Serialize(new Hidden())", null, ""),
        ("JsonSerializer.Serialize(anything)", null, ""),
        ("JsonSerializer.Serialize(ada, given)", null, ""),
        ("JsonSerializer.Serialize(ada, Changed)", null, ""),
    ];

    private const string Code = """
        using System.Net.Http.Json;
        using System.Text.Json;

        namespace Shop;

        public record Person(string Name, int Age);

        public class Bag
        {
            public object? What { get; set; }
        }

        public static class Till
        {
            private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };

            private static JsonSerializerOptions Changed = new();

            private class Hidden
            {
            }

            public static object? Rings<T>(Person ada, string text, Stream held, JsonElement element, HttpClient client, T anything, JsonSerializerOptions given) => CALL;
        }
        """;

    private const string Usings = "global using System;\nglobal using System.Collections.Generic;\nglobal using System.IO;\nglobal using System.Net.Http;\nglobal using System.Reflection;\nglobal using System.Threading;\n";

    [Fact]
    public Task Json_through_reflection_goes_through_a_context_told_of_its_type_or_is_offered_no_change() => Cases.EachAsync(Json, async row =>
    {
        using AdhocWorkspace workspace = Workspace(Code.Replace("CALL", row.Written, StringComparison.Ordinal), out DocumentId till);
        Solution? made = await FixedAsync(workspace.CurrentSolution, till, row.Written, "IL2026", new JsonFixes());
        Assert.Equal(row.Becomes is null, made is null);
        if (made is null)
        {
            return;
        }
        Assert.Contains($"=> {row.Becomes};", await TextAsync(made, till), StringComparison.Ordinal);
        Assert.Equal(row.Written.EndsWith("Pretty)", StringComparison.Ordinal), (await TextAsync(made, till)).Contains("new() { WriteIndented = true, TypeInfoResolver = AppJsonContext.Default }", StringComparison.Ordinal));
        (string name, string type) = (row.Told[..row.Told.IndexOf(':', StringComparison.Ordinal)], row.Told[(row.Told.IndexOf(':', StringComparison.Ordinal) + 2)..]);
        Document added = Assert.Single(made.Projects.Single().Documents, d => workspace.CurrentSolution.GetDocument(d.Id) is null);
        Assert.Equal(Path.Combine(Path.GetDirectoryName(Project)!, name + ".cs"), added.FilePath);
        string web = name.Contains("Web", StringComparison.Ordinal) ? "[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]\n" : "";
        Assert.EndsWith($"using System.Text.Json.Serialization;\n\nnamespace Shop;\n\n{web}[JsonSerializable(typeof({type}))]\ninternal partial class {name} : JsonSerializerContext\n{{\n}}\n", await TextAsync(made, added.Id), StringComparison.Ordinal);
    }, row => row.Written);

    /// <summary>Options several calls share: what stands beside the one fixed, and the types the context is told of, null where
    /// another use would build and then fail, so nothing is offered.</summary>
    private static readonly (string Name, string Beside, string[]? Told)[] Shared =
    [
        ("another call's type is told too", "public static string B(Bought o) => JsonSerializer.Serialize(o, Pretty);", ["Person", "Bought"]),
        ("one of the same type once", "public static string B(Person o) => JsonSerializer.Serialize(o, (Till.Pretty)!);", ["Person"]),
        ("the options' own settings ask for none", "public static bool B() => Pretty.WriteIndented && nameof(Pretty).Length > 0;", ["Person"]),
        ("another's options of the name are not these", "public static string B(JsonSerializerOptions Pretty) => JsonSerializer.Serialize(new { X = 1 }, Pretty);", ["Person"]),
        ("a type with no name", "public static string B(Person p) => JsonSerializer.Serialize(new { p.Name }, Pretty);", null),
        ("any type at all", "public static string B(object o) => JsonSerializer.Serialize(o, Pretty);", null),
        ("a type parameter", "public static string B<T>(T o) => JsonSerializer.Serialize(o, Pretty);", null),
        ("options handed on", "public static string B() => Given(Pretty); private static string Given(JsonSerializerOptions o) => \"\";", null),
        ("options given away", "public static JsonSerializerOptions B() => Pretty;", null),
        ("options copied", "public static JsonSerializerOptions B() => new(Pretty);", null),
        ("options asked for a type", "public static object B() => Pretty.GetConverter(typeof(Bag));", null),
    ];

    [Fact]
    public Task Options_shared_by_several_calls_get_a_context_only_where_it_knows_what_each_reads_and_writes() => Cases.EachAsync(Shared, async row =>
    {
        const string Call = "JsonSerializer.Serialize(ada, Pretty)";
        using AdhocWorkspace workspace = Workspace(Code.Replace("CALL;", $"{Call};\n\n    {row.Beside}", StringComparison.Ordinal) + "\npublic record Bought(int Count);\n", out DocumentId till);
        Solution? made = await FixedAsync(workspace.CurrentSolution, till, Call, "IL2026", new JsonFixes());
        Assert.Equal(row.Told is null, made is null);
        if (made is not null)
        {
            Document added = Assert.Single(made.Projects.Single().Documents, d => workspace.CurrentSolution.GetDocument(d.Id) is null);
            string context = (await added.GetTextAsync(Cancel)).ToString();
            Assert.Equal(row.Told!.Select(type => $"[JsonSerializable(typeof({type}))]"), context.ReplaceLineEndings("\n").Split('\n').Where(line => line.Contains("JsonSerializable(", StringComparison.Ordinal)));
            Assert.Contains(row.Beside, await TextAsync(made, till), StringComparison.Ordinal);
        }
    }, row => row.Name);

    /// <summary>Options others can see: in the project each use of them is looked for, beyond it none can be, as where the project lets
    /// another have its internals.</summary>
    [Fact]
    public Task Options_others_can_see_get_a_context_only_where_no_other_project_does() => Cases.EachAsync(
        ((string Kept, bool Befriended, bool Offered)[])[("internal static readonly", false, true), ("public static readonly", false, false), ("internal static readonly", true, false), ("protected internal static readonly", true, false),
            ("private static readonly", true, true)], async row =>
    {
        const string Call = "JsonSerializer.Serialize(ada, Pretty)";
        using AdhocWorkspace workspace = Workspace(Code.Replace("CALL", Call, StringComparison.Ordinal).Replace("private static readonly", row.Kept, StringComparison.Ordinal), out DocumentId till);
        if (row.Befriended)
        {
            workspace.AddDocument(till.ProjectId, "Friends.cs", SourceText.From("[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Shop.Tests\")]\n"));
        }
        Assert.Equal(row.Offered, await FixedAsync(workspace.CurrentSolution, till, Call, "IL2026", new JsonFixes()) is not null);
    }, row => $"{row.Kept}{(row.Befriended ? ", the project's internals shared" : "")}");

    [Fact]
    public Task A_context_of_the_projects_own_is_told_of_the_type_it_lacks() => Cases.AllAsync(
        ("each on a line of its own after those before it, its name told apart from another type's of that name", async () =>
        {
            const string Contexts = "using System.Text.Json.Serialization;\n\nnamespace Shop.Json\n{\n    /// <summary>What is written.</summary>\n    [JsonSerializable(typeof(Other.Person))]\n    public partial class Written : JsonSerializerContext\n    {\n    }\n}\n\nnamespace Shop.Other\n{\n    public record Person;\n}\n";
            (string code, string contexts) = await ToldAsync(Contexts);
            Assert.Contains("=> JsonSerializer.Serialize(ada, Written.Default.Person2);", code, StringComparison.Ordinal);
            Assert.Contains("using Shop.Json;\n", code, StringComparison.Ordinal);
            Assert.Contains("    [JsonSerializable(typeof(Other.Person))]\n    [JsonSerializable(typeof(Person), TypeInfoPropertyName = \"Person2\")]\n    public partial class Written", contexts, StringComparison.Ordinal);
        }),
        ("one that knows the type is left as it is", async () =>
        {
            const string Contexts = "using System.Text.Json.Serialization;\n\nnamespace Shop;\n\n[JsonSerializable(typeof(Person), TypeInfoPropertyName = \"Somebody\")]\npublic partial class Written : JsonSerializerContext\n{\n}\n";
            (string code, string contexts) = await ToldAsync(Contexts);
            Assert.Contains("=> JsonSerializer.Serialize(ada, Written.Default.Somebody);", code, StringComparison.Ordinal);
            Assert.Equal(Contexts, contexts);
        }),
        ("one with settings of its own is not taken for a call that names none", async () =>
        {
            const string Contexts = "using System.Text.Json.Serialization;\n\nnamespace Shop;\n\n[JsonSourceGenerationOptions(WriteIndented = true)]\npublic partial class AppJsonContext : JsonSerializerContext\n{\n}\n";
            (string code, string contexts) = await ToldAsync(Contexts);
            Assert.Contains("=> JsonSerializer.Serialize(ada, AppJsonContext2.Default.Person);", code, StringComparison.Ordinal);
            Assert.Equal(Contexts, contexts);
        }));

    /// <summary>As its generator makes it: an endpoint that answers with one element of a list told of has all it needs.</summary>
    [Fact]
    public async Task A_context_knows_what_the_types_it_is_told_of_are_made_of()
    {
        const string Contexts = """
            using System.Text.Json.Serialization;

            namespace Shop;

            public record Line(int Count, Unit? Unit);
            public enum Unit { Piece, Box }
            public class Order { public Person Buyer { get; set; } = null!; public Dictionary<string, List<Line>> Lines { get; } = []; [JsonIgnore] public Bag? Bag { get; set; } }
            public class Again<T> { public Again<Again<T>>? Inner { get; set; } }

            [JsonSerializable(typeof(Order[]))]
            [JsonSerializable(typeof(Again<int>))]
            public partial class Written : JsonSerializerContext;
            """;
        using AdhocWorkspace workspace = Workspace(Code.Replace("CALL", "null", StringComparison.Ordinal), out DocumentId till);
        workspace.AddDocument(till.ProjectId, "Contexts.cs", SourceText.From(Contexts));
        (_, IReadOnlyCollection<ITypeSymbol> known) = Assert.Single((await JsonContexts.OfAsync(workspace.CurrentSolution.GetProject(till.ProjectId)!, Cancel))!.Own);
        string[] names = [.. known.Select(t => t.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat))];
        Assert.All((string[])["Order[]", "Order", "Person", "Line", "Unit", "Again<int>"], name => Assert.Contains(name, names));
        Assert.DoesNotContain("Bag", names);
    }

    /// <summary>A line, what of it is told of (all of it where none is named), and what it becomes.</summary>
    private static readonly (string Written, string? Told, string? Becomes)[] Others =
    [
        ("Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!, \"a\")", "Assembly.GetExecutingAssembly().Location", "Path.Combine(AppContext.BaseDirectory, \"a\")"),
        // Its folder's own folder is asked for: the separator BaseDirectory ends in would give the folder itself.
        ("Path.GetDirectoryName(Path.GetDirectoryName(typeof(Till).Assembly.Location))", "typeof(Till).Assembly.Location", "Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))"),
        ("File.GetLastWriteTimeUtc(typeof(Till).Assembly.Location)", "typeof(Till).Assembly.Location", null),
        ("Array.CreateInstance(typeof(Person), text.Length)", null, "new Person[text.Length]"),
        ("Array.CreateInstance(anything!.GetType(), 3)", null, null),
        ("Array.CreateInstance(typeof(Person), 3, 4)", null, null),
    ];

    [Fact]
    public Task The_apps_folder_and_an_array_are_asked_for_in_a_way_that_works_as_one_file() => Cases.EachAsync(Others, async row =>
    {
        using AdhocWorkspace workspace = Workspace(Code.Replace("CALL", row.Written, StringComparison.Ordinal), out DocumentId till);
        Solution? made = await FixedAsync(workspace.CurrentSolution, till, row.Told ?? row.Written, row.Told is null ? "IL3050" : "IL3000", new AotFixes());
        Assert.Equal(row.Becomes, made is null ? null : (await TextAsync(made, till)).Split("=> ")[1].Split(";\n")[0]);
    }, row => row.Written);

    private static async Task<(string Code, string Contexts)> ToldAsync(string contexts)
    {
        const string Call = "JsonSerializer.Serialize(ada)";
        using AdhocWorkspace workspace = Workspace(Code.Replace("CALL", Call, StringComparison.Ordinal), out DocumentId till);
        Document held = workspace.AddDocument(till.ProjectId, "Contexts.cs", SourceText.From(contexts));
        Solution made = (await FixedAsync(workspace.CurrentSolution, till, Call, "IL2026", new JsonFixes()))!;
        return (await TextAsync(made, till), await TextAsync(made, held.Id));
    }

    /// <summary>The solution once what is offered at a place told of is made; null where nothing is.</summary>
    private static async Task<Solution?> FixedAsync(Solution solution, DocumentId id, string told, string warning, CodeFixProvider offers)
    {
        Document document = solution.GetDocument(id)!;
        SyntaxNode root = (await document.GetSyntaxRootAsync(Cancel))!;
        ExpressionSyntax at = root.DescendantNodes().OfType<ExpressionSyntax>().First(e => e.ToString() == told);
        Diagnostic diagnostic = Diagnostic.Create(new DiagnosticDescriptor(warning, warning, warning, "Trimming", DiagnosticSeverity.Warning, true), at.GetLocation());
        List<CodeAction> offered = [];
        await offers.RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic, (action, _) => offered.Add(action), Cancel));
        return offered is [] ? null : Assert.IsType<ApplyChangesOperation>(Assert.Single(await Assert.Single(offered).GetOperationsAsync(Cancel))).ChangedSolution;
    }

    private static async Task<string> TextAsync(Solution solution, DocumentId id) => (await solution.GetDocument(id)!.GetTextAsync(Cancel)).ToString().ReplaceLineEndings("\n");

    private static AdhocWorkspace Workspace(string code, out DocumentId id)
    {
        AdhocWorkspace workspace = new();
        Project project = workspace.AddProject(ProjectInfo.Create(ProjectId.CreateNewId(), VersionStamp.Default, "Shop", "Shop", LanguageNames.CSharp, filePath: Project,
            metadataReferences: PlatformReferences.System, compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable)));
        workspace.AddDocument(project.Id, "Usings.cs", SourceText.From(Usings));
        id = workspace.AddDocument(project.Id, "Till.cs", SourceText.From(code)).Id;
        return workspace;
    }
}
