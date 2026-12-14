using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>A component's collection of components (a strip's or a menu item's items, a grid's or a list view's columns, a tab
/// control's pages) edited as the classic designer's collection editors edit it: an item added last, made as its editor makes
/// one, its size where Windows Forms lays it out the drawing's measure; an item moved up or down its list, the fields of what
/// it moves declared again where Windows Forms then first meets them.</summary>
public static partial class FormEdits
{
    private const string Forms = "System.Windows.Forms.";

    /// <summary>What an item of a kind is made with: the type its collection's AddRange makes an array of (none for a tab page,
    /// its tab control's Controls adding one at a time), whether its name is its Text, and whether its size is its layout's.</summary>
    private sealed record ItemKind(string? Element, bool Texted, bool Sized);

    /// <summary>An item kind by its type's full name; null for one the model does not make.</summary>
    private static ItemKind? ItemOf(string type) => type switch
    {
        FormKinds.TabPage => new ItemKind(null, Texted: true, Sized: true),
        Forms + "ColumnHeader" => new ItemKind(Forms + "ColumnHeader", Texted: false, Sized: false),
        _ when type.StartsWith(Forms + "DataGridView", StringComparison.Ordinal) && type.EndsWith("Column", StringComparison.Ordinal)
            => new ItemKind(Forms + "DataGridViewColumn", Texted: false, Sized: false),
        _ when type.StartsWith(Forms + "ToolStrip", StringComparison.Ordinal) && !type.EndsWith("Strip", StringComparison.Ordinal) && !type.EndsWith("Container", StringComparison.Ordinal)
            => new ItemKind(Forms + "ToolStripItem", Texted: type != Forms + "ToolStripSeparator", Sized: true),
        _ => null,
    };

    /// <summary>An item added last to a component's collection (its property's name) as the classic designer's collection
    /// editor adds one: named after its type, its Text its name where its kind shows one, its size the drawing's layout
    /// (<paramref name="laid"/>), a tab page placed there too, its tab index its place, in the system's colour; its
    /// collection's AddRange written again with it last (a tab page added after the others), a strip's or tab control's
    /// first bracketing its layout. Null for a kind the model does not make, another kind's collection, a localizable form.</summary>
    public static FormEdited? AddItem(FormModel model, string owner, string collection, string type,
        Func<string, string> spell, IReadOnlyDictionary<string, DesignBounds>? laid = null)
    {
        if (ItemOf(type) is not { } kind || Localized(model) || owner.Length == 0 || owner.Contains('.') || model.TypeOf(owner) is not { } held
            || Bracket(model, string.Empty, "SuspendLayout") is not int begins || Bracket(model, string.Empty, "ResumeLayout") is not int ends
            || !Takes(held, collection, kind))
        {
            return null;
        }
        string name = FormKinds.NameFor(type, [.. model.Fields.Select(f => f.Name), .. model.Components]);
        DesignBounds? size = laid?.GetValueOrDefault(name);
        bool page = kind.Element is null;
        List<string> items = page ? [.. model.ControlsOf(owner)]
            : [.. RangeOf(model, owner, collection) is int at && model.Statements[at].Arguments is [{ Kind: DesignerValueKinds.Array, Arguments: { } named }]
                ? named.Where(v => v.Kind == DesignerValueKinds.Name).Select(v => v.Name!) : []];
        List<(string Key, DesignerStatement Statement)> section =
        [
            ("Name", Assigned(name, "Name", Literal(name))),
            .. kind.Texted ? [("Text", Assigned(name, "Text", Literal(name)))] : Array.Empty<(string, DesignerStatement)>(),
            .. kind.Sized ? [("Size", Assigned(name, "Size", FormModel.Pair(spell("System.Drawing.Size"), size?.Width ?? 0, size?.Height ?? 0)))] : Array.Empty<(string, DesignerStatement)>(),
            .. page ? [("Location", Assigned(name, "Location", FormModel.Pair(spell("System.Drawing.Point"), size?.X ?? 0, size?.Y ?? 0))), ("TabIndex", Assigned(name, "TabIndex", FormModel.Number(items.Count))),
                ("UseVisualStyleBackColor", Assigned(name, "UseVisualStyleBackColor", Truth(true)))] : Array.Empty<(string, DesignerStatement)>(),
        ];
        List<DesignerStatement> made =
        [
            new(DesignerAct.Create, name, null, 0) { Value = new DesignerValue(DesignerValueKinds.New) { Type = spell(type), Arguments = [] } },
            .. Sectioned(section, name),
        ];
        FormModel set = new(made, [new DesignerField(name, spell(type))], model.Code.Qualified);
        FormCode code = Knowing(model, set);
        // A strip lays its items out as its layout resumes; a context menu, only as it drops down.
        IEnumerable<DesignerChange> brackets = held.EndsWith("Strip", StringComparison.Ordinal) || page
            ? Holding(model, owner, items.Count == 0, sizing: !page && !held.EndsWith("ContextMenuStrip", StringComparison.Ordinal), begins, ends) : [];
        DesignerChange holding = kind.Element is { } element ? Ranged(model, code, owner, collection, spell(element), [.. items, name]) : AddedAfter(model, code, owner, "Controls.Add", name);
        return new FormEdited(Made(model, set, code, name, begins, ends, brackets, holding), name)
        {
            Measures = kind.Sized ? [name] : [],
        };
    }

