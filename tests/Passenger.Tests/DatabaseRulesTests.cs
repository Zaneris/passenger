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
        foreach ((string relative, string file) in SourceFiles.CSharp().Where(f => f.Relative.StartsWith("src/Passenger.App/Database/", StringComparison.Ordinal)))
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
        Assert.True(found.Count == 0, $"SQL Server cannot find these views under Turkish_CI_AS, where i and I differ:\n{string.Join('\n', found)}");
    }

    /// <summary>A default arm can reach SQL Server unless the switch already has an arm for it.</summary>
    private static bool OtherEngine(SyntaxNode node) => node switch
    {
        SwitchExpressionArmSyntax { Pattern: DiscardPatternSyntax, Parent: SwitchExpressionSyntax choice } =>
            choice.Arms.Any(a => a.Pattern.ToString() == "DatabaseKind.SqlServer"),
        SwitchExpressionArmSyntax arm => arm.Pattern.ToString() is "DatabaseKind.Postgres" or "DatabaseKind.MySql" or "DatabaseKind.DuckDb" or "DatabaseKind.Snowflake",
        SwitchSectionSyntax { Labels: [CaseSwitchLabelSyntax label] } => label.Value.ToString() == "DatabaseKind.MySql",
        MethodDeclarationSyntax method => method.Identifier.ValueText is "AnalyticalSchemaAsync" or "MySqlAsync" or "ReadsExpressionsAsync",
        VariableDeclaratorSyntax variable => variable.Identifier.ValueText == "MySqlExpressionIndexes",
        _ => false,
    };
}
