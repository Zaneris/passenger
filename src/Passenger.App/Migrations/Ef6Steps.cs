using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.App.Migrations;

/// <summary>Reads what a migration of Entity Framework 6's does and may lose, as <see cref="EfLosses"/> reads EF Core's: calls
/// of its own class, a table's schema written in its name, the table given before the column. SQL of its own is not read,
/// nor a step made by a helper.</summary>
internal static class Ef6Steps
{
    /// <summary>The class its migrations derive from.</summary>
    private const string Migration = "DbMigration";

    /// <summary>Whether a file declares one.</summary>
    public static bool Are(SyntaxNode root) => root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<ClassDeclarationSyntax>()
        .Any(c => c.BaseList?.Types.Any(t => t.Type.ToString().Split('.')[^1] == Migration) == true);

    /// <summary>What <paramref name="method"/> of the migration a file declares does.</summary>
    public static EfSteps Of(SyntaxNode root, string method)
    {
        List<EfLoss> losses = [];
        List<string> makes = [];
        List<EfTable> tables = [];
        List<EfStep> does = [];
        foreach ((string step, InvocationExpressionSyntax call) in Calls(root, method))
        {
            if (step is "Sql" or "SqlFile" or "SqlResource" or "CreateStoredProcedure" or "AlterStoredProcedure" or "DropStoredProcedure" or "RenameStoredProcedure" or "MoveStoredProcedure")
            {
                does.Add(new EfStep(EfStepKind.RunsSql, string.Empty));
                continue;
            }
            if (TableOf(step, call) is not { } of)
            {
                continue;
            }
            if (!tables.Contains(of))
            {
                tables.Add(of);
            }
            string? column = EfLosses.Text(call, step == "CreateIndex" ? "column" : "name", 1);
            string place = column is null ? of.Place : $"{of.Place}.{column}";
            EfStep On(EfStepKind kind, string at, string? to = null) => new(kind, at, to) { Table = of.Place };
            switch (step)
            {
                case "CreateTable":
                    makes.Add(of.Place);
                    does.Add(new EfStep(EfStepKind.MakesTable, of.Place));
                    break;
                case "DropTable":
                    losses.Add(new EfLoss(EfLossKind.Table, of.Schema, of.Name, null));
                    does.Add(new EfStep(EfStepKind.DropsTable, of.Place));
                    break;
                case "RenameTable" or "MoveTable":
                    does.Add(new EfStep(EfStepKind.Renames, of.Place, EfLosses.Text(call, step == "RenameTable" ? "newName" : "newSchema", 1)));
                    break;
                case "AddColumn" when column is not null:
                    makes.Add(place);
                    does.Add(On(EfStepKind.AddsColumn, place));
                    break;
                case "DropColumn" when column is not null:
                    losses.Add(new EfLoss(EfLossKind.Column, of.Schema, of.Name, column));
                    does.Add(On(EfStepKind.DropsColumn, place));
                    break;
                case "AlterColumn" when column is not null:
                    if (Changes(call, Other(root, method, of, column)) is { } change)
                    {
                        losses.Add(new EfLoss(change, of.Schema, of.Name, column));
                    }
                    does.Add(On(EfStepKind.ChangesColumn, place));
                    break;
                case "RenameColumn" when column is not null:
                    does.Add(On(EfStepKind.Renames, place, EfLosses.Text(call, "newName", 2)));
                    break;
                case "CreateIndex":
                    does.Add(On(EfStepKind.MakesIndex, place));
                    break;
                case "DropIndex":
                    does.Add(On(EfStepKind.DropsIndex, of.Place));
                    break;
                case "AddForeignKey" or "DropForeignKey" or "AddPrimaryKey" or "DropPrimaryKey":
                    does.Add(On(EfStepKind.ChangesKeys, of.Place));
                    break;
            }
        }
        return new EfSteps(losses, makes) { Tables = tables, Does = does };
    }

