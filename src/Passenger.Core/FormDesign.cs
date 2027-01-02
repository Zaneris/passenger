using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

// What Passenger and its Windows Forms designer (src/Passenger.WinFormsDesigner) say to each other, and the designer code
// both read: the App compiles it with Core, the designer as a linked file. Passenger reads a form's InitializeComponent
// (DesignerCode) into its statements, each value as the code writes it, and sends them as a JSON line whenever they or
// the window's scale change; the designer answers the newest it has read: the form drawn as Windows Forms draws it, with
// each component's box, what it could not make of a statement, or why there is nothing to draw.
namespace Passenger.Core;

/// <summary>What a statement of designer code does to a component: makes it, sets a property of it, hooks a handler to one of
/// its events, or calls a method of it (adds a control to it, begins its layout); anything else the designer writes is other.</summary>
public enum DesignerAct
{
    Create,
    Assign,
    Hook,
    Call,
    Other,
}

/// <summary>A statement of a Windows Forms class's InitializeComponent: what it does, to which component (the class's field,
/// empty for the class's own root) and which of its members (a property's dotted path, an event, a method's), where it
/// starts in the text as an offset (the editor's lines, never Roslyn's, are counted from it), and its value (what a
/// creation makes, an assignment sets, a hook hooks) or a call's arguments, as the code writes them. One the reader takes
/// apart no further is other, of no target, its value unread, naming what it acts on where it acts on one.</summary>
public sealed record DesignerStatement(DesignerAct Act, string Target, string? Member, int At)
{
    public DesignerValue? Value { get; init; }

    public IReadOnlyList<DesignerValue>? Arguments { get; init; }

    /// <summary>The component whose section comment it stands under (the last one above it); none before the first.</summary>
    public string? Section { get; init; }

    /// <summary>The interface a call is made through, as written (<c>System.ComponentModel.ISupportInitialize</c>); none for a
    /// call on the component itself.</summary>
    public string? Via { get; init; }

    /// <summary>The names it starts at: the component it acts on, the local it makes, what its values read, and every name in
    /// code the reader doesn't take apart.</summary>
    public IEnumerable<string> Names() =>
        [.. Target.Length > 0 ? [Target] : Member is { } member ? [First(member)] : Array.Empty<string>(), .. Value?.Names() ?? [], .. (Arguments ?? []).SelectMany(a => a.Names())];

    /// <summary>The component or local it is a statement of: the one it acts on or makes, one of <paramref name="locals"/> its
    /// path starts at, or what a statement the reader doesn't take apart acts on; null for the class's own.</summary>
    public string? Owner(IReadOnlySet<string> locals) =>
        Target.Length > 0 ? Target : Member is { } member ? locals.Contains(First(member)) ? First(member) : null : Act == DesignerAct.Other ? Value?.Name : null;

    internal static string First(string dotted) => dotted.IndexOf('.') is var dot and > 0 ? dotted[..dot] : dotted;
}

/// <summary>A value of designer code as the code writes it, its names unresolved (the designer resolves them by the file's
/// usings): of a kind (<see cref="DesignerValueKinds"/>), with the type it names, a dotted name, a literal's text, and the
/// values it holds.</summary>
public sealed record DesignerValue(string Kind)
{
    /// <summary>A type as written: a new object's, an array's items', a cast's, a typeof's; a literal's C# type.</summary>
    public string? Type { get; init; }

    /// <summary>A dotted name as written (<c>DockStyle.Fill</c>, <c>button1</c>, <c>this</c>), or a call's method with what it
    /// is called on (<c>Color.FromArgb</c>).</summary>
    public string? Name { get; init; }

    /// <summary>A literal's value in invariant text.</summary>
    public string? Text { get; init; }

    public IReadOnlyList<DesignerValue>? Arguments { get; init; }

    /// <summary>The names code the reader doesn't take apart holds, none for what it does.</summary>
    public IReadOnlyList<string>? Unread { get; init; }

    /// <summary>The names the value reads, each a dotted one's first.</summary>
    public IEnumerable<string> Names() => [.. Name is { } name ? [DesignerStatement.First(name)] : Array.Empty<string>(), .. Unread ?? [], .. (Arguments ?? []).SelectMany(a => a.Names())];
}

/// <summary>The kinds of <see cref="DesignerValue"/>.</summary>
public static class DesignerValueKinds
{
    public const string Literal = "literal";

    /// <summary>A component of the class, an enum's member, a static field or property: a dotted name.</summary>
    public const string Name = "name";

    public const string New = "new";

    /// <summary>A static method's result, or a method of a local (<c>resources.GetObject</c>).</summary>
    public const string Call = "call";

    public const string Array = "array";

    public const string Cast = "cast";

    /// <summary>Flags ored together.</summary>
    public const string Or = "or";

    public const string Negate = "negate";

    public const string TypeOf = "typeof";

    /// <summary>An expression the designer does not write (a lambda, an initializer), its text kept to say so.</summary>
    public const string Unread = "unread";

