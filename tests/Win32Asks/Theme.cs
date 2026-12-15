using System.Drawing.Imaging;
using System.Windows.Forms.VisualStyles;

namespace Win32Asks;

/// <summary>The theme's parts: what each says of itself, and each drawn.</summary>
internal static class Theme
{
    private const int MostParts = 24, MostStates = 16, Cell = 40, Side = 24, Wide = 34;

    private static readonly string[] Classes =
    [
        "BUTTON", "COMBOBOX", "EDIT", "EXPLORERBAR", "HEADER", "LISTBOX", "LISTVIEW", "MENU", "PROGRESS", "REBAR", "SCROLLBAR", "SPIN", "STATUS", "TAB", "TOOLBAR", "TOOLTIP", "TRACKBAR", "TREEVIEW", "Explorer::TreeView", "Explorer::ListView",
        "ItemsView::Header", "WINDOW",
    ];

    private static IEnumerable<(string Class, int Part, int State)> Parts() =>
        from theme in Classes from part in Enumerable.Range(1, MostParts) from state in Enumerable.Range(1, MostStates) where VisualStyleRenderer.IsElementDefined(VisualStyleElement.CreateElement(theme, part, state)) select (theme, part, state);

    public static void Ask()
    {
        using Bitmap picture = new(Cell, Cell);
        using Graphics g = Graphics.FromImage(picture);
        Rectangle at = new(0, 0, 60, 30);
        Dictionary<(string, int), string> first = [];
        foreach ((string theme, int part, int state) in Parts())
        {
            VisualStyleRenderer part1 = new(theme, part, state);
            Padding room = part1.GetMargins(g, MarginProperty.ContentMargins);
            string told = $"{part1.GetPartSize(g, ThemeSizeType.True)} {part1.GetPartSize(g, ThemeSizeType.Minimum)} {part1.GetBackgroundContentRectangle(g, at)} {part1.GetBackgroundExtent(g, at)} {part1.GetColor(ColorProperty.TextColor).ToArgb():X} {part1.GetMargins(g, MarginProperty.SizingMargins)} {room} {part1.IsBackgroundPartiallyTransparent()}";
            // A state told the same as the part's first says nothing more.
            if (state == 1 || first[(theme, part)] != told)
            {
                Program.Tell($"{theme} {part} {state}", told);
            }
            first.TryAdd((theme, part), told);
        }
    }

    /// <summary>A sheet for each class: a row for each part, its states across, on the ground of a control.</summary>
    public static void Pictures(string into)
    {
        Directory.CreateDirectory(into);
        foreach (IGrouping<string, (string Class, int Part, int State)> theme in Parts().GroupBy(part => part.Class))
        {
            using Bitmap picture = new(MostStates * Cell, MostParts * Cell, PixelFormat.Format32bppRgb);
            using Graphics g = Graphics.FromImage(picture);
            g.Clear(SystemColors.Control);
            foreach ((string name, int part, int state) in theme)
            {
                new VisualStyleRenderer(name, part, state).DrawBackground(g, new Rectangle(((state - 1) * Cell) + 3, ((part - 1) * Cell) + 8, Wide, Side));
            }
            picture.Save(Path.Combine(into, $"theme-{theme.Key.Replace("::", "-")}.png"), ImageFormat.Png);
        }
    }
}
