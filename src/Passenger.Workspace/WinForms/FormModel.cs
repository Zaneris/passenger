using System.Globalization;
using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>A form's or user control's design as its InitializeComponent says it, with no Windows Forms underneath: its
/// statements in order, each by the component it belongs to (the root's empty, a container's own part, a split container's
/// panel, by its full name), the components in the order the code makes them (the root last, as the designer writes its
/// section last), what each holds in its Controls in order (the first in front), and where the classic designer writes each
/// part of InitializeComponent: the container, the locals, the components made, the layouts suspended, each component's
/// section (its properties by name, then its events by name), the layouts resumed.</summary>
public sealed class FormModel
{
    private readonly HashSet<string> locals;
    private readonly List<string> components;
    private readonly string[] owners;

    public FormModel(IReadOnlyList<DesignerStatement> statements, IReadOnlyList<DesignerField> fields, bool qualified, bool basic = false)
    {
        Statements = statements;
        Fields = fields;
        declared = [.. statements.Where(s => s is { Act: DesignerAct.Other, Target.Length: > 0, Value.Kind: DesignerValueKinds.Declared }).Select(s => s.Target)];
        components = [.. statements.Select(MadeOf).OfType<string>().Distinct()];
        locals = [.. statements.Where(s => s.Act == DesignerAct.Other && s.Target.Length > 0 && !components.Contains(s.Target)).Select(s => s.Target)];
        // A part a component makes of its own, named by its section's comment, stands after it in the sections' order.
        foreach (string section in statements.Select(s => s.Section).OfType<string>().Distinct().Reverse())
        {
            if (section.Contains('.') && !components.Contains(section) && components.IndexOf(section[..section.IndexOf('.')]) is int holder and >= 0)
            {
                components.Insert(holder + 1, section);
            }
        }
        components.Add(string.Empty);
        owners = [.. statements.Select(OwnerOf)];
        Code = FormCode.Of(basic, qualified, new HashSet<string>([.. fields.Select(f => f.Name), Container], StringComparer.Ordinal),
            new HashSet<string>([.. statements.Where(s => s.Act == DesignerAct.Other && s.Target.Length > 0).Select(s => s.Target)], StringComparer.Ordinal));
    }

    /// <summary>Other statements and fields of a design written as this one is.</summary>
    public FormModel With(IReadOnlyList<DesignerStatement> statements, IReadOnlyList<DesignerField> fields) => new(statements, fields, Code.Qualified, Code.IsBasic);

    /// <summary>A new component's name as the designer names one, by its type and, for a strip's item, the text typed for it
    /// (<see cref="FormKinds.NameFor"/>), none of <paramref name="taken"/>.</summary>
    public string NameFor(string type, IEnumerable<string> taken, string? text = null) => FormKinds.NameFor(type, taken, text, Code);

    /// <summary>A new component's field, of the access the designer gives one.</summary>
    public DesignerField Declared(string name, string type) => new(name, type) { Modifiers = Code.Access };

    /// <summary>The names no component of the form may take, told apart as its language tells them.</summary>
    public HashSet<string> TakenNames() => new(Taken, Code.Names);

    /// <summary>The locals declared with no value yet (<c>Label label1;</c>), which a later assignment makes.</summary>
    private readonly HashSet<string> declared;

    /// <summary>The component a statement makes: a field's, or one made as a local of InitializeComponent, of no field (one whose
    /// GenerateMember is false), by the assignment of a local declared before (<c>label1 = new Label();</c>) or by its declaration
    /// (<c>Label label1 = new Label();</c>), never the designer's own locals (its resource manager); none for any other.</summary>
    public string? MadeOf(DesignerStatement statement) => statement switch
    {
        { Act: DesignerAct.Create } when statement.Target != Container => statement.Target,
        { Act: DesignerAct.Assign, Target.Length: 0, Member: { } local, Value.Kind: DesignerValueKinds.New } when declared.Contains(local) => local,
        { Act: DesignerAct.Other, Target.Length: > 0, Value: { Kind: DesignerValueKinds.New, Type: { } type } } when !type.EndsWith("ResourceManager", StringComparison.Ordinal) => statement.Target,
        _ => null,
    };