    /// <summary>What a local declared with no value yet holds (<c>Label label1;</c>, a component of no field the code makes
    /// later): none, of the type it is declared of.</summary>
    public const string Declared = "declared";
}

/// <summary>A field of the class: its name and its type as written, with its modifiers as written (<c>private</c>).</summary>
public sealed record DesignerField(string Name, string Type)
{
    public string Modifiers { get; init; } = "private";

    /// <summary>In Visual Basic, whether it is declared without WithEvents, so no method can say it handles an event of it.</summary>
    public bool Mute { get; init; }
}

/// <summary>A form or user control to draw: its class's full name, the type it derives from as written, the namespaces its
/// names are read in (its file's usings, its project's global ones, its own namespace's), its fields and its
/// InitializeComponent's statements, how the file writes its code (<see cref="Qualified"/>), and whether to list the Toolbox's
/// items with the frame.</summary>
public sealed record FormDesignRequest
{
    public required int Sequence { get; init; }

    public required string Class { get; init; }

    public string? Base { get; init; }

    public IReadOnlyList<string> Usings { get; init; } = [];

    public IReadOnlyList<DesignerField> Fields { get; init; } = [];

    public IReadOnlyList<DesignerStatement> Statements { get; init; } = [];

    /// <summary>The file writes its code as .NET Framework's designer did (<c>this.</c>, full type names, CodeDOM's
    /// parentheses), rather than as .NET's does (short names in the file's scope, method groups).</summary>
    public bool Qualified { get; init; }

    public bool Toolbox { get; init; }

    /// <summary>The component whose properties and events to list with the frame or the trial (the root's empty); none for none.</summary>
    public string? Inspect { get; init; }

    /// <summary>The components chosen beside that one, whose properties and events are listed too, and which of them all share
    /// (<see cref="FormDesignReply.Together"/>).</summary>
    public IReadOnlyList<string> Beside { get; init; } = [];

    /// <summary>The tab pages brought in the design, by their fields, each shown in place of the page its tab control's code chooses.</summary>
    public IReadOnlyList<string> Pages { get; init; } = [];

    /// <summary>What a strip's or menu's empty place for its next item says, whose room is kept in the drawing; none to keep none.</summary>
    public string? TypeHere { get; init; }

    /// <summary>The project's code annotates nullability, which a handler written for an event follows.</summary>
    public bool Nullable { get; init; }

    /// <summary>The form's .resx beside its code: its path, and its text as the editor has it (none for a file not there).</summary>
    public string? ResourcesPath { get; init; }

    public string? Resources { get; init; }

    /// <summary>The language Passenger speaks, by its culture's name, in which the cultures a form may be designed in are named;
    /// none for the machine's own.</summary>
    public string? Spoken { get; init; }

    /// <summary>A name to be given to a component, which the answer's <see cref="FormDesignReply.Names"/> hold where the class
    /// uses it; none where none is asked about.</summary>
    public string? Called { get; init; }

    /// <summary>The culture the properties' values are written in, by its name (empty the invariant one, for a program that
    /// reads them); none for the machine's own.</summary>
    public string? ValuesIn { get; init; }

    /// <summary>The texts of the form's .resx for other cultures beside it (MainForm.fr.resx), by culture name.</summary>
    public IReadOnlyDictionary<string, string> Cultures { get; init; } = new Dictionary<string, string>();

    /// <summary>The language a localizable form is designed in, as its Language property shows it; none for its default.</summary>
    public string? Language { get; init; }

    /// <summary>Whether to answer with the code Windows Forms' own serializers write of the form as drawn
    /// (<see cref="FormDesignReply.Written"/>).</summary>
    public bool Written { get; init; }

    /// <summary>A form an edit would make, laid out as a design surface lays out an edit, every holder's layout performed, for
    /// the bounds it measures (each component's box), and drawn nowhere.</summary>
    public bool Trial { get; init; }

    /// <summary>With a trial, a Toolbox kind (its type's name with its assembly's) to say how a new one is made
    /// (<see cref="FormDesignReply.Making"/>); none for none.</summary>
    public string? Making { get; init; }

    /// <summary>With a trial, kinds of component as the form's code names them, to say what a localizable form's .resx keeps
    /// of each and of the form's base (<see cref="FormDesignReply.Localized"/>); none for none.</summary>
    public IReadOnlyList<string>? Localizing { get; init; }

    /// <summary>With a trial, an item of a type for a component's collection, to say how its collection's editor makes one
    /// (<see cref="FormDesignReply.Making"/>); none for none.</summary>
    public DesignItem? MakingItem { get; init; }

    /// <summary>Whether a trial says which of the form's .resx files cannot be read whole (<see cref="FormDesignReply.Misread"/>).</summary>
    public bool ReadingResources { get; init; }

    /// <summary>How many pixels to draw each of the form's units with, the window's: drawn so where Passenger answers for
    /// Windows, at one by Windows itself.</summary>
    public float PixelsPerUnit { get; init; } = 1;

