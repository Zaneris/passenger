using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.Tests;

/// <summary>DB Deck's catalog queries, including those shared by several engines.</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed class DatabaseRulesTests
{
    [Fact]
    public void Sql_Server_is_asked_for_INFORMATION_SCHEMA_views_by_their_exact_names()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Regex view = new(@"\bINFORMATION_SCHEMA\s*\.\s*\w+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        List<string> found = [];
        foreach ((string relative, string file) in SourceFiles.CSharp())
        {
            string text = File.ReadAllText(file);
            if (!view.IsMatch(text))
            {
                continue;
            }
            SyntaxNode root = CSharpSyntaxTree.ParseText(text, cancellationToken: cancel).GetRoot(cancel);
            foreach (SyntaxToken token in root.DescendantTokens(node => !OtherEngine(node)))
            {
                foreach (Match match in view.Matches(token.ValueText))
                {
                    if (match.Value != match.Value.ToUpperInvariant())
                    {
                        found.Add($"{relative} (line {token.GetLocation().GetLineSpan().StartLinePosition.Line + 1}) {match.Value}");
                    }
                }
            }
        }
        Assert.True(found.Count == 0, "SQL Server cannot find these views under Turkish_CI_AS, where i and I differ, so each is written in capitals, "
            + $"or, where no SQL Server reads it, in another engine's arm of a switch on DatabaseKind or a member {nameof(OtherEngine)} names:\n{string.Join('\n', found)}");
    }

    /// <summary>Whether no SQL Server reads what a node holds: another engine's arm or section of a switch on DatabaseKind, a
    /// default arm of one with an arm for SQL Server, or a member only another engine's queries reach, each named here.</summary>
    private static bool OtherEngine(SyntaxNode node) => node switch
    {
        SwitchExpressionArmSyntax { Pattern: DiscardPatternSyntax, Parent: SwitchExpressionSyntax choice } => choice.Arms.Any(a => Names(a.Pattern) is true),
        SwitchExpressionArmSyntax arm => Names(arm.Pattern) is false,
        SwitchSectionSyntax { Labels: var labels } => labels.Count > 0 && labels.All(l => l is CaseSwitchLabelSyntax named && Names(named.Value) is false),
        MethodDeclarationSyntax method => method.Identifier.ValueText is "AnalyticalSchemaAsync" or "MySqlAsync" or "ReadsExpressionsAsync",
        VariableDeclaratorSyntax variable => variable.Identifier.ValueText == "MySqlExpressionIndexes",
        _ => false,
    };

    /// <summary>Whether a pattern or label naming kinds of database names SQL Server's; null for one naming no kind.</summary>
    private static bool? Names(SyntaxNode kinds) => kinds.ToString() is var written && written.Contains("DatabaseKind.", StringComparison.Ordinal)
        ? written.Contains("DatabaseKind.SqlServer", StringComparison.Ordinal) : null;
}
