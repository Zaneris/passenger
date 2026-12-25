using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.App.Migrations;

/// <summary>Whether a migration's file from before, with what was written by hand in it (SQL that moves data), can stand in
/// the place of the one dotnet ef writes as the migration is added again. The model is in its designer file and the snapshot
/// alone, so the file is what its Up and Down do and nothing more.</summary>
public static class EfCarry
{
    /// <summary>What a MigrationBuilder's steps that change the schema begin with. Rows written by hand are data to move.</summary>
    private static readonly string[] Schema = ["Add", "Alter", "Create", "Drop", "Rename", "Restart", "Ensure"];

    /// <summary>Whether <paramref name="before"/> does all that <paramref name="anew"/> does, in its order, and beside it only
    /// what changes no schema: a step of the schema dotnet ef writes no more is one the other branch has made.</summary>
    public static bool StandsFor(SyntaxNode before, SyntaxNode anew) =>
        ClassOf(before) is { } had && ClassOf(anew) is { } has && NameOf(had) == NameOf(has)
        && new[] { EfLosses.Up, EfLosses.Down }.All(method => Holds(MethodOf(had, method), MethodOf(has, method)));

    private static bool Holds(MethodDeclarationSyntax? before, MethodDeclarationSyntax? anew)
    {
        Queue<string> wanted = new(Statements(anew).Select(Said));
        string? builder = before?.ParameterList.Parameters.FirstOrDefault()?.Identifier.ValueText;
        foreach (SyntaxNode statement in Statements(before))
        {
            if (wanted.TryPeek(out string? next) && next == Said(statement))
            {
                wanted.Dequeue();
            }
            else if (ChangesSchema(statement, builder))
            {
                return false;
            }
        }
        return wanted.Count == 0;
    }

    private static bool ChangesSchema(SyntaxNode statement, string? builder) => statement.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>()
        .Any(call => call is { Expression: IdentifierNameSyntax of, Name.Identifier.ValueText: { } step } && of.Identifier.ValueText == builder && Schema.Any(s => step.StartsWith(s, StringComparison.Ordinal)));

    private static ClassDeclarationSyntax? ClassOf(SyntaxNode file) => file.DescendantNodes().OfType<ClassDeclarationSyntax>().FirstOrDefault(c => MethodOf(c, EfLosses.Up) is not null);

    private static MethodDeclarationSyntax? MethodOf(ClassDeclarationSyntax migration, string name) =>
        migration.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.ValueText == name);

    /// <summary>The class by its whole name, which its designer file writes the other part of.</summary>
    private static string NameOf(ClassDeclarationSyntax migration) =>
        string.Join('.', migration.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(n => n.Name.ToString()).Append(migration.Identifier.ValueText));

    private static IEnumerable<SyntaxNode> Statements(MethodDeclarationSyntax? method) =>
        method?.Body is { } body ? body.Statements : method?.ExpressionBody is { } arrow ? [arrow.Expression] : [];

    /// <summary>A statement as its words alone, however it is laid out or commented.</summary>
    private static string Said(SyntaxNode statement) => string.Join(' ', statement.DescendantTokens().Select(t => t.Text));
}