    /// <summary>A method's calls of the migration's own steps, by their names, in order.</summary>
    private static IEnumerable<(string Step, InvocationExpressionSyntax Call)> Calls(SyntaxNode root, string method) =>
        root.DescendantNodes().OfType<MethodDeclarationSyntax>().Where(m => m.Identifier.ValueText == method).SelectMany(m => m.DescendantNodes().OfType<InvocationExpressionSyntax>())
            .Select(c => (Step: c.Expression switch
            {
                IdentifierNameSyntax own => own.Identifier.ValueText,
                MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } own => own.Name.Identifier.ValueText,
                _ => null,
            }, Call: c)).Where(c => c.Step is not null).Select(c => (c.Step!, c.Call));

    /// <summary>The table a step changes, its schema read out of its name; null for one that names none.</summary>
    private static EfTable? TableOf(string step, InvocationExpressionSyntax call)
    {
        string? name = step switch
        {
            "CreateTable" or "DropTable" or "RenameTable" or "MoveTable" => EfLosses.Text(call, "name", 0),
            "AddForeignKey" or "DropForeignKey" => EfLosses.Text(call, "dependentTable", 0),
            "AddColumn" or "DropColumn" or "AlterColumn" or "RenameColumn" or "CreateIndex" or "DropIndex" or "AddPrimaryKey" or "DropPrimaryKey" => EfLosses.Text(call, "table", 0),
            _ => null,
        };
        return name is null ? null : name.IndexOf('.', StringComparison.Ordinal) is > 0 and var dot ? new EfTable(name[..dot], name[(dot + 1)..]) : new EfTable(null, name);
    }

    /// <summary>The migration's other way's change of the same column, which gives it back what it was; null for none.</summary>
    private static InvocationExpressionSyntax? Other(SyntaxNode root, string method, EfTable of, string column) =>
        Calls(root, method == EfLosses.Up ? EfLosses.Down : EfLosses.Up).FirstOrDefault(c => c.Step == "AlterColumn" && TableOf(c.Step, c.Call) == of && EfLosses.Text(c.Call, "name", 1) == column).Call;

    /// <summary>What a column's new definition may lose of its old one's: a type of another kind, unless a whole number's longer
    /// one, or a shorter length or fewer digits; where the old one isn't told, that it may.</summary>
    private static EfLossKind? Changes(InvocationExpressionSyntax now, InvocationExpressionSyntax? was)
    {
        if (Defined(now) is not { } to || was is null || Defined(was) is not { } from)
        {
            return EfLossKind.Type;
        }
        if (to.Type != from.Type)
        {
            return Array.IndexOf(Whole, from.Type) is >= 0 and var had && Array.IndexOf(Whole, to.Type) > had ? null : EfLossKind.Type;
        }
        if (Text(to.Call, "storeType") is { } store && Text(from.Call, "storeType") is { } stored && store != stored)
        {
            return EfColumnTypes.Lost(stored, store);
        }
        return Shorter("maxLength", int.MaxValue) || Shorter("precision", DefaultPrecision) || Shorter("scale", DefaultScale) ? EfLossKind.Narrowed : null;

        bool Shorter(string size, int otherwise) => (Number(to.Call, size) ?? otherwise) < (Number(from.Call, size) ?? otherwise);
    }

    /// <summary>Whole numbers' types by the names its columns are written with, each holding every value of those before it.</summary>
    private static readonly string[] Whole = ["Boolean", "Byte", "Short", "Int", "Long"];

    /// <summary>A decimal's digits, and those after its point, where a column gives none.</summary>
    private const int DefaultPrecision = 18;

    private const int DefaultScale = 2;

    /// <summary>A column's definition, as <c>c =&gt; c.String(maxLength: 40)</c> writes it: its type's name and the call.</summary>
    private static (string Type, InvocationExpressionSyntax Call)? Defined(InvocationExpressionSyntax step) =>
        step.ArgumentList.Arguments.Select(a => a.Expression).OfType<LambdaExpressionSyntax>().FirstOrDefault()?.Body is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax type } call
            ? (type.Name.Identifier.ValueText, call) : null;

    private static string? Text(InvocationExpressionSyntax call, string name) => EfLosses.Text(call, name, int.MaxValue);

    private static int? Number(InvocationExpressionSyntax call, string name) =>
        call.ArgumentList.Arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == name)?.Expression is LiteralExpressionSyntax { Token.Value: int number } ? number : null;
}
