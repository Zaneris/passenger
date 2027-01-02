namespace Passenger.Win32;

/// <summary>Where everything in a dialog of tasks stands at a width, as Windows lays it out (tests/Win32Asks' tasks), in dots from the corner of its client area: a column with the
/// heading, the text, a bar, choices and links; under it a foot with the buttons and what stands at their left; and under that a note.</summary>
internal sealed class TaskLayout
{
    public const int Edge = 10, IconSize = 32, FootIconSize = 16, ButtonHeight = 23, BarHeight = 15, ToggleHeight = 21, TickHeight = 20;

    private const int IconRoom = 42, ColorEdge = 5, ColorIconRoom = 42, Between = 15, ToMore = 10, AfterBar = 10, ChoicesIn = 10, UnderText = 14, UnderParts = 9, AboveNote = 11, NoteIn = 25, NoteIconIn = 2,
        LeastButton = 68, BesideWords = 36, BetweenButtons = 6, BesideMark = 29, BeforeButtons = 22, Alone = 32, BesideLink = 20, WidestLink = 520, BesideText = 10, WidestText = 536, WidestBeside = 299, UnderChoice = 5, BesideChoice = 16, LeastWidth = 350;

    public static readonly Face Heading = Face.Of("Segoe UI", -16, 400, italic: false), Body = Face.Of("Segoe UI", -12, 400, italic: false);

    public Rect Icon { get; private set; }
    public Rect? Color { get; private set; }
    public Rect Title { get; private set; }
    public Rect Text { get; private set; }
    public Rect More { get; private set; }
    public Rect Bar { get; private set; }
    public Rect[] Choices { get; private set; } = [];
    public Rect[] Links { get; private set; } = [];
    public Rect[] Buttons { get; private set; } = [];
    public Rect Toggle { get; private set; }
    public Rect Tick { get; private set; }
    public Rect FootIcon { get; private set; }
    public Rect Foot { get; private set; }

    /// <summary>Where the foot begins, and each part under it, with a line over it.</summary>
    public List<int> Lines { get; } = [];

    public Size Size { get; private set; }

    /// <summary>The layout of a page as it is now, as wide as it needs to be or as it was before, where that is more, less what a bar beside it takes.</summary>
    public static TaskLayout Of(TaskPage page, int least = 0, int beside = 0)
    {
        int width = Math.Max(least, page.Width > 0 ? Math.Max(FootWidth(page), page.Width * Body.MiddleWidth / 4) : WidthFor(page));
        return new TaskLayout(page, width - beside, page.IsOpen);
    }

    /// <summary>Words without the mark of the letter that leads there.</summary>
    private static string Unmarked(string text) => text.Replace("&", string.Empty, StringComparison.Ordinal);

    private static int Wide(string text) => Body.Width(Unmarked(text), kerned: true);

    private static int ToggleWidth(TaskPage page) => page.More.Length == 0 ? 0 : Math.Max(Wide(page.MoreWords), Wide(page.LessWords)) + BesideMark;

    private static int TickWidth(TaskPage page) => page.Tick.Length == 0 ? 0 : Wide(page.Tick) + BesideMark;

    /// <summary>How wide each button is: its words and the room beside them, and from the widest on, those nearly as wide as it.</summary>
    private static int[] ButtonWidths(TaskPage page)
    {
        const double Nearly = 1.185;
        int[] own = [.. page.Buttons.Select(each => Math.Max(LeastButton, Wide(each.Text) + BesideWords))];
        Dictionary<int, int> grown = [];
        int widest = 0;
        foreach (int each in own.Distinct().OrderDescending())
        {
            widest = widest == 0 || each * Nearly < widest ? each : widest;
            grown[each] = widest;
        }
        return [.. own.Select(each => grown[each])];
    }

    /// <summary>The width its foot needs.</summary>
    private static int FootWidth(TaskPage page)
    {
        int left = Math.Max(ToggleWidth(page), TickWidth(page)), buttons = page.Buttons.Length == 0 ? 0 : ButtonWidths(page).Sum() + ((page.Buttons.Length - 1) * BetweenButtons);
        return Math.Max(LeastWidth, (left > 0 ? Edge + left + (buttons > 0 ? BeforeButtons : 0) : Alone) + buttons + Edge);
    }

    /// <summary>How wide it is where the program says nothing: as its foot and its links need, and wider the more is in it, all of it shown: its area at its widest is given a form of
    /// five to three.</summary>
    private static int WidthFor(TaskPage page)
    {
        const int Widest = 556, WidestOfLinks = 540;
        int high = (int)Math.Sqrt(LeastWidth * 3.0 / 5 * new TaskLayout(page, Widest, isOpen: true).Size.Height), wide = high * 5 / 3;
        wide = page.Links.Length > 0 ? Math.Min(wide, WidestOfLinks) : wide;
        int link = page.Links.Select(each => Math.Min(WidestLink, PushButton.WidthOf(each.Parts.Title, each.Parts.Note) + BesideLink)).DefaultIfEmpty().Max();
        int text = page.Has(TaskPage.FitsContent) ? Math.Min(WidestText, new[] { page.Text, page.More }.SelectMany(each => TaskWords.Plain(each).Split('\n')).Max(Wide) + BesideText) : 0;
        return Math.Max(wide, Math.Max(FootWidth(page), Math.Max(link, text) + LeftOf(page) + RightOf(page)));
    }

    private static int LeftOf(TaskPage page) => page.Bar is not null ? ColorEdge + (page.MainPicture is not null ? ColorIconRoom : ColorEdge) : page.MainPicture is not null ? Edge + IconRoom : Edge;

