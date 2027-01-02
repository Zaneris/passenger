using System.Globalization;
using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>A design's edits made on its model as the classic designer makes them, each as the code it changes, placed by the
/// model's statements (<see cref="DesignerChange"/>): a property given its value where the code sets it, else in its
/// component's section at its place by name (a section begun under its comment where the component has none), its events
/// after its properties; a control taken out with every statement naming it and what it holds; one brought to the front or
/// sent to the back as its holder's Controls add it. What Windows Forms' own layout decides (a docked control's place, an
/// auto-sized one's size) the drawing lays out for it; a localizable form is edited as the plain form it stands for. Null
/// where the model makes no such edit, which is then refused.</summary>
public static partial class FormEdits
{
    /// <summary>Controls moved by a distance in their holders; a docked one, and one a layout panel places, left where its
    /// holder's layout puts it, as Windows Forms leaves them (<see cref="Rearranged"/> moves one alone within its panel). Null
    /// on a localizable form.</summary>
    public static IReadOnlyList<DesignerChange>? Move(FormModel model, IReadOnlyList<string> moved, int dx, int dy)
    {
        List<DesignerChange> changes = [];
        foreach (string component in moved.Where(c => !Docked(model, c) && !Arranged(model, c)))
        {
            if (component.Length == 0 || Localized(model) || model.ValueOf(component, "Location") is not { } location || PlaceOf(model, component) is not { } at)
            {
                return null;
            }
            changes.AddRange(Given(model, component, "Location", FormModel.Pair(location.Type!, at.First + dx, at.Second + dy)));
        }
        return changes;
    }

    /// <summary>A control given its place in its holder's Tab order; no change where its code gives it that.</summary>
    public static IReadOnlyList<DesignerChange> TabPlaced(FormModel model, string component, int place) =>
        FormModel.WholeOf(model.ValueOf(component, "TabIndex")) == place ? [] : Given(model, component, "TabIndex", FormModel.Number(place));

    /// <summary>Where a control's code stands it: its Location, and what sets a part of its place after that (its Left, its
    /// Top), which has its way; null where the code says it otherwise than in whole numbers.</summary>
    private static (int First, int Second)? PlaceOf(FormModel model, string component)
    {
        (int First, int Second)? place = null;
        for (int i = 0; i < model.Statements.Count; i++)
        {
            if (model.Statements[i].Act != DesignerAct.Assign || model.Owner(i) != component)
            {
                continue;
            }
            DesignerValue? value = model.Statements[i].Value;
            switch (model.MemberOf(i))
            {
                case "Location":
                    place = FormModel.PairOf(value);
                    break;
                case "Left":
                    place = FormModel.WholeOf(value) is int left ? (left, place?.Second ?? 0) : null;
                    break;
                case "Top":
                    place = FormModel.WholeOf(value) is int top ? (place?.First ?? 0, top) : null;
                    break;
            }
        }
        return place;
    }

    /// <summary>The last statement setting a part of a control's place or size after a whole one (its Left after its
    /// Location), which would have its way over the whole one written again; -1 for none.</summary>
    private static int Overruling(FormModel model, string component, string property)
    {
        string[] parts = property switch { "Location" => ["Left", "Top", "Bounds"], "Size" => ["Width", "Height", "Bounds"], _ => [] };
        return parts.Length == 0 ? -1 : Enumerable.Range(0, model.Statements.Count).LastOrDefault(i => model.Statements[i].Act == DesignerAct.Assign && model.Owner(i) == component
            && parts.Contains(model.MemberOf(i)), -1);
    }

    /// <summary>A control given a place in its holder's client area and a size, or the root a size (its client area's,
    /// where its code sizes that). Where the form docks, anchors or lays out a control, the drawing lays the request out and
    /// what it made of each is written (<see cref="Relaid"/>); a control its dock or its own size places or sizes takes only
    /// that (<paramref name="measured"/>, the layout's second pass), one a layout panel places its size alone. Null on a
    /// localizable form.</summary>
    public static FormEdited? Resize(FormModel model, string component, int x, int y, int width, int height, bool measured)
    {
        bool follows = model.Components.Any(c => c.Length > 0 && (Docked(model, c) || model.SetAt(c, "Anchor") is not null || model.TypeOf(c) is { } type && LaysOut(type)));
        if (component.Length == 0)
        {
            string? sized = model.SetAt(string.Empty, "ClientSize") is not null ? "ClientSize" : model.SetAt(string.Empty, "Size") is not null ? "Size" : null;
            return sized is null || Localized(model) ? null
                : new FormEdited(Given(model, string.Empty, sized, FormModel.Pair(model.ValueOf(string.Empty, sized)!.Type!, width, height)), string.Empty) { LaysOut = follows };
        }
        bool docked = Docked(model, component);
        bool arranged = Arranged(model, component);
        bool own = Sized(model, component);
        if (Localized(model) || model.ValueOf(component, "Location") is not { Type: { } point })
        {
            return null;
        }
        if (measured && (docked || own))
        {
            return new FormEdited([], component);
        }
        string size = model.ValueOf(component, "Size")?.Type ?? (point.EndsWith("Point", StringComparison.Ordinal) ? point[..^"Point".Length] + "Size" : "Size");
        return new FormEdited([.. docked || arranged ? [] : Given(model, component, "Location", FormModel.Pair(point, x, y)), .. Given(model, component, "Size", FormModel.Pair(size, width, height))],
            component)
        {
            LaysOut = follows || docked || own || arranged,
        };
    }

    /// <summary>The step of Windows Forms' design grid, which one put beside another goes on by.</summary>
    private const int Grid = 8;

    /// <summary>Where a control given no point goes in its holder, as Windows Forms' designer has it: a step from the control
    /// chosen there (<paramref name="beside"/>), at the corner where none is or it would have no room, and on by a step from
    /// every control standing just there, so that each of several added in turn is seen; the corner of a layout panel, which
    /// places its own.</summary>
    public static (int X, int Y) Standing(FormModel model, string holder, string? beside, (int Width, int Height) room, (int Width, int Height) size)
    {
        if (model.TypeOf(holder) is { } type && LaysOut(type))
        {
            return (0, 0);
        }
        HashSet<(int, int)> taken = [.. model.ControlsOf(holder).Select(c => FormModel.PairOf(model.ValueOf(c, "Location"))).OfType<(int, int)>()];
        (int x, int y) = beside is { Length: > 0 } && FormModel.PairOf(model.ValueOf(beside, "Location")) is (int left, int above) ? (left + Grid, above + Grid) : (0, 0);
        if (x + size.Width >= room.Width || y + size.Height >= room.Height)
        {
            (x, y) = (0, 0);
        }
        while (taken.Contains((x, y)))
        {
            (x, y) = (x + Grid, y + Grid);
            if (x + Grid > room.Width || y + Grid > room.Height)
            {
                return (0, 0);
            }
        }
        return (x, y);
    }

    /// <summary>A Toolbox kind's new component added as the classic designer adds one: a control to a holder at a place in its
    /// client area (<see cref="Inserted"/>), named after its type, its tab index after its holder's others', what its kind
    /// sets, a tab control with its pages, a split container filling a holder where nothing stands undocked, a strip docked,
    /// a menu the form's main one where it has none; a tray component in the form's container (<see cref="Trayed"/>); the
    /// bounds and tray places it measures, all in another default font than today's (<paramref name="isSegoe"/>), given by <paramref name="laid"/> once laid out. Null where the model makes none.</summary>
    public static FormEdited? Add(FormModel model, FormKind kind, string holder, int x, int y, Func<string, string> spell, IReadOnlyDictionary<string, DesignBounds>? laid = null,
        (IReadOnlyList<int> Columns, IReadOnlyList<int> Rows)? cells = null, bool isSegoe = true)
    {
        List<string> taken = [.. model.Taken];
        string name = model.Called ?? model.NameFor(kind.Type, taken);
        List<string> pages = [];
        for (int i = 0; i < kind.Pages; i++)
        {
            pages.Add(model.NameFor(FormKinds.TabPage, [.. taken, name, .. pages]));
        }
        bool fills = kind.Fills && model.ControlsOf(holder).All(c => Docked(model, c));
        bool flows = model.TypeOf(holder) is { } layout && LaysOut(layout);
        bool placed = fills || kind.Docks || flows;
        // In another font than its kinds' sizes are of, a control's size is what the drawing makes of it there.
        bool measured = kind.Measured || !kind.Tray && !(isSegoe && DefaultFont(model, holder));
        string tray = TrayOf(name);
        List<string> measures =
        [
            .. measured || placed ? [name] : Array.Empty<string>(), .. fills ? [$"{name}.Panel1"] : Array.Empty<string>(), .. pages,
            .. kind.Trayed ? [tray] : Array.Empty<string>(),
        ];
        DesignBounds at = laid?.GetValueOrDefault(name) is { Width: > 0 } bounds && (measured || placed)
            ? new DesignBounds(placed ? bounds.X : x, placed ? bounds.Y : y, bounds.Width, bounds.Height) : new DesignBounds(x, y, kind.Width, kind.Height);
        // A kind of no size of its own stands at the size it makes for itself until the drawing measures it.
        bool sized = !kind.Unsized && (at.Width > 0 || laid is not null);
        List<(string Key, DesignerStatement Statement)> section =
        [
            .. kind.Texted ? [(kind.TextIs, Assigned(name, kind.TextIs, Literal(name)))] : Array.Empty<(string, DesignerStatement)>(),
            .. kind.Set.Select(p => (p.Property, Assigned(name, p.Property, Spelled(p.Value, spell)))),
            .. kind.Calls.Select(c => (c.Method.Split('.')[0], new DesignerStatement(DesignerAct.Call, name, c.Method, 0) { Arguments = [Spelled(c.Argument, spell)] })),
            .. pages.Select(p => ("Controls", Called(name, "Controls.Add", new DesignerValue(DesignerValueKinds.Name) { Name = p }))),
            .. fills ? [("Dock", Assigned(name, "Dock", Spelled(new DesignerValue(DesignerValueKinds.Name) { Name = "System.Windows.Forms.DockStyle.Fill" }, spell)))] : Array.Empty<(string, DesignerStatement)>(),
            .. fills && laid?.GetValueOrDefault($"{name}.Panel1") is { Width: > 0 } first ? [("SplitterDistance", Assigned(name, "SplitterDistance", FormModel.Number(first.Width)))] : Array.Empty<(string, DesignerStatement)>(),
        ];
        if (kind.Tray)
        {
            // A tray component's own Name is a control's alone: a context menu's, sized as it lays out.
            section.AddRange(kind.Measured ? [("Name", Assigned(name, "Name", Literal(name))), ("Size", Assigned(name, "Size", FormModel.Pair(spell("System.Drawing.Size"), at.Width, at.Height)))] : []);
        }
        else
        {
            int tab = model.ControlsOf(holder).Select(c => FormModel.WholeOf(model.ValueOf(c, "TabIndex")) ?? 0).DefaultIfEmpty(-1).Max() + 1;
            section.AddRange([.. Placing(name, at, spell, sized), ("Name", Assigned(name, "Name", Literal(name))), ("TabIndex", Assigned(name, "TabIndex", FormModel.Number(tab)))]);
        }
        DesignerValue making = new(DesignerValueKinds.New)
        {
            Type = spell(kind.Type), Arguments = kind.Contained ? [new DesignerValue(DesignerValueKinds.Name) { Name = FormModel.Container }] : [],
        };
        List<DesignerStatement> made =
        [
            new(DesignerAct.Create, name, null, 0) { Value = making },
            .. pages.Select(p => new DesignerStatement(DesignerAct.Create, p, null, 0) { Value = new DesignerValue(DesignerValueKinds.New) { Type = spell(FormKinds.TabPage), Arguments = [] } }),
            .. kind.Initialized ? [Initialized(name, "BeginInit")] : Array.Empty<DesignerStatement>(),
            .. kind.Suspends ? [Called(name, "SuspendLayout")] : Array.Empty<DesignerStatement>(),
            .. Sectioned(section, name),
            .. pages.SelectMany((p, i) => Sectioned(Page(p, i, laid?.GetValueOrDefault(p), spell), p)),
            .. kind.Initialized ? [Initialized(name, "EndInit")] : Array.Empty<DesignerStatement>(),
            .. kind.Suspends ? [Called(name, "ResumeLayout", Truth(false))] : Array.Empty<DesignerStatement>(),
        ];
        FormModel set = model.With(made, [model.Declared(name, spell(kind.Type)), .. pages.Select(p => model.Declared(p, spell(FormKinds.TabPage)))]);
        IReadOnlyList<DesignerChange>? changes = kind.Tray ? Trayed(model, set, name, kind.Contained) : Inserted(model, set, name, holder, kind.Sizing, CellOf(model, holder, x, y, cells));
        if (changes is null)
        {
            return null;
        }
        if (kind.Main && holder.Length == 0 && model.SetAt(string.Empty, "MainMenuStrip") is null)
        {
            DesignerStatement main = Assigned(string.Empty, "MainMenuStrip", new DesignerValue(DesignerValueKinds.Name) { Name = name });
            changes = [.. changes, Placed(model, string.Empty, "MainMenuStrip", Knowing(model, set).Statement(main)!, hook: false)];
        }
        // Whatever the component tray shows keeps its place there, as the drawing places it.
        IReadOnlyList<DesignResourceChange> resources = laid?.GetValueOrDefault(tray) is { } place ? [TrayPlace(name, place)] : [];
        return new FormEdited(changes, name) { Measures = measures, Resources = resources };
    }

