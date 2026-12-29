using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>A design's own properties, which the form's code never sets as values, given as the classic designer gives them:
/// a component's Modifiers its field's access, its GenerateMember whether it has a field or is a local of InitializeComponent,
/// and the rest (a control's Locked) kept as the form's .resx's metadata, which only the designer reads.</summary>
public static partial class FormEdits
{
    /// <summary>A design-only property given the value typed as its converter writes it; null for one the model keeps nowhere
    /// (the form's Localizable and Language, which the design itself follows), and on a localizable form.</summary>
    public static FormEdited? Designed(FormModel model, string component, DesignProperty property, string text)
    {
        if (Localized(model) || property.Name is "Localizable" or "Language")
        {
            return null;
        }
        return property.Name switch
        {
            "Modifiers" => Accessed(model, component, text) is { } access ? new FormEdited(access, component) { Resources = Metadata(component, property, text) is { } kept ? [kept] : [] } : null,
            "GenerateMember" when bool.TryParse(text, out bool member) => Membered(model, component, member) is { } made
                ? new FormEdited(made, component) { Resources = Metadata(component, property, text) is { } kept ? [kept] : [] } : null,
            _ => Metadata(component, property, text) is { } kept ? new FormEdited([], component) { Resources = [kept] } : null,
        };
    }

    /// <summary>A component's field declared again with the access named (Public, Protected Internal), as C# writes it; none
    /// for a component of no field, or one declared so already.</summary>
    private static IReadOnlyList<DesignerChange>? Accessed(FormModel model, string component, string text)
    {
        string modifiers = text.Trim().ToLowerInvariant().Replace("friend", "internal", StringComparison.Ordinal);
        if (modifiers is not ("public" or "protected" or "protected internal" or "internal" or "private"))
        {
            return null;
        }
        int at = model.Fields.ToList().FindIndex(f => f.Name == component);
        if (at < 0 || model.Fields[at].Modifiers == modifiers)
        {
            return [];
        }
        return [new DesignerChange(DesignerChangeKinds.Undeclare, at), new DesignerChange(DesignerChangeKinds.Declare, at) { Text = model.Code.Declaration(model.Fields[at] with { Modifiers = modifiers }), Before = true }];
    }

    /// <summary>A Visual Basic field declared again WithEvents, so a method can handle its events.</summary>
    public static IReadOnlyList<DesignerChange> Heard(FormModel model, int field) =>
        [new DesignerChange(DesignerChangeKinds.Undeclare, field), new DesignerChange(DesignerChangeKinds.Declare, field) { Text = model.Code.Declaration(model.Fields[field] with { Mute = false }), Before = true }];