    /// <summary>Whether the model makes an item of a type itself (<see cref="AddItem"/>); one it does not is made as its
    /// collection's editor makes one (<see cref="AddItemMade"/>).</summary>
    public static bool MakesItem(string type) => ItemOf(type) is not null;

    /// <summary>An item of a type the model knows only as its collection's editor makes one, added last to a component's
    /// collection as its template (<see cref="TemplateText"/>, a blank form holding a new one of the owner's type with one such
    /// item) makes it: the item and what it makes with it renamed where the form has their names, its Text saying its new name
    /// where it said its old one, sized and placed as the drawing lays it out (<paramref name="laid"/>) and its tray place kept
    /// where it has one; the owner's collection given it last in the template's way (an AddRange written again, else an Add
    /// after the others), its layout bracketed as the template brackets its owner's. Null where the template adds none, the
    /// owner is no component of the form, and on a localizable form.</summary>
    public static FormEdited? AddItemMade(FormModel model, string owner, string collection, string type, FormModel template, IReadOnlyList<DesignResourceChange> kept,
        Func<string, string> spell, IReadOnlyDictionary<string, DesignBounds>? laid = null)
    {
        if (Localized(model) || owner.Length == 0 || owner.Contains('.') || !model.Components.Contains(owner)
            || Bracket(model, string.Empty, "SuspendLayout") is not int begins || Bracket(model, string.Empty, "ResumeLayout") is not int ends
            || template.Components.LastOrDefault(c => c.Length > 0 && template.TypeOf(c) == type) is not { } top
            || Enumerable.Range(0, template.Statements.Count).FirstOrDefault(i => template.Statements[i].Act == DesignerAct.Call && template.MemberOf(i) is var member
                && (member == $"{collection}.Add" || member == $"{collection}.AddRange") && (template.Statements[i].Arguments ?? []).Any(a => FormModel.Names(a, top)), -1)
                is not (>= 0 and var adding))
        {
            return null;
        }
        string held = template.Owner(adding);
        IReadOnlyList<string> within = template.Within(top);
        HashSet<string> taken = [.. model.Fields.Select(f => f.Name), .. model.Components];
        Dictionary<string, string> names = new(StringComparer.Ordinal) { [held] = owner };
        foreach (string component in within.Where(c => !c.Contains('.')))
        {
            string name = component == top ? FormKinds.NameFor(type, taken) : taken.Contains(component) && template.TypeOf(component) is { } made ? FormKinds.NameFor(made, taken) : component;
            names[component] = name;
            taken.Add(name);
        }
        string named = names[top];
        List<DesignerStatement> statements = [];
        for (int i = 0; i < template.Statements.Count; i++)
        {
            DesignerStatement statement = template.Statements[i];
            if (i == adding || !within.Contains(template.Owner(i)))
            {
                continue;
            }
            string at = Renamed(template.Owner(i), names);
            DesignerStatement renamed = Taken(template, i, names, spell);
            if (statement.Act == DesignerAct.Assign && renamed.Value is { Type: { } pair } && template.MemberOf(i) is "Location" or "Size" && laid?.GetValueOrDefault(at) is { Width: > 0 } bounds)
            {
                renamed = renamed with { Value = template.MemberOf(i) == "Location" ? FormModel.Pair(pair, bounds.X, bounds.Y) : FormModel.Pair(pair, bounds.Width, bounds.Height) };
            }
            statements.Add(renamed);
        }
        FormModel set = new(statements, [.. template.Fields.Where(f => names.ContainsKey(f.Name) && f.Name != held).Select(f => f with { Name = names[f.Name], Type = spell(f.Type) })],
            model.Code.Qualified);
        FormCode code = Knowing(model, set);
        DesignerChange holding = template.Statements[adding].Arguments is [{ Kind: DesignerValueKinds.Array, Type: { } element }]
            ? Ranged(model, code, owner, collection, spell(element), [.. RangeOf(model, owner, collection) is int ranged
                && model.Statements[ranged].Arguments is [{ Kind: DesignerValueKinds.Array, Arguments: { } items }] ? items.Where(v => v.Kind == DesignerValueKinds.Name).Select(v => v.Name!) : [], named])
            : AddedAfter(model, code, owner, $"{collection}.Add", named);
        // A holder whose layout its new item changes suspends and resumes it as the template's does, performing it where it does.
        bool brackets = Enumerable.Range(0, template.Statements.Count).Any(i => template.Owner(i) == held && template.Bracketing(i) && template.MemberOf(i) == "SuspendLayout");
        bool performs = Enumerable.Range(0, template.Statements.Count).Any(i => template.Owner(i) == held && template.Bracketing(i) && template.MemberOf(i) == "PerformLayout");
        IEnumerable<DesignerChange> bracketing = brackets ? Holding(model, owner, Bracket(model, owner, "SuspendLayout") is null, performs, begins, ends) : [];
        string tray = TrayOf(named);
        bool trayed = kept.Any(r => r.Name == TrayOf(top));
        List<DesignResourceChange> resources = [.. kept.Where(r => r.Name != TrayOf(top)).Select(r => Renamed(r, names))];
        if (trayed && laid?.GetValueOrDefault(tray) is { } stands)
        {
            resources.Add(TrayPlace(named, stands));
        }
        bool sized = statements.Any(s => s.Act == DesignerAct.Assign && s.Target == named && s.Member is "Size" or "Location");
        return new FormEdited(Made(model, set, code, named, begins, ends, bracketing, holding), named)
        {
            Measures = [.. sized ? [named] : Array.Empty<string>(), .. trayed ? [tray] : Array.Empty<string>()],
            Resources = resources,
        };
    }

