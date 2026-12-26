using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>What of a batch or a procedure is wrong whatever its tables are: a variable named before it is declared or declared twice, and a
/// word that has no place where it stands. SQL Server says so before any of it runs.</summary>
internal sealed class Shape : TSqlFragmentVisitor
{
    private readonly HashSet<string> declared;
    private readonly List<DeclareVariableElement> variables = [];
    private readonly List<DeclareTableVariableBody> tables = [];
    private readonly bool isProcedure;
    private int loops, catches;

    private Shape(IEnumerable<string> declared, bool isProcedure) => (this.declared, this.isProcedure) = (new(declared, StringComparer.OrdinalIgnoreCase), isProcedure);

    /// <summary>The variables a batch declares, wherever in it.</summary>
    public static IReadOnlyList<DeclareVariableElement> Hold(IEnumerable<TSqlStatement> statements, IEnumerable<string> given, bool isProcedure, out IReadOnlyList<DeclareTableVariableBody> tables)
    {
        Shape shape = new(given, isProcedure);
        foreach (TSqlStatement statement in statements)
        {
            statement.Accept(shape);
        }
        tables = shape.tables;
        return shape.variables;
    }

    /// <summary>Of a procedure's own statements nothing is said here: it is held to them as it is made.</summary>
    public override void ExplicitVisit(CreateProcedureStatement node)
    {
    }

    public override void ExplicitVisit(AlterProcedureStatement node)
    {
    }

    public override void ExplicitVisit(CreateOrAlterProcedureStatement node)
    {
    }

    /// <summary>Nor of a trigger's.</summary>
    public override void ExplicitVisit(CreateTriggerStatement node)
    {
    }

    public override void ExplicitVisit(AlterTriggerStatement node)
    {
    }

    public override void ExplicitVisit(CreateOrAlterTriggerStatement node)
    {
    }

    public override void ExplicitVisit(PrintStatement node)
    {
        Subqueries sought = new();
        node.Accept(sought);
        if (sought.IsAny)
        {
            throw new SqlFault(1046, "Subqueries are not allowed in this context. Only scalar expressions are allowed.", 15) { Line = node.StartLine };
        }
        node.AcceptChildren(this);
    }

    private sealed class Subqueries : TSqlFragmentVisitor
    {
        public bool IsAny { get; private set; }

        public override void Visit(ScalarSubquery node) => IsAny = true;
    }

    public override void ExplicitVisit(DeclareVariableElement node)
    {
        node.Value?.Accept(this);
        if (!declared.Add(node.VariableName.Value))
        {
            throw Twice(node.VariableName.Value, node.StartLine);
        }
        variables.Add(node);
    }

    public override void ExplicitVisit(DeclareTableVariableBody node)
    {
        if (node.VariableName is { } name)
        {
            tables.Add(declared.Add(name.Value) ? node : throw Twice(name.Value, node.StartLine));
        }
    }

    /// <summary>The name before a value is the called one's.</summary>
    public override void ExplicitVisit(ExecuteParameter node) => node.ParameterValue?.Accept(this);

    /// <summary>A table's name is looked for as such.</summary>
    public override void ExplicitVisit(VariableTableReference node)
    {
        if (!declared.Contains(node.Variable.Name))
        {
            throw new SqlFault(1087, $"Must declare the table variable \"{node.Variable.Name}\".", 15) { Line = node.StartLine };
        }
    }

    public override void ExplicitVisit(VariableReference node)
    {
        if (!declared.Contains(node.Name))
        {
            throw new SqlFault(137, $"Must declare the scalar variable \"{node.Name}\".", 15) { Line = node.StartLine };
        }
    }

    public override void ExplicitVisit(WhileStatement node)
    {
        node.Predicate.Accept(this);
        loops++;
        node.Statement.Accept(this);
        loops--;
    }

    public override void ExplicitVisit(BreakStatement node) => HoldToLoop(135, "BREAK", node);

    public override void ExplicitVisit(ContinueStatement node) => HoldToLoop(136, "CONTINUE", node);

    private void HoldToLoop(int number, string word, TSqlStatement node)
    {
        if (loops == 0)
        {
            throw new SqlFault(number, $"Cannot use a {word} statement outside the scope of a WHILE statement.", 15) { Line = node.StartLine };
        }
    }

    public override void ExplicitVisit(TryCatchStatement node)
    {
        node.TryStatements?.Accept(this);
        catches++;
        node.CatchStatements?.Accept(this);
        catches--;
    }

    public override void ExplicitVisit(ThrowStatement node)
    {
        if (node.ErrorNumber is null && catches == 0)
        {
            throw new SqlFault(10704, "To rethrow an error, a THROW statement must be used inside a CATCH block. Insert the THROW statement inside a CATCH block, or add error parameters to the THROW statement.", 15) { Line = node.StartLine };
        }
        node.AcceptChildren(this);
    }

    public override void ExplicitVisit(ReturnStatement node)
    {
        if (node.Expression is not null && !isProcedure)
        {
            throw new SqlFault(178, "A RETURN statement with a return value cannot be used in this context.", 15) { Line = node.StartLine };
        }
        node.AcceptChildren(this);
    }

    public static SqlFault Twice(string name, int line) => new(134, $"The variable name '{name}' has already been declared. Variable names must be unique within a query batch or stored procedure.", 15) { Line = line };
}