    /// <summary>Whether each component's look is asked for with its box (<see cref="DesignedBox.Look"/>).</summary>
    public bool Looks { get; init; }

    /// <summary>The form laid out as its app lays it out at 96 DPI rather than on a design surface, for its controls' bounds
    /// alone (<see cref="FormDesignReply.Components"/>): the judge of the design's layout, which Windows Forms alone answers.</summary>
    public bool Running { get; init; }
}

/// <summary>An item of a type (its full name with its assembly's) for a component's collection (its property's name), the
/// component named by its field.</summary>
public sealed record DesignItem(string Owner, string Collection, string Type);

/// <summary>A change to a design, as a gesture or a key makes it (<see cref="DesignEditKinds"/>): the components it is made to
/// (their fields, the root's empty), the type to add (its full name with its assembly's), the component to add into or move
/// into (the root's empty; none: where the point is for an add, where they are for a move), and its numbers: an add's point
/// in the frame, a move's distance, a resize's new box in the frame; a property's or an event's name (<see cref="Member"/>)
/// and the text it is given, a value as typed or a handler's name (none: the one the designer names).</summary>
public sealed record DesignEdit(string Kind)
{
    public string? Member { get; init; }

    public string? Text { get; init; }

    public IReadOnlyList<string> Components { get; init; } = [];

    public string? Type { get; init; }

    public string? Parent { get; init; }

    /// <summary>The control of the <see cref="Parent"/> chosen as an item of no point of its own is added, which it goes a step from.</summary>
    public string? Beside { get; init; }

    /// <summary>What a component added is called; none for the designer's own name for it.</summary>
    public string? Called { get; init; }

    public int X { get; init; }

    public int Y { get; init; }

    public int Width { get; init; }

    public int Height { get; init; }

    /// <summary>What is done to each control of several (<see cref="DesignEditKinds.Arrange"/>'s moves and resizes,
    /// <see cref="DesignEditKinds.TabOrder"/>'s places), one a control; none for any other.</summary>
    public IReadOnlyList<DesignEdit>? Each { get; init; }

    /// <summary>How the controls are to be arranged (<see cref="DesignEditKinds.Arrange"/>), from where each stands as the edit is
    /// made; none where <see cref="Each"/> says what is done.</summary>
    public FormArrangement? How { get; init; }

    /// <summary>Whether a key held down asked it again, so it joins that key's step where one still waits its turn.</summary>
    public bool Held { get; init; }
}

/// <summary>How several controls chosen on a form are lined up, sized alike or spaced out.</summary>
public enum FormArrangement
{
    Lefts,

    /// <summary>One above another, their middles across in line.</summary>
    Centers,
    Rights,
    Tops,

    /// <summary>Side by side, their middles down in line.</summary>
    Middles,
    Bottoms,
    SameWidth,
    SameHeight,
    SameSize,
    SpaceAcross,
    SpaceDown,
}

/// <summary>The kinds of <see cref="DesignEdit"/>.</summary>
public static class DesignEditKinds
{
    /// <summary>A Toolbox item made at a point of the frame, or in the chosen container's place where it has none.</summary>
    public const string Add = "add";

    public const string Move = "move";

    public const string Resize = "resize";

    /// <summary>Controls sized by so much (X across, Y down) from the size each has as the edit is made.</summary>
    public const string Grow = "grow";

    /// <summary>Several controls each moved or resized in its holder at once (<see cref="DesignEdit.Each"/>), or arranged as
    /// its <see cref="DesignEdit.How"/> says from where each stands as it is made.</summary>
    public const string Arrange = "arrange";

    /// <summary>Controls each given its place in the Tab order (<see cref="DesignEdit.Each"/>, the place their X).</summary>
    public const string TabOrder = "tab-order";

    public const string Delete = "delete";

    public const string Front = "front";

    public const string Back = "back";

    /// <summary>A property given a value from its text, as its type converter reads it.</summary>
    public const string Set = "set";

    /// <summary>A property put back to its default, which the code then leaves unset.</summary>
    public const string Reset = "reset";

    /// <summary>A handler hooked to an event: the one named, or the designer's own name for it, kept where one is hooked.</summary>
    public const string Hook = "hook";

    public const string Unhook = "unhook";

    /// <summary>A list of words (a ListBox's Items) given as its text, a line an item.</summary>
    public const string Items = "items";

    /// <summary>An item of a type added to a component's collection (a strip's items, a list's columns), named by its member.</summary>
    public const string AddItem = "item";

    /// <summary>An item of a list moved up (X -1) or down (X 1) in it.</summary>
    public const string Order = "order";

    /// <summary>A picture's property (an Image, an Icon) given the picture in the file at the edit's text.</summary>
    public const string Picture = "picture";

    /// <summary>Components copied as their designer code (the edit's text) added into the container named.</summary>
    public const string Paste = "paste";
}