    /// <summary>Whether a component is a local of InitializeComponent, of no field.</summary>
    public bool IsLocal(string component) => components.Contains(component) && Fields.All(f => f.Name != component);

    /// <summary>The field of the container the class's tray components are made in.</summary>
    public const string Container = "components";

    /// <summary>The form itself as its code names it.</summary>
    public const string This = "this";

    public IReadOnlyList<DesignerStatement> Statements { get; }

    public IReadOnlyList<DesignerField> Fields { get; }

    /// <summary>The code the design's statements are written in, as its file writes it.</summary>
    public FormCode Code { get; }

    /// <summary>The statements the drawing could not make of the code, by their places; none where it was not asked.</summary>
    public IReadOnlySet<int> Undrawn { get; init; } = new HashSet<int>();

    /// <summary>The names the class uses beside the designer file's (its other file's members, its base's).</summary>
    public IReadOnlyCollection<string> Reserved { get; init; } = [];

    /// <summary>What the component an edit adds is called; none for the designer's own name for it.</summary>
    public string? Called { get; init; }

    /// <summary>Whether a name can't be a component's: it holds what none may, or is a word of the language.</summary>
    public bool IsNoName(string name) => !CSharpNames.Starts(name.FirstOrDefault()) || !name.All(CSharpNames.Continues) || Code.IsWord(name);

    /// <summary>The events the class's own methods say they handle, beside its InitializeComponent (Visual Basic's Handles).</summary>
    public IReadOnlyList<FormHandled> Handled { get; init; } = [];

    /// <summary>Every name a new component may not take: the fields', the components', the locals' and the class's others.</summary>
    public IEnumerable<string> Taken => Fields.Select(f => f.Name).Concat(components).Concat(locals).Concat(Reserved);

    /// <summary>The components in the order the code makes them, a container's own part after it, the root (empty) last.</summary>
    public IReadOnlyList<string> Components => components;

    /// <summary>The component a statement belongs to: the one it makes, or the deepest one its target's path names (a split
    /// container's panel for <c>splitContainer1.Panel1.Controls.Add</c>); a call of a local (the resource manager's) the
    /// section's it stands in; the root's (empty) for the rest.</summary>
    public string Owner(int statement) => owners[statement];

    private string OwnerOf(DesignerStatement statement)
    {
        if (MadeOf(statement) is { } making)
        {
            return making;
        }
        if (statement is { Act: DesignerAct.Other, Target.Length: > 0 } && components.Contains(statement.Target))
        {
            return statement.Target;
        }
        // Code no designer writes is of the component it acts on.
        if (statement is { Act: DesignerAct.Other, Target.Length: 0, Value.Name: { } acting } && components.Contains(acting))
        {
            return acting;
        }
        if (statement.Act == DesignerAct.Create)
        {
            return statement.Target;
        }
        string path = statement.Target.Length == 0 ? statement.Member ?? string.Empty : $"{statement.Target}.{statement.Member}";
        if (path.Split('.')[0] is var first && locals.Contains(first))
        {
            return statement.Section is { } section && components.Contains(section) ? section : string.Empty;
        }
        return components.Where(c => c.Length > 0 && path.StartsWith(c + ".", StringComparison.Ordinal)).MaxBy(c => c.Length) ?? string.Empty;
    }

    /// <summary>A statement's member on the component it belongs to (<c>Controls.Add</c> of <c>splitContainer1.Panel1</c>).</summary>
    public string MemberOf(int statement)
    {
        DesignerStatement s = Statements[statement];
        string path = s.Target.Length == 0 ? s.Member ?? string.Empty : $"{s.Target}.{s.Member}";
        string owner = owners[statement];
        return owner.Length > 0 && path.StartsWith(owner + ".", StringComparison.Ordinal) ? path[(owner.Length + 1)..] : path;
    }

    /// <summary>Where a component's property is given its value whole, the last time where it is more than once, which has its
    /// way; null where the code does not set it.</summary>
    public int? SetAt(string component, string property)
    {
        for (int i = Statements.Count - 1; i >= 0; i--)
        {
            if (Statements[i].Act == DesignerAct.Assign && owners[i] == component && MemberOf(i) == property)
            {
                return i;
            }
        }
        return null;
    }

