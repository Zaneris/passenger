using System.Globalization;
using System.Text.RegularExpressions;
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

    /// <summary>A column takes a type that may not hold every value it has.</summary>
    Type,
}

/// <summary>A step of a migration that may lose data: the table it drops, or the column it drops or narrows.</summary>
public sealed record EfLoss(EfLossKind Kind, string? Schema, string Table, string? Column)
{
    /// <summary>The table or column as a person names it: Trees, Trees.Height.</summary>
    public string Place => string.Join('.', new[] { Schema, Table, Column }.OfType<string>());

    /// <summary>What the step does, as a migration's row says it.</summary>
    public Words Said => Kind == EfLossKind.Type ? MigrationsWords.ChangesType(Place) : MigrationsWords.Drops(Place);
}

/// <summary>What a migration's Up or Down does to what a database holds, read from its code: the steps that may lose data,
/// in order, and the tables and columns it makes itself (<see cref="EfLoss.Place"/>'s), which hold nothing before it runs.</summary>
public sealed record EfSteps(IReadOnlyList<EfLoss> Losses, IReadOnlyList<string> Makes)
{
    public static readonly EfSteps None = new([], []);
}

/// <summary>Reads the steps of a migration's code that may lose data, as dotnet ef scaffolds them, calls of its
/// MigrationBuilder. SQL of a migration's own is not read, nor a step made by a helper.</summary>
public static partial class EfLosses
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
                case "AlterColumn" when Text(call, "name", 0) is { } altered && Text(call, "table", 1) is { } of && Narrows(call):
                    losses.Add(new EfLoss(EfLossKind.Type, Text(call, "schema", int.MaxValue), of, altered));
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

    /// <summary>Whether an AlterColumn's new type may not hold what the old one does: a shorter length, or a type of another
    /// name that is no wider number of its kind.</summary>
    private static bool Narrows(InvocationExpressionSyntax call)
    {
        if (Number(call, "maxLength") is { } most && (Number(call, "oldMaxLength") is not { } had || most < had))
        {
            return true;
        }
        if (Text(call, "type", int.MaxValue) is not { } now || Text(call, "oldType", int.MaxValue) is not { } was || now.Equals(was, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        (string Name, int[] Sizes) to = Sized(now);
        (string Name, int[] Sizes) from = Sized(was);
        if (to.Name == from.Name)
        {
            if (to.Sizes is [var precision, var scale] && from.Sizes is [var digits, var scaled])
            {
                // A decimal's digits before its point go where more are kept after it.
                return scale < scaled || precision - scale < digits - scaled;
            }
            // A size left out, or max, holds any; one given where there was none may not.
            return to.Sizes.Length > 0 && (from.Sizes.Length != to.Sizes.Length || to.Sizes.Zip(from.Sizes).Any(s => s.First < s.Second));
        }
        return !Widening.Any(kinds => Array.IndexOf(kinds, from.Name) is >= 0 and int narrow && Array.IndexOf(kinds, to.Name) > narrow);
    }

    /// <summary>Whole numbers' types, each holding every value of those before it.</summary>
    private static readonly string[][] Widening =
    [
        ["tinyint", "smallint", "int", "bigint"],
        ["smallint", "integer", "bigint"],
    ];

    /// <summary>A database type's name without its sizes, and the sizes: nvarchar and 100, decimal and 18, 2.</summary>
    private static (string Name, int[] Sizes) Sized(string type)
    {
        Match sized = Sizes().Match(type);
        return !sized.Success ? (type.Trim().ToLowerInvariant(), [])
            : ((type[..sized.Index] + type[(sized.Index + sized.Length)..]).Trim().ToLowerInvariant(),
                [.. sized.Groups[1].Value.Split(',').Select(s => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int size) ? size : int.MaxValue)]);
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

    [GeneratedRegex(@"\(\s*([^)]*)\)", RegexOptions.CultureInvariant)]
    private static partial Regex Sizes();
}
