using System.Buffers;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>The .NET test frameworks, each one record (src/Passenger.Workspace/TestFrameworks), which every part asks.</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed class TestFrameworkRulesTests
{
    /// <summary>Whatever differs by test framework is read off its record, so one more framework is its record, its words and
    /// its test graph: a framework's name, package, settings section, exception, SDK or template written in a string anywhere
    /// else under src fails here, naming its line, but in the places <see cref="Kept"/> names, each saying why.</summary>
    [Fact]
    public void Every_difference_between_test_frameworks_is_their_records()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        HashSet<string> named = new(TestFrameworks.All.SelectMany(Named), StringComparer.OrdinalIgnoreCase);
        string[] families = [.. TestFrameworks.All.Select(f => f.Family).OfType<string>().Select(f => $"{f}.")];
        SearchValues<string> any = SearchValues.Create([.. named], StringComparison.OrdinalIgnoreCase);
        List<string> found = [];
        foreach ((string relative, string file) in SourceFiles.CSharp())
        {
            if (!relative.StartsWith("src/", StringComparison.Ordinal) || Kept.Any(k => relative.StartsWith(k.Place, StringComparison.Ordinal)))
            {
                continue;
            }
            string text = File.ReadAllText(file);
            if (!text.AsSpan().ContainsAny(any))
            {
                continue;
            }
            SyntaxNode root = CSharpSyntaxTree.ParseText(text, cancellationToken: cancel).GetRoot(cancel);
            found.AddRange(root.DescendantTokens()
                .Where(t => t.IsKind(SyntaxKind.StringLiteralToken) || t.IsKind(SyntaxKind.InterpolatedStringTextToken) || t.IsKind(SyntaxKind.Utf8StringLiteralToken))
                .Where(t => named.Contains(t.ValueText) || families.Any(f => t.ValueText.StartsWith(f, StringComparison.OrdinalIgnoreCase)))
                .Select(t => $"{relative} (line {t.GetLocation().GetLineSpan().StartLinePosition.Line + 1}) {t.ValueText}"));
        }
        Assert.True(found.Count == 0, "These name a test framework outside its record, so one more framework would need them changed too: read what differs "
            + $"off the framework's record (TestFrameworks) in place of each:\n{string.Join('\n', found)}");
    }

    /// <summary>Every framework's record is in <see cref="TestFrameworks.All"/> once, by a name of its own: a record left out
    /// of it would be asked by nothing that asks every framework.</summary>
    [Fact]
    public void Every_test_framework_is_one_record_in_All()
    {
        TestFramework[] declared = [.. typeof(TestFrameworks).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(TestFramework)).Select(p => (TestFramework)p.GetValue(null)!)];
        Assert.Equal(declared.Length, TestFrameworks.All.Count);
        Assert.All(declared, framework => Assert.Contains(TestFrameworks.All, listed => ReferenceEquals(listed, framework)));
        Assert.Equal(TestFrameworks.All.Count, TestFrameworks.All.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    /// <summary>What names a framework in a string: its name, packages, family, exceptions, section, SDK, templates and the
    /// property its adapter names a case's method by. Its attributes are left out, as plain words other code says too.</summary>
    private static IEnumerable<string> Named(TestFramework framework) =>
        new[] { framework.Name, framework.Family, framework.Section, framework.Sdk, framework.ProjectTemplate, framework.ItemTemplate, framework.CaseMethodProperty }
            .OfType<string>().Concat(framework.Packages).Concat(framework.Adapters).Concat(framework.SkipExceptions);

    /// <summary>The places under src that may name a framework, each with why.</summary>
    private static readonly (string Place, string Why)[] Kept =
    [
        ("src/Passenger.Workspace/TestFrameworks/", "the records themselves"),
        ("src/Passenger.Analyzers/", "Passenger's own build rules, which tell its own test projects apart by xUnit's attribute"),
        ("src/Passenger.TestFrames/", "Passenger's frames hook, loaded into an xUnit v3 test host, which reads xUnit v3's types by name"),
        ("src/Passenger.App/Testing/TestFrames.cs", "the frames hook's start, which looks for the xUnit v3 assembly the hook reads beside the tests"),
        ("src/Passenger.Host/UnityAssemblyDefinitions.cs", "a Unity assembly definition's references as Unity writes them, read in the project host"),
        ("src/Passenger.App/Templates/TemplatePacks.cs", "template packs' own entries: their templates' names and classifications as each pack gives them"),
    ];
}