    /// <summary>The name a component's place in the component tray is kept by in the form's .resx.</summary>
    public static string TrayOf(string component) => $"{component}.TrayLocation";

    /// <summary>A component's place in the component tray as Windows Forms' resource writer keeps it in the form's .resx.</summary>
    private static DesignResourceChange TrayPlace(string component, DesignBounds place) => new("metadata", TrayOf(component),
        $"<metadata name=\"{TrayOf(component)}\" type=\"System.Drawing.Point, System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a\">\n"
        + $"    <value>{place.X.ToString(CultureInfo.InvariantCulture)}, {place.Y.ToString(CultureInfo.InvariantCulture)}</value>\n  </metadata>");

    /// <summary>The tray places an edit's layout moved of the components the tray already shows, by the places Windows Forms
    /// gave them before it and after it, kept again where the edit's own resources (<paramref name="made"/>) keep none.</summary>
    public static IReadOnlyList<DesignResourceChange> Retrayed(IReadOnlyDictionary<string, DesignBounds> before, IReadOnlyDictionary<string, DesignBounds> after,
        IReadOnlyList<DesignResourceChange> made) =>
        [.. after.Where(a => a.Key.EndsWith(TrayOf(string.Empty), StringComparison.Ordinal) && before.TryGetValue(a.Key, out DesignBounds? was) && was != a.Value
                && !made.Any(r => r.Name == a.Key))
            .Select(a => TrayPlace(a.Key[..^TrayOf(string.Empty).Length], a.Value))];

    /// <summary>Tray components made as the classic designer makes them (<see cref="Made"/>), in no holder: the form's container
    /// made first where the code makes none and the kind is made in it, its field declared where the class has none. Null for
    /// a localizable form.</summary>
    private static IReadOnlyList<DesignerChange>? Trayed(FormModel model, FormModel set, string top, bool contained)
    {
        if (Localized(model) || Bracket(model, string.Empty, "SuspendLayout") is not int begins || Bracket(model, string.Empty, "ResumeLayout") is not int ends)
        {
            return null;
        }
        FormCode code = Knowing(model, set);
        return [.. contained ? Containing(model) : [], .. Made(model, set, code, top, begins, ends, [], null)];
    }

    /// <summary>The form's container of components made first, where the code makes none, and its field declared first, where
    /// the class has none.</summary>
    private static IEnumerable<DesignerChange> Containing(FormModel model)
    {
        if (!model.Taken.Contains(FormModel.Container))
        {
            yield return new DesignerChange(DesignerChangeKinds.Declare, -1) { Text = model.Code.Declaration(new DesignerField(FormModel.Container, "System.ComponentModel.IContainer")) };
        }
        if (model.Statements.Any(s => s.Act == DesignerAct.Create && s.Target == FormModel.Container))
        {
            yield break;
        }
        DesignerStatement making = new(DesignerAct.Create, FormModel.Container, null, 0) { Value = new DesignerValue(DesignerValueKinds.New) { Type = "System.ComponentModel.Container", Arguments = [] } };
        yield return new DesignerChange(DesignerChangeKinds.Insert, -1) { Text = model.Code.Statement(making) };
    }

    /// <summary>A section's statements in the order the designer writes them, by their properties' names, under its comment.</summary>
    private static IEnumerable<DesignerStatement> Sectioned(IEnumerable<(string Key, DesignerStatement Statement)> section, string component) =>
        section.OrderBy(s => s.Key, Comparer<string>.Create(FormModel.Compare)).Select(s => s.Statement with { Section = component });

    /// <summary>A control's Location and Size statements, a size where it writes one.</summary>
    private static IEnumerable<(string Key, DesignerStatement Statement)> Placing(string component, DesignBounds at, Func<string, string> spell, bool sized) =>
        [("Location", Assigned(component, "Location", FormModel.Pair(spell("System.Drawing.Point"), at.X, at.Y))),
            .. sized ? [("Size", Assigned(component, "Size", FormModel.Pair(spell("System.Drawing.Size"), at.Width, at.Height)))] : Array.Empty<(string, DesignerStatement)>()];

    /// <summary>A tab control's page as its designer adds one: its place and size the tab control's layout's (a stand-in
    /// until laid out), padded by 3, its name its text, in the system's colour, its tab index its place among the pages.</summary>
    private static IEnumerable<(string Key, DesignerStatement Statement)> Page(string page, int place, DesignBounds? laid, Func<string, string> spell) =>
    [
        .. Placing(page, laid ?? new DesignBounds(4, 24, 192, 72), spell, sized: true),
        ("Name", Assigned(page, "Name", Literal(page))),
        ("Padding", Assigned(page, "Padding", new DesignerValue(DesignerValueKinds.New) { Type = spell("System.Windows.Forms.Padding"), Arguments = [FormModel.Number(3)] })),
        ("TabIndex", Assigned(page, "TabIndex", FormModel.Number(place))),
        ("Text", Assigned(page, "Text", Literal(page))),
        ("UseVisualStyleBackColor", Assigned(page, "UseVisualStyleBackColor", Truth(true))),
    ];

    private static DesignerValue Literal(string text) => new(DesignerValueKinds.Literal) { Type = "string", Text = text };

    /// <summary>Whether a control is docked: its code docks it, or its kind docks by default (a strip).</summary>
    private static bool Docked(FormModel model, string control) =>
        model.ValueOf(control, "Dock") is { Kind: DesignerValueKinds.Name, Name: { } dock } ? !dock.EndsWith(".None", StringComparison.Ordinal) : FormKinds.DocksItself(model.TypeOf(control));

    /// <summary>Components put into a holder (the form, a panel, a tab page) as the classic designer adds them, from their own
    /// code (<paramref name="set"/>, its control <paramref name="top"/> holding the rest): made, bracketed, sectioned and
    /// declared after the others (fields where Windows Forms first meets them), the top first of its holder's Controls, a
    /// holder's first control suspending and resuming its layout. Null for a holder that
    /// holds controls in its parts alone, and a localizable form.</summary>
    private static IReadOnlyList<DesignerChange>? Inserted(FormModel model, FormModel set, string top, string holder, bool sizing, (int Column, int Row)? cell = null)
    {
        int? rootBegins = Bracket(model, string.Empty, "SuspendLayout");
        int? rootEnds = Bracket(model, string.Empty, "ResumeLayout");
        if (Localized(model) || rootBegins is not int begins || rootEnds is not int ends
            || holder.Contains('.') && !model.Components.Contains(holder[..holder.LastIndexOf('.')])
            || holder.Length > 0 && !holder.Contains('.') && (model.TypeOf(holder) is not { } held || !Holds(held)))
        {
            return null;
        }
        FormCode code = Knowing(model, set);
        DesignerChange adding = model.TypeOf(holder) is { } type && LaysOut(type) ? AddedLast(model, code, holder, top, cell) : AddedFirst(model, code, holder, top);
        return Made(model, set, code, top, begins, ends, Holding(model, holder, model.ControlsOf(holder).Count == 0, sizing, begins, ends), adding);
    }

    /// <summary>A control added last of a layout panel's, which lays its controls out in that order: in a table, at its cell.</summary>
    private static DesignerChange AddedLast(FormModel model, FormCode code, string holder, string control, (int Column, int Row)? cell)
    {
        DesignerStatement adding = new(DesignerAct.Call, holder, "Controls.Add", 0)
        {
            Arguments = [new DesignerValue(DesignerValueKinds.Name) { Name = control }, .. cell is (int column, int row) ? [FormModel.Number(column), FormModel.Number(row)] : Array.Empty<DesignerValue>()],
        };
        int last = Enumerable.Range(0, model.Statements.Count)
            .LastOrDefault(i => model.Statements[i].Act == DesignerAct.Call && model.Owner(i) == holder && model.MemberOf(i) is "Controls.Add" or "Controls.AddRange", -1);
        return last >= 0 ? new DesignerChange(DesignerChangeKinds.Insert, last) { Text = code.Statement(adding) }
            : Placed(model, holder, "Controls", code.Statement(adding)!, hook: false);
    }

