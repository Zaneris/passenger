using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Passenger.Roslyn.Extension;

namespace Passenger.UnitTests.Roslyn;

/// <summary>A program's solution brought to the solution as it stands, its generator drivers kept (FollowedSolutions): an
/// .editorconfig read again alike, which gives the project's options a provider of syntax tree options anew, is followed, both
/// providers answering its trees alike; an .editorconfig's change reaches the followed solution and what its trees are told;
/// options that changed are followed by no driver.</summary>
public sealed class FollowedSolutionsTests
{
    private static readonly CancellationToken Cancel = CancellationToken.None;

    private const string Unused = "[*.cs]\ndotnet_diagnostic.CS0168.severity = none\n";

    [Fact]
    public Task A_programs_solution_follows_an_editorconfig_read_again_or_changed_and_never_options_that_changed() => Cases.AllAsync(
        ("an editorconfig read again alike is followed, its trees answered alike", An_editorconfig_read_again_alike_is_followed_its_trees_answered_alike),
        ("an editorconfig's change reaches the followed solution and what its trees are told", An_editorconfigs_change_reaches_the_followed_solution_and_what_its_trees_are_told),
        ("options that changed are not followed", Options_that_changed_are_not_followed));

    private static (Solution Kept, ProjectId Project, DocumentId Code, DocumentId Config) Made()
    {
        AdhocWorkspace workspace = new();
        ProjectId project = ProjectId.CreateNewId();
        workspace.AddProject(ProjectInfo.Create(project, VersionStamp.Create(), "Shop", "Shop", LanguageNames.CSharp, filePath: "/shop/Shop.csproj",
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)));
        DocumentId code = DocumentId.CreateNewId(project);
        DocumentId config = DocumentId.CreateNewId(project);
        Solution kept = workspace.CurrentSolution
            .AddDocument(code, "Shop.cs", SourceText.From("class Shop { void M() { int unused; } }"), filePath: "/shop/Shop.cs")
            .AddAnalyzerConfigDocument(config, ".editorconfig", SourceText.From("root = true\n" + Unused), filePath: "/shop/.editorconfig");
        return (kept, project, code, config);
    }

    /// <summary>What a project's provider of syntax tree options says of CS0168 in a document, and whether it is generated code.</summary>
    private static async Task<(bool Said, ReportDiagnostic Severity, GeneratedKind Generated)> Told(Solution solution, ProjectId project, DocumentId code)
    {
        SyntaxTree tree = (await solution.GetDocument(code)!.GetSyntaxTreeAsync(Cancel))!;
        SyntaxTreeOptionsProvider provider = solution.GetProject(project)!.CompilationOptions!.SyntaxTreeOptionsProvider!;
        bool said = provider.TryGetDiagnosticValue(tree, "CS0168", Cancel, out ReportDiagnostic severity);
        return (said, severity, provider.IsGenerated(tree, Cancel));
    }

    private static async Task An_editorconfig_read_again_alike_is_followed_its_trees_answered_alike()
    {
        (Solution kept, ProjectId project, DocumentId code, DocumentId config) = Made();
        Solution again = kept.WithAnalyzerConfigDocumentText(config, SourceText.From("root = true\n" + Unused));
        Assert.False(Equals(again.GetProject(project)!.CompilationOptions, kept.GetProject(project)!.CompilationOptions),
            "Options whose provider was made anew compare equal, so the row no longer holds the drivers followed past one");
        Solution? followed = await FollowedSolutions.FollowedAsync(kept, again, Cancel);
        Assert.NotNull(followed);
        (bool Said, ReportDiagnostic Severity, GeneratedKind Generated) told = await Told(kept, project, code);
        Assert.Equal((true, ReportDiagnostic.Suppress), (told.Said, told.Severity));
        Assert.Equal(told, await Told(again, project, code));
        Assert.Equal(told, await Told(followed, project, code));
    }

    private static async Task An_editorconfigs_change_reaches_the_followed_solution_and_what_its_trees_are_told()
    {
        (Solution kept, ProjectId project, DocumentId code, DocumentId config) = Made();
        string error = "root = true\n" + Unused.Replace("none", "error", StringComparison.Ordinal);
        Solution changed = kept.WithAnalyzerConfigDocumentText(config, SourceText.From(error));
        Solution? followed = await FollowedSolutions.FollowedAsync(kept, changed, Cancel);
        Assert.NotNull(followed);
        Assert.Equal(error, (await followed.GetAnalyzerConfigDocument(config)!.GetTextAsync(Cancel)).ToString());
        (bool Said, ReportDiagnostic Severity, GeneratedKind Generated) told = await Told(followed, project, code);
        Assert.Equal((true, ReportDiagnostic.Error), (told.Said, told.Severity));
        Assert.Equal(await Told(changed, project, code), told);
    }

    private static async Task Options_that_changed_are_not_followed()
    {
        (Solution kept, ProjectId project, _, _) = Made();
        Solution nullable = kept.WithProjectCompilationOptions(project, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        Assert.Null(await FollowedSolutions.FollowedAsync(kept, nullable, Cancel));
    }
}
