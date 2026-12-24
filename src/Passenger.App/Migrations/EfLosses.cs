using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Core;

namespace Passenger.App.Migrations;

/// <summary>What a step of a migration does to values the database holds.</summary>
public enum EfLossKind
{
    /// <summary>A table goes with its rows.</summary>
    Table,

    /// <summary>A column goes with its values.</summary>
    Column,

    /// <summary>A column takes a shorter length or a smaller size than it has.</summary>
    Narrowed,

    /// <summary>A column takes a type of another kind, which may not hold every value it has as it is.</summary>
    Type,
}

/// <summary>A step of a migration that may lose data: the table it drops, or the column it drops or narrows.</summary>
public sealed record EfLoss(EfLossKind Kind, string? Schema, string Table, string? Column)
{
    /// <summary>The table or column as a person names it: Trees, Trees.Height.</summary>
    public string Place => string.Join('.', new[] { Schema, Table, Column }.OfType<string>());

    /// <summary>Whether it changes what a column may hold, which loses nothing where a column holds any value whatever it
    /// declares (SQLite's).</summary>
    public bool OfType => Kind is EfLossKind.Narrowed or EfLossKind.Type;

    /// <summary>What the step does, as a migration's row says it.</summary>
    public Words Said => Kind switch
    {
        EfLossKind.Narrowed => MigrationsWords.Narrows(Place),
        EfLossKind.Type => MigrationsWords.ChangesType(Place),
        _ => MigrationsWords.Drops(Place),
    };
}

/// <summary>What a migration's Up or Down does to what a database holds, read from its code: the steps that may lose data,
/// in order, and the tables and columns it makes itself (<see cref="EfLoss.Place"/>'s), which hold nothing before it runs.</summary>
public sealed record EfSteps(IReadOnlyList<EfLoss> Losses, IReadOnlyList<string> Makes)
{
    public static readonly EfSteps None = new([], []);
}

/// <summary>Reads the steps of a migration's code that may lose data, as dotnet ef scaffolds them, calls of its
/// MigrationBuilder. SQL of a migration's own is not read, nor a step made by a helper.</summary>
public static class EfLosses
{
    /// <summary>The method a migration goes forward by.</summary>
    public const string Up = "Up";

    /// <summary>The method a migration is taken back by.</summary>
    public const string Down = "Down";

    /// <summary>What <paramref name="method"/> of the migration a file declares does.</summary>
    public static EfSteps Of(SyntaxNode root, string method)
    {
        List<EfLoss> losses = [];
        List<string> makes = [];
        foreach (InvocationExpressionSyntax call in root.DescendantNodes().OfType<MethodDeclarationSyntax>().Where(m => m.Identifier.ValueText == method)
            .SelectMany(m => m.DescendantNodes().OfType<InvocationExpressionSyntax>()))
        {
            if (call.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: { } step })
            {
                continue;
            }
            switch (step)
            {
                case "DropTable" when Text(call, "name", 0) is { } table:
                    losses.Add(new EfLoss(EfLossKind.Table, Text(call, "schema", 1), table, null));
                    break;
                case "DropColumn" when Text(call, "name", 0) is { } column && Text(call, "table", 1) is { } from:
                    losses.Add(new EfLoss(EfLossKind.Column, Text(call, "schema", 2), from, column));
                    break;
                case "AlterColumn" when Text(call, "name", 0) is { } altered && Text(call, "table", 1) is { } of && Changes(call) is { } change:
                    losses.Add(new EfLoss(change, Text(call, "schema", int.MaxValue), of, altered));
                    break;
                case "CreateTable" when Text(call, "name", 0) is { } made:
                    makes.Add(new EfLoss(EfLossKind.Table, Text(call, "schema", 2), made, null).Place);
                    break;
                case "AddColumn" when Text(call, "name", 0) is { } added && Text(call, "table", 1) is { } to:
                    makes.Add(new EfLoss(EfLossKind.Column, Text(call, "schema", int.MaxValue), to, added).Place);
                    break;
            }
        }
        return new EfSteps(losses, makes);
    }

    /// <summary>How an AlterColumn's new type may not hold what the old one does; null where it holds it all.</summary>
    private static EfLossKind? Changes(InvocationExpressionSyntax call)
    {
        if (Text(call, "type", int.MaxValue) is { } now && Text(call, "oldType", int.MaxValue) is { } was)
        {
            return EfColumnTypes.Lost(was, now);
        }
        // Written by hand with no types, its lengths alone say.
        return Number(call, "maxLength") is { } most && (Number(call, "oldMaxLength") is not { } had || most < had) ? EfLossKind.Narrowed : null;
    }

    /// <summary>A call's argument by its name, else by its place among those given with none; null where it has neither.</summary>
    private static ExpressionSyntax? Argument(InvocationExpressionSyntax call, string name, int place) =>
        call.ArgumentList.Arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == name)?.Expression
        ?? (place < call.ArgumentList.Arguments.Count && call.ArgumentList.Arguments[place] is { NameColon: null } given ? given.Expression : null);

    /// <summary>An argument's text: a literal's value, or its code where it is a name kept elsewhere; null for none, or null itself.</summary>
    private static string? Text(InvocationExpressionSyntax call, string name, int place) => Argument(call, name, place) switch
    {
        null => null,
        LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } literal => literal.Token.ValueText,
        LiteralExpressionSyntax => null,
        { } other => other.ToString(),
    };

    private static int? Number(InvocationExpressionSyntax call, string name) =>
        Argument(call, name, int.MaxValue) is LiteralExpressionSyntax { Token.Value: int number } ? number : null;
}