    /// <summary>An item added last of a component's collection one at a time (<paramref name="adding"/>, its Add): after the
    /// last line adding one, else at the collection's place by name in the component's section.</summary>
    private static DesignerChange AddedAfter(FormModel model, FormCode code, string owner, string adding, string item)
    {
        string text = code.Statement(Called(owner, adding, new DesignerValue(DesignerValueKinds.Name) { Name = item }))!;
        int last = Enumerable.Range(0, model.Statements.Count).LastOrDefault(i => model.Statements[i].Act == DesignerAct.Call && model.Owner(i) == owner && model.MemberOf(i) == adding, -1);
        return last >= 0 ? new DesignerChange(DesignerChangeKinds.Insert, last) { Text = text } : Placed(model, owner, adding.Split('.')[0], text, hook: false);
    }

    /// <summary>Whether a component's collection takes items of a kind: a strip's or a menu item's items strip items, a grid's
    /// or a list view's columns its own kind of column, a tab control's pages tab pages.</summary>
    private static bool Takes(string owner, string collection, ItemKind kind) => (collection, kind.Element) switch
    {
        ("Items" or "DropDownItems", Forms + "ToolStripItem") => true,
        ("Columns", Forms + "DataGridViewColumn") => owner.EndsWith("DataGridView", StringComparison.Ordinal),
        ("Columns", Forms + "ColumnHeader") => owner.EndsWith("ListView", StringComparison.Ordinal),
        ("TabPages", null) => owner.EndsWith("TabControl", StringComparison.Ordinal),
        _ => false,
    };

