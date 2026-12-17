using System.Globalization;
using System.Text.Json.Serialization.Metadata;

// Windows Forms' own facts as its design surface gives them, captured on Windows by its designer
// (Passenger.WinFormsDesigner --capture, just winforms-data) and carried for a design drawn where no Windows Forms runs.
// Compiled into Core and, as a linked file, into the designer that captures them.
namespace Passenger.Core;

/// <summary>What the carried facts hold in place of the day and the moment they were captured at: a component made takes its
/// own (a date picker's value, a calendar's day), which its properties list wherever and whenever they are read.</summary>
public static class CapturedTimes
{
    private const string Today = "(today)";

    private const string Now = "(now)";

    /// <summary>A value's invariant text as carried: a date or a moment of the capture's own days (from <paramref name="began"/>
    /// to <paramref name="now"/>) by its mark, any other text as it is.</summary>
    public static string Kept(string type, string text, DateTime began, DateTime now) => type switch
    {
        "DateTime" when DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime at) && at.Date >= began.Date && at.Date <= now.Date =>
            at.TimeOfDay == TimeSpan.Zero ? Today : Now,
        "SelectionRange" => string.Join(", ", text.Split(',', StringSplitOptions.TrimEntries).Select(d => Kept("DateTime", d, began, now))),
        _ => text,
    };

    /// <summary>A carried value's invariant text as a component made now has it: today's date and this minute where it is
    /// marked.</summary>
    public static string Read(string text, DateTime now) => !text.Contains('(', StringComparison.Ordinal) ? text
        : text.Replace(Today, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace(Now, now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMinute)).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
}

/// <summary>What Windows Forms' design surface says of its own kinds of component, at the version of Windows Forms it ran
/// on: each kind its Toolbox offers, each kind those make with them (a tab control's pages, a strip's items), and the two
/// roots a design has (a form, a user control). Values are written as their type converters write them in the invariant
/// culture, types by their full names, as a qualified file names them. What belongs to the machine captured on is left out: its
/// day (<see cref="CapturedTimes"/>) and its cultures, which the machine drawing lists its own of; the fonts a font's Name
/// offers are Windows 11's own, which a form runs on.</summary>
public sealed record FormFacts(string Version)
{
    public IReadOnlyList<KindFacts> Kinds { get; init; } = [];

    /// <summary>A form and a user control as a design's root.</summary>
    public IReadOnlyList<KindFacts> Roots { get; init; } = [];

    /// <summary>The Toolbox's items, in the order Windows Forms' designer lists them.</summary>
    public IReadOnlyList<ToolboxEntry> Toolbox { get; init; } = [];

    /// <summary>Each colour Windows Forms names (a system colour as Windows gives it), alpha first, by its name.</summary>
    public IReadOnlyDictionary<string, uint> Colours { get; init; } = new Dictionary<string, uint>();

    /// <summary>The sizes Windows gives a window's parts at 96 DPI, by their names: a form's title bar's height
    /// (<c>Caption</c>), and how much wider and taller a form is than its client area for each border style
    /// (<c>Border.Sizable.Width</c>).</summary>
    public IReadOnlyDictionary<string, int> Metrics { get; init; } = new Dictionary<string, int>();
}

/// <summary>A kind of component as Windows Forms' design surface has it (its type's full name with its assembly's): the name
/// a new one takes there, the types it is (its bases, nearest first, and its interfaces), how the Toolbox makes one (none
/// for a kind made only with another), how a collection's editor makes each item it takes, what a localizable form's .resx
/// keeps of it, its properties and events as the property grid lists them for one just made, those of its properties that
/// take its holder's value until set, and its default event.</summary>
public sealed record KindFacts(string Type)
{
    public string? Field { get; init; }

    public IReadOnlyList<string> Bases { get; init; } = [];

    public IReadOnlyList<string> Interfaces { get; init; } = [];

    public ToolboxMaking? Making { get; init; }

    /// <summary>Its Toolbox picture where the Toolbox lists it not (a base, a part): the picture a project's own type built on
    /// it is offered with.</summary>
    public byte[]? Png { get; init; }

    public IReadOnlyList<ItemFacts> Items { get; init; } = [];

    public LocalizedKind? Localized { get; init; }

    public IReadOnlyList<DesignProperty> Properties { get; init; } = [];

    public IReadOnlyList<EventFacts> Events { get; init; } = [];

    public IReadOnlyList<string> Follows { get; init; } = [];

    public string? DefaultEvent { get; init; }

