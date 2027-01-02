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

    /// <summary>The tables its steps change, each once, in their order.</summary>
    public IReadOnlyList<EfTable> Tables { get; init; } = [];

    /// <summary>All its steps, in their order.</summary>
    public IReadOnlyList<EfStep> Does { get; init; } = [];

    /// <summary>The table a statement of the steps failed at: the first it names, as EF Core quotes one, else the only one
    /// they change; null where that is not known, or for one they make themselves, which the failure took back with the rest
    /// unless making it is what failed.</summary>
    public EfTable? FailedAt(string? statement)
    {
        bool making = statement?.StartsWith("CREATE TABLE", StringComparison.OrdinalIgnoreCase) == true;
        EfTable? named = statement is null ? null : Tables.Select(t => (Table: t, At: t.NamedIn(statement))).Where(t => t.At >= 0).OrderBy(t => t.At).FirstOrDefault().Table;
        return (named ?? (Tables is [var only] ? only : null)) is { } table && (making || !Makes.Contains(table.Place)) ? table : null;
    }
}

/// <summary>A table a migration's step names, with its schema where the step gives one.</summary>
public sealed record EfTable(string? Schema, string Name)
{
    /// <summary>The table as a person names it (<see cref="EfLoss.Place"/>'s).</summary>
    public string Place => Schema is null ? Name : $"{Schema}.{Name}";

    /// <summary>Where a statement of EF Core's first names it, in the quotes of the database it is for; below 0 for nowhere.</summary>
    internal int NamedIn(string statement)
    {
        int[] at = [.. new[] { $"\"{Name}\"", $"[{Name}]", $"`{Name}`" }.Select(quoted => statement.IndexOf(quoted, StringComparison.Ordinal)).Where(i => i >= 0)];
        return at.Length == 0 ? -1 : at.Min();
    }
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
        if (Ef6Steps.Are(root))
        {
            return Ef6Steps.Of(root, method);
        }
        List<EfLoss> losses = [];
        List<string> makes = [];
        List<EfTable> tables = [];
        List<EfStep> does = [];
        foreach (InvocationExpressionSyntax call in root.DescendantNodes().OfType<MethodDeclarationSyntax>().Where(m => m.Identifier.ValueText == method)
            .SelectMany(m => m.DescendantNodes().OfType<InvocationExpressionSyntax>()))
        {
            if (call.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: { } step })
            {
                continue;
            }
            EfTable? of = TableOf(call, step);
            if (of is not null && !tables.Contains(of))
            {
                tables.Add(of);
            }
            if (StepOf(call, step, of) is { } said)
            {
                does.Add(said);
            }
            switch (step)
            {
                case "DropTable" when Text(call, "name", 0) is { } table:
                    losses.Add(new EfLoss(EfLossKind.Table, Text(call, "schema", 1), table, null));
                    break;
                case "DropColumn" when Text(call, "name", 0) is { } column && Text(call, "table", 1) is { } from:
                    losses.Add(new EfLoss(EfLossKind.Column, Text(call, "schema", 2), from, column));
                    break;
                case "AlterColumn" when Text(call, "name", 0) is { } altered && Text(call, "table", 1) is { } holds && Changes(call) is { } change:
                    losses.Add(new EfLoss(change, Text(call, "schema", int.MaxValue), holds, altered));
                    break;
                case "CreateTable" when Text(call, "name", 0) is { } made:
                    makes.Add(new EfLoss(EfLossKind.Table, Text(call, "schema", 2), made, null).Place);
                    break;
                case "AddColumn" when Text(call, "name", 0) is { } added && Text(call, "table", 1) is { } to:
                    makes.Add(new EfLoss(EfLossKind.Column, Text(call, "schema", int.MaxValue), to, added).Place);
                    break;
            }
        }
        return new EfSteps(losses, makes) { Tables = tables, Does = does };
    }

    /// <summary>A step of a MigrationBuilder as a migration's row says it; null for one it says nothing of.</summary>
    private static EfStep? StepOf(InvocationExpressionSyntax call, string step, EfTable? of)
    {
        if (step == "Sql")
        {
            return new EfStep(EfStepKind.RunsSql, string.Empty);
        }
        if (of is null)
        {
            return null;
        }
        string Column(string name) => $"{of.Place}.{name}";
        EfStep On(EfStepKind kind, string place, string? to = null) => new(kind, place, to) { Table = of.Place };
        return step switch
        {
            "CreateTable" => new EfStep(EfStepKind.MakesTable, of.Place),
            "DropTable" => new EfStep(EfStepKind.DropsTable, of.Place),
            "RenameTable" when Text(call, "newName", 2) is { } to => new EfStep(EfStepKind.Renames, of.Place, to),
            "AddColumn" when Text(call, "name", 0) is { } name => On(EfStepKind.AddsColumn, Column(name)),
            "DropColumn" when Text(call, "name", 0) is { } name => On(EfStepKind.DropsColumn, Column(name)),
            "AlterColumn" when Text(call, "name", 0) is { } name => On(EfStepKind.ChangesColumn, Column(name)),
            "RenameColumn" when Text(call, "name", 0) is { } name && Text(call, "newName", 2) is { } to => On(EfStepKind.Renames, Column(name), to),
            // Its column where it is of one, else its table.
            "CreateIndex" => On(EfStepKind.MakesIndex, Text(call, "column", 2) is { } column ? Column(column) : of.Place),
            "DropIndex" => On(EfStepKind.DropsIndex, of.Place),
            "InsertData" or "UpdateData" or "DeleteData" => On(EfStepKind.ChangesRows, of.Place),
            "AlterTable" or "RenameIndex" => null,
            _ => On(EfStepKind.ChangesKeys, of.Place),
        };
    }

    /// <summary>The table a step of a MigrationBuilder changes, by where that step takes its name; null for one that names none.</summary>
    internal static EfTable? TableOf(InvocationExpressionSyntax call, string step)
    {
        string? name = step switch
        {
            "CreateTable" or "DropTable" or "RenameTable" or "AlterTable" => Text(call, "name", 0),
            "InsertData" or "UpdateData" or "DeleteData" => Text(call, "table", 0),
            "AddColumn" or "DropColumn" or "AlterColumn" or "RenameColumn" or "CreateIndex" or "DropIndex" or "AddForeignKey" or "DropForeignKey"
                or "AddPrimaryKey" or "DropPrimaryKey" or "AddUniqueConstraint" or "DropUniqueConstraint" or "AddCheckConstraint" or "DropCheckConstraint" => Text(call, "table", 1),
            "RenameIndex" => Text(call, "table", int.MaxValue),
            _ => null,
        };
        return name is null ? null : new EfTable(Text(call, "schema", int.MaxValue), name);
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
    internal static string? Text(InvocationExpressionSyntax call, string name, int place) => Argument(call, name, place) switch
    {
        null => null,
        LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } literal => literal.Token.ValueText,
        LiteralExpressionSyntax => null,
        { } other => other.ToString(),
    };

    private static int? Number(InvocationExpressionSyntax call, string name) =>
        Argument(call, name, int.MaxValue) is LiteralExpressionSyntax { Token.Value: int number } ? number : null;
}