    private static int RightOf(TaskPage page) => page.Bar is not null ? ColorEdge : Edge;

    private static int High(Face face, string text, int room) => text.Length == 0 ? 0 : TaskWords.Broken(face, TaskWords.Plain(text), Math.Max(1, room)).Count * face.Height;

    private TaskLayout(TaskPage page, int width, bool isOpen)
    {
        bool isColored = page.Bar is not null, hasIcon = page.MainPicture is not null;
        int right = width - RightOf(page), left = LeftOf(page), room = right - left;
        int iconAt = isColored ? ColorEdge : Edge;
        Icon = hasIcon ? new Rect(iconAt, iconAt, iconAt + IconSize, iconAt + IconSize) : default;
        int y = Edge + High(Heading, page.Heading, room);
        Title = new Rect(left, Edge, right, y);
        if (isColored)
        {
            int ends = Math.Max(ColorEdge + IconSize + ColorEdge, y + AboveNote);
            Color = new Rect(0, 0, width, ends);
            // With no text nothing stands between the color and the foot.
            y = page.Text.Length > 0 ? ends + Edge : ends - UnderParts - 1;
        }
        else
        {
            y = page.Heading.Length > 0 ? y + Between : Between;
        }
        Text = new Rect(left, y, right, y + High(Body, page.Text, room));
        y = Text.Bottom;
        bool isMoreHere = page.More.Length > 0 && !page.Has(TaskPage.ExpandsFoot);
        if (isMoreHere)
        {
            More = new Rect(left, y + ToMore, right, y + ToMore + (isOpen ? High(Body, page.More, room) : 0));
            y = More.Bottom;
        }
        int under = isColored ? UnderParts : UnderText;
        bool hasBar = page.Has(TaskPage.HasBar) || page.Has(TaskPage.HasEndlessBar);
        if (hasBar)
        {
            Bar = new Rect(left, y + Between, right, y + Between + BarHeight);
            (y, under) = (Bar.Bottom, UnderParts);
        }
        if (page.Choices.Length > 0)
        {
            int top = y + (hasBar ? AfterBar : Between);
            Choices = [.. page.Choices.Select(each => { Rect at = new(left + ChoicesIn, top, right - ChoicesIn, top + High(Body, Unmarked(each.Text), room - (2 * ChoicesIn) - BesideChoice) + 2); top = at.Bottom + UnderChoice; return at; })];
            (y, under) = (Choices[^1].Bottom, UnderText);
        }
        if (page.Links.Length > 0)
        {
            y += hasBar && page.Choices.Length == 0 ? AfterBar : Between;
            Links = [.. page.Links.Select(each => { (string title, string note) = each.Parts; Rect at = new(left, y, right, y + PushButton.HeightOf(title, note, each.HasShield, room)); y = at.Bottom; return at; })];
            under = UnderParts;
        }
        y = isColored ? y + under : Math.Max(y + under, Icon.Bottom + UnderParts);
        y = LayFoot(page, width, y);
        y = LayNote(page, width, y, isOpen);
        Size = new Size(width, y);
    }

    private int LayFoot(TaskPage page, int width, int y)
    {
        int toggle = Math.Min(WidestBeside, ToggleWidth(page)), tick = Math.Min(WidestBeside, TickWidth(page));
        if (page.Buttons.Length == 0 && toggle + tick == 0)
        {
            return y + 1;
        }
        Lines.Add(y);
        int top = y + Edge, x = width - Edge, below = top + (page.Buttons.Length > 0 ? ButtonHeight : 0);
        int[] widths = ButtonWidths(page);
        Buttons = new Rect[widths.Length];
        for (int i = widths.Length - 1; i >= 0; i--)
        {
            Buttons[i] = new Rect(x - widths[i], top, x, top + ButtonHeight);
            x -= widths[i] + BetweenButtons;
        }
        int at = toggle > 0 && tick > 0 ? top : top + 1;
        if (toggle > 0)
        {
            Toggle = new Rect(Edge, at, Edge + toggle, at + Math.Max(ToggleHeight, High(Body, Unmarked(page.IsOpen ? page.LessWords : page.MoreWords), toggle - BesideMark) + 1));
            at = Toggle.Bottom;
        }
        if (tick > 0)
        {
            Tick = new Rect(Edge, at, Edge + tick, at + Math.Max(TickHeight, High(Body, Unmarked(page.Tick), tick - BesideMark) + 4));
            at = Tick.Bottom;
        }
        return Math.Max(below, at) + UnderParts;
    }

    private int LayNote(TaskPage page, int width, int y, bool isOpen)
    {
        if (page.Foot.Length > 0)
        {
            bool hasIcon = page.FootPicture is not null;
            Lines.Add(y);
            int top = y + AboveNote, left = Edge + (hasIcon ? NoteIn : 0);
            Foot = new Rect(left, top, width - Edge, top + High(Body, page.Foot, width - Edge - left));
            FootIcon = hasIcon ? new Rect(Edge + NoteIconIn, top, Edge + NoteIconIn + FootIconSize, top + FootIconSize) : default;
            y = Math.Max(Foot.Bottom, FootIcon.Bottom) + UnderParts;
        }
        if (page.More.Length > 0 && page.Has(TaskPage.ExpandsFoot) && isOpen)
        {
            Lines.Add(y);
            More = new Rect(Edge, y + AboveNote, width - Edge, y + AboveNote + High(Body, page.More, width - (2 * Edge)));
            y = More.Bottom + UnderParts;
        }
        return y;
    }
}