    /// <summary>The cell of a table layout a control dropped at a point of it goes in: the one under the point, by the columns
    /// and rows the drawing laid out (<paramref name="cells"/>), where no control holds it, else the first one free, row by row,
    /// else the first of a row past the table's, which its layout adds; none for a holder of no cells.</summary>
    private static (int Column, int Row)? CellOf(FormModel model, string holder, int x, int y, (IReadOnlyList<int> Columns, IReadOnlyList<int> Rows)? cells)
    {
        if (model.TypeOf(holder) is not { } type || !type.EndsWith("TableLayoutPanel", StringComparison.Ordinal))
        {
            return null;
        }
        int columns = Math.Max(1, FormModel.WholeOf(model.ValueOf(holder, "ColumnCount")) ?? 0);
        int rows = FormModel.WholeOf(model.ValueOf(holder, "RowCount")) ?? 0;
        HashSet<(int, int)> taken = [.. Enumerable.Range(0, model.Statements.Count)
            .Where(i => model.Statements[i].Act == DesignerAct.Call && model.Owner(i) == holder && model.MemberOf(i) == "Controls.Add")
            .Select(i => model.Statements[i].Arguments is [_, var column, var row] && FormModel.WholeOf(column) is int c && FormModel.WholeOf(row) is int r ? (c, r) : (-1, -1))];
        if (cells is var (widths, heights) && Under(widths, x) is int under && Under(heights, y) is int beneath && !taken.Contains((under, beneath)))
        {
            return (under, beneath);
        }
        int free = Enumerable.Range(0, columns * Math.Max(rows, 0)).FirstOrDefault(i => !taken.Contains((i % columns, i / columns)), -1);
        return free >= 0 ? (free % columns, free / columns) : (0, Math.Max(rows, taken.Select(t => t.Item2 + 1).DefaultIfEmpty(0).Max()));
    }

    /// <summary>A table's columns' widths and rows' heights in its room (<paramref name="width"/>, <paramref name="height"/>), as
    /// its styles share it out: an absolute one its own size, a percent one its share of what the absolute ones leave, an
    /// auto-sized one (and one no style names) none; null for a holder that is no table.</summary>
    public static (IReadOnlyList<int> Columns, IReadOnlyList<int> Rows)? Cells(FormModel model, string table, int width, int height) =>
        model.TypeOf(table) is { } type && type.EndsWith("TableLayoutPanel", StringComparison.Ordinal)
            ? (Strips(model, table, "Column", width), Strips(model, table, "Row", height)) : null;

    private static List<int> Strips(FormModel model, string table, string strip, int room)
    {
        List<(string Kind, float Size)> styles = [.. Enumerable.Range(0, model.Statements.Count)
            .Where(i => model.Statements[i].Act == DesignerAct.Call && model.Owner(i) == table && model.MemberOf(i) == $"{strip}Styles.Add")
            .Select(i => model.Statements[i].Arguments is [{ Arguments: [{ Kind: DesignerValueKinds.Name, Name: { } kind }, ..] } style]
                ? (kind[(kind.LastIndexOf('.') + 1)..], style.Arguments is [_, { Text: { } size }] && float.TryParse(size, NumberStyles.Float, CultureInfo.InvariantCulture, out float read) ? read : 0)
                : ("AutoSize", 0f))];
        int count = Math.Max(FormModel.WholeOf(model.ValueOf(table, $"{strip}Count")) ?? 0, styles.Count);
        float fixedRoom = styles.Where(s => s.Kind == "Absolute").Sum(s => s.Size);
        float percents = styles.Where(s => s.Kind == "Percent").Sum(s => s.Size);
        float left = Math.Max(0, room - fixedRoom);
        return [.. Enumerable.Range(0, count).Select(i => i < styles.Count ? styles[i] switch
        {
            ("Absolute", var size) => (int)size,
            ("Percent", var share) when percents > 0 => (int)(left * share / percents),
            _ => 0,
        } : 0)];
    }

    /// <summary>The column or row of a table a point lies in, by their widths or heights in order; none past the last.</summary>
    private static int? Under(IReadOnlyList<int> sizes, int at)
    {
        int end = 0;
        for (int i = 0; i < sizes.Count; i++)
        {
            end += sizes[i];
            if (at < end)
            {
                return i;
            }
        }
        return null;
    }

    /// <summary>A control a layout panel places moved alone within it, by where each was laid out (<paramref name="laid"/>) and
    /// how far it was dragged: in a flow from left to right, before the first other its middle now lies before (last where
    /// none); in a table, into the free cell its middle lies in (<paramref name="cells"/>, the columns' widths and rows' heights).
    /// The drawing lays the panel out again; no change where it stays. Null for a control no layout panel holds, and on a
    /// localizable form.</summary>
    public static FormEdited? Rearranged(FormModel model, string component, int dx, int dy, IReadOnlyDictionary<string, DesignBounds> laid,
        (IReadOnlyList<int> Columns, IReadOnlyList<int> Rows)? cells)
    {
        if (Localized(model) || model.ParentOf(component) is not { } holder || model.TypeOf(holder) is not { } type || !LaysOut(type) || laid.GetValueOrDefault(component) is not { } was)
        {
            return null;
        }
        (int x, int y) = (was.X + was.Width / 2 + dx, was.Y + was.Height / 2 + dy);
        int line = Enumerable.Range(0, model.Statements.Count).FirstOrDefault(i => model.Statements[i] is { Act: DesignerAct.Call, Arguments: [{ Kind: DesignerValueKinds.Name } added, ..] }
            && added.Name == component && model.Owner(i) == holder && model.MemberOf(i) == "Controls.Add", -1);
        FormEdited stays = new([], component);
        if (line < 0)
        {
            return stays;
        }
        if (type.EndsWith("TableLayoutPanel", StringComparison.Ordinal))
        {
            if (cells is not var (widths, heights) || Under(widths, x) is not int column || Under(heights, y) is not int row
                || Enumerable.Range(0, model.Statements.Count).Any(i => model.Statements[i] is { Act: DesignerAct.Call, Arguments: [_, var c, var r] }
                    && model.Owner(i) == holder && model.MemberOf(i) == "Controls.Add" && FormModel.WholeOf(c) == column && FormModel.WholeOf(r) == row))
            {
                return stays;
            }
            DesignerStatement celled = model.Statements[line] with { Arguments = [new DesignerValue(DesignerValueKinds.Name) { Name = component }, FormModel.Number(column), FormModel.Number(row)] };
            return new FormEdited([new DesignerChange(DesignerChangeKinds.Replace, line) { Text = model.Code.Statement(celled) }], component) { LaysOut = true };
        }
        IReadOnlyList<string> order = model.ControlsOf(holder);
        if (model.ValueOf(holder, "FlowDirection") is { Name: { } direction } && !direction.EndsWith(".LeftToRight", StringComparison.Ordinal)
            || order.Any(c => c != component && !laid.ContainsKey(c)))
        {
            return stays;
        }
        string? before = FlowBefore([.. order.Where(c => c != component)], x, y, laid);
        List<string> now = [.. order.Where(c => c != component)];
        now.Insert(before is null ? now.Count : now.IndexOf(before), component);
        if (now.SequenceEqual(order))
        {
            return stays;
        }
        string text = model.Code.Statement(model.Statements[line])!;
        int lastAdd = Enumerable.Range(0, model.Statements.Count).Last(i => model.Statements[i].Act == DesignerAct.Call && model.Owner(i) == holder && model.MemberOf(i) == "Controls.Add");
        int beforeAdd = before is null ? -1 : Enumerable.Range(0, model.Statements.Count).First(i => model.Statements[i] is { Act: DesignerAct.Call, Arguments: [{ Kind: DesignerValueKinds.Name } added, ..] }
            && added.Name == before && model.Owner(i) == holder && model.MemberOf(i) == "Controls.Add");
        DesignerChange put = before is null ? new DesignerChange(DesignerChangeKinds.Insert, lastAdd) { Text = text } : new DesignerChange(DesignerChangeKinds.Insert, beforeAdd) { Text = text, Before = true };
        return new FormEdited([new DesignerChange(DesignerChangeKinds.Remove, line), put], component) { LaysOut = true };
    }

    /// <summary>The code the model's statements are written in, knowing the components a set makes.</summary>
    internal static FormCode Knowing(FormModel model, FormModel set) => set.Components.Where(set.IsLocal)
        .Where(c => c.Length > 0 && !c.Contains('.')).Aggregate(set.Fields.Aggregate(model.Code, (known, field) => known.Knowing(field.Name)), (known, local) => known.KnowingLocal(local));

    /// <summary>A set of components made after the form's others as the classic designer writes them: made after the last
    /// made, their brackets after the others' (with <paramref name="holding"/>, their holder's), their sections after the
    /// others', the line holding the top one (<paramref name="held"/>, none for the tray's), their fields declared where Windows
    /// Forms first meets them.</summary>
    internal static List<DesignerChange> Made(FormModel model, FormModel set, FormCode code, string top, int begins, int ends, IEnumerable<DesignerChange> holding, DesignerChange? held)
    {
        List<DesignerChange> changes = [];
        int made = Enumerable.Range(0, model.Statements.Count).LastOrDefault(i => model.Statements[i].Act == DesignerAct.Create || model.Statements[i] is { Act: DesignerAct.Other, Target.Length: > 0 }, -1);
        List<int> creating = [.. Enumerable.Range(0, set.Statements.Count).Where(i => set.Statements[i].Act == DesignerAct.Create)];
        // The locals a control is made with (its items, its nodes) stand before every component made, after the form's own.
        List<int> local = [.. Enumerable.Range(0, set.Statements.Count).Where(i => set.Statements[i] is { Act: DesignerAct.Other, Target.Length: > 0 })];
        int locals = Enumerable.Range(0, model.Statements.Count).LastOrDefault(i => model.Statements[i] is { Act: DesignerAct.Other, Target.Length: > 0 } && model.Components.Contains(model.Statements[i].Target), -1);
        List<int> opening = [.. Enumerable.Range(0, set.Statements.Count).Where(i => set.Bracketing(i) && (set.Statements[i].Member == "BeginInit" || set.MemberOf(i) == "SuspendLayout"))];
        List<int> closing = [.. Enumerable.Range(0, set.Statements.Count).Where(i => set.Bracketing(i) && !opening.Contains(i))];
        changes.AddRange(local.Select(i => new DesignerChange(DesignerChangeKinds.Insert, Math.Max(locals, 0)) { Text = code.Statement(set.Statements[i]), Before = locals < 0 }));
        changes.AddRange(creating.Select(i => new DesignerChange(DesignerChangeKinds.Insert, made) { Text = code.Statement(set.Statements[i]) }));
        changes.AddRange(holding);
        changes.AddRange(opening.Select(i => new DesignerChange(DesignerChangeKinds.Insert, begins) { Text = code.Statement(set.Statements[i]), Before = true }));
        // A new component's section stands after the fields' components', before those made as locals, as Windows Forms writes them.
        int sections = Enumerable.Range(0, model.Statements.Count).LastOrDefault(i => model.SectionHolder(i) is { Length: > 0 } held && !model.IsLocal(held.Split('.')[0]), -1);
        int anchor = Math.Max(sections, begins);
        string? heading = null;
        foreach (int i in Enumerable.Range(0, set.Statements.Count).Where(i => !creating.Contains(i) && !local.Contains(i) && !opening.Contains(i) && !closing.Contains(i)))
        {
            DesignerStatement statement = set.Statements[i];
            changes.Add(new DesignerChange(DesignerChangeKinds.Insert, anchor) { Text = code.Statement(statement), Header = statement.Section != heading ? statement.Section : null });
            heading = statement.Section;
        }
        if (held is not null)
        {
            changes.Add(held);
        }
        changes.AddRange(closing.Select(i => new DesignerChange(DesignerChangeKinds.Insert, ends) { Text = code.Statement(set.Statements[i]), Before = true }));
        IReadOnlyList<string> met = model.MetOrder((top, held?.At ?? -2, held is null || !held.Before));
        string? before = met.TakeWhile(c => c != top).LastOrDefault(c => model.Fields.Any(f => f.Name == c));
        int declaredAfter = before is null ? -1 : model.Fields.ToList().FindIndex(f => f.Name == before);
        foreach (string field in set.MetOrder().Where(c => set.Fields.Any(f => f.Name == c)))
        {
            changes.Add(new DesignerChange(DesignerChangeKinds.Declare, declaredAfter) { Text = code.Declaration(set.Fields.First(f => f.Name == field)) });
        }
        return changes;
    }