/// <summary>A property of the component inspected, as Windows Forms' property grid shows it: its name, category and type,
/// its value as its type converter writes it, whether the code sets it, whether it takes no value typed, the values it
/// offers to choose from (only those where <see cref="Exclusive"/>), and what it is for.</summary>
public sealed record DesignProperty(string Name, string Category, string Type, string Text)
{
    /// <summary>What a place or a size is drawn at where that is not what its code gives it (<see cref="Text"/>): its form's
    /// scale or its holder's layout changed it; none where they are alike.</summary>
    public string? Drawn { get; init; }

    /// <summary>Whether that is its layout's doing rather than its form's scale alone; Passenger's own word, never the designer's.</summary>
    [JsonIgnore]
    public bool DrawnByLayout { get; init; }

    public bool Set { get; init; }

    public bool ReadOnly { get; init; }

    public IReadOnlyList<string>? Choices { get; init; }

    public bool Exclusive { get; init; }

    public string? Description { get; init; }

    /// <summary>Its name is shown in parentheses, as the component's own name, (Name), is: first, apart from the rest.</summary>
    public bool Parenthesized { get; init; }

    /// <summary>The name it is shown by where that is not its own: an extender's, "ToolTip on toolTip1".</summary>
    public string? Shown { get; init; }

    /// <summary>The component that gives it, by its name, for an extender's (a tool tip's ToolTip on a control); none for the
    /// component's own.</summary>
    public string? Provider { get; init; }

    /// <summary>A colour's value, alpha first, for its swatch; none for a value of another type.</summary>
    public uint? Argb { get; init; }

    /// <summary>A flags enum's flags (Anchor's Top, Bottom, Left, Right), each turned on or off alone; none for any other.</summary>
    public IReadOnlyList<string>? Flags { get; init; }

    /// <summary>A list of words' items (a ListBox's Items), a line each, which the list is given whole; none for any other value.</summary>
    public IReadOnlyList<string>? Lines { get; init; }

    /// <summary>What the array is of that such a list's AddRange takes, as C# writes it: object, or string.</summary>
    public string? LinesOf { get; init; }

    /// <summary>The types of item a collection of components takes (a strip's menu items and buttons, a list's columns), each
    /// its full name with its assembly's; none for a value of no such items.</summary>
    public IReadOnlyList<string>? Adds { get; init; }

    /// <summary>The parts of a value its type lists apart (a Point's X and Y, a Font's Bold, a button's FlatAppearance's
    /// BorderSize), each set by its dotted name; none for a value of no parts.</summary>
    public IReadOnlyList<DesignProperty>? Parts { get; init; }

    /// <summary>A picture (an Image, an Icon), given from a file and kept in the form's .resx.</summary>
    public bool Picture { get; init; }

    /// <summary>Whether components chosen together hold different values of it, its text then empty; Passenger's own word, never
    /// the designer's, as is <see cref="Held"/>.</summary>
    [JsonIgnore]
    public bool Differs { get; init; }

    /// <summary>For flags that differ so, those any of the components hold, and whether every one does; none for any other.</summary>
    [JsonIgnore]
    public IReadOnlyDictionary<string, bool>? Held { get; init; }

    /// <summary>Its value's parts are set in place, each written at its own path (a button's FlatAppearance.BorderSize), as
    /// Windows Forms writes a value it serializes by its content, rather than made again whole.</summary>
    public bool Content { get; init; }

    /// <summary>Its type as the form's code names it (<c>AnchorStyles</c>, or <c>System.Windows.Forms.AnchorStyles</c> in a
    /// qualified file), from which the design's model writes a value of it.</summary>
    public string? TypeWritten { get; init; }

    /// <summary>The value its type declares the default, as its type converter writes it; none where it declares none.</summary>
    public string? Default { get; init; }

    /// <summary>Its type is an enum, whose values are its members by name (<see cref="Choices"/>, or <see cref="Flags"/> ored).</summary>
    public bool Enum { get; init; }

    /// <summary>It is the design's alone (Localizable, Locked), which the form's code never sets.</summary>
    public bool DesignOnly { get; init; }

    /// <summary>For a design's own property, the type its value is kept as in the form's .resx's metadata, its full name with
    /// its assembly's as the .resx names it; none for any other.</summary>
    public string? Kept { get; init; }
}

/// <summary>A component with its properties and events as listed, which an edit of one of them reads.</summary>
public sealed record Inspection(string Field, IReadOnlyList<DesignProperty> Properties, IReadOnlyList<DesignEvent> Events)
{
    /// <summary>Its events by name in the order Windows Forms writes them hooked; none where it is not known.</summary>
    public IReadOnlyList<string>? EventOrder { get; init; }

    /// <summary>The components chosen beside it, as listed; none where it is chosen alone.</summary>
    [JsonIgnore]
    public IReadOnlyList<Inspection> Beside { get; init; } = [];