    /// <summary>Where a component's collection is given its items at once (its AddRange); null where the code gives none.</summary>
    private static int? RangeOf(FormModel model, string owner, string collection)
    {
        for (int i = 0; i < model.Statements.Count; i++)
        {
            if (model.Statements[i].Act == DesignerAct.Call && model.Owner(i) == owner && model.MemberOf(i) == $"{collection}.AddRange")
            {
                return i;
            }
        }
        return null;
    }

    /// <summary>A collection's AddRange of its items in order: written again where the code adds them, else made at its place
    /// by name in its owner's section.</summary>
    private static DesignerChange Ranged(FormModel model, FormCode code, string owner, string collection, string element, IReadOnlyList<string> items)
    {
        DesignerStatement adding = Called(owner, $"{collection}.AddRange",
            new DesignerValue(DesignerValueKinds.Array) { Type = element, Arguments = [.. items.Select(i => new DesignerValue(DesignerValueKinds.Name) { Name = i })] });
        string text = code.Statement(adding)!;
        return RangeOf(model, owner, collection) is int at ? new DesignerChange(DesignerChangeKinds.Replace, at) { Text = text } : Placed(model, owner, collection, text, hook: false);
    }

    /// <summary>An item moved by <paramref name="by"/> places in its list (up where negative), no further than its ends: the
    /// AddRange naming it written again in the new order, or a tab page's line among its tab control's moved; the fields
    /// Windows Forms then meets in another order declared again where it meets them. None where it stays; null for a
    /// component of no list the model knows.</summary>
    public static IReadOnlyList<DesignerChange>? OrderItem(FormModel model, string item, int by)
    {
        if (Localized(model))
        {
            return null;
        }
        for (int i = 0; i < model.Statements.Count; i++)
        {
            if (model.Statements[i] is { Act: DesignerAct.Call, Arguments: [{ Kind: DesignerValueKinds.Array, Arguments: { } named } array] } call
                && model.MemberOf(i).EndsWith(".AddRange", StringComparison.Ordinal) && named.Select(v => v.Name).ToList().IndexOf(item) is int from and >= 0)
            {
                List<DesignerValue> order = [.. named];
                int to = Math.Clamp(from + by, 0, order.Count - 1);
                if (to == from)
                {
                    return [];
                }
                DesignerValue moved = order[from];
                order.RemoveAt(from);
                order.Insert(to, moved);
                DesignerStatement now = call with { Arguments = [array with { Arguments = order }] };
                List<DesignerStatement> statements = [.. model.Statements];
                statements[i] = now;
                return [new DesignerChange(DesignerChangeKinds.Replace, i) { Text = model.Code.Statement(now) }, .. Remet(model, statements)];
            }
        }
        if (model.ParentOf(item) is not { } owner || model.TypeOf(owner)?.EndsWith("TabControl", StringComparison.Ordinal) != true)
        {
            return null;
        }
        List<int> adds = [.. Enumerable.Range(0, model.Statements.Count).Where(i => model.Statements[i].Act == DesignerAct.Call && model.Owner(i) == owner && model.MemberOf(i) == "Controls.Add")];
        int at = adds.FindIndex(i => model.Statements[i].Arguments is [{ Name: var added }] && added == item);
        int place = Math.Clamp(at + by, 0, adds.Count - 1);
        if (at < 0 || place == at)
        {
            return at < 0 ? null : [];
        }
        List<DesignerStatement> reordered = [.. model.Statements];
        DesignerStatement line = reordered[adds[at]];
        reordered.RemoveAt(adds[at]);
        reordered.Insert(adds[place], line);
        return
        [
            new DesignerChange(DesignerChangeKinds.Remove, adds[at]),
            new DesignerChange(DesignerChangeKinds.Insert, adds[place]) { Text = model.Code.Statement(line), Before = place < at },
            .. Remet(model, reordered),
        ];
    }

