using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The theme's parts that Windows 11's dark theme draws in colors of its own, as Windows showed them of a form that is dark by
/// its own word. What it leaves light there (a text box's edge, a date box) is so here too.</summary>
internal static class DarkParts
{
    /// <summary>The theme Windows Forms gives most controls of a dark app.</summary>
    public const string ThemeOfControls = "DarkMode_Explorer";

    /// <summary>What text, a control's ground, its edge, a page's line and a list's titles are drawn in.</summary>
    public const uint Ink = 0xFFDEDEDE, OffInk = 0xFF6D6D6D, Ground = 0xFF333333, Edge = 0xFF9B9B9B, PageLine = 0xFF000000, Titles = 0xFF191919, TitlesLine = 0xFF636363;

    /// <summary>A scroll bar's ground, a chevron, and the ground of the button it stands on.</summary>
    public const uint Bar = 0xFF171717, Chevron = 0xFFAEAEAE, OffChevron = 0xFF545454, ButtonGround = 0xFF383838;

    /// <summary>The words on a button, and the arrows of a scroll bar and of one that has nowhere to go.</summary>
    public const uint ButtonInk = 0xFFFFFFFF, Arrow = 0xFFCDCDCD, OffArrow = 0xFF505050;

    /// <summary>What a list's groups are titled in, the line beside a title, and the two lines each column ends with. Windows 11's own titles are as hard to read in the dark, and they are kept so.</summary>
    public const uint GroupInk = 0xFF1E3287, GroupLine = 0xFF2D2D2D, ColumnEnd = 0xFF515151, BesideColumn = 0xFF2E3741, ColumnInChosen = 0x1FFFFFFF;

    /// <summary>One chosen in a list or a tree: its ground and its edge, with the keys there and with them elsewhere.</summary>
    public static (uint Ground, uint Edge) Chosen(bool inTree, bool hasKeys) => (inTree, hasKeys) switch
    {
        (true, true) => (0xFF626262, 0xFF60CDFF), (true, false) => (Ground, 0xFF3D3D3D), (false, true) => (0xFF28445B, 0xFF0078D4), _ => (0xFF2B2B2B, 0xFF1D1D1D),
    };

    /// <summary>What marks a box or a round one: its ground and its ring where it is on, and where it is not.</summary>
    private static readonly MarkColors Marks = new(On: [0xFF60CDFF, 0xFF5BBDE9, 0xFF55ACD4, 0xFF4A4A4A], Ring: [0xFFAAAAAA, 0xFFAAAAAA, 0xFF4A4A4A, 0xFF4A4A4A], Ground: [0xFF242424, 0xFF313131, 0xFF373737, 0xFF282828], Sign: [0xFF000000, 0xFF000000, 0x80000000, 0xFF868686]);

    /// <summary>A button's or a closed list's ground at rest, under the pointer, pressed and greyed; a title's the first three.</summary>
    private static readonly uint[] Grounds = [Ground, 0xFF454545, 0xFF666666, Ground], TitleGrounds = [Titles, 0xFF434343, 0xFF838383];

    /// <summary>The mark on a button that drops a list down, in the same four states.</summary>
    private static readonly uint[] DropMarks = [Chevron, Ink, 0xFFB7B7B7, OffChevron];

