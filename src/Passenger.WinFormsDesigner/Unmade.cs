using Passenger.Core;

namespace Passenger.WinFormsDesigner;

/// <summary>The components of a form's code that were not made, why said once: what the code then says of one is not run.</summary>
internal sealed class Unmade
{
    private readonly HashSet<string> fields = new(StringComparer.Ordinal);

    public void Add(string field) => fields.Add(field);

    /// <summary>A statement as it is run without them: a list's items less those of them, and null for one of one of them.</summary>
    public DesignerStatement? Without(DesignerStatement statement)
    {
        if (fields.Count == 0)
        {
            return statement;
        }
        if (fields.Contains(statement.Target) || (statement.Value is { } value && Names(value)))
        {
            return null;
        }
        if (statement.Arguments is [{ Kind: DesignerValueKinds.Array, Arguments: { } items } list])
        {
            return items.Any(Names) ? statement with { Arguments = [list with { Arguments = [.. items.Where(i => !Names(i))] }] } : statement;
        }
        return statement.Arguments?.Any(Names) is true ? null : statement;
    }

    private bool Names(DesignerValue value) => fields.Any(f => Names(value, f));

    /// <summary>Whether a value is of a field, or holds it.</summary>
    private static bool Names(DesignerValue value, string field) =>
        (value.Name is { } name && (name.StartsWith("this.", StringComparison.Ordinal) ? name["this.".Length..] : name).Split('.')[0] == field) || value.Arguments?.Any(a => Names(a, field)) is true;

    /// <summary>Whether a form's code puts a field's component among a control's own, so it is a control whatever its type.</summary>
    public static bool Placed(FormDesignRequest request, string field) =>
        request.Statements.Any(s => s is { Act: DesignerAct.Call, Member: { } member, Arguments: { } given }
            && (member.EndsWith("Controls.Add", StringComparison.Ordinal) || member.EndsWith("Controls.AddRange", StringComparison.Ordinal)) && given.Any(g => Names(g, field)));
}
