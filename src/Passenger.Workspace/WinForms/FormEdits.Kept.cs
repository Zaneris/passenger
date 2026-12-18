using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>What an edit of a design never writes over: code no designer writes, which the model can keep as it is but not
/// write again. An edit that would lose or repeat some of it is refused whole, and a control such code still names is not
/// taken out; the locals only the code of what goes uses (items, nodes, cell styles) go with it.</summary>
public static partial class FormEdits
{
    /// <summary>Why the code a form keeps refuses an edit: a property or collection the code sets otherwise than a designer
    /// writes it, by its component and its name there; null where every line the edit writes over is one a designer writes.
    /// What the drawing could not make (<see cref="FormModel.Undrawn"/>), a value read from code it does not know or a
    /// collection holding what it made none of, would not be shown as edited; an item taken out of one leaves it as it was.</summary>
    public static FormKept? Kept(FormModel model, IReadOnlyList<DesignerChange> changes, IReadOnlySet<string> gone)
    {
        foreach (DesignerChange change in changes.Where(c => c.Kind is DesignerChangeKinds.Replace or DesignerChangeKinds.Remove))
        {
            DesignerStatement statement = model.Statements[change.At];
            bool unwritten = statement.Act == DesignerAct.Assign && (model.Undrawn.Contains(change.At) || Unread(statement.Value))
                || statement.Act == DesignerAct.Call && (gone.Count == 0 && (model.Undrawn.Contains(change.At) || MadeElsewhere(model, statement)) || (statement.Arguments ?? []).Any(Unread));
            if (unwritten && !gone.Contains(model.Owner(change.At)))
            {
                return new FormKept(model.Owner(change.At), model.KeyOf(change.At));
            }
        }
        return null;
    }

    /// <summary>A property whose value the code keeps elsewhere: one of words it reads from other code (<c>Strings.Title</c>),
    /// which a text typed would take the place of, or a part (<paramref name="part"/>) of one it keeps in a local (a grid's
    /// cell style); null for any other, and for one it reads from the form's own resources.</summary>
    public static FormKept? Elsewhere(FormModel model, string component, DesignProperty property, bool part) =>
        model.ValueOf(component, property.Name) is { } value && (part ? value is { Kind: DesignerValueKinds.Name, Name: { } local } && model.IsLocal(local)
            : property.Type == "String" && value.Kind is DesignerValueKinds.Name or DesignerValueKinds.Call && !model.ReadsLocal(value))
            ? new FormKept(component, property.Name) : null;

    /// <summary>A list of words the code fills otherwise than a designer does, by one AddRange of them: an item at a time, or
    /// more than once; null for one it fills so or not at all.</summary>
    public static FormKept? FilledByHand(FormModel model, string component, string property)
    {
        List<int> filling = [.. Enumerable.Range(0, model.Statements.Count).Where(i => model.Statements[i].Act == DesignerAct.Call && model.Owner(i) == component
            && model.MemberOf(i).StartsWith(property + ".", StringComparison.Ordinal))];
        return filling.Count == 0 || filling is [var only] && model.MemberOf(only) == $"{property}.AddRange" && model.Statements[only].Arguments is [{ Kind: DesignerValueKinds.Array } items] && !Unread(items)
            ? null : new FormKept(component, property);
    }

    /// <summary>Whether a statement names a component the code makes by a call of its own (<c>MakeColumn()</c>), which the
    /// designer makes none of.</summary>
    private static bool MadeElsewhere(FormModel model, DesignerStatement statement) => statement.Names().ToList() is var names
        && model.Statements.Any(s => s is { Act: DesignerAct.Create, Value.Kind: not DesignerValueKinds.New } && names.Contains(s.Target));

    /// <summary>What goes as components are taken out: each with all it holds, and the locals only their code uses.</summary>
    public static IReadOnlySet<string> Gone(FormModel model, IReadOnlyList<string> deleted)
    {
        HashSet<string> gone = [.. deleted.SelectMany(model.Within)];
        gone.UnionWith(OnlyTheirs(model, gone));
        return gone;
    }

    /// <summary>The components an edited form's code names before it makes them, each made before the first line naming it. A
    /// designer makes every component before all else, so only an edit of a file written in another order leaves one so; none
    /// for any other.</summary>
    public static IReadOnlyList<DesignerChange> MadeFirst(FormModel model)
    {
        Dictionary<string, int> named = new(StringComparer.Ordinal);
        List<DesignerChange> changes = [];
        for (int i = 0; i < model.Statements.Count; i++)
        {
            DesignerStatement statement = model.Statements[i];
            if (statement.Act == DesignerAct.Create && named.TryGetValue(statement.Target, out int use) && model.Code.Statement(statement) is { } making)
            {
                changes.AddRange([new DesignerChange(DesignerChangeKinds.Remove, i), new DesignerChange(DesignerChangeKinds.Insert, use) { Text = making, Before = true }]);
            }
            foreach (string name in statement.Names())
            {
                named.TryAdd(name, i);
            }
        }
        return changes;
    }

