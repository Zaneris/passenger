using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>A Toolbox kind the model knows only as its Toolbox item makes one (<see cref="ToolboxMaking"/>): the code Windows
/// Forms writes of a blank form holding a new one, its template, made again in the form as the classic designer adds it.</summary>
public static partial class FormEdits
{
    /// <summary>The class a kind's template is read as.</summary>
    public const string Template = "ToolboxTemplate";

    /// <summary>A kind's template (<see cref="ToolboxMaking"/>) as designer code of a class of its own (<see cref="Template"/>).</summary>
    public static string TemplateText(ToolboxMaking making) =>
        $"partial class {Template}\n{{\n    private void InitializeComponent()\n    {{\n{string.Concat(making.Lines.Select(l => $"        {l}\n"))}    }}\n\n"
        + $"{string.Concat(making.Fields.Select(f => $"    {f}\n"))}}}\n";

    /// <summary>A new component of a type added as its template (<see cref="TemplateText"/>) makes it and what its designer made
    /// with it (a navigator's items, a container's parts): each renamed where the form has its name, the blank form's own
    /// statements left to its holder (<see cref="Inserted"/>) or the tray (<see cref="Trayed"/>), its tab index after the
    /// holder's others', each placed and sized as the drawing lays it out (<paramref name="laid"/>), and the template's .resx
    /// values kept under their new names (<paramref name="kept"/>). Null where the template makes none of the type.</summary>
    public static FormEdited? AddMade(FormModel model, string type, FormModel template, IReadOnlyList<DesignResourceChange> kept, string cls, string holder, int x, int y,
        Func<string, string> spell, IReadOnlyDictionary<string, DesignBounds>? laid = null, (IReadOnlyList<int> Columns, IReadOnlyList<int> Rows)? cells = null)
    {
        if (template.Components.FirstOrDefault(c => c.Length > 0 && template.TypeOf(c) == type) is not { } top)
        {
            return null;
        }
        HashSet<string> taken = [.. model.Fields.Select(f => f.Name), .. model.Components];
        Dictionary<string, string> names = new(StringComparer.Ordinal);
        foreach (string component in template.Components.Where(c => c.Length > 0 && !c.Contains('.')).OrderBy(c => c != top))
        {
            string name = component == top ? FormKinds.NameFor(type, taken)
                : taken.Contains(component) && template.TypeOf(component) is { } made ? FormKinds.NameFor(made, taken) : component;
            names[component] = name;
            taken.Add(name);
        }
        string named = names[top];
        bool held = template.ParentOf(top) is not null;
        int tab = model.ControlsOf(holder).Select(c => FormModel.WholeOf(model.ValueOf(c, "TabIndex")) ?? 0).DefaultIfEmpty(-1).Max() + 1;
        List<DesignerStatement> statements = [];
        for (int i = 0; i < template.Statements.Count; i++)
        {
            DesignerStatement statement = template.Statements[i];
            // The blank form's own statements, container and locals are the form's: its holder's, its container, its resource manager.
            if (template.Owner(i).Length == 0 || statement.Act == DesignerAct.Other || statement.Target == FormModel.Container)
            {
                continue;
            }
            string owner = Renamed(template.Owner(i), names);
            DesignerStatement renamed = Taken(template, i, names, spell);
            if (statement.Act == DesignerAct.Assign && renamed.Value is { Type: { } pair } && template.MemberOf(i) is "Location" or "Size")
            {
                bool place = template.MemberOf(i) == "Location";
                (int First, int Second)? at = laid?.GetValueOrDefault(owner) is { Width: > 0 } bounds ? place ? (bounds.X, bounds.Y) : (bounds.Width, bounds.Height)
                    : place && owner == named ? (x, y) : null;
                renamed = at is var (first, second) ? renamed with { Value = FormModel.Pair(pair, first, second) } : renamed;
            }
            else if (statement.Act == DesignerAct.Assign && owner == named && template.MemberOf(i) == "TabIndex")
            {
                renamed = renamed with { Value = FormModel.Number(tab) };
            }
            statements.Add(renamed);
        }
        FormModel set = new(statements, [.. template.Fields.Select(f => f with { Name = names.GetValueOrDefault(f.Name, f.Name), Type = spell(f.Type) })], model.Code.Qualified);
        bool contained = statements.Any(s => s is { Act: DesignerAct.Create, Value.Arguments: [{ Kind: DesignerValueKinds.Name, Name: FormModel.Container }] });
        if (contained && model.Fields.All(f => f.Name != FormModel.Container))
        {
            return null;
        }
        // A holder whose control sizes itself performs its layout as it resumes it, as the blank form did.
        bool sizing = Enumerable.Range(0, template.Statements.Count).Any(i => template.Owner(i).Length == 0 && template.Bracketing(i) && template.MemberOf(i) == "PerformLayout");
        IReadOnlyList<DesignerChange>? changes = held ? Inserted(model, set, named, holder, sizing, CellOf(model, holder, x, y, cells)) : Trayed(model, set, named, contained: false);
        if (changes is null)
        {
            return null;
        }
        // The container first, then the resource manager, as the designer writes them before the components made.
        IEnumerable<DesignerChange> before = [.. contained ? Containing(model) : [], .. statements.Any(ReadsResources) ? Managing(model, cls) : []];
        List<DesignResourceChange> resources = [.. kept.Select(r => Renamed(r, names))];
        string tray = TrayOf(named);
        if (laid?.GetValueOrDefault(tray) is { } stands)
        {
            resources.Add(TrayPlace(named, stands));
        }
        return new FormEdited([.. before, .. changes], named)
        {
            Measures = [held ? named : tray],
            Resources = resources,
        };
    }