    /// <summary>Controls of one holder and what they hold as the classic designer copies them: their code, the class's fields of
    /// them and the statements of InitializeComponent making, setting up, hooking and holding them, with the locals only they use
    /// (a list's items, a tree's nodes), as the file writes it, in a class of its own (<see cref="Copies"/>) that holds them in
    /// their order; the components they name besides are fields it never makes. Null for the form, a component no control's
    /// holder holds, a container's own part, controls of several holders and one whose values are in the form's .resx.</summary>
    public static string? Copied(FormModel model, params IReadOnlyList<string> components)
    {
        if (components.Any(c => c.Length == 0 || c.Contains('.')) || components.Select(model.ParentOf).Distinct().ToList() is not [{ } holder] || Localized(model))
        {
            return null;
        }
        IReadOnlySet<string> within = Gone(model, components);
        // The font and the scale the form's numbers are written at go with them, which a form they are pasted into has to share.
        List<DesignerStatement> statements = [.. Enumerable.Range(0, model.Statements.Count).Where(i => within.Contains(model.Owner(i)) || Metric(model, i)).Select(i => model.Statements[i]),
            .. model.ControlsOf(holder).Where(components.Contains).Select(c => Called(string.Empty, "Controls.Add", new DesignerValue(DesignerValueKinds.Name) { Name = c }))];
        if (statements.Any(s => model.ReadsLocal(s.Value) || (s.Arguments ?? []).Any(model.ReadsLocal)) || Plain(model) is not { } plain || plain.Written(statements) is not { } lines)
        {
            return null;
        }
        HashSet<string> named = [.. statements.SelectMany(s => s.Names())];
        IEnumerable<DesignerField> fields = [.. model.MetOrder().Where(within.Contains).Select(c => model.Fields.FirstOrDefault(f => f.Name == c)).OfType<DesignerField>(),
            .. model.Fields.Where(f => named.Contains(f.Name) && !within.Contains(f.Name))];
        return $"partial class {Copies}\n{{\n    private void InitializeComponent()\n    {{\n{string.Concat(lines.Select(l => $"        {l}\n"))}    }}\n\n"
            + $"{string.Concat(fields.Select(f => $"    {plain.Declaration(f)}\n"))}}}\n";
    }

    /// <summary>The code of a design in the language a copy is written in, C#, whichever its file's, so one form's controls go into another's.</summary>
    private static FormCode Plain(FormModel model) => model.Code.IsBasic ? new FormModel(model.Statements, model.Fields, model.Code.Qualified).Code : model.Code;

    /// <summary>The class copied components' code is written in.</summary>
    public const string Copies = "CopiedComponents";

    /// <summary>How controls copied (<see cref="Copied"/>, read as <paramref name="copy"/>) go into a holder as the classic
    /// designer pastes them: each component renamed after its type where the form has its name; the whole group centred in the
    /// holder's client area (<paramref name="room"/>), standing as it stood, bumped by the grid off controls standing just there;
    /// their tab indexes after the holder's others, in their order. Null for no copy in the form's style, font and scale.</summary>
    public static FormPaste? Pasting(FormModel model, FormModel copy, string holder, (int Width, int Height) room)
    {
        IReadOnlyList<string> tops = copy.ControlsOf(string.Empty);
        if (tops.Count == 0 || copy.Code.Qualified != model.Code.Qualified || holder.Length > 0 && model.SetAt(holder, "Font") is not null || !Metrics(copy).SequenceEqual(Metrics(model)))
        {
            return null;
        }
        List<(int X, int Y, int Width, int Height)> stood = [];
        foreach (string top in tops)
        {
            if (FormModel.PairOf(copy.ValueOf(top, "Location")) is not (int left, int above) || FormModel.PairOf(copy.ValueOf(top, "Size")) is not (int width, int height))
            {
                return null;
            }
            stood.Add((left, above, width, height));
        }
        HashSet<string> taken = model.TakenNames();
        Dictionary<string, string> names = new(StringComparer.Ordinal);
        IReadOnlySet<string> copied = Gone(copy, tops);
        foreach (string component in copy.Components.Where(c => copied.Contains(c) && !c.Contains('.')))
        {
            string name = taken.Contains(component) && copy.TypeOf(component) is { } type ? model.NameFor(type, taken) : component;
            names[component] = name;
            taken.Add(name);
        }
        (int fromX, int fromY) = (stood.Min(b => b.X), stood.Min(b => b.Y));
        (int x, int y) = PastePlace(model, holder, room, (stood.Max(b => b.X + b.Width) - fromX, stood.Max(b => b.Y + b.Height) - fromY), [.. stood.Select(b => b with { X = b.X - fromX, Y = b.Y - fromY })]);
        int last = model.ControlsOf(holder).Select(c => FormModel.WholeOf(model.ValueOf(c, "TabIndex")) ?? 0).DefaultIfEmpty(tops.Count > 1 ? -1 : 0).Max();
        // One alone keeps a later number than the others' where it has one.
        int first = (tops.Count > 1 ? last : Math.Max(last, Tab(tops[0]))) + 1;
        List<string> tabbed = [.. tops.OrderBy(Tab)];
        return new FormPaste(tops, names, tops.Select((top, i) => (top, i)).ToDictionary(t => t.top, t => (x + stood[t.i].X - fromX, y + stood[t.i].Y - fromY, first + tabbed.IndexOf(t.top)), StringComparer.Ordinal));

        int Tab(string top) => FormModel.WholeOf(copy.ValueOf(top, "TabIndex")) ?? 0;
    }

    /// <summary>One control of a copy pasted with what it holds, as <paramref name="paste"/> names and places it: its Text too
    /// where that was its name, what it says of another of the copy said of that one's new name, its handlers left behind, and
    /// what it says of a component the form has not; then <see cref="Inserted"/>, whose refusals are null here.</summary>
    public static IReadOnlyList<DesignerChange>? Pasted(FormModel model, FormModel copy, FormPaste paste, string top, string holder)
    {
        IReadOnlySet<string> within = Gone(copy, [top]);
        HashSet<string> strange = [.. copy.Fields.Select(f => f.Name).Where(f => !paste.Names.ContainsKey(f) && !model.Components.Contains(f))];
        (int x, int y, int tab) = paste.Places[top];
        string named = paste.Names[top];
        List<DesignerStatement> statements = [];
        for (int i = 0; i < copy.Statements.Count; i++)
        {
            DesignerStatement statement = copy.Statements[i];
            if (!within.Contains(copy.Owner(i)) || statement.Act == DesignerAct.Hook || Metric(copy, i) || statement.Names().Any(strange.Contains))
            {
                continue;
            }
            DesignerStatement renamed = Renamed(statement, paste.Names);
            if (statement.Act == DesignerAct.Assign && copy.Owner(i) == top && copy.MemberOf(i) is "Location" or "TabIndex")
            {
                renamed = renamed with { Value = copy.MemberOf(i) == "Location" ? FormModel.Pair(statement.Value!.Type!, x, y) : FormModel.Number(tab) };
            }
            statements.Add(renamed);
        }
        FormModel set = model.With(statements, [.. copy.Fields.Where(f => within.Contains(f.Name)).Select(f => model.Declared(paste.Names.GetValueOrDefault(f.Name, f.Name), f.Type) with { Modifiers = f.Modifiers == copy.Code.Access ? model.Code.Access : f.Modifiers })]);
        bool sizing = set.ValueOf(named, "AutoSize") is { Kind: DesignerValueKinds.Literal, Text: var auto } ? auto == "true" : FormKinds.SizesItself(set.TypeOf(named));
        return Inserted(model, set, named, holder, sizing);
    }

    /// <summary>The turn a copy's controls are put into a holder in, for the holder to have them in their order: a layout panel
    /// takes each last, any other holder each in front of its others.</summary>
    public static IEnumerable<string> PasteTurn(FormModel model, FormPaste paste, string holder) =>
        model.TypeOf(holder) is { } type && LaysOut(type) ? paste.Tops : paste.Tops.Reverse();

    /// <summary>Whether a statement gives the form the font or the scale its numbers are written at.</summary>
    private static bool Metric(FormModel model, int at) => model.Statements[at].Act == DesignerAct.Assign && model.Owner(at).Length == 0 && model.MemberOf(at) is "Font" or "AutoScaleDimensions";

    private static IEnumerable<string?> Metrics(FormModel model) =>
        Enumerable.Range(0, model.Statements.Count).Where(i => Metric(model, i)).Select(i => Plain(model).Statement(model.Statements[i])).Order(StringComparer.Ordinal);

    /// <summary>Where pasted controls go in their holder, as Windows Forms' paste places one: centred together, bumped by the
    /// grid (8 by 8) while a control the holder holds has just the bounds of one (<paramref name="pasted"/>, from the group's
    /// corner), back to the corner once past the holder's room; a group with no room there from the corner on.</summary>
    private static (int X, int Y) PastePlace(FormModel model, string holder, (int Width, int Height) room, (int Width, int Height) size, IReadOnlyList<(int X, int Y, int Width, int Height)> pasted)
    {
        List<(int X, int Y, int Width, int Height)> standing = [.. model.ControlsOf(holder).Select(c => (FormModel.PairOf(model.ValueOf(c, "Location")), FormModel.PairOf(model.ValueOf(c, "Size"))))
            .Where(b => b.Item1 is not null && b.Item2 is not null).Select(b => (b.Item1!.Value.First, b.Item1.Value.Second, b.Item2!.Value.First, b.Item2.Value.Second))];
        (int x, int y) = (room.Width / 2 - size.Width / 2, room.Height / 2 - size.Height / 2);
        (x, y) = pasted.Count > 1 ? (Math.Max(0, x), Math.Max(0, y)) : (x, y);
        bool wrapped = false;
        while (pasted.Any(p => standing.Contains((x + p.X, y + p.Y, p.Width, p.Height))))
        {
            (x, y) = (x + Grid, y + Grid);
            if (x + Grid > room.Width || y + Grid > room.Height)
            {
                (x, y) = (0, 0);
                if (wrapped)
                {
                    break;
                }
                wrapped = true;
            }
        }
        return (x, y);
    }

    /// <summary>A statement with its components renamed (its target, the names its values read, its section), and a Name or
    /// a Text that said a renamed one's old name saying its new one.</summary>
    private static DesignerStatement Renamed(DesignerStatement statement, IReadOnlyDictionary<string, string> names)
    {
        DesignerStatement renamed = statement with
        {
            Target = Renamed(statement.Target, names),
            Member = statement is { Target.Length: 0, Member: { } path } ? Renamed(path, names) : statement.Member,
            Section = statement.Section is { } section ? Renamed(section, names) : null,
            Value = statement.Value is { } value ? Renamed(value, names) : null,
            Arguments = statement.Arguments is { } arguments ? [.. arguments.Select(a => Renamed(a, names))] : null,
        };
        return statement is { Act: DesignerAct.Assign, Member: "Name" or "Text", Value: { Kind: DesignerValueKinds.Literal, Text: { } said } } && names.TryGetValue(statement.Target, out string? now)
            && said == statement.Target && now != said
            ? renamed with { Value = statement.Value with { Text = now } }
            : renamed;
    }