    /// <summary>The listing of one of the components chosen, itself or one beside it; null for any other's.</summary>
    public Inspection? Of(string field) => field == Field ? this : Beside.FirstOrDefault(b => b.Field == field);
}

/// <summary>What components chosen together have in common: the names of the properties and events every one of them has, of one
/// type, that can be given to all at once (never a name, a place in the Tab order or a collection, which are one component's),
/// and those chosen beside the inspected one as listed, their choices and descriptions left out, which the inspected one's say.</summary>
public sealed record DesignTogether(IReadOnlyList<string> Properties, IReadOnlyList<string> Events, IReadOnlyList<Inspection> Beside);

/// <summary>An event of the component inspected: its name and category, the handler hooked to it (none where none is), and
/// what it is for.</summary>
public sealed record DesignEvent(string Name, string Category)
{
    public string? Handler { get; init; }

    /// <summary>Whether components chosen together have different handlers, or only some of them one; Passenger's own word.</summary>
    [JsonIgnore]
    public bool Differs { get; init; }

    public string? Description { get; init; }

    /// <summary>Its delegate's type as the form's code names it, which a qualified file makes a handler of.</summary>
    public string? Delegate { get; init; }

    /// <summary>A handler's return type and parameters as the form's code declares them (<c>void</c>,
    /// <c>object? sender, EventArgs e</c>).</summary>
    public string? Returns { get; init; }

    public string? Parameters { get; init; }
}

/// <summary>A line of designer code a change writes, by the request's statements: a statement made after the one at
/// <c>At</c> (before the first where it is -1) or before it (<see cref="Before"/>), with its section's comment first where
/// the file has none for its component (<see cref="Header"/>); the one at <c>At</c> taken out or written again; a field declared after the request's
/// field at <c>At</c> (where the file declares the class's components, at the end of the class where it is -1), or taken out.
/// <see cref="Text"/> is the code as the file writes it, its lines broken with '\n' and indented from the first.</summary>
public sealed record DesignerChange(string Kind, int At)
{
    public string? Text { get; init; }

    public string? Header { get; init; }

    /// <summary>A statement made before the one at <c>At</c> (the first of its section the file writes), or a field declared
    /// before the field at <c>At</c>, rather than after it.</summary>
    public bool Before { get; init; }
}

/// <summary>The kinds of <see cref="DesignerChange"/>.</summary>
public static class DesignerChangeKinds
{
    public const string Insert = "insert";

    public const string Remove = "remove";

    public const string Replace = "replace";

    public const string Declare = "declare";

    public const string Undeclare = "undeclare";
}

/// <summary>An item of the Toolbox: what it makes (its name, its type's full name with its assembly's), the group it is
/// listed under (its heading's words), its picture (a PNG, 16 pixels square, none where its type gives none) and what it is
/// for.</summary>
public sealed record ToolboxEntry(string Name, string Type, DesignerSaid Group)
{
    public byte[]? Png { get; init; }

    public string? Description { get; init; }

    /// <summary>Whether it is of the project's own code and in none of its builds yet, so nothing makes one; Passenger's own
    /// word, never the designer's.</summary>
    [JsonIgnore]
    public bool Unbuilt { get; init; }
}

/// <summary>Why some of a library's types are not in the Toolbox, by the group its others are listed under.</summary>
public sealed record ToolboxLack(DesignerSaid Group, DesignerSaid Why);

/// <summary>A new component of a kind as the Toolbox makes one, as data: the code Windows Forms' own serializers write of a
/// blank form in its default font once the kind's Toolbox item has made one on it, with whatever its designer made with it
/// (a navigator's items, a container's own parts), InitializeComponent's lines (types written whole) and the fields, and
/// what the form's .resx then keeps of it (a picture), its tray place aside; or, for an item of a collection, of a blank form
/// holding a new component of the collection's owner's type with one item added as its collection's editor adds it, the
/// item's tray place kept where it has one.</summary>
public sealed record ToolboxMaking(IReadOnlyList<string> Lines, IReadOnlyList<string> Fields)
{
    public IReadOnlyList<DesignResourceChange> Resources { get; init; } = [];

    /// <summary>The kind with its assembly's whole name, as a project's licenses.licx names one whose maker licenses it; null for any other.</summary>
    public string? Licensed { get; init; }
}

/// <summary>A kind of component as a localizable form's .resx keeps one, as data: the kind as the form's code names it (empty
/// for the form's base), its type as the .resx names it (<c>&gt;&gt;button1.Type</c>), whether it is a control (whose holder
/// and place among the holder's controls the .resx keeps too), its localizable properties, and the localizable properties
/// it gives other components (a tool tip's ToolTip).</summary>
public sealed record LocalizedKind(string Kind, string Type)
{
    public bool Control { get; init; }

    public IReadOnlyList<LocalizedProperty> Properties { get; init; } = [];

    public IReadOnlyList<LocalizedProperty> Gives { get; init; } = [];
}