    /// <summary>A component made a field of the class again, or a local of InitializeComponent, as Windows Forms writes either:
    /// a local declared of its type before every statement (after the locals declared so), made and sectioned after every
    /// field's component, as Windows Forms writes its locals last, every statement naming it written again by that name, its
    /// field taken out; a field made again where the local was made, declared where Windows Forms meets it. None where it is so
    /// already.</summary>
    private static IReadOnlyList<DesignerChange>? Membered(FormModel model, string component, bool member)
    {
        int made = Enumerable.Range(0, model.Statements.Count).FirstOrDefault(i => model.MadeOf(model.Statements[i]) == component, -1);
        if (made < 0 || model.TypeOf(component) is not { } type || model.Statements[made].Value is not { } value)
        {
            return null;
        }
        if (model.IsLocal(component) != member)
        {
            return [];
        }
        HashSet<string> fields = [.. model.Fields.Select(f => f.Name), FormModel.Container];
        HashSet<string> locals = [.. model.Statements.Where(s => s.Act == DesignerAct.Other && s.Target.Length > 0).Select(s => s.Target)];
        if (member)
        {
            fields.Add(component);
            locals.Remove(component);
        }
        else
        {
            fields.Remove(component);
            locals.Add(component);
        }
        FormCode code = FormCode.Of(model.Code.IsBasic, model.Code.Qualified, fields, locals);
        DesignerStatement making = member ? new DesignerStatement(DesignerAct.Create, component, null, 0) { Value = value }
            : new DesignerStatement(DesignerAct.Assign, string.Empty, component, 0) { Value = value };
        List<DesignerChange> changes = [];
        int lastField = Enumerable.Range(0, model.Statements.Count).LastOrDefault(i => model.Statements[i].Act == DesignerAct.Create && model.MadeOf(model.Statements[i]) is { } made
            && made != component && !model.IsLocal(made), -1);
        changes.AddRange(!member && lastField > made
            ? [new DesignerChange(DesignerChangeKinds.Remove, made), new DesignerChange(DesignerChangeKinds.Insert, lastField) { Text = code.Statement(making) }]
            : [new DesignerChange(DesignerChangeKinds.Replace, made) { Text = code.Statement(making) }]);
        // A local's section stands after every field's component's, the form's own after them.
        IReadOnlyList<int> section = model.SectionOf(component);
        int lastSection = Enumerable.Range(0, model.Statements.Count).LastOrDefault(i => model.SectionHolder(i) is { Length: > 0 } held && held != component
            && !held.StartsWith(component + ".", StringComparison.Ordinal) && !model.IsLocal(held), -1);
        bool moves = !member && section.Count > 0 && lastSection > section[0];
        if (moves)
        {
            changes.AddRange(section.Select(i => new DesignerChange(DesignerChangeKinds.Remove, i)));
            changes.Add(new DesignerChange(DesignerChangeKinds.Insert, lastSection)
            {
                Text = string.Join("\n", section.Select(i => code.Statement(model.Statements[i]))), Header = component,
            });
        }
        int declaration = Enumerable.Range(0, model.Statements.Count).FirstOrDefault(i => model.Statements[i] is { Act: DesignerAct.Other, Value.Kind: DesignerValueKinds.Declared } other
            && other.Target == component, -1);
        // A qualified file names a field after this. and a local without it.
        for (int i = 0; i < model.Statements.Count; i++)
        {
            if (i != made && i != declaration && !(moves && section.Contains(i))
                && (model.Owner(i) == component || FormModel.Names(model.Statements[i].Value, component) || (model.Statements[i].Arguments ?? []).Any(a => FormModel.Names(a, component)))
                && code.Statement(model.Statements[i]) is { } again && again != model.Code.Statement(model.Statements[i]))
            {
                changes.Add(new DesignerChange(DesignerChangeKinds.Replace, i) { Text = again });
            }
        }
        if (!member)
        {
            int lastDeclared = Enumerable.Range(0, model.Statements.Count).TakeWhile(i => model.Statements[i] is { Act: DesignerAct.Other, Value.Kind: DesignerValueKinds.Declared }).LastOrDefault(-1);
            changes.Add(new DesignerChange(DesignerChangeKinds.Insert, lastDeclared)
            {
                Text = code.Statement(new DesignerStatement(DesignerAct.Other, component, null, 0) { Value = new DesignerValue(DesignerValueKinds.Declared) { Type = type } }),
            });
            int at = model.Fields.ToList().FindIndex(f => f.Name == component);
            return at < 0 ? changes : [.. changes, new DesignerChange(DesignerChangeKinds.Undeclare, at)];
        }
        if (declaration >= 0)
        {
            changes.Add(new DesignerChange(DesignerChangeKinds.Remove, declaration));
        }
        string? before = model.MetOrder().TakeWhile(c => c != component).LastOrDefault(c => model.Fields.Any(f => f.Name == c));
        int after = before is null ? -1 : model.Fields.ToList().FindIndex(f => f.Name == before);
        return [.. changes, new DesignerChange(DesignerChangeKinds.Declare, after) { Text = model.Code.Declaration(model.Declared(component, type)) }];
    }

    /// <summary>A design-only property kept as the form's .resx's metadata, by the component's name (the form's <c>$this</c>),
    /// as Windows Forms' resource writer writes it: its value in the invariant culture, taken out at its default; null for a
    /// type the model keeps no metadata of.</summary>
    private static DesignResourceChange? Metadata(string component, DesignProperty property, string text)
    {
        string name = $"{(component.Length == 0 ? "$this" : component)}.{property.Name}";
        string? value = property.Type switch
        {
            "Boolean" when bool.TryParse(text, out bool truth) => truth ? "True" : "False",
            // A member's access by its name in CodeDOM's own terms, as its type's converter writes one.
            "MemberAttributes" => text.Trim().ToLowerInvariant() switch
            {
                "public" => "Public",
                "protected" => "Family",
                "protected internal" or "protected friend" => "FamilyOrAssembly",
                "internal" or "friend" => "Assembly",
                "private" => "Private",
                _ => null,
            },
            _ => null,
        };
        if (value is null || property.Kept is not { } type)
        {
            return null;
        }
        return property.Default == text || property.Default == value ? new DesignResourceChange("metadata", name, null)
            : new DesignResourceChange("metadata", name, $"<metadata name=\"{Passenger.Text.XmlEntities.Encode(name, '"')}\" type=\"{Passenger.Text.XmlEntities.Encode(type, '"')}\">\n    <value>{value}</value>\n  </metadata>");
    }
}