    private static DesignerValue Renamed(DesignerValue value, IReadOnlyDictionary<string, string> names) => value with
    {
        Name = value is { Kind: DesignerValueKinds.Name, Name: { } name } ? Renamed(name, names) : value.Name,
        Arguments = value.Arguments is { } arguments ? [.. arguments.Select(a => Renamed(a, names))] : null,
    };

    /// <summary>A dotted name with its first part renamed where it is a renamed component.</summary>
    private static string Renamed(string dotted, IReadOnlyDictionary<string, string> names)
    {
        int dot = dotted.IndexOf('.');
        string first = dot < 0 ? dotted : dotted[..dot];
        return names.TryGetValue(first, out string? now) ? now + dotted[first.Length..] : dotted;
    }

    private static DesignerStatement Assigned(string component, string property, DesignerValue value) =>
        new(DesignerAct.Assign, component, property, 0) { Value = value };

    private static DesignerStatement Called(string component, string method, params DesignerValue[] arguments)
    {
        int dot = component.IndexOf('.');
        return dot < 0 ? new DesignerStatement(DesignerAct.Call, component, method, 0) { Arguments = arguments }
            : new DesignerStatement(DesignerAct.Call, component[..dot], $"{component[(dot + 1)..]}.{method}", 0) { Arguments = arguments };
    }

    private static DesignerStatement Initialized(string component, string method) =>
        new(DesignerAct.Call, component, method, 0) { Arguments = [], Via = "System.ComponentModel.ISupportInitialize" };

    private static DesignerValue Truth(bool truth) => new(DesignerValueKinds.Literal) { Type = "bool", Text = truth ? "true" : "false" };

    /// <summary>A value of full type names as the file names them: a new object's type, a member's type before its name.</summary>
    private static DesignerValue Spelled(DesignerValue value, Func<string, string> spell) => value with
    {
        Type = value.Type is { } type && type.Contains('.') ? spell(type) : value.Type,
        Name = value is { Kind: DesignerValueKinds.Name, Name: { } named } && named.StartsWith("System.", StringComparison.Ordinal)
            ? $"{spell(named[..named.LastIndexOf('.')])}.{named[(named.LastIndexOf('.') + 1)..]}" : value.Name,
        Arguments = value.Arguments is { } arguments ? [.. arguments.Select(a => Spelled(a, spell))] : null,
    };

    /// <summary>Where a component's layout is suspended or resumed, or performed; null where its code does neither.</summary>
    private static int? Bracket(FormModel model, string component, string method)
    {
        for (int i = 0; i < model.Statements.Count; i++)
        {
            if (model.Owner(i) == component && model.Bracketing(i) && model.MemberOf(i) == method)
            {
                return i;
            }
        }
        return null;
    }

    /// <summary>The first bracket, of those the designer writes before every section (<paramref name="begin"/>) or after them,
    /// of a component made after the given one, before which that one's own goes; null where the root's own is first.</summary>
    private static int? After(FormModel model, string component, bool begin)
    {
        List<string> order = [.. model.Components];
        int place = order.IndexOf(component);
        for (int i = 0; i < model.Statements.Count; i++)
        {
            string owner = model.Owner(i);
            if (model.Bracketing(i) && owner.Length > 0 && order.IndexOf(owner) > place
                && (begin ? model.MemberOf(i) == "SuspendLayout" || model.Statements[i].Member == "BeginInit" : model.MemberOf(i) is "ResumeLayout" || model.Statements[i].Member == "EndInit"))
            {
                return i;
            }
        }
        return null;
    }

    /// <summary>Whether a layout panel holds a control, placing it in its order or its cells.</summary>
    private static bool Arranged(FormModel model, string control) => model.ParentOf(control) is { } holder && model.TypeOf(holder) is { } type && LaysOut(type);

    /// <summary>Whether a holder lays out what it holds itself (a flow or a table).</summary>
    private static bool LaysOut(string type) => type.EndsWith("FlowLayoutPanel", StringComparison.Ordinal) || type.EndsWith("TableLayoutPanel", StringComparison.Ordinal);

    /// <summary>Whether the form and the holder draw in the default font the kinds' sizes are of: no font set on either, and
    /// the form scaled from Segoe UI 9's 7 by 15.</summary>
    private static bool DefaultFont(FormModel model, string holder) =>
        model.SetAt(string.Empty, "Font") is null && (holder.Length == 0 || model.SetAt(holder, "Font") is null)
        && model.ValueOf(string.Empty, "AutoScaleDimensions") is { Kind: DesignerValueKinds.New, Arguments: [{ Text: "7" }, { Text: "15" }] };

    /// <summary>Components taken out with what they hold (a control, a strip's or a menu's item, a column, a tray component):
    /// every statement making, setting, hooking or adding any of them, an item of an array of others taken out of it, the
    /// locals only they use, their fields, a holder's or strip's layout brackets once it holds nothing; what the form's .resx
    /// keeps of them, its resource manager once unread; what the layout moves of the others where a docked control goes. Kept
    /// where code no designer writes still names one; null for the form, a container's part and a localizable form.</summary>
    public static FormEdited? Delete(FormModel model, IReadOnlyList<string> deleted)
    {
        if (deleted.Any(c => c.Length == 0 || c.Contains('.') || !model.Components.Contains(c)) || Localized(model))
        {
            return null;
        }
        IReadOnlySet<string> gone = Gone(model, deleted);
        List<DesignerChange> changes = [];
        HashSet<int> removed = [];
        List<DesignResourceChange> resources = [.. gone.Select(c => new DesignResourceChange("metadata", TrayOf(c), null))];
        for (int i = 0; i < model.Statements.Count; i++)
        {
            DesignerStatement statement = model.Statements[i];
            if (gone.Contains(model.Owner(i)) || gone.Contains(statement.Target) || statement is { Target.Length: 0, Member: { } path } && gone.Contains(path.Split('.')[0]))
            {
                changes.Add(new DesignerChange(DesignerChangeKinds.Remove, i));
                removed.Add(i);
                resources.AddRange(model.ResourcesRead(statement).Select(key => new DesignResourceChange("data", key, null)));
                continue;
            }
            if (NamedApart(model, i, gone) is { } apart)
            {
                return new FormEdited([], null) { Kept = new FormKept(apart, null) { At = i } };
            }
            if (!gone.Any(g => FormModel.Names(statement.Value, g) || (statement.Arguments ?? []).Any(a => FormModel.Names(a, g))))
            {
                continue;
            }
            // An array naming others keeps them: the statement written again without those taken out.
            if (statement is { Act: DesignerAct.Call, Arguments: [{ Kind: DesignerValueKinds.Array, Arguments: { } items } array] }
                && items.Where(v => !gone.Any(g => FormModel.Names(v, g))).ToList() is { Count: > 0 } kept)
            {
                changes.Add(new DesignerChange(DesignerChangeKinds.Replace, i) { Text = model.Code.Statement(statement with { Arguments = [array with { Arguments = kept }] }) });
                continue;
            }
            changes.Add(new DesignerChange(DesignerChangeKinds.Remove, i));
            removed.Add(i);
        }
        foreach (string holder in deleted.Select(model.ParentOf).OfType<string>().Where(h => !gone.Contains(h)).Distinct())
        {
            changes.AddRange(Left(model, holder, gone));
        }
        foreach (string strip in deleted.Select(c => ListOwner(model, c)).OfType<string>().Where(o => !gone.Contains(o) && model.ControlsOf(o).Count == 0).Distinct())
        {
            // A strip whose last item goes suspends its layout for none.
            if (Enumerable.Range(0, model.Statements.Count).Where(i => model.Owner(i) == strip && model.MemberOf(i).EndsWith(".AddRange", StringComparison.Ordinal)).All(removed.Contains))
            {
                changes.AddRange(Left(model, strip, gone));
            }
        }
        changes.AddRange(Unread(model, removed));
        for (int i = 0; i < model.Fields.Count; i++)
        {
            if (gone.Contains(model.Fields[i].Name))
            {
                changes.Add(new DesignerChange(DesignerChangeKinds.Undeclare, i));
            }
        }
        return new FormEdited(changes, deleted.Select(model.ParentOf).FirstOrDefault(h => h is not null) ?? string.Empty)
        {
            Resources = resources,
            // A docked control leaves room the others take; one of the tray leaves a place the tray's others move up into.
            LaysOut = gone.Any(c => model.ParentOf(c) is null || Docked(model, c)),
        };
    }

    /// <summary>The component whose list of items (a strip's, a menu item's, a grid's columns) names a component; null for
    /// one of no such list.</summary>
    private static string? ListOwner(FormModel model, string item)
    {
        for (int i = 0; i < model.Statements.Count; i++)
        {
            if (model.Statements[i] is { Act: DesignerAct.Call, Arguments: [{ Kind: DesignerValueKinds.Array, Arguments: { } named }] } && model.MemberOf(i).EndsWith(".AddRange", StringComparison.Ordinal)
                && named.Any(v => v is { Kind: DesignerValueKinds.Name, Name: var n } && n == item))
            {
                return model.Owner(i);
            }
        }
        return null;
    }

    /// <summary>The locals taken out that the statements <paramref name="removed"/> were the last to read, as the resource manager; none that they never read.</summary>
    public static IEnumerable<DesignerChange> Unread(FormModel model, IReadOnlySet<int> removed)
    {
        for (int i = 0; i < model.Statements.Count; i++)
        {
            if (model.Statements[i] is { Act: DesignerAct.Other, Target: { Length: > 0 } local } && !removed.Contains(i) && !model.Components.Contains(local)
                && Enumerable.Range(0, model.Statements.Count).Where(j => j != i && FormModel.Reads(model.Statements[j], local)).ToList() is { Count: > 0 } readers && readers.All(removed.Contains))
            {
                yield return new DesignerChange(DesignerChangeKinds.Remove, i);
            }
        }
    }

    /// <summary>A list of words given whole (a list box's Items), a line an item, its empty last line left out, as the classic
    /// designer writes one: its items added in one AddRange where the code adds them, else at its place by name,
    /// taken out where it holds none. Null for a localizable form.</summary>
    /// <param name="type">What the array is of that its AddRange takes, as C# writes it.</param>
    public static IReadOnlyList<DesignerChange>? Items(FormModel model, string component, string property, string text, string type = "object")
    {
        if (Localized(model))
        {
            return null;
        }
        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        IReadOnlyList<string> items = lines is [.. var some, ""] ? some : lines;
        int? at = Enumerable.Range(0, model.Statements.Count).Cast<int?>().FirstOrDefault(i => model.Statements[i!.Value].Act == DesignerAct.Call && model.Owner(i.Value) == component
            && model.MemberOf(i.Value).StartsWith(property + ".", StringComparison.Ordinal));
        if (items.Count == 0)
        {
            return at is int taken ? [new DesignerChange(DesignerChangeKinds.Remove, taken)] : [];
        }
        int dot = component.IndexOf('.');
        DesignerStatement adding = new(DesignerAct.Call, dot < 0 ? component : component[..dot], dot < 0 ? $"{property}.AddRange" : $"{component[(dot + 1)..]}.{property}.AddRange", 0)
        {
            Arguments = [new DesignerValue(DesignerValueKinds.Array) { Type = type, Arguments = [.. items.Select(i => new DesignerValue(DesignerValueKinds.Literal) { Type = "string", Text = i })] }],
        };
        string written = model.Code.Statement(adding)!;
        if (at is int set)
        {
            return model.Code.Statement(model.Statements[set]) == written ? [] : [new DesignerChange(DesignerChangeKinds.Replace, set) { Text = written }];
        }
        return [Placed(model, component, property, written, hook: false)];
    }