    /// <summary>Draws a part, or says that the dark theme has none of its own there.</summary>
    public static bool Draws(SKCanvas canvas, string windowClass, int part, int state, SKRect at)
    {
        const int Push = 1, Radio = 2, Check = 3, Border = 4, ReadOnly = 5, Drop = 1, DropRight = 6, DropLeft = 7, Cue = 8, Row = 9, LinkArrow = 7, DropMark = 11, Hot = 2, Pressed = 3, Disabled = 4, Pane = 9, Branch = 2, HotBranch = 4, SortArrow = 4, TitleDrop = 5, TitleOverflow = 7;
        // A state past those a part has looks as it does at rest.
        int four = state is >= 1 and <= Disabled ? state - 1 : 0;
        switch (windowClass)
        {
            case "BUTTON" when part == Push:
                // From the fifth on it is the default one, in as many shades of being so.
                uint edge = state == Disabled ? 0xFF404040 : state > Disabled ? ButtonInk : Edge;
                at.Inflate(-1, -1);
                Shapes.Rounded(canvas, at, 4, state > Disabled ? Ground : Grounds[four], edge, state == Disabled ? edge : state > Disabled ? 0xFFE5E5E5 : 0xFF8B8B8B);
                return true;
            case "BUTTON" when part is Radio or Check:
                PartDrawing.Mark(canvas, part == Radio, part == Radio && state > 2 * Disabled ? 1 : state, at, Marks);
                return true;
            case "BUTTON" when part == LinkArrow:
                uint arrow = state switch { Hot => 0xFF074AE5, Pressed => 0xFF062073, Disabled => 0xFFCCCCCC, _ => 0xFF0078D7 };
                (float middle, float level) = (MathF.Round(at.MidX), at.MidY + 2.2f);
                Shapes.Line(canvas, arrow, 1.7f, [new(middle - 8, level), new(middle + 8, level)]);
                Shapes.Line(canvas, arrow, 1.6f, [new(middle + 2, level - 6), new(middle + 8, level), new(middle + 2, level + 6)]);
                return true;
            case "BUTTON" when part == DropMark:
                Shapes.Box(canvas, at, ButtonInk, PageLine);
                return true;
            case "COMBOBOX" when part is Drop or DropRight or DropLeft:
                if (part == Drop)
                {
                    Shapes.Box(canvas, at, Grounds[four], state == Disabled ? 0xFF404040 : Edge);
                }
                else if (state is Hot or Pressed)
                {
                    Shapes.Box(canvas, at, Grounds[four], state == Hot ? 0xFFC8C8C8 : ButtonInk);
                }
                Shapes.Chevron(canvas, PartDrawing.Middle(at), DropMarks[four], 1.1f);
                return true;
            case "COMBOBOX" when part is Cue or Row:
                Shapes.Box(canvas, at, (part, state) switch { (Row, 1) => ButtonGround, (Row, Hot) => 0xFF0078D4, _ => ButtonInk }, 0xFFABADB3);
                return true;
            case "COMBOBOX" when part == ReadOnly:
                Shapes.Box(canvas, at, Grounds[four], state == Disabled ? 0xFF404040 : Edge);
                return true;
            case "COMBOBOX" when part == Border:
                Shapes.Box(canvas, at, state == Disabled ? Ground : ButtonGround, state switch { 2 => 0xFFC8C8C8, 3 => 0xFFFFFFFF, Disabled => 0xFF404040, _ => Edge });
                return true;
            case "HEADER" or "ITEMSVIEW::HEADER" when part == 1:
                // Three states each for one by itself, one sorted by, and one of either with a picture.
                int title = (state - 1) % 3;
                Shapes.Box(canvas, at, state <= 12 ? TitleGrounds[title] : Titles);
                if (title == 0 || state > 12)
                {
                    Shapes.Box(canvas, new SKRect(at.Right - 1, at.Top, at.Right, at.Bottom), TitlesLine);
                }
                return true;
            case "HEADER" or "ITEMSVIEW::HEADER" when part == SortArrow:
                BarDrawing.Sorted(canvas, up: state != 2, Edge, at);
                return true;
            case "HEADER" or "ITEMSVIEW::HEADER" when part == TitleDrop:
                // The mark that drops a title's choices down is there only under the pointer and pressed.
                if (state is 2 or 3)
                {
                    BarDrawing.Sorted(canvas, up: false, state == 2 ? Chevron : ButtonInk, at);
                }
                return true;
            case "HEADER" or "ITEMSVIEW::HEADER" when part is > TitleDrop and <= TitleOverflow:
                Shapes.Box(canvas, at, Titles);
                return true;
            case "TAB" when part <= Pane:
                Shapes.Box(canvas, at, Ground, PageLine);
                return true;
            case "SCROLLBAR":
                PartDrawing.ScrollBar(canvas, part, at, Bar, ((state - 1) % Disabled) switch { 0 => Bar, 3 => OffArrow, _ => Arrow }, state);
                return true;
            case "TREEVIEW" or "EXPLORER::TREEVIEW" when part is Branch or HotBranch:
                BarDrawing.Branch(canvas, opened: state == 2, (state == 2) != (part == HotBranch) ? ButtonInk : Ink, at);
                return true;
            default:
                return false;
        }
    }
}

/// <summary>The colors of a check box's or a radio button's mark, each at rest, under the pointer, pressed and greyed.</summary>
internal sealed record MarkColors(uint[] On, uint[] Ring, uint[] Ground, uint[] Sign);