    /// <summary>What an edit's layout moved or sized otherwise of the components the code already holds (a strip grown taller
    /// for a taller item, its other items with it, a docked control making room for a strip), by their bounds as Windows Forms
    /// laid them out before it and after it: their Location and Size written again where their code sets them, but where the
    /// edit's own changes (<paramref name="made"/>) write those lines already.</summary>
    public static IReadOnlyList<DesignerChange> Relaid(FormModel model, IReadOnlyDictionary<string, DesignBounds> before, IReadOnlyDictionary<string, DesignBounds> after,
        IReadOnlyList<DesignerChange> made)
    {
        HashSet<int> written = [.. made.Where(c => c.Kind is DesignerChangeKinds.Replace or DesignerChangeKinds.Remove).Select(c => c.At)];
        List<DesignerChange> changes = [];
        foreach (string component in model.Components.Where(c => c.Length > 0))
        {
            if (!before.TryGetValue(component, out DesignBounds? was) || !after.TryGetValue(component, out DesignBounds? now) || was == now)
            {
                continue;
            }
            if ((was.X, was.Y) != (now.X, now.Y) && model.ValueOf(component, "Location") is { Type: { } point })
            {
                changes.AddRange(Given(model, component, "Location", FormModel.Pair(point, now.X, now.Y)));
            }
            if ((was.Width, was.Height) != (now.Width, now.Height) && model.ValueOf(component, "Size") is { Type: { } size })
            {
                changes.AddRange(Given(model, component, "Size", FormModel.Pair(size, now.Width, now.Height)));
            }
        }
        return [.. changes.Where(c => c.Kind != DesignerChangeKinds.Replace || !written.Contains(c.At))];
    }

    /// <summary>The fields Windows Forms meets in another order once the code says <paramref name="now"/>, declared again where
    /// it meets them: those off the longest run already in that order taken out, each run of them declared after the field met
    /// just before it, else before the one met just after it.</summary>
    public static IEnumerable<DesignerChange> Remet(FormModel model, IReadOnlyList<DesignerStatement> now)
    {
        List<string> declared = [.. model.Fields.Select(f => f.Name)];
        List<string> met = [.. new FormModel(now, model.Fields, model.Code.Qualified).MetOrder().Where(declared.Contains)];
        int[] places = [.. met.Select(m => declared.IndexOf(m))];
        HashSet<int> kept = Sorted.LongestRising(places);
        for (int i = 0; i < met.Count; i++)
        {
            if (!kept.Contains(i))
            {
                yield return new DesignerChange(DesignerChangeKinds.Undeclare, places[i]);
            }
        }
        for (int i = 0; i < met.Count; i++)
        {
            if (kept.Contains(i))
            {
                continue;
            }
            int after = Enumerable.Range(0, i).LastOrDefault(kept.Contains, -1);
            int next = Enumerable.Range(i + 1, met.Count - i - 1).FirstOrDefault(kept.Contains, -1);
            string text = FormCode.Field(model.Fields[places[i]]);
            yield return after >= 0 ? new DesignerChange(DesignerChangeKinds.Declare, places[after]) { Text = text }
                : new DesignerChange(DesignerChangeKinds.Declare, places[next]) { Text = text, Before = true };
        }
    }
}