    /// <summary>A holder's layout brackets taken out as controls leave it: all of them once it holds nothing (the form's
    /// stay), its PerformLayout once no control left sizes itself and it lays out no items.</summary>
    private static IEnumerable<DesignerChange> Left(FormModel model, string holder, IReadOnlySet<string> leaving)
    {
        List<string> left = [.. model.ControlsOf(holder).Where(c => !leaving.Contains(c))];
        bool sizing = left.Any(c => SizesItself(model, c));
        for (int i = 0; i < model.Statements.Count; i++)
        {
            string called = model.MemberOf(i);
            if (model.Owner(i) == holder && model.Bracketing(i) && called is "SuspendLayout" or "ResumeLayout" or "PerformLayout"
                && (left.Count == 0 && holder.Length > 0 || called == "PerformLayout" && !sizing && !HoldsItems(model, holder)))
            {
                yield return new DesignerChange(DesignerChangeKinds.Remove, i);
            }
        }
    }

    /// <summary>Whether a control sizes itself: its code says so, or its kind does by default and its code says nothing of it.</summary>
    private static bool SizesItself(FormModel model, string control) => model.ValueOf(control, "AutoSize") is { Kind: DesignerValueKinds.Literal, Text: var auto }
        ? auto == "true" : FormKinds.SizesItself(model.TypeOf(control));

    /// <summary>A control moved into another holder at a place in its client area (<paramref name="x"/>, <paramref name="y"/>),
    /// as the classic designer moves one: first of its Controls, a flow's before the control its middle lies before
    /// (<paramref name="drawn"/>), a table's in the free cell under it (<paramref name="cells"/>), both holders' brackets kept;
    /// where a layout or another font places or sizes it, at what the drawing lays out (<paramref name="laid"/>), as only Windows
    /// Forms' layout knows it. Null for a component no holder holds, a holder within it, and a localizable form.</summary>
    public static FormEdited? MoveInto(FormModel model, string component, string into, int x, int y, IReadOnlyDictionary<string, DesignBounds> drawn,
        IReadOnlyDictionary<string, DesignBounds>? laid = null, (IReadOnlyList<int> Columns, IReadOnlyList<int> Rows)? cells = null)
    {
        if (component.Length == 0 || component.Contains('.') || model.ParentOf(component) is not { } holder || holder == into || model.Within(component).Contains(into)
            || Localized(model) || model.ValueOf(component, "Location") is not { Type: { } point }
            || InParts(model.TypeOf(into)) || into.Length > 0 && !model.Components.Contains(into) && !(into.LastIndexOf('.') is > 0 and var dot && model.Components.Contains(into[..dot]))
            || AddOf(model, holder, component) is not int from
            || Bracket(model, string.Empty, "SuspendLayout") is not int begins || Bracket(model, string.Empty, "ResumeLayout") is not int ends)
        {
            return null;
        }
        // The line adding it: one of its own taken out, an AddRange of others written again without it.
        List<DesignerChange> changes = [model.Statements[from] is { Arguments: [{ Kind: DesignerValueKinds.Array, Arguments: { Count: > 1 } items } array] } ranged
            ? new DesignerChange(DesignerChangeKinds.Replace, from) { Text = model.Code.Statement(ranged with { Arguments = [array with { Arguments = [.. items.Where(i => !FormModel.Names(i, component))] }] }) }
            : new DesignerChange(DesignerChangeKinds.Remove, from)];
        bool placed = model.TypeOf(into) is { } type && LaysOut(type) || Docked(model, component);
        if (!placed || laid?.GetValueOrDefault(component) is not null)
        {
            DesignBounds? now = placed ? laid?.GetValueOrDefault(component) : null;
            changes.AddRange(Given(model, component, "Location", FormModel.Pair(point, now?.X ?? x, now?.Y ?? y)));
        }
        changes.AddRange(Left(model, holder, new HashSet<string>([component], StringComparer.Ordinal)));
        bool first = model.ControlsOf(into).Count == 0;
        (int middleX, int middleY) = drawn.GetValueOrDefault(component) is { } size ? (x + size.Width / 2, y + size.Height / 2) : (x, y);
        changes.Add(model.TypeOf(into) is { } layout && LaysOut(layout) ? Arranging(model, into, component, middleX, middleY, drawn, cells) : AddedFirst(model, model.Code, into, component));
        changes.AddRange(Holding(model, into, first, model.Within(component).Any(c => SizesItself(model, c)), begins, ends));
        bool refont = FontOf(model, holder) != FontOf(model, into) && model.Within(component).Any(c => SizesItself(model, c));
        return new FormEdited(changes, component)
        {
            Measures = placed ? [component] : [],
            LaysOut = placed || refont || model.TypeOf(holder) is { } left && LaysOut(left),
        };
    }

    /// <summary>The statement adding a control to its holder's Controls, alone or among others; null where none does.</summary>
    private static int? AddOf(FormModel model, string holder, string control)
    {
        for (int i = 0; i < model.Statements.Count; i++)
        {
            if (model.Statements[i].Act == DesignerAct.Call && model.Owner(i) == holder && model.MemberOf(i) is "Controls.Add" or "Controls.AddRange"
                && model.Statements[i].Arguments is [var first, ..] && (first is { Kind: DesignerValueKinds.Name, Name: var added } && added == control
                    || first is { Kind: DesignerValueKinds.Array, Arguments: { } items } && items.Any(v => v is { Kind: DesignerValueKinds.Name, Name: var item } && item == control)))
            {
                return i;
            }
        }
        return null;
    }

    /// <summary>A control added to a layout panel at a point of it: a table's in the free cell under it (<see cref="CellOf"/>), a
    /// flow's from left to right before the first control the point lies before, as drawn, else last.</summary>
    private static DesignerChange Arranging(FormModel model, string panel, string control, int x, int y, IReadOnlyDictionary<string, DesignBounds> drawn,
        (IReadOnlyList<int> Columns, IReadOnlyList<int> Rows)? cells)
    {
        if (model.TypeOf(panel)?.EndsWith("TableLayoutPanel", StringComparison.Ordinal) == true)
        {
            return AddedLast(model, model.Code, panel, control, CellOf(model, panel, x, y, cells));
        }
        IReadOnlyList<string> order = model.ControlsOf(panel);
        bool across = model.ValueOf(panel, "FlowDirection") is not { Name: { } direction } || direction.EndsWith(".LeftToRight", StringComparison.Ordinal);
        string? before = across && order.All(drawn.ContainsKey) ? FlowBefore(order, x, y, drawn) : null;
        if (before is null || AddOf(model, panel, before) is not int at)
        {
            return AddedLast(model, model.Code, panel, control, null);
        }
        return new DesignerChange(DesignerChangeKinds.Insert, at)
        {
            Text = model.Code.Statement(Called(panel, "Controls.Add", new DesignerValue(DesignerValueKinds.Name) { Name = control })), Before = true,
        };
    }

    /// <summary>The control of a flow laid out from left to right a point lies before, by where each was laid out: the first
    /// whose row it lies above, or in whose row it lies left of the middle; none past them all.</summary>
    private static string? FlowBefore(IReadOnlyList<string> order, int x, int y, IReadOnlyDictionary<string, DesignBounds> laid) =>
        order.FirstOrDefault(c => laid[c] is var other && (y < other.Y || y < other.Y + other.Height && x < other.X + other.Width / 2));

    /// <summary>A control added first of a holder's Controls: before the holder's first line adding one, else at the place
    /// by name of its Controls in the holder's section.</summary>
    private static DesignerChange AddedFirst(FormModel model, FormCode code, string holder, string control)
    {
        DesignerStatement adding = new(DesignerAct.Call, holder, "Controls.Add", 0) { Arguments = [new DesignerValue(DesignerValueKinds.Name) { Name = control }] };
        int first = Enumerable.Range(0, model.Statements.Count)
            .FirstOrDefault(i => model.Statements[i].Act == DesignerAct.Call && model.Owner(i) == holder && model.MemberOf(i) is "Controls.Add" or "Controls.AddRange", -1);
        return first >= 0 ? new DesignerChange(DesignerChangeKinds.Insert, first) { Text = code.Statement(adding), Before = true }
            : Placed(model, holder, "Controls", code.Statement(adding)!, hook: false);
    }

    /// <summary>The font a component draws in as its code sets it: its own Font's, else its holder's, the form's; null for the
    /// default one. A control sizing itself to its text measures again in another.</summary>
    private static string? FontOf(FormModel model, string component)
    {
        for (string? at = component; at is not null; at = at.Length == 0 ? null : model.ParentOf(at) ?? string.Empty)
        {
            if (model.SetAt(at, "Font") is int set)
            {
                return model.Code.Statement(model.Statements[set] with { Target = string.Empty, Member = "Font" });
            }
        }
        return null;
    }

    /// <summary>A holder's layout brackets as a control comes into it: where it is the holder's first (the form's are always
    /// there), its SuspendLayout and ResumeLayout among the others' at its place in the components' order, and its
    /// PerformLayout where the control sizes itself and the holder performs none yet.</summary>
    private static IEnumerable<DesignerChange> Holding(FormModel model, string holder, bool first, bool sizing, int begins, int ends)
    {
        if (first && holder.Length > 0)
        {
            yield return new DesignerChange(DesignerChangeKinds.Insert, PartBracket(model, holder, begin: true) ?? After(model, holder, begin: true) ?? begins)
            {
                Text = model.Code.Statement(Called(holder, "SuspendLayout")), Before = true,
            };
            int resumes = PartBracket(model, holder, begin: false) ?? After(model, holder, begin: false) ?? ends;
            yield return new DesignerChange(DesignerChangeKinds.Insert, resumes) { Text = model.Code.Statement(Called(holder, "ResumeLayout", Truth(false))), Before = true };
            if (sizing)
            {
                yield return new DesignerChange(DesignerChangeKinds.Insert, resumes) { Text = model.Code.Statement(Called(holder, "PerformLayout")), Before = true };
            }
        }
        else if (sizing && Bracket(model, holder, "PerformLayout") is null && Bracket(model, holder, "ResumeLayout") is int resumed)
        {
            yield return new DesignerChange(DesignerChangeKinds.Insert, resumed) { Text = model.Code.Statement(Called(holder, "PerformLayout")) };
        }
    }