    /// <summary>The value the code gives a component's property; null where it gives none.</summary>
    public DesignerValue? ValueOf(string component, string property) => SetAt(component, property) is int at ? Statements[at].Value : null;

    /// <summary>The controls a component holds, in its Controls' order (the first in front), as the code adds them.</summary>
    public IReadOnlyList<string> ControlsOf(string component) =>
        [.. AddsOf(component).SelectMany(i => Added(Statements[i]))];

    /// <summary>The statements adding controls to a component, in order.</summary>
    private IEnumerable<int> AddsOf(string component) =>
        Enumerable.Range(0, Statements.Count).Where(i => Statements[i].Act == DesignerAct.Call && owners[i] == component && MemberOf(i) is "Controls.Add" or "Controls.AddRange");

    /// <summary>The components a statement adds to a collection, by their fields, in order.</summary>
    private static IEnumerable<string> Added(DesignerStatement statement) => (statement.Arguments ?? []) switch
    {
        [{ Kind: DesignerValueKinds.Array, Arguments: { } items }] => items.Where(v => v.Kind == DesignerValueKinds.Name).Select(v => v.Name!),
        [{ Kind: DesignerValueKinds.Name, Name: { } control }, ..] => [control],
        _ => [],
    };

    /// <summary>The component whose Controls hold a component; null for the root, a tray component, a strip's item.</summary>
    public string? ParentOf(string component)
    {
        int dot = component.LastIndexOf('.');
        if (dot > 0 && components.Contains(component[..dot]))
        {
            return component[..dot];
        }
        return components.FirstOrDefault(c => ControlsOf(c).Contains(component));
    }

    /// <summary>The type a component is made of, as the code writes it; null for the root and a container's own part.</summary>
    public string? TypeOf(string component) =>
        Statements.FirstOrDefault(s => MadeOf(s) == component)?.Value?.Type;

    /// <summary>A component and every one it holds, deepest last: its own parts, its controls and the items its collections
    /// add (a strip's items, a grid's columns), and theirs.</summary>
    public IReadOnlyList<string> Within(string component)
    {
        List<string> within = [component];
        for (int i = 0; i < within.Count; i++)
        {
            string at = within[i];
            IEnumerable<string> held = Enumerable.Range(0, Statements.Count)
                .Where(s => Statements[s].Act == DesignerAct.Call && owners[s] == at && MemberOf(s).Split('.')[^1] is "Add" or "AddRange")
                .SelectMany(s => Added(Statements[s])).Where(components.Contains);
            within.AddRange(held.Concat(components.Where(c => c.Length > at.Length && c.StartsWith(at + ".", StringComparison.Ordinal))).Where(c => !within.Contains(c)).Distinct());
        }
        return within;
    }

    /// <summary>The components in the order Windows Forms' serializer first meets them, which it declares their fields in: each
    /// in the order the code makes them, the root last, and as one is met, what its statements name (a container's
    /// controls, a strip's items, a grid's columns, the form itself and so what the form's statements name) at once, depth
    /// first. <paramref name="added"/>, a component the code does not hold yet, is met at its holder's statement it is to
    /// stand before (or after, where <c>after</c>).</summary>
    public IReadOnlyList<string> MetOrder((string Name, int At, bool After)? added = null)
    {
        List<string> met = [];
        HashSet<string> seen = [];
        void Visit(string component)
        {
            if (!seen.Add(component))
            {
                return;
            }
            met.Add(component);
            for (int i = 0; i < Statements.Count; i++)
            {
                // An extender's call is met with the component it gives a property to, in whose section it is written, its giver there.
                string owner = Extending(i) ?? owners[i];
                if (owner != component && !owner.StartsWith(component + ".", StringComparison.Ordinal) || component.Length == 0 && owner.Length > 0)
                {
                    continue;
                }
                if (added is { } before && before.At == i && !before.After)
                {
                    Visit(before.Name);
                }
                if (Extending(i) is not null)
                {
                    Visit(owners[i]);
                }
                foreach (string named in Named([Statements[i].Value, .. Statements[i].Arguments ?? []]).Select(c => c == This ? string.Empty : c).Where(c => c.Length == 0 || components.Contains(c)))
                {
                    Visit(named);
                }
                if (added is { } after && after.At == i && after.After)
                {
                    Visit(after.Name);
                }
            }
        }
        foreach (string component in components.Where(c => c.Length > 0 && !c.Contains('.')))
        {
            Visit(component);
        }
        if (added is { } last)
        {
            Visit(last.Name);
        }
        Visit(string.Empty);
        return [.. met.Where(c => c.Length > 0)];
    }