/// <summary>A localizable property as listed (<see cref="DesignProperty"/>, its value read and written as its type converter
/// writes it in the invariant culture), the type a .resx writes its value as, its full name with its assembly's (none for a
/// string, written as text), and the value the .resx keeps of it where the code sets none (a control's Enabled; none for one
/// kept only once set).</summary>
public sealed record LocalizedProperty(DesignProperty Property)
{
    public string? Resx { get; init; }

    public string? Always { get; init; }
}

/// <summary>What a statement of designer code is to the designer, whoever reads it: the same key for the same act on the
/// same member of the same component, whatever value it gives, so a change found by the designer's own code is placed
/// at the line the file writes it on. None for what no change is placed by.</summary>
public static class DesignerKeys
{
    public static string? Of(DesignerStatement statement) => statement.Act switch
    {
        DesignerAct.Create => $"new {statement.Target}",
        DesignerAct.Assign => $"set {statement.Target}.{statement.Member}",
        DesignerAct.Hook => $"hook {statement.Target}.{statement.Member} {Handler(statement.Value)}",
        DesignerAct.Call => $"call {statement.Target}.{statement.Member}({string.Join(',', (statement.Arguments ?? []).Where(a => a.Kind == DesignerValueKinds.Name).Select(a => Last(a.Name!)))})",
        DesignerAct.Other when statement.Target.Length > 0 => $"local {statement.Target}",
        _ => null,
    };

    /// <summary>The method a hook hooks: a method group's, or the one a delegate is made of.</summary>
    private static string? Handler(DesignerValue? value) => value switch
    {
        { Kind: DesignerValueKinds.Name, Name: { } name } => Last(name),
        { Kind: DesignerValueKinds.New, Arguments: [{ Kind: DesignerValueKinds.Name, Name: { } made }] } => Last(made),
        _ => null,
    };

    private static string Last(string dotted) => dotted[(dotted.LastIndexOf('.') + 1)..];
}

/// <summary>The designer's answer to the newest request it read: the form as a PNG with its title bar (a form's), as many
/// pixels to each of its units as were asked where the system draws so, and each component's box in it, in those units (<see cref="DesignedBox"/>), what it could not make of statements (<see cref="DesignNote"/>),
/// the Toolbox's items and a component's properties and events where asked; or why it drew nothing.</summary>
public sealed record FormDesignReply
{
    public required string Kind { get; init; }

    public required int Sequence { get; init; }

    public byte[]? Png { get; init; }

    public IReadOnlyList<DesignedBox>? Components { get; init; }

    /// <summary>How much the form was scaled as it loaded, across and down, as its app scales it (its AutoScaleFactor): what an
    /// edit made on its drawing is divided by to be written in its code's units; none where it was not scaled.</summary>
    public float[]? Scale { get; init; }

    public IReadOnlyList<DesignNote>? Notes { get; init; }

    /// <summary>The statements passed over in whole or in part, by their places, for naming a component that could not be made:
    /// the note says so of the one that makes it, once, and what these set or fill is not drawn as the code has it.</summary>
    public IReadOnlyList<int>? Passed { get; init; }

    /// <summary>The events of the component inspected in the order Windows Forms writes them hooked, its types' own.</summary>
    public IReadOnlyList<string>? EventOrder { get; init; }

    /// <summary>The menus open for the component inspected, from the strip outward: the one of each item it lies under, and its own.</summary>
    public IReadOnlyList<DesignMenu>? Menus { get; init; }

    /// <summary>Where the next item of the strip or menu inspected is typed, and where the text of the item inspected is typed over;
    /// none for what takes or shows none.</summary>
    public DesignField? Next { get; init; }

    public DesignField? Over { get; init; }

    /// <summary>How many types' names it looked for in the assemblies, which a drawing after another asks again of none.</summary>
    public int Looked { get; init; }

    /// <summary>The names ending in a number, as a new component's does, that the class's base and the rest of it, as last
    /// built, use, and the one asked about where they use it: a new component takes none of them.</summary>
    public IReadOnlyList<string>? Names { get; init; }

    public DesignerSaid? Message { get; init; }

    public IReadOnlyList<ToolboxEntry>? Toolbox { get; init; }

    /// <summary>The libraries of which not every type could be read for the Toolbox, each once; none where all were.</summary>
    public IReadOnlyList<ToolboxLack>? ToolboxLacks { get; init; }

    /// <summary>How a new one of the kind a trial asked of is made (<see cref="FormDesignRequest.Making"/>), or a new item of a
    /// collection (<see cref="FormDesignRequest.MakingItem"/>); none where its Toolbox item or its collection made none.</summary>
    public ToolboxMaking? Making { get; init; }

    /// <summary>Why the kind a trial asked of was not made, where making it failed.</summary>
    public DesignerSaid? Unmade { get; init; }

    /// <summary>What a localizable form's .resx keeps of each kind a trial asked of and of the form's base
    /// (<see cref="FormDesignRequest.Localizing"/>), a kind its code names no type of left out.</summary>
    public IReadOnlyList<LocalizedKind>? Localized { get; init; }

