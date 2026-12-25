using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.App.Migrations;

/// <summary>From a table or column a migration names to the entity and property mapped to it, by the model its designer file
/// (or the snapshot) holds as dotnet ef writes it.</summary>
public static class EfEntities
{
    /// <summary>The table, and the column where one is named, of the MigrationBuilder's step the text at an offset is in; null
    /// where the offset is on no text of a step.</summary>
    public static (EfTable Table, string? Column)? NamedAt(SyntaxNode migration, int offset)
    {
        if (migration.FindToken(offset) is not { RawKind: (int)SyntaxKind.StringLiteralToken, Parent.Parent: ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call } } named
            || !named.Span.Contains(offset) || call.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: { } step } || EfLosses.TableOf(call, step) is not { } table)
        {
            return null;
        }
        // Another text of the step (a type, an index's name) stands for its table.
        return (table, step is "AddColumn" or "DropColumn" or "AlterColumn" && named.ValueText != table.Name ? EfLosses.Text(call, "name", 0)
            : step == "CreateIndex" && named.ValueText == EfLosses.Text(call, "column", 2) ? named.ValueText : null);
    }

    /// <summary>The entity a model maps to a table, by its type's full name, and its property for the column; null for a table
    /// the model has no more.</summary>
    public static (string Entity, string? Property)? Mapped(SyntaxNode model, EfTable table, string? column)
    {
        foreach (InvocationExpressionSyntax entity in Calls(model, "Entity"))
        {
            if (entity.ArgumentList.Arguments is not [{ Expression: LiteralExpressionSyntax { Token.Value: string type } }, { Expression: LambdaExpressionSyntax { Body: { } body } }, ..]
                || !Calls(body, "ToTable").Any(t => EfLosses.Text(t, "name", 0) == table.Name && (table.Schema is null || t.ArgumentList.Arguments.Any(a => a.Expression is LiteralExpressionSyntax { Token.Value: string schema } && schema == table.Schema))))
            {
                continue;
            }
            string? property = column is null ? null : Calls(body, "Property").FirstOrDefault(p => ColumnOf(p) == column) is { } mapped ? EfLosses.Text(mapped, "name", 0) : null;
            return (type, property);
        }
        return null;
    }

    /// <summary>Whether two of dotnet ef's own files hold the same model (a snapshot and the last migration's designer file, where
    /// nothing came between), the version of EF Core that wrote each aside.</summary>
    public static bool SameModel(SyntaxNode one, SyntaxNode other) => ModelOf(one) is var model && model.Count > 0 && model.SequenceEqual(ModelOf(other), StringComparer.Ordinal);

    /// <summary>The model a file builds, as its words with nothing between them; none for a file that builds none.</summary>
    private static IReadOnlyList<string> ModelOf(SyntaxNode file) => file.DescendantNodes().OfType<MethodDeclarationSyntax>()
        .FirstOrDefault(m => m.Identifier.ValueText is "BuildModel" or "BuildTargetModel")?.Body is not { } body ? []
            : [.. body.DescendantTokens().Where(t => !(t.Parent?.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Arguments: [{ Expression: LiteralExpressionSyntax { Token.Value: "ProductVersion" } }, ..] } }))
                .Select(t => t.Text)];

    /// <summary>The column a property is kept in: the one its chain of calls names, else its own name.</summary>
    private static string? ColumnOf(InvocationExpressionSyntax property) =>
        property.Ancestors().TakeWhile(a => a is MemberAccessExpressionSyntax or InvocationExpressionSyntax).OfType<InvocationExpressionSyntax>()
            .FirstOrDefault(c => c.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "HasColumnName" }) is { } named
            ? EfLosses.Text(named, "name", 0) : EfLosses.Text(property, "name", 0);

    private static IEnumerable<InvocationExpressionSyntax> Calls(SyntaxNode within, string method) => within.DescendantNodes().OfType<InvocationExpressionSyntax>()
        .Where(c => c.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: { } called } && called == method);
}