    /// <summary>The components values name, in the order they name them (an array's items in turn), by their first names.</summary>
    private static IEnumerable<string> Named(IEnumerable<DesignerValue?> values)
    {
        foreach (DesignerValue? value in values)
        {
            if (value is { Kind: DesignerValueKinds.Name, Name: { } name })
            {
                yield return name.Split('.')[0];
            }
            foreach (string inner in Named(value?.Arguments ?? []))
            {
                yield return inner;
            }
        }
    }

    /// <summary>Whether a value reads one of the code's locals (the resource manager's <c>GetObject</c>).</summary>
    public bool ReadsLocal(DesignerValue? value) => value is not null
        && (value is { Kind: DesignerValueKinds.Call or DesignerValueKinds.Name, Name: { } name } && locals.Contains(name.Split('.')[0])
            || (value.Arguments ?? []).Any(ReadsLocal));

    /// <summary>The names of the values a statement reads from the form's resources (<c>resources.GetObject("pictureBox1.Image")</c>).</summary>
    public IEnumerable<string> ResourcesRead(DesignerStatement statement) => ResourcesRead([statement.Value, .. statement.Arguments ?? []]);

    private IEnumerable<string> ResourcesRead(IEnumerable<DesignerValue?> values)
    {
        foreach (DesignerValue? value in values)
        {
            if (value is { Kind: DesignerValueKinds.Call, Name: { } called, Arguments: [{ Kind: DesignerValueKinds.Literal, Type: "string", Text: { } key }] } && locals.Contains(called.Split('.')[0]))
            {
                yield return key;
            }
            foreach (string inner in ResourcesRead(value?.Arguments ?? []))
            {
                yield return inner;
            }
        }
    }

    /// <summary>Whether a statement reads a local, by a value or as what it calls a method of.</summary>
    public bool Reads(DesignerStatement statement, string local) =>
        statement is { Act: DesignerAct.Call, Target.Length: 0, Member: { } member } && member.StartsWith(local + ".", StringComparison.Ordinal)
        || ((DesignerValue?[])[statement.Value, .. statement.Arguments ?? []]).Any(v => Names(v, local) || Calls(v, local));

    /// <summary>Whether a value calls a method of a local, itself or within it.</summary>
    private static bool Calls(DesignerValue? value, string local) => value is not null
        && (value is { Kind: DesignerValueKinds.Call, Name: { } name } && name.StartsWith(local + ".", StringComparison.Ordinal) || (value.Arguments ?? []).Any(a => Calls(a, local)));

    /// <summary>Whether a statement calls a method of one of the code's locals (the resource manager's <c>ApplyResources</c>).</summary>
    public bool CallsLocal(int statement) => Statements[statement] is { Act: DesignerAct.Call, Target.Length: 0, Member: { } member }
        && locals.Contains(member.Split('.')[0]);

    /// <summary>Whether a value names a component, itself or a part of it (<c>splitContainer1.Panel1</c>).</summary>
    public static bool Names(DesignerValue? value, string component) => value is not null
        && (value is { Kind: DesignerValueKinds.Name, Name: { } name } && (name == component || name.StartsWith(component + ".", StringComparison.Ordinal))
            || (value.Arguments ?? []).Any(a => Names(a, component)));

    /// <summary>Whether a statement is one the designer writes before every section (a layout suspended, an initialization
    /// begun) or after them (a layout resumed or performed, an initialization ended).</summary>
    public bool Bracketing(int statement) => Statements[statement] is { Act: DesignerAct.Call } call
        && (call.Via is not null && call.Member is "BeginInit" or "EndInit" or "LoadComponentSettings"
            || MemberOf(statement) is "SuspendLayout" or "ResumeLayout" or "PerformLayout");