    /// <summary>The inspected component's properties and events (<see cref="FormDesignRequest.Inspect"/>).</summary>
    public IReadOnlyList<DesignProperty>? Properties { get; init; }

    public IReadOnlyList<DesignEvent>? Events { get; init; }

    /// <summary>What the inspected component has in common with those chosen beside it (<see cref="FormDesignRequest.Beside"/>);
    /// none where it is chosen alone.</summary>
    public DesignTogether? Together { get; init; }

    /// <summary>The cultures whose .resx cannot be read whole (empty for the form's own), so that a value written beside what it
    /// holds could lose it; where a trial asked (<see cref="FormDesignRequest.ReadingResources"/>).</summary>
    public IReadOnlyList<string>? Misread { get; init; }

    /// <summary>InitializeComponent's body as Windows Forms' own serializers write the form as drawn, its lines unindented and
    /// in the file's style, each component's statements under its section's comment; where asked (<see cref="FormDesignRequest.Written"/>).</summary>
    public IReadOnlyList<string>? Written { get; init; }

    /// <summary>The components' fields as those serializers declare them, the container's left out.</summary>
    public IReadOnlyList<string>? WrittenFields { get; init; }

    /// <summary>The .resx files those serializers write of the form as drawn, whole, by culture (the form's own empty).</summary>
    public IReadOnlyList<DesignResourceFile>? WrittenResources { get; init; }
}

/// <summary>A .resx of a form for a culture (empty for its own, the neutral one) and its text.</summary>
public sealed record DesignResourceFile(string Culture, string Text);

/// <summary>An element of a form's .resx an edit wrote, by its kind (a value's <c>data</c>, the <c>metadata</c> only the
/// designer reads, such as a tray component's place, or the <c>assembly</c> a type's alias names) and its name or alias: the
/// element as Windows Forms' resource writer writes it, its lines broken with '\n' and indented as at the file's second level;
/// none for one the edit took out.</summary>
public sealed record DesignResourceChange(string Kind, string Name, string? Xml)
{
    /// <summary>The culture whose .resx it is in: empty for the form's own.</summary>
    public string Culture { get; init; } = string.Empty;
}

/// <summary>A component as drawn: its field (empty for the root), its type's name, the component holding it (none for the root
/// and for one in the tray), its box in the frame in pixels (empty for one in the tray, which draws nothing), and whether it
/// holds controls.</summary>
public sealed record DesignedBox(string Field, string Type, string? Parent, double X, double Y, double Width, double Height, bool Holds)
{
    /// <summary>The event a double click on it hooks, as its type says; none where it says none.</summary>
    public string? DefaultEvent { get; init; }

    /// <summary>Its place, from 0, in the list in order it is an item of (a menu's, a strip's, a list's columns, a tab control's
    /// pages), where it moves up or down; null for one of no such list.</summary>
    public int? Place { get; init; }

    /// <summary>How many items that list holds; 0 for one of no list.</summary>
    public int Places { get; init; }

    /// <summary>A strip's or a menu's item's Text, as it is typed over; none for any other.</summary>
    public string? Text { get; init; }

    /// <summary>What a strip or an item with a menu keeps its items in; none for any other.</summary>
    public DesignItems? Items { get; init; }

    /// <summary>A control's place in the order the Tab key goes through its holder's (its TabIndex); none for what is no control.</summary>
    public int? TabPlace { get; init; }

    /// <summary>A tab page's tab in the frame, shown or not, where a click brings the page; none for what is no page, and for one
    /// whose tab control isn't drawn.</summary>
    public DesignBounds? Tab { get; init; }

    /// <summary>How it is drawn, where the request asks (<see cref="FormDesignRequest.Looks"/>) and it is drawn at all.</summary>
    public ElementLook? Look { get; init; }

    /// <summary>Why it is not drawn, which the window says in its place; none for one that is.</summary>
    public DesignerSaid? Stopped { get; init; }

    /// <summary>Whether it is a control, which stands in front of or behind the others its holder holds.</summary>
    public bool Control { get; init; }

    /// <summary>The lines its designer snaps others to and it to others (<see cref="DesignSnap"/>); none for one drawn nowhere.</summary>
    public IReadOnlyList<DesignSnap>? Snaps { get; init; }

    /// <summary>Where its client area starts in the frame, from which what it holds is placed (a form's under its title bar,
    /// a bordered panel's inside its border); its box's corner where the drawing says none.</summary>
    public double? ClientX { get; init; }

    public double? ClientY { get; init; }

    /// <summary>Its client area's size, what it holds is placed within; none where the drawing says none.</summary>
    public double? ClientWidth { get; init; }

    public double? ClientHeight { get; init; }

    /// <summary>Its place in its holder and its size as Windows Forms lays it out, drawn or not (a tab page not chosen, a
    /// menu's items), as the code is to write them; none for what has no bounds of its own (a list's column, the tray's).</summary>
    public DesignBounds? Laid { get; init; }

