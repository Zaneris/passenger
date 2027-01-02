namespace Passenger.Win32;

/// <summary>Which of the things in a program's windows one is: the window it is in, and its way from there by its place among what each holds, as "2/0"; the window
/// itself has none.</summary>
internal readonly record struct SaidKey(nint Window, string Way);

/// <summary>One thing of a window as who reads the screen is told of it: what it says of itself (Windows Forms' accessible objects, an app's own with them), read on
/// the program's thread and handed over as a value, so that no code of the program's runs where a reader asks.</summary>
/// <param name="Kind">What it is, by UI Automation's number (<see cref="SaidKinds"/>).</param>
internal sealed record Said(SaidKey Key, int Kind, string Name)
{
    public string? Value { get; init; }

    /// <summary>In a field a person types in: where the caret stands in its value, and what is chosen there; null where it says neither, as a password's.</summary>
    public (int Caret, int Start, int End)? Stands { get; init; }

    public SaidStates States { get; init; }

    /// <summary>Where it is on what the system shows of its top window.</summary>
    public Rect Place { get; init; }

    public string Help { get; init; } = string.Empty;

    /// <summary>The keys that do it or lead to it, as "Ctrl+N" or "Alt+O".</summary>
    public string Keys { get; init; } = string.Empty;

    /// <summary>What is done as it is pressed, in words; empty where nothing is.</summary>
    public string Does { get; init; } = string.Empty;

    /// <summary>Whether a person can tick it, as a row or a cell with a box before it; its states say whether it is.</summary>
    public bool Ticks { get; init; }

    /// <summary>Its place among what its list holds, from 1, and how many there are; 0 where it is in none.</summary>
    public (int At, int Of) Among { get; init; }

    public IReadOnlyList<Said> Inside { get; init; } = [];

    public bool Is(SaidStates state) => (States & state) != 0;

    /// <summary>It and all there is in it.</summary>
    public IEnumerable<Said> All() => Inside.SelectMany(each => each.All()).Prepend(this);
}

/// <summary>What Windows says of a thing's state (STATE_SYSTEM_), by its own numbers.</summary>
[Flags]
internal enum SaidStates
{
    None = 0,
    Unavailable = 0x1,
    Selected = 0x2,
    Focused = 0x4,
    Pressed = 0x8,
    Checked = 0x10,
    Mixed = 0x20,
    ReadOnly = 0x40,
    Default = 0x100,
    Expanded = 0x200,
    Collapsed = 0x400,
    Invisible = 0x8000,
    Offscreen = 0x10000,
    Focusable = 0x100000,
    Selectable = 0x200000,
    Protected = 0x20000000,
}

/// <summary>What a thing is, by UI Automation's numbers (UIA_…ControlTypeId).</summary>
internal static class SaidKinds
{
    public const int Button = 50000, Calendar = 50001, CheckBox = 50002, ComboBox = 50003, Edit = 50004, Link = 50005, Image = 50006, ListItem = 50007, List = 50008, Menu = 50009, MenuBar = 50010, MenuItem = 50011,
        ProgressBar = 50012, Radio = 50013, ScrollBar = 50014, Slider = 50015, Spinner = 50016, StatusBar = 50017, Tab = 50018, TabItem = 50019, Text = 50020, ToolBar = 50021, ToolTip = 50022, Tree = 50023, TreeItem = 50024,
        Custom = 50025, Group = 50026, Thumb = 50027, DataGrid = 50028, DataItem = 50029, Document = 50030, SplitButton = 50031, Window = 50032, Pane = 50033, Header = 50034, HeaderItem = 50035, Table = 50036, TitleBar = 50037,
        Separator = 50038;

    /// <summary>What a role of Windows' older way (ROLE_SYSTEM_) is, for what says no more of itself.</summary>
    public static int Of(int role) => role switch
    {
        0x1 => TitleBar, 0x2 => MenuBar, 0x3 => ScrollBar, 0x4 or 0x27 => Thumb, 0x8 or 0x9 or 0x12 => Window, 0xB => Menu, 0xC => MenuItem, 0xD => ToolTip, 0xF => Document, 0x14 => Group, 0x15 => Separator, 0x16 => ToolBar,
        0x17 => StatusBar, 0x18 => Table, 0x19 or 0x1A => Header, 0x1C or 0x1D => DataItem, 0x1E => Link, 0x21 => List, 0x22 => ListItem, 0x23 => Tree, 0x24 => TreeItem, 0x25 => TabItem, 0x28 => Image, 0x29 => Text, 0x2A => Edit,
        0x2B => Button, 0x2C => CheckBox, 0x2D => Radio, 0x2E => ComboBox, 0x30 => ProgressBar, 0x33 => Slider, 0x34 => Spinner, 0x38 or 0x39 or 0x3A => Button, 0x3C => Tab, 0x3E => SplitButton, _ => Pane,
    };
}