    /// <summary>The statements of a component's own section in order: its properties, its collections' calls, the calls other
    /// components make giving it their properties (<see cref="Extending"/>) and its events, those it makes, brackets and those
    /// of its own parts left out.</summary>
    public IReadOnlyList<int> SectionOf(string component) => [.. Enumerable.Range(0, Statements.Count).Where(i => SectionHolder(i) == component)];

    /// <summary>The component whose section a statement stands in: its owner's, or the one an extender's call gives a property
    /// to; null for one standing in no section (a component made, a bracket).</summary>
    public string? SectionHolder(int statement) =>
        Statements[statement].Act is DesignerAct.Assign or DesignerAct.Hook or DesignerAct.Call && !Bracketing(statement) ? Extending(statement) ?? owners[statement] : null;

    /// <summary>The component a call of another's gives a property to, where it stands in that one's section, as Windows Forms
    /// writes an extender's property (<c>toolTip1.SetToolTip(button1, "…")</c> in button1's); null for any other statement.</summary>
    public string? Extending(int statement)
    {
        if (Statements[statement] is not { Act: DesignerAct.Call, Section: { } section, Member: { } member, Arguments: [{ Kind: DesignerValueKinds.Name, Name: { } named }, _] }
            || !member.Split('.')[^1].StartsWith("Set", StringComparison.Ordinal) || owners[statement] is not { Length: > 0 } owner)
        {
            return null;
        }
        string given = named == This ? string.Empty : named;
        bool standing = components.Contains(section) ? section == given : given.Length == 0;
        return standing && given != owner && components.Contains(given) ? given : null;
    }

    /// <summary>The name a property or a collection's call is sorted by in a section: a property's path (a part set in place
    /// after its value's other parts, <c>FlatAppearance.BorderSize</c>), a call's first name; an extender's call's, the
    /// property it gives.</summary>
    public string KeyOf(int statement) => Extending(statement) is not null ? MemberOf(statement).Split('.')[^1]["Set".Length..]
        : Statements[statement].Act == DesignerAct.Assign ? MemberOf(statement) : MemberOf(statement).Split('.')[0];

    /// <summary>Names sorted as the designer sorts a component's properties and events.</summary>
    public static int Compare(string left, string right) => string.Compare(left, right, StringComparison.InvariantCulture);

    /// <summary>A number as code writes it: a negative one as its magnitude negated, but the least of all, which has none, as a whole.</summary>
    public static DesignerValue Number(int number) =>
        number is < 0 and > int.MinValue ? new DesignerValue(DesignerValueKinds.Negate) { Arguments = [Number(-number)] }
            : new DesignerValue(DesignerValueKinds.Literal) { Type = "int", Text = number.ToString(CultureInfo.InvariantCulture) };

    /// <summary>A pair of numbers as a value of their type (a Point, a Size) makes them.</summary>
    public static DesignerValue Pair(string type, int first, int second) =>
        new(DesignerValueKinds.New) { Type = type, Arguments = [Number(first), Number(second)] };

    /// <summary>The two whole numbers a value of a pair (a Point, a Size) is made of; null for any other.</summary>
    public static (int First, int Second)? PairOf(DesignerValue? value) =>
        value is { Kind: DesignerValueKinds.New, Arguments: [var first, var second] } && Whole(first) is int x && Whole(second) is int y ? (x, y) : null;

    /// <summary>The whole number a value is; null for any other value.</summary>
    public static int? WholeOf(DesignerValue? value) => value is null ? null : Whole(value);

    private static int? Whole(DesignerValue value) => value switch
    {
        { Kind: DesignerValueKinds.Literal, Type: "int", Text: { } text } when int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number) => number,
        { Kind: DesignerValueKinds.Negate, Arguments: [var negated] } when Whole(negated) is int number and > int.MinValue => -number,
        _ => null,
    };
}

/// <summary>An event of a component (the form's own, empty) a method of the class says it handles.</summary>
public sealed record FormHandled(string Component, string Event, string Method);