    /// <summary>A template's statement as the form takes it: its components renamed (<paramref name="names"/>), what it reads
    /// from the resources under their new names, its types as the file names them, and what its designer gave a renamed one's
    /// name to (its Text, a dialog's FileName) saying its new name.</summary>
    private static DesignerStatement Taken(FormModel template, int at, Dictionary<string, string> names, Func<string, string> spell)
    {
        DesignerStatement statement = template.Statements[at];
        string owner = Renamed(template.Owner(at), names);
        DesignerStatement renamed = Spelled(Renamed(statement, names), spell);
        renamed = renamed with { Value = renamed.Value is { } value ? Rekeyed(value, names) : null };
        return statement is { Act: DesignerAct.Assign, Value: { Kind: DesignerValueKinds.Literal, Type: "string", Text: { } said } } && said == template.Owner(at) && owner != said
            ? renamed with { Value = statement.Value with { Text = owner } }
            : renamed;
    }

    /// <summary>Whether a statement reads the form's resources through the resource manager the designer names.</summary>
    private static bool ReadsResources(DesignerStatement statement) =>
        ((DesignerValue?[])[statement.Value, .. statement.Arguments ?? []]).Any(v => v is not null && Reads(v));

    private static bool Reads(DesignerValue value) =>
        value is { Kind: DesignerValueKinds.Call, Name: { } called } && called.StartsWith(Resources + ".", StringComparison.Ordinal) || (value.Arguments ?? []).Any(Reads);

    /// <summary>A value with the names of what it reads from the resources (<c>resources.GetObject("old.Image")</c>) renamed
    /// where they begin with a renamed component's.</summary>
    private static DesignerValue Rekeyed(DesignerValue value, Dictionary<string, string> names) => value with
    {
        Arguments = value is { Kind: DesignerValueKinds.Call, Name: { } called, Arguments: [{ Kind: DesignerValueKinds.Literal, Type: "string", Text: { } key } literal] }
            && called.StartsWith(Resources + ".", StringComparison.Ordinal)
            ? [literal with { Text = Renamed(key, names) }]
            : value.Arguments is { } arguments ? [.. arguments.Select(a => Rekeyed(a, names))] : null,
    };

    /// <summary>A .resx element kept under a renamed component's name, its text saying the new name.</summary>
    private static DesignResourceChange Renamed(DesignResourceChange element, Dictionary<string, string> names)
    {
        string name = element.Kind == "assembly" ? element.Name : Renamed(element.Name, names);
        return name == element.Name ? element
            : element with { Name = name, Xml = element.Xml?.Replace($"name=\"{Passenger.Text.XmlEntities.Encode(element.Name, '"')}\"", $"name=\"{Passenger.Text.XmlEntities.Encode(name, '"')}\"", StringComparison.Ordinal) };
    }

    /// <summary>A statement's values with full type names as the file names them (<see cref="Spelled(DesignerValue, Func{string, string})"/>).</summary>
    private static DesignerStatement Spelled(DesignerStatement statement, Func<string, string> spell) => statement with
    {
        Value = statement.Value is { } value ? Spelled(value, spell) : null,
        Arguments = statement.Arguments is { } arguments ? [.. arguments.Select(a => Spelled(a, spell))] : null,
    };
}
