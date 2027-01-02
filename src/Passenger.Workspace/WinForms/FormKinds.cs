using System.Globalization;
using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>A Toolbox kind as the classic designer makes a new one of it on a form in its default font (Segoe UI 9 at 96
/// DPI): its size (none where it writes none), the properties its designer sets (its Text its name, its system colour,
/// its formatting), whether it is made between an initialization's brackets, and whether it sizes itself, which has its
/// holder lay it out once its layout resumes. Read from what Windows Forms' own designers write, which the Windows tests
/// hold the model to.</summary>
public sealed record FormKind(string Type, int Width, int Height)
{
    /// <summary>Its name is its Text (or the property <see cref="TextIs"/> names).</summary>
    public bool Texted { get; init; }

    /// <summary>The property its name is given to where it is <see cref="Texted"/>: a dialog's FileName.</summary>
    public string TextIs { get; init; } = "Text";

    /// <summary>It stands in the component tray alone, in no holder, with no place, tab index or name of its own (a timer), but
    /// a context menu's name and measured size.</summary>
    public bool Tray { get; init; }

    /// <summary>It is made in the form's container of components, which disposes of it with the form.</summary>
    public bool Contained { get; init; }

    /// <summary>The component tray shows it, its place there kept in the form's .resx (every tray kind, and a strip).</summary>
    public bool Trayed { get; init; }

    /// <summary>Its holder's layout docks it by default (a strip), placing and sizing it.</summary>
    public bool Docks { get; init; }

    /// <summary>It is the form's main menu where the form has none.</summary>
    public bool Main { get; init; }

    /// <summary>It is made and set up between BeginInit and EndInit (ISupportInitialize).</summary>
    public bool Initialized { get; init; }

    /// <summary>It sizes itself by default (AutoSize), so its holder performs its layout as it resumes it.</summary>
    public bool Sizing { get; init; }

    /// <summary>It is a container that controls may be added to, placed where they are put.</summary>
    public bool Holds { get; init; }

    /// <summary>It writes no Size.</summary>
    public bool Unsized { get; init; }

    /// <summary>Its Size is what the drawing measures of it (its text's, in its font), its kind's own but a stand-in.</summary>
    public bool Measured { get; init; }

    /// <summary>How many tab pages it is made with, each placed and sized by its tab control's layout.</summary>
    public int Pages { get; init; }

    /// <summary>It fills its holder where nothing else there stands undocked, placed and sized by the holder's layout, its
    /// splitter where its first panel's layout ends (a split container's AutoDock).</summary>
    public bool Fills { get; init; }

    /// <summary>It suspends and resumes its own layout around the sections, as what holds controls of its own does.</summary>
    public bool Suspends { get; init; }

    /// <summary>The other properties its designer sets, as full type names write them, in no order.</summary>
    public IReadOnlyList<(string Property, DesignerValue Value)> Set { get; init; } = [];

    /// <summary>Statements its designer writes of its collections (a table's columns and rows), each a method and its
    /// argument, in order.</summary>
    public IReadOnlyList<(string Method, DesignerValue Argument)> Calls { get; init; } = [];
}

/// <summary>The Toolbox kinds the design's model makes itself (<see cref="FormKind"/>), by their types' full names, what its
/// layout decides (a size to its text, a split container's filling its holder, a strip's docked place, a tab control's
/// pages, a place in the component tray) measured by the drawing.</summary>
public static class FormKinds
{
    private const string Forms = "System.Windows.Forms.";

    private static DesignerValue Truth(bool truth) => new(DesignerValueKinds.Literal) { Type = "bool", Text = truth ? "true" : "false" };

    private static DesignerValue Member(string type, string member) => new(DesignerValueKinds.Name) { Name = $"{type}.{member}" };

    /// <summary>A table's column or row style of half its room.</summary>
    private static DesignerValue Half(string style) => new(DesignerValueKinds.New)
    {
        Type = Forms + style,
        Arguments = [Member(Forms + "SizeType", "Percent"), new DesignerValue(DesignerValueKinds.Literal) { Type = "float", Text = "50" }],
    };

    private static readonly (string Property, DesignerValue Value) Formatting = ("FormattingEnabled", Truth(true));

    public static IReadOnlyDictionary<string, FormKind> All { get; } = new Dictionary<string, FormKind>(StringComparer.Ordinal)
    {
        [Forms + "Button"] = new(Forms + "Button", 75, 23) { Texted = true, Set = [("UseVisualStyleBackColor", Truth(true))] },
        [Forms + "CheckBox"] = new(Forms + "CheckBox", 82, 19) { Texted = true, Sizing = true, Measured = true, Set = [("AutoSize", Truth(true)), ("UseVisualStyleBackColor", Truth(true))] },
        [Forms + "CheckedListBox"] = new(Forms + "CheckedListBox", 120, 94) { Set = [Formatting] },
        [Forms + "Label"] = new(Forms + "Label", 38, 15) { Texted = true, Sizing = true, Measured = true, Set = [("AutoSize", Truth(true))] },
        [Forms + "LinkLabel"] = new(Forms + "LinkLabel", 60, 15) { Texted = true, Sizing = true, Measured = true, Set = [("AutoSize", Truth(true)), ("TabStop", Truth(true))] },
        [Forms + "RadioButton"] = new(Forms + "RadioButton", 94, 19)
        {
            Texted = true, Sizing = true, Measured = true, Set = [("AutoSize", Truth(true)), ("TabStop", Truth(true)), ("UseVisualStyleBackColor", Truth(true))],
        },
        [Forms + "ComboBox"] = new(Forms + "ComboBox", 121, 23) { Set = [Formatting] },
        [Forms + "DateTimePicker"] = new(Forms + "DateTimePicker", 200, 23),
        [Forms + "DomainUpDown"] = new(Forms + "DomainUpDown", 120, 23) { Texted = true },
        [Forms + "ListBox"] = new(Forms + "ListBox", 120, 94) { Set = [Formatting] },
        [Forms + "ListView"] = new(Forms + "ListView", 121, 97) { Set = [("UseCompatibleStateImageBehavior", Truth(false))] },
        [Forms + "MaskedTextBox"] = new(Forms + "MaskedTextBox", 100, 23) { Sizing = true },
        [Forms + "MonthCalendar"] = new(Forms + "MonthCalendar", 0, 0) { Unsized = true },
        [Forms + "NumericUpDown"] = new(Forms + "NumericUpDown", 120, 23) { Initialized = true },
        [Forms + "PictureBox"] = new(Forms + "PictureBox", 100, 50) { Initialized = true, Set = [("TabStop", Truth(false))] },
        [Forms + "ProgressBar"] = new(Forms + "ProgressBar", 100, 23),
        [Forms + "RichTextBox"] = new(Forms + "RichTextBox", 100, 96) { Set = [("Text", new DesignerValue(DesignerValueKinds.Literal) { Type = "string", Text = string.Empty })] },
        [Forms + "TextBox"] = new(Forms + "TextBox", 100, 23) { Sizing = true },
        [Forms + "TreeView"] = new(Forms + "TreeView", 121, 97),
        [Forms + "TrackBar"] = new(Forms + "TrackBar", 104, 45) { Initialized = true, Sizing = true },
        [Forms + "HScrollBar"] = new(Forms + "HScrollBar", 80, 17),
        [Forms + "VScrollBar"] = new(Forms + "VScrollBar", 17, 80),
        [Forms + "Panel"] = new(Forms + "Panel", 200, 100) { Holds = true },
        [Forms + "GroupBox"] = new(Forms + "GroupBox", 200, 100) { Texted = true, Holds = true, Set = [("TabStop", Truth(false))] },
        [Forms + "FlowLayoutPanel"] = new(Forms + "FlowLayoutPanel", 200, 100) { Holds = true },
        [Forms + "TabControl"] = new(Forms + "TabControl", 200, 100) { Holds = true, Pages = 2, Suspends = true, Set = [("SelectedIndex", FormModel.Number(0))] },
        [Forms + "SplitContainer"] = new(Forms + "SplitContainer", 150, 100) { Texted = true, Initialized = true, Fills = true, Suspends = true },
        [Forms + "MenuStrip"] = new(Forms + "MenuStrip", 0, 0) { Texted = true, Sizing = true, Docks = true, Trayed = true, Main = true },
        [Forms + "ToolStrip"] = new(Forms + "ToolStrip", 0, 0) { Texted = true, Sizing = true, Docks = true, Trayed = true },
        [Forms + "StatusStrip"] = new(Forms + "StatusStrip", 0, 0) { Texted = true, Sizing = true, Docks = true, Trayed = true },
        [Forms + "ContextMenuStrip"] = new(Forms + "ContextMenuStrip", 0, 0) { Tray = true, Trayed = true, Contained = true, Measured = true },
        [Forms + "Timer"] = new(Forms + "Timer", 0, 0) { Tray = true, Trayed = true, Contained = true },
        [Forms + "ToolTip"] = new(Forms + "ToolTip", 0, 0) { Tray = true, Trayed = true, Contained = true },
        [Forms + "NotifyIcon"] = new(Forms + "NotifyIcon", 0, 0) { Tray = true, Trayed = true, Contained = true, Texted = true, Set = [("Visible", Truth(true))] },
        [Forms + "ImageList"] = new(Forms + "ImageList", 0, 0)
        {
            Tray = true, Trayed = true, Contained = true,
            Set = [("ColorDepth", Member(Forms + "ColorDepth", "Depth32Bit")), ("ImageSize", FormModel.Pair("System.Drawing.Size", 16, 16)), ("TransparentColor", Member("System.Drawing.Color", "Transparent"))],
        },
        [Forms + "BindingSource"] = new(Forms + "BindingSource", 0, 0) { Tray = true, Trayed = true, Contained = true, Initialized = true },
        [Forms + "ErrorProvider"] = new(Forms + "ErrorProvider", 0, 0)
        {
            Tray = true, Trayed = true, Contained = true, Initialized = true, Set = [("ContainerControl", new DesignerValue(DesignerValueKinds.Name) { Name = FormModel.This })],
        },
        [Forms + "HelpProvider"] = new(Forms + "HelpProvider", 0, 0) { Tray = true, Trayed = true },
        [Forms + "OpenFileDialog"] = new(Forms + "OpenFileDialog", 0, 0) { Tray = true, Trayed = true, Texted = true, TextIs = "FileName" },
        [Forms + "SaveFileDialog"] = new(Forms + "SaveFileDialog", 0, 0) { Tray = true, Trayed = true },
        [Forms + "ColorDialog"] = new(Forms + "ColorDialog", 0, 0) { Tray = true, Trayed = true },
        [Forms + "FontDialog"] = new(Forms + "FontDialog", 0, 0) { Tray = true, Trayed = true },
        [Forms + "FolderBrowserDialog"] = new(Forms + "FolderBrowserDialog", 0, 0) { Tray = true, Trayed = true },
        [Forms + "PageSetupDialog"] = new(Forms + "PageSetupDialog", 0, 0) { Tray = true, Trayed = true },
        [Forms + "PrintDialog"] = new(Forms + "PrintDialog", 0, 0) { Tray = true, Trayed = true, Set = [("UseEXDialog", Truth(true))] },
        [Forms + "TableLayoutPanel"] = new(Forms + "TableLayoutPanel", 200, 100)
        {
            Holds = true,
            Set = [("ColumnCount", FormModel.Number(2)), ("RowCount", FormModel.Number(2))],
            Calls = [("ColumnStyles.Add", Half("ColumnStyle")), ("ColumnStyles.Add", Half("ColumnStyle")), ("RowStyles.Add", Half("RowStyle")), ("RowStyles.Add", Half("RowStyle"))],
        },
        [Forms + "DataGridView"] = new(Forms + "DataGridView", 240, 150)
        {
            Texted = true, Initialized = true,
            Set = [("ColumnHeadersHeightSizeMode", Member(Forms + "DataGridViewColumnHeadersHeightSizeMode", "AutoSize"))],
        },
    };

    /// <summary>The kind the model makes of a Toolbox item, by its type's name with its assembly's as the Toolbox names it;
    /// null for one it does not make itself.</summary>
    public static FormKind? Named(string typed) => All.GetValueOrDefault(typed.Split(',')[0].Trim().Replace('+', '.'));

    /// <summary>A tab control's page's type, by its full name.</summary>
    public const string TabPage = Forms + "TabPage";

    /// <summary>The kinds docked by default though their code says nothing of it (a menu, a tool strip, a status strip), by
    /// their types as written.</summary>
    public static bool DocksItself(string? written) =>
        written is not null && ((string[])["MenuStrip", "ToolStrip", "StatusStrip"]).Any(t => written == t || written == Forms + t);

    /// <summary>The kinds that size themselves by default though their code says nothing of it, by their types' full names.</summary>
    public static bool SizesItself(string? written) => written is not null && All.Values.Any(k => k.Sizing && (k.Type == written || k.Type.EndsWith("." + written, StringComparison.Ordinal)));

    /// <summary>The namespaces besides Windows Forms' whose own type of a Toolbox kind's name a using would bring too.</summary>
    private static readonly Dictionary<string, string[]> Clashing = new(StringComparer.Ordinal)
    {
        ["Timer"] = ["System.Threading", "System.Timers"],
    };

    /// <summary>A type by its full name as the file names it: whole in a qualified file, else by its name alone where the
    /// file's usings bring its namespace and no other type of that name.</summary>
    public static Func<string, string> Spelling(bool qualified, IReadOnlyCollection<string> usings) => full =>
    {
        int dot = full.LastIndexOf('.');
        if (qualified || dot < 0)
        {
            return full;
        }
        string name = full[(dot + 1)..];
        return usings.Contains(full[..dot]) && !(Clashing.TryGetValue(name, out string[]? others) && others.Any(usings.Contains)) ? name : full;
    };

    /// <summary>A strip's item's name from what was typed for it, as Windows Forms' designer names one: its words joined, each but
    /// the first with a capital, and its type's name after them ("Save &amp;As..." is saveAsToolStripMenuItem), with the first
    /// number no component of the form has where one has that name; its type's alone (<see cref="NameFor(string, IEnumerable{string}, FormCode)"/>)
    /// for a text no name begins with.</summary>
    public static string NameFor(string written, IEnumerable<string> taken, string? text, FormCode? code = null)
    {
        code ??= Plain;
        string joined = string.Concat((text ?? string.Empty).Replace("&", string.Empty, StringComparison.Ordinal).Split([.. (text ?? string.Empty).Where(c => !char.IsLetterOrDigit(c))], StringSplitOptions.RemoveEmptyEntries)
            .Select((word, i) => i == 0 ? code.Cased(word) : char.ToUpperInvariant(word[0]) + word[1..]));
        if (joined.Length == 0 || !char.IsLetter(joined[0]))
        {
            return NameFor(written, taken, code);
        }
        string name = joined + written[(written.LastIndexOf('.') + 1)..];
        HashSet<string> names = new(taken, code.Names);
        return !names.Contains(name) ? name : Enumerable.Range(1, names.Count + 1).Select(n => name + n.ToString(CultureInfo.InvariantCulture)).First(n => !names.Contains(n));
    }

    private static readonly FormCode Plain = new(false, new HashSet<string>());

    /// <summary>The kinds of item a strip or a menu takes, its usual one (by its type's full name) first, the rest as given.</summary>
    public static IReadOnlyList<string> UsualFirst(string? usual, IReadOnlyList<string> kinds) => [.. kinds.OrderBy(k => k.Split(',')[0] == usual ? 0 : 1)];

    /// <summary>A new component's name as the designer names one: its type's name with its first letter lower (Visual Basic's upper), and the first
    /// number from 1 no component of the form has.</summary>
    private static string NameFor(string written, IEnumerable<string> taken, FormCode code)
    {
        string type = written[(written.LastIndexOf('.') + 1)..];
        string stem = code.Cased(type);
        HashSet<string> names = new(taken, code.Names);
        for (int number = 1; ; number++)
        {
            string name = stem + number.ToString(CultureInfo.InvariantCulture);
            if (!names.Contains(name))
            {
                return name;
            }
        }
    }
}