    private static bool Unread(DesignerValue? value) => value is { Kind: DesignerValueKinds.Unread } || (value?.Arguments ?? []).Any(Unread);

    /// <summary>The locals only the code of the components taken out uses, each with what only it uses in turn: one whose own
    /// lines do something for a component that stays, or that a line that stays names, stays too. The form's resource manager
    /// is none of them.</summary>
    private static HashSet<string> OnlyTheirs(FormModel model, IReadOnlySet<string> gone)
    {
        IReadOnlyList<DesignerStatement> statements = model.Statements;
        HashSet<string> locals = [.. statements.Where(s => s is { Act: DesignerAct.Other, Target.Length: > 0 }).Select(s => s.Target)];
        List<HashSet<string>> names = [.. statements.Select(s => s.Names().ToHashSet(StringComparer.Ordinal))];
        List<string?> owners = [.. statements.Select(s => s.Owner(locals))];
        locals.RemoveWhere(local => !model.Components.Contains(local) && statements.Any(s => s.Target == local && s.Value?.Type?.EndsWith("ResourceManager", StringComparison.Ordinal) == true));
        HashSet<string> theirs = new(StringComparer.Ordinal);
        Stack<string> reached = new(Enumerable.Range(0, statements.Count).Where(i => owners[i] is { } owner && gone.Contains(owner)).SelectMany(i => names[i]).Where(locals.Contains));
        while (reached.TryPop(out string? local))
        {
            if (theirs.Add(local))
            {
                Enumerable.Range(0, statements.Count).Where(i => owners[i] == local).SelectMany(i => names[i]).Where(locals.Contains).ToList().ForEach(reached.Push);
            }
        }
        HashSet<string> staying = [.. model.Fields.Select(f => f.Name).Where(f => !gone.Contains(f))];
        while (Enumerable.Range(0, statements.Count).Where(i => owners[i] is not { } owner || !gone.Contains(owner) && (!theirs.Contains(owner) || names[i].Overlaps(staying)))
            .SelectMany(i => names[i]).FirstOrDefault(n => theirs.Contains(n) && !gone.Contains(n)) is { } used)
        {
            theirs.Remove(used);
        }
        return theirs;
    }

    /// <summary>The first component taken out that a statement names in code no designer writes, which would have to be taken
    /// apart to leave it out; null where it names none so.</summary>
    private static string? NamedApart(FormModel model, int at, IReadOnlySet<string> gone)
    {
        DesignerStatement statement = model.Statements[at];
        return statement is { Act: DesignerAct.Other, Target.Length: 0 } || statement.Act == DesignerAct.Call && CallsApart(model, at)
            ? statement.Names().FirstOrDefault(gone.Contains)
            : ((DesignerValue?[])[statement.Value, .. statement.Arguments ?? []]).Select(v => NamedApart(model, v, gone)).FirstOrDefault(n => n is not null);
    }

    private static string? NamedApart(FormModel model, DesignerValue? value, IReadOnlySet<string> gone) => value switch
    {
        null => null,
        { Kind: DesignerValueKinds.Unread or DesignerValueKinds.Call } => value.Names().FirstOrDefault(gone.Contains),
        // A member of one (its Width); a container's own part is a component itself.
        { Kind: DesignerValueKinds.Name, Name: { } name } => name.Contains('.') && !model.Components.Contains(name) && name.Split('.')[0] is var first && gone.Contains(first) ? first : null,
        _ => (value.Arguments ?? []).Select(a => NamedApart(model, a, gone)).FirstOrDefault(n => n is not null),
    };

    /// <summary>Whether a call is one no designer writes: the form's own method or a component's own, but those that hold and
    /// let go of a layout, begin and end an initialization, or give another component a property (an extender's Set).</summary>
    private static bool CallsApart(FormModel model, int at) =>
        !model.CallsLocal(at) && !model.Bracketing(at) && !model.MemberOf(at).Contains('.')
        && !(model.Owner(at).Length > 0 && model.MemberOf(at).StartsWith("Set", StringComparison.Ordinal) && model.Statements[at].Arguments is [{ Kind: DesignerValueKinds.Name }, _]);
}

/// <summary>Code of a form's an edit may not lose: a component's property or collection (the form's own for an empty
/// component), or a component itself (<paramref name="Member"/> none), which code no designer writes still names.</summary>
public sealed record FormKept(string Component, string? Member);