    /// <summary>The properties it gives the controls it extends (a tool tip's ToolTip), as a button lists them; none for no
    /// provider of any.</summary>
    public IReadOnlyList<DesignProperty> Gives { get; init; } = [];

    /// <summary>It gives them to a design's root too.</summary>
    public bool GivesRoot { get; init; }

    public bool Control { get; init; }

    /// <summary>The size a new one has before its code gives it one (its DefaultSize); none for a kind no constructor of no
    /// arguments makes, or no control.</summary>
    public int[]? Size { get; init; }

    /// <summary>What a control's window adds round its client area (its border, as its window styles make it), its width and
    /// height, which scaling keeps: as made under the empty name, and by each BorderStyle it may take; none for no control.</summary>
    public IReadOnlyDictionary<string, int[]>? Adornments { get; init; }

    /// <summary>Its width, or its height, is its own, which scaling leaves (its control styles FixedWidth and FixedHeight).</summary>
    public bool FixedWidth { get; init; }

    public bool FixedHeight { get; init; }


    public bool Holds { get; init; }
}

/// <summary>An item of a type (its full name with its assembly's) a kind's collection (its property's name) takes, and how its
/// collection's editor makes one (<see cref="ToolboxMaking"/>; none where it makes none).</summary>
public sealed record ItemFacts(string Collection, string Type)
{
    public ToolboxMaking? Making { get; init; }
}

/// <summary>An event as the property grid lists it, its handler's types by their full names: its delegate's, what a handler
/// returns (<c>void</c>) and each parameter's, with its name and whether its type is annotated nullable.</summary>
public sealed record EventFacts(string Name, string Category)
{
    public string? Description { get; init; }

    public string? Delegate { get; init; }

    public string? Returns { get; init; }

    public IReadOnlyList<ParameterFacts> Parameters { get; init; } = [];
}

/// <summary>How Windows draws and measures a face's text at a size in pixels (96 DPI) and a style, as GDI lays it out: its
/// height, ascent, descent and leadings, its average character width, each character's advance in whole pixels (by the
/// ranges <see cref="TextFacts.Ranges"/> names, in order), and the extents of sample strings as Windows Forms measures
/// them, with its padding and with none.</summary>
public sealed record FaceFacts(string Face, int Pixels, string Style)
{
    public int Height { get; init; }

    public int Ascent { get; init; }

    public int Descent { get; init; }

    public int InternalLeading { get; init; }

    public int ExternalLeading { get; init; }

    public int AverageWidth { get; init; }

    public IReadOnlyList<int> Advances { get; init; } = [];

    /// <summary>The pairs of characters TextRenderer moves closer or apart (each first, second and the change in pixels), as
    /// it measures each pair of the printable characters.</summary>
    public IReadOnlyList<int[]> Kerning { get; init; } = [];

    public IReadOnlyList<SampleFacts> Samples { get; init; } = [];

    /// <summary>The height Windows gives a combo box of the face whose text can be typed in (DropDown), whatever its code
    /// sets.</summary>
    public int ComboHeight { get; init; }

    /// <summary>The height Windows gives a combo box of the face whose text is only chosen (DropDownList).</summary>
    public int ComboListHeight { get; init; }

    /// <summary>The width Windows Forms scales a form by in the face (its font's auto-scale width): the average of the Latin
    /// letters' extent, rounded, for a face of variable pitch, else the face's average character width.</summary>
    public int ScaleWidth { get; init; }
}

/// <summary>A sample string's extent as Windows Forms measures it: with its default padding, with none, and as GDI's own text
/// extent gives it.</summary>
public sealed record SampleFacts(string Text, int Width, int Height, int Unpadded, int Extent);

/// <summary>Faces' text as Windows measures it, each character's advance listed over these ranges of code points (first,
/// last), in order.</summary>
public sealed record TextFacts(IReadOnlyList<int[]> Ranges)
{
    public IReadOnlyList<FaceFacts> Faces { get; init; } = [];

    /// <summary>Each face's family in each style as GDI+ reads it, of which a font's height in Windows Forms is made.</summary>
    public IReadOnlyList<FamilyFacts> Families { get; init; } = [];
}

/// <summary>A face's family in a style as GDI+ reads it, in the font's design units: its em's height and its lines' spacing.</summary>
public sealed record FamilyFacts(string Face, string Style, int EmHeight, int LineSpacing);

/// <summary>The carried facts' types as JSON reads and writes them.</summary>
public static class FormFactsWire
{
    public static JsonTypeInfo<FormFacts> Facts { get; } = PeerJson.Of<FormFacts>();

    public static JsonTypeInfo<TextFacts> Text { get; } = PeerJson.Of<TextFacts>();
}
