using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>Finds a SELECT that gives a variable a value made from one it gives: each row goes on from the one before it.</summary>
internal sealed class Follows : TSqlFragmentVisitor
{
    private readonly HashSet<string> given;
    private bool isSo;

    private Follows(IEnumerable<string> given) => this.given = new(given, StringComparer.OrdinalIgnoreCase);

    public static bool Any(IReadOnlyList<SelectSetVariable> sets)
    {
        Follows follows = new(sets.Select(each => each.Variable.Name));
        foreach (SelectSetVariable each in sets)
        {
            follows.isSo |= each.AssignmentKind != AssignmentKind.Equals;
            each.Expression.Accept(follows);
        }
        return follows.isSo;
    }

    public static bool Any(IReadOnlyList<SelectSetVariable> sets, TSqlFragment part)
    {
        Follows follows = new(sets.Select(each => each.Variable.Name));
        part.Accept(follows);
        return follows.isSo;
    }

    public override void ExplicitVisit(VariableReference node) => isSo |= given.Contains(node.Name);
}