    /// <summary>A control brought in front of the others its holder holds, or sent behind them: its line adding it to its
    /// holder's Controls made first or last of those lines.</summary>
    public static IReadOnlyList<DesignerChange>? Order(FormModel model, string component, bool front)
    {
        if (model.ParentOf(component) is not { } holder)
        {
            return null;
        }
        List<int> adds = [.. Enumerable.Range(0, model.Statements.Count).Where(i => model.Statements[i].Act == DesignerAct.Call && model.Owner(i) == holder
            && model.MemberOf(i) is "Controls.Add" or "Controls.AddRange")];
        if (adds.Any(i => model.MemberOf(i) == "Controls.AddRange"))
        {
            // Controls added at once are written again a line each in their new order, as Windows Forms writes them.
            List<string> order = [.. model.ControlsOf(holder).Where(c => c != component)];
            order.Insert(front ? 0 : order.Count, component);
            string written = string.Join("\n", order.Select(c => model.Code.Statement(Called(holder, "Controls.Add", new DesignerValue(DesignerValueKinds.Name) { Name = c }))));
            return [new DesignerChange(DesignerChangeKinds.Replace, adds[0]) { Text = written }, .. adds.Skip(1).Select(i => new DesignerChange(DesignerChangeKinds.Remove, i))];
        }
        if (adds.FindIndex(i => model.Statements[i].Arguments is [{ Name: var added }, ..] && added == component) is not (>= 0 and var at))
        {
            return null;
        }
        int line = adds[at];
        if (line == (front ? adds[0] : adds[^1]))
        {
            return [];
        }
        string text = model.Code.Statement(model.Statements[line])!;
        return [new DesignerChange(DesignerChangeKinds.Remove, line), new DesignerChange(DesignerChangeKinds.Insert, front ? adds[0] : adds[^1]) { Text = text, Before = front }];
    }

    /// <summary>The properties whose value Windows Forms' layout or scaling follows, so other values than their own change with
    /// them (a docked control's place, an auto-sized one's size, what a container's font scales), which the drawing lays out
    /// for the model.</summary>
    private static readonly HashSet<string> Laying = new(StringComparer.Ordinal)
    {
        "AutoScaleDimensions", "AutoScaleMode", "AutoSize", "AutoSizeMode", "ClientSize", "Dock", "Font", "Margin", "MaximumSize", "MinimumSize", "Padding", "Size",
    };

    /// <summary>Whether a property's value changes what Windows Forms lays out: one of the layout's own, or any but those that
    /// leave a size be on an auto-sized control (its Text).</summary>
    public static bool Lays(FormModel model, string component, string property) =>
        Laying.Contains(property) || Sized(model, component) && !Unsizing.Contains(property);

    /// <summary>The properties of an auto-sized control that leave its size as it is.</summary>
    private static readonly HashSet<string> Unsizing = new(StringComparer.Ordinal)
    {
        "Anchor", "BackColor", "Cursor", "Enabled", "ForeColor", "Location", "TabIndex", "TabStop", "Tag", "UseVisualStyleBackColor", "Visible",
    };

    /// <summary>A component's property given a value as the classic designer gives it: its default by taking its lines out, any
    /// other written where its code sets it or at its place by name; a button's own colour turning off its system colour
    /// (UseVisualStyleBackColor), as Windows Forms' ButtonBase does in a design. <paramref name="listed"/> are its properties as
    /// listed. Null for a localizable form.</summary>
    public static IReadOnlyList<DesignerChange>? Set(FormModel model, string component, DesignProperty property, string text, DesignerValue value, IReadOnlyList<DesignProperty> listed)
    {
        // A part of a value set in place (a button's FlatAppearance.BorderSize) is written at its own path.
        bool own = property.Name.IndexOf('.') is > 0 and var dot && listed.Any(p => p is { Content: true } && p.Name == property.Name[..dot]);
        string name = own ? property.Name : property.Name.Split('.')[0];
        // The design's own properties and another component's (an extender's ToolTip on it) are set elsewhere than its code.
        if (property.DesignOnly || property.Shown is not null || Unset(model, component, name) is not { } leaves)
        {
            return null;
        }
        // A value of no type of its own (a Tag) defaults to none, which no text typed is.
        if (property.Default is { } given && given == text && (own || !property.Name.Contains('.')) && property.Type != "Object")
        {
            return leaves;
        }
        List<DesignerChange> changes = [.. Given(model, component, name, value)];
        if (name == "BackColor" && listed.Any(p => p.Name == "UseVisualStyleBackColor"))
        {
            changes.AddRange(Given(model, component, "UseVisualStyleBackColor", new DesignerValue(DesignerValueKinds.Literal) { Type = "bool", Text = "false" }));
        }
        return changes;
    }

    /// <summary>The styles a table's new columns or rows take as its count of them is set (<paramref name="property"/>,
    /// <paramref name="now"/>), each 20 units wide as its designer gives one; none where the table has a style for less than
    /// each it has, whose new ones would be taken by those, or styles left over for the new ones.</summary>
    public static IReadOnlyList<DesignerChange> Styled(FormModel model, string table, string property, string now, Func<string, string> spell)
    {
        if (property is not ("ColumnCount" or "RowCount") || model.TypeOf(table)?.EndsWith("TableLayoutPanel", StringComparison.Ordinal) != true
            || !int.TryParse(now, NumberStyles.None, CultureInfo.InvariantCulture, out int count))
        {
            return [];
        }
        string strip = property[..^"Count".Length];
        List<int> styles = [.. Enumerable.Range(0, model.Statements.Count).Where(i => model.Statements[i].Act == DesignerAct.Call && model.Owner(i) == table && model.MemberOf(i) == $"{strip}Styles.Add")];
        if (styles.Count < (FormModel.WholeOf(model.ValueOf(table, property)) ?? 0) || count <= styles.Count)
        {
            return [];
        }
        DesignerStatement style = Called(table, $"{strip}Styles.Add", new DesignerValue(DesignerValueKinds.New)
        {
            Type = spell($"{Forms}{strip}Style"),
            Arguments = [new DesignerValue(DesignerValueKinds.Name) { Name = $"{spell($"{Forms}SizeType")}.Absolute" }, new DesignerValue(DesignerValueKinds.Literal) { Type = "float", Text = "20" }],
        });
        string text = model.Code.Statement(style)!;
        return [.. Enumerable.Repeat(styles.Count > 0 ? new DesignerChange(DesignerChangeKinds.Insert, styles[^1]) { Text = text } : Placed(model, table, $"{strip}Styles", text, hook: false), count - styles.Count)];
    }

    /// <summary>A property another component gives a control (a tool tip's ToolTip on it) given a value, as the classic
    /// designer writes it, the giver's call in the control's section by the property's name; taken out for none (an empty
    /// text). Null on a localizable form.</summary>
    public static IReadOnlyList<DesignerChange>? Extended(FormModel model, string component, string provider, string property, DesignerValue? value)
    {
        if (Localized(model) || provider.Length == 0)
        {
            return null;
        }
        int at = Enumerable.Range(0, model.Statements.Count).FirstOrDefault(i => model.Statements[i] is { Act: DesignerAct.Call } call
            && model.Owner(i) == provider && model.MemberOf(i) == $"Set{property}" && call.Arguments is [{ Kind: DesignerValueKinds.Name } given, _] && given.Name == component, -1);
        bool none = value is null || value is { Kind: DesignerValueKinds.Literal, Type: "string", Text: "" };
        if (none)
        {
            return at < 0 ? [] : [new DesignerChange(DesignerChangeKinds.Remove, at)];
        }
        string text = model.Code.Statement(Called(provider, $"Set{property}", new DesignerValue(DesignerValueKinds.Name) { Name = component }, value!))!;
        return at >= 0 ? [new DesignerChange(DesignerChangeKinds.Replace, at) { Text = text }] : [Placed(model, component, property, text, hook: false)];
    }

    /// <summary>A component's property put back to its default, which the code then leaves unset: its lines and its parts'
    /// taken out, with what the form's .resx keeps of a picture; a button's colour leaving it off the system's colour, as
    /// Windows Forms leaves it. Null for a localizable form.</summary>
    public static FormEdited? Reset(FormModel model, string component, string property)
    {
        if (Unset(model, component, property) is not { } taken)
        {
            return null;
        }
        // A picture's value goes from the form's .resx with its line, and the resource manager once nothing else reads it.
        HashSet<int> removed = [.. taken.Select(c => c.At)];
        return new FormEdited([.. taken, .. Unread(model, removed)], component)
        {
            Resources = [.. removed.SelectMany(i => model.ResourcesRead(model.Statements[i])).Select(key => new DesignResourceChange("data", key, null))],
        };
    }

    /// <summary>The lines setting a property of a component or a part of it taken out; null where the model leaves the
    /// property to the drawing.</summary>
    private static IReadOnlyList<DesignerChange>? Unset(FormModel model, string component, string property)
    {
        if (Localized(model) || property == "Location" && component.Length > 0 && Laid(model, component))
        {
            return null;
        }
        return [.. Enumerable.Range(0, model.Statements.Count).Where(i => model.Statements[i].Act == DesignerAct.Assign && model.Owner(i) == component
            && (model.MemberOf(i) == property || model.MemberOf(i).StartsWith(property + ".", StringComparison.Ordinal)))
            .Select(i => new DesignerChange(DesignerChangeKinds.Remove, i))];
    }

    /// <summary>A handler hooked to a component's event, made in a qualified file as a delegate of the event's type; the one
    /// hooked there written again only where it is another. None where the code hooks it so already. A new one stands among
    /// the component's others as its events are in <paramref name="order"/>, by name where that is not known.</summary>
    public static IReadOnlyList<DesignerChange> Hook(FormModel model, string component, string raised, string handler, string? delegated, IReadOnlyList<string>? order = null)
    {
        int dot = component.IndexOf('.');
        DesignerValue method = new(DesignerValueKinds.Name) { Name = handler };
        DesignerStatement made = new(DesignerAct.Hook, dot < 0 ? component : component[..dot], dot < 0 ? raised : $"{component[(dot + 1)..]}.{raised}", 0)
        {
            Value = model.Code.Qualified && delegated is not null ? new DesignerValue(DesignerValueKinds.New) { Type = delegated, Arguments = [method] } : method,
        };
        string text = model.Code.Statement(made)!;
        if (HookedAt(model, component, raised) is int at)
        {
            return model.Code.Statement(model.Statements[at]) == text ? [] : [new DesignerChange(DesignerChangeKinds.Replace, at) { Text = text }];
        }
        return [Placed(model, component, raised, text, hook: true, order)];
    }

    /// <summary>A component's event's handler taken off it: its line taken out.</summary>
    public static IReadOnlyList<DesignerChange> Unhook(FormModel model, string component, string raised) =>
        HookedAt(model, component, raised) is int at ? [new DesignerChange(DesignerChangeKinds.Remove, at)] : [];

    /// <summary>The method a component's event is hooked to in the code; null where none is.</summary>
    public static string? HandlerOf(FormModel model, string component, string raised) => model.Handled.FirstOrDefault(h => h.Component == component && h.Event == raised) is { } handled ? handled.Method
        : HookedAt(model, component, raised) is int at
        ? model.Statements[at].Value switch
        {
            { Kind: DesignerValueKinds.Name, Name: { } name } => name[(name.LastIndexOf('.') + 1)..],
            { Kind: DesignerValueKinds.New, Arguments: [{ Kind: DesignerValueKinds.Name, Name: { } name }] } => name[(name.LastIndexOf('.') + 1)..],
            _ => null,
        }
        : null;