    /// <summary>Its place in the component tray, as the form's .resx keeps it (a strip's, and that of each component drawn
    /// nowhere), its size none; none for one not in the tray.</summary>
    public DesignBounds? Tray { get; init; }

    /// <summary>What Windows Forms' scaling changes of a control besides its bounds, as laid out; none for what is no control.</summary>
    public DesignScaling? Scaling { get; init; }
}

/// <summary>A control's values Windows Forms scales with its font, or its holder's: its margin and padding (left, top, right,
/// bottom), its least and most sizes (width, height), and a container's scale dimensions now (its font's, or the screen's).</summary>
public sealed record DesignScaling(IReadOnlyList<int> Margin, IReadOnlyList<int> Padding, IReadOnlyList<int> Least, IReadOnlyList<int> Most)
{
    /// <summary>The width and height it scales by (its AutoScaleDimensions as they are now); none for no container.</summary>
    public IReadOnlyList<float>? Dimensions { get; init; }

    /// <summary>How much its window adds round its client area, across and down, which scaling leaves as it is.</summary>
    public IReadOnlyList<int>? Border { get; init; }

    /// <summary>It keeps its width, or its height, as its form scales (an AutoSize text box its height).</summary>
    public bool FixedWidth { get; init; }

    public bool FixedHeight { get; init; }
}

/// <summary>Where a strip or a menu keeps its items: its collection's property, and the type (its full name) one typed on the
/// form is made of, the kind it is given most.</summary>
public sealed record DesignItems(string Collection, string Usual);

/// <summary>A menu open in the design: the item or the context menu whose it is, its size in the form's units, its picture as
/// Windows Forms draws it, and its items' places in it.</summary>
public sealed record DesignMenu(string Owner, double Width, double Height, byte[] Png, IReadOnlyList<DesignMenuItem> Items);

/// <summary>A place where an item's text is typed, as Windows Forms lays the item out: the component it is for, its box (in the
/// frame on a strip, in the menu's picture in a menu), where in that its text stands, and how the text looks there.</summary>
public sealed record DesignField(string Owner, DesignBounds At, DesignBounds Text, DesignLook Look);

/// <summary>How a text looks on a form: the ground drawn under it, its colour and the one Windows Forms has for text that is off,
/// each with its alpha first, and its font, its em in the form's units.</summary>
public sealed record DesignLook(uint Ground, uint Text, uint Faint, string Font, double Size, bool Bold, bool Italic);

/// <summary>An item of an open menu, by its field, where it stands in the menu.</summary>
public sealed record DesignMenuItem(string Field, DesignBounds At);

/// <summary>A place and a size in whole pixels: a control's in its holder's client area, a strip's item's in its strip.</summary>
public sealed record DesignBounds(int X, int Y, int Width, int Height);

/// <summary>A line a control's designer snaps by, as Windows Forms' designers give it: its kind (an edge, Left, Right, Top or
/// Bottom; its text's Baseline; a margin's or a padding's Vertical or Horizontal), where it lies in the frame (across for a
/// line of Left, Right or Vertical, down for the rest), and which margin or padding it stands for (none for the rest).</summary>
public sealed record DesignSnap(string Type, int At, string? Filter = null);

/// <summary>What the designer could not make of a statement (by its place in the list sent) or of the form as a whole.</summary>
public sealed record DesignNote(DesignerSaid Message, int? Statement = null);

/// <summary>Words the designer says for a person to read, made by <see cref="DesignerSays"/>: their English, which any reader
/// takes as it is (an agent, a log), and their key in Core's FormDesignerWords with its arguments, which the window says in
/// the person's language; no key for words said as written (Windows Forms' own, a program's, a name).</summary>
public sealed partial record DesignerSaid(
    [property: VerbatimWords("the designer's own English, another program's words, said as written where this build's resources lack their key")] string English,
    string? Key = null, IReadOnlyList<DesignerSaidArgument>? Arguments = null);

/// <summary>An argument of <see cref="DesignerSaid"/> by its name in the words' pattern: a number, or text as written.</summary>
public sealed record DesignerSaidArgument(string Name, string? Text = null, double? Number = null);

/// <summary>The designer's wire: its answers' type and how one is written.</summary>
public static class FormDesignWire
{
    public static JsonTypeInfo<FormDesignReply> Reply { get; } = PeerJson.Of<FormDesignReply>();

    /// <summary>Statements of designer code as Hot Reload hands them to a running app's inspector.</summary>
    public static JsonTypeInfo<List<DesignerStatement>> Statements { get; } = PeerJson.Of<List<DesignerStatement>>();

    /// <summary>An answer written as its line, whole, whichever thread answers.</summary>
    public static void Answer(TextWriter protocol, FormDesignReply reply)
    {
        string line = JsonSerializer.Serialize(reply, Reply);
        lock (protocol)
        {
            protocol.WriteLine(line);
        }
    }
}