    private static int? HookedAt(FormModel model, string component, string raised)
    {
        for (int i = 0; i < model.Statements.Count; i++)
        {
            if (model.Statements[i].Act == DesignerAct.Hook && model.Owner(i) == component && model.MemberOf(i) == raised)
            {
                return i;
            }
        }
        return null;
    }

    /// <summary>A component's property given a value: its statement written again where the code sets it otherwise, else one
    /// made at its place in the component's section; none where the code sets it so already.</summary>
    public static IReadOnlyList<DesignerChange> Given(FormModel model, string component, string property, DesignerValue value)
    {
        int dot = component.IndexOf('.');
        DesignerStatement made = dot < 0
            ? new DesignerStatement(DesignerAct.Assign, component, property, 0) { Value = value }
            : new DesignerStatement(DesignerAct.Assign, component[..dot], $"{component[(dot + 1)..]}.{property}", 0) { Value = value };
        string text = model.Code.Statement(made)!;
        int overruling = Overruling(model, component, property);
        if (model.SetAt(component, property) is int at)
        {
            if (overruling > at)
            {
                // Past what sets a part of it, which would have its way.
                return [new DesignerChange(DesignerChangeKinds.Remove, at), new DesignerChange(DesignerChangeKinds.Insert, overruling) { Text = text }];
            }
            return model.Code.Statement(model.Statements[at]) == text ? [] : [new DesignerChange(DesignerChangeKinds.Replace, at) { Text = text }];
        }
        if (overruling >= 0)
        {
            return [new DesignerChange(DesignerChangeKinds.Insert, overruling) { Text = text }];
        }
        return [Placed(model, component, property, text, hook: false)];
    }

    /// <summary>A new statement of a component's placed as the designer orders its section: a property or a collection's
    /// call before the first of them it sorts before, else after the last of them; an event among its events likewise, in
    /// <paramref name="order"/> where that names both, after the properties; a section begun under its comment after the sections of the components made before it.</summary>
    private static DesignerChange Placed(FormModel model, string component, string key, string text, bool hook, IReadOnlyList<string>? order = null)
    {
        int Before(string one, string other) => order?.ToList() is { } events && events.IndexOf(one) is >= 0 and var first && events.IndexOf(other) is >= 0 and var second
            ? first.CompareTo(second) : FormModel.Compare(one, other);
        IReadOnlyList<int> section = model.SectionOf(component);
        List<int> kind = [.. section.Where(i => (model.Statements[i].Act == DesignerAct.Hook) == hook)];
        if (kind.FirstOrDefault(i => Before(hook ? model.MemberOf(i) : model.KeyOf(i), key) > 0, -1) is int later and >= 0)
        {
            return new DesignerChange(DesignerChangeKinds.Insert, later) { Text = text, Before = true };
        }
        if (kind.Count > 0)
        {
            return new DesignerChange(DesignerChangeKinds.Insert, kind[^1]) { Text = text };
        }
        if (section.Count > 0)
        {
            return hook ? new DesignerChange(DesignerChangeKinds.Insert, section[^1]) { Text = text } : new DesignerChange(DesignerChangeKinds.Insert, section[0]) { Text = text, Before = true };
        }
        if (PartAt(model, component) is int inside)
        {
            return new DesignerChange(DesignerChangeKinds.Insert, inside) { Text = text, Header = component };
        }
        int place = model.Components.ToList().IndexOf(component);
        HashSet<string> before = [.. model.Components.Take(place)];
        int after = Enumerable.Range(0, model.Statements.Count).LastOrDefault(i => model.SectionHolder(i) is { } held && before.Contains(held), -1);
        if (after < 0)
        {
            after = Enumerable.Range(0, model.Statements.Count).LastOrDefault(i => model.Statements[i].Section is null, -1);
        }
        return new DesignerChange(DesignerChangeKinds.Insert, after) { Text = text, Header = component.Length == 0 ? null : component };
    }

    /// <summary>The statement a container's own part's new section follows, inside its owner's where the owner's property of
    /// its name stands among the others (a split container's Panel1 after its Name, before its Size), after an earlier part's
    /// section and before a later one's header; null for a component no container of the form owns.</summary>
    private static int? PartAt(FormModel model, string part)
    {
        if (part.LastIndexOf('.') is not (> 0 and var dot) || part[..dot] is not { } owner || !model.Components.Contains(owner))
        {
            return null;
        }
        string name = part[(dot + 1)..];
        IReadOnlyList<int> own = model.SectionOf(owner);
        int next = Enumerable.Range(0, model.Statements.Count).FirstOrDefault(i => own.Contains(i) && (model.Statements[i].Act == DesignerAct.Hook || FormModel.Compare(model.KeyOf(i), name) > 0)
            || model.SectionHolder(i) is { } at && at.StartsWith(owner + ".", StringComparison.Ordinal) && string.CompareOrdinal(at, part) > 0, -1);
        return next > 0 ? next - 1 : own.Count > 0 ? own[^1] : null;
    }

    /// <summary>Where a container's own part's layout brackets go (<paramref name="begin"/>, its SuspendLayout, or its
    /// ResumeLayout): before a later part's, else before its owner's own (its EndInit first, where it resumes); null for a
    /// component no container owns.</summary>
    private static int? PartBracket(FormModel model, string part, bool begin)
    {
        if (part.LastIndexOf('.') is not (> 0 and var dot))
        {
            return null;
        }
        string owner = part[..dot];
        for (int i = 0; i < model.Statements.Count; i++)
        {
            string at = model.Owner(i);
            bool later = at.StartsWith(owner + ".", StringComparison.Ordinal) && string.CompareOrdinal(at, part) > 0;
            if (model.Bracketing(i) && (later || at == owner) && (begin ? model.MemberOf(i) == "SuspendLayout" : model.MemberOf(i) == "ResumeLayout" || model.Statements[i].Member == "EndInit"))
            {
                return i;
            }
        }
        return null;
    }

    /// <summary>Whether Windows Forms' layout places a control rather than its Location: docked, or held by a layout panel.</summary>
    private static bool Laid(FormModel model, string component) =>
        Docked(model, component) || Localized(model)
        || model.ParentOf(component) is { } holder && model.TypeOf(holder) is { } type && LaysOut(type);

    /// <summary>Whether Windows Forms sizes a control rather than its Size: sized to its content, or held to a least or most size.</summary>
    private static bool Sized(FormModel model, string component) =>
        model.ValueOf(component, "AutoSize") is { Kind: DesignerValueKinds.Literal, Text: "true" }
        || model.SetAt(component, "MinimumSize") is not null || model.SetAt(component, "MaximumSize") is not null;

    /// <summary>What decides a side of a control's size in place of its Size: its Dock, its AutoSize or the least or most size it is
    /// held to, by the property's name; null where its Size does.</summary>
    public static string? Decides(FormModel model, string component, bool across)
    {
        string? dock = model.ValueOf(component, "Dock")?.Name?.Split('.')[^1];
        return dock == "Fill" || dock is "Top" or "Bottom" && across || dock is "Left" or "Right" && !across ? "Dock"
            : model.ValueOf(component, "AutoSize") is { Kind: DesignerValueKinds.Literal, Text: "true" } ? "AutoSize"
            : model.SetAt(component, "MinimumSize") is not null ? "MinimumSize" : model.SetAt(component, "MaximumSize") is not null ? "MaximumSize" : null;
    }

    /// <summary>What places a control in place of its Location: its Dock, or the layout panel holding it, by its name; null where
    /// its Location does.</summary>
    public static string? Places(FormModel model, string component) =>
        Docked(model, component) ? $"{component}.Dock" : Arranged(model, component) ? model.ParentOf(component) : null;

    /// <summary>A control's Size given as typed (a side not typed none), once laid out: each side as typed where the layout took it,
    /// within what a scaled form rounds off (<paramref name="off"/>), else as the code has it where it is drawn as before, else
    /// as laid out; and the first side the layout did not take, by its name.</summary>
    public static (IReadOnlyList<DesignerChange> Changes, string? Untaken) Resized(FormModel model, string component, (int? Width, int? Height) typed, DesignBounds before, DesignBounds after, (int Width, int Height) off)
    {
        if (model.ValueOf(component, "Size") is not { Type: { } type } written || FormModel.PairOf(written) is not (int width, int height))
        {
            return ([], null);
        }
        bool wide = typed.Width is int across && Math.Abs((long)after.Width - across) <= off.Width;
        bool high = typed.Height is int down && Math.Abs((long)after.Height - down) <= off.Height;
        string? untaken = typed.Width is int asked && !wide && asked != width ? "Width" : typed.Height is int wanted && !high && wanted != height ? "Height" : null;
        return (Given(model, component, "Size", FormModel.Pair(type, wide ? typed.Width!.Value : before.Width == after.Width ? width : after.Width,
            high ? typed.Height!.Value : before.Height == after.Height ? height : after.Height)), untaken);
    }

    /// <summary>A form's Size typed, which its code gives as its client area: that area of the window typed, less what the window
    /// has round it, by its Size as listed; null for one whose code gives its Size itself.</summary>
    public static IReadOnlyList<DesignerChange>? Framed(FormModel model, (int Width, int Height) listed, (int Width, int Height) typed) =>
        model.ValueOf(string.Empty, "ClientSize") is { Type: { } type } written && FormModel.PairOf(written) is (int width, int height)
            ? Given(model, string.Empty, "ClientSize", FormModel.Pair(type, Math.Max(0, typed.Width - listed.Width + width), Math.Max(0, typed.Height - listed.Height + height))) : null;

    /// <summary>Whether the form keeps values in its .resx through a resource manager, which an edit of its code alone misses.</summary>
    private static bool Localized(FormModel model) => Enumerable.Range(0, model.Statements.Count).Any(model.CallsLocal);

    /// <summary>Whether a component holds items its layout places (a strip's), which its PerformLayout lays out.</summary>
    private static bool HoldsItems(FormModel model, string component) =>
        Enumerable.Range(0, model.Statements.Count).Any(i => model.Owner(i) == component && model.MemberOf(i) is "Items.AddRange" or "Items.Add");
}

/// <summary>An edit the model made: the code it changes, the component to choose after it, the components whose bounds (or
/// tray places, by the names the form's .resx keeps them by) the drawing is to lay out before it is written, the elements of
/// the form's .resx files it writes or takes out, and whether what its layout moves of the others is written with it; or why
/// it is not made, the code that would lose by it (<see cref="Kept"/>).</summary>
public sealed record FormEdited(IReadOnlyList<DesignerChange> Changes, string? Chosen)
{
    public FormKept? Kept { get; init; }

    public IReadOnlyList<string> Measures { get; init; } = [];

    public IReadOnlyList<DesignResourceChange> Resources { get; init; } = [];

    public bool LaysOut { get; init; }
}

/// <summary>How a copy's controls (<paramref name="Tops"/>, front first) are pasted: each component's name in the form, and each
/// control's place in its holder with its tab index.</summary>
public sealed record FormPaste(IReadOnlyList<string> Tops, IReadOnlyDictionary<string, string> Names, IReadOnlyDictionary<string, (int X, int Y, int Tab)> Places);
