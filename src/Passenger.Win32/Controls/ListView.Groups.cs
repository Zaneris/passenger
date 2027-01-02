using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A list view's groups: what a program gives each, how its heading and its footer are drawn, and folding it, after which its items show nowhere.</summary>
internal sealed unsafe partial class ListView
{
    /// <summary>A group: its number, its words (heading, subtitle, footer and link), its picture and where its words stand (LVGA_).</summary>
    internal sealed class Group
    {
        public const uint Folds = 0x8, IsFoldedNow = 0x1, HasKeys = 0x10, IsChosen = 0x20;

        public required int Id { get; init; }

        public string Heading { get; set; } = string.Empty;

        public string Subtitle { get; set; } = string.Empty;

        public string Footer { get; set; } = string.Empty;

        public string Link { get; set; } = string.Empty;

        public int Picture { get; set; } = -1;

        public uint Stands { get; set; }

        /// <summary>What it is in (LVGS_): whether it can be folded, and is.</summary>
        public uint State { get; set; }

        public bool CanFold => (State & Folds) != 0;

        public bool IsFolded => (State & (Folds | IsFoldedNow)) == (Folds | IsFoldedNow);
    }

    /// <summary>LVGROUP.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct GroupGiven
    {
        public const uint HasHeading = 0x1, HasFooter = 0x2, HasState = 0x4, HasAlign = 0x8, HasSubtitle = 0x100, HasLink = 0x200, HasPicture = 0x1000;

        public uint Size, Mask;
        public char* Heading;
        public int HeadingLength;
        public char* Footer;
        public int FooterLength, Id;
        public uint StateMask, State, Align;
        public char* Subtitle;
        public uint SubtitleLength;
        public char* Link;
        public uint LinkLength;
        public char* Above;
        public uint AboveLength;
        public char* Below;
        public uint BelowLength;
        public int Picture;
    }

    /// <summary>The pictures its headings have (LVSIL_GROUPHEADER).</summary>
    private nint headingPictures;

    public ImageList? HeadingPictures => ImageList.Of(headingPictures);

    /// <summary>The group an item stands in; none where it stands in none, or they aren't shown.</summary>
    private Group? GroupOf(int index) => Layout.IsGrouped ? Groups.Find(group => group.Id == At(index).Group) : null;

    private bool IsHidden(int index) => GroupOf(index) is { IsFolded: true };

    private static void Take(Group group, GroupGiven* given)
    {
        bool Has(uint part) => (given->Mask & part) != 0;

        group.Heading = Has(GroupGiven.HasHeading) ? TextAt(given->Heading) : group.Heading;
        group.Subtitle = Has(GroupGiven.HasSubtitle) ? TextAt(given->Subtitle) : group.Subtitle;
        group.Footer = Has(GroupGiven.HasFooter) ? TextAt(given->Footer) : group.Footer;
        group.Link = Has(GroupGiven.HasLink) ? TextAt(given->Link) : group.Link;
        group.Picture = Has(GroupGiven.HasPicture) ? given->Picture : group.Picture;
        group.Stands = Has(GroupGiven.HasAlign) ? given->Align : group.Stands;
        uint asked = given->StateMask == 0 ? uint.MaxValue : given->StateMask;
        group.State = Has(GroupGiven.HasState) ? (group.State & ~asked) | (given->State & asked) : group.State;
    }

    private nint? AnswerGroups(uint message, nint w, nint l)
    {
        Group? named = Groups.Find(group => group.Id == (int)w);
        switch (message)
        {
            case Lvm.InsertGroup:
                Group made = new() { Id = ((GroupGiven*)l)->Id };
                Take(made, (GroupGiven*)l);
                int place = (int)w < 0 || w > Groups.Count ? Groups.Count : (int)w;
                Groups.Insert(place, made);
                return Done(place);
            case Lvm.SetGroupInfo:
                if (named is null)
                {
                    return -1;
                }
                Take(named, (GroupGiven*)l);
                return Done(named.Id);
            case Lvm.GetGroupState:
                uint chosen = named is not null && headed >= 0 && Groups.IndexOf(named) == headed ? Group.HasKeys | Group.IsChosen : 0;
                return named is null ? 0 : (nint)((named.State | chosen) & (uint)l);
            case Lvm.RemoveGroup:
                return Done(Groups.RemoveAll(group => group.Id == (int)w) > 0 ? w : -1);
            case Lvm.RemoveAllGroups:
                Groups.Clear();
                return Done(0);
            case Lvm.EnableGroupView:
                bool changes = IsGrouped != (w != 0);
                IsGrouped = w != 0;
                return Done(changes ? 1 : 0);
            case Lvm.HasGroup:
                return named is null ? 0 : 1;
            case Lvm.IsGroupViewEnabled:
                return IsGrouped ? 1 : 0;
            case Lvm.GetGroupRect:
                // Which part of it is asked for stands where the top of the answer comes.
                const int Whole = 0, Heading = 1, Words = 2;
                Rect* asks = (Rect*)l;
                if (named is null || Layout.BlockIn(Groups.IndexOf(named)) is not { } block || asks->Top is not (Whole or Heading or Words))
                {
                    *asks = default;
                    return 0;
                }
                *asks = asks->Top switch { Whole => block.Head with { Bottom = block.Bottom }, Heading => block.Head, _ => WordsOf(named, block.Head) };
                return 1;
            default:
                return null;
        }
    }

    /// <summary>What headings are written in, whatever font the list has.</summary>
    private static readonly Face Themed = Face.Of("Segoe UI", -12, 400, italic: false);

    /// <summary>What a heading leaves at its sides, over its words and under its picture; the room of its arrow, and between its words and its line.</summary>
    private const int BesideHeading = 10, OverWords = 2, ArrowRoom = 15, BeforeWords = 2, BesideWords = 4;

    private Rect WordsOf(Group group, Rect head) =>
        new(BesideHeading, head.Top + OverWords, BesideHeading + Face.Width(group.Heading, kerned: true), head.Top + OverWords + Face.Height);

    /// <summary>Where a heading's line ends, and its link, which stands at the end of that.</summary>
    private (int End, int Link) EndsOf(Group group, Rect head)
    {
        int end = head.Right - BesideHeading - (group.CanFold ? ArrowRoom : 0);
        return (end, group.Link.Length > 0 ? end - Themed.Width(group.Link, kerned: true) : end);
    }

    /// <summary>The arrow by which a heading is folded, as it is pressed, and its link; neither where it has none.</summary>
    private bool IsOnArrow(Group group, Rect head, Point at) =>
        group.CanFold && at.X >= head.Right - ArrowRoom - LeftOfArrow && at.X < head.Right - LeftOfArrow && at.Y >= head.Top + OverWords && at.Y < head.Top + OverWords + HeadingLine;

    private const int LeftOfArrow = 5, HeadingLine = 15;

    /// <summary>What a point is on of a group (LVHT_EX_GROUP_), and the group's number: its heading, its arrow or its footer; what lies beside items is none's.</summary>
    private (uint Sign, int Number)? UnderGroup(Point at)
    {
        const uint Heading = 0x10000000, Footer = 0x20000000, Arrow = 0x40000000, Ground = 0x80000000;
        foreach (ListViewLayout.Block block in Layout.BlocksInSight)
        {
            if (at.Y < Layout.Header || at.Y < block.Head.Top || at.Y >= block.Ends || Groups.ElementAtOrDefault(block.Group) is not { } group)
            {
                continue;
            }
            if (block.Head.Holds(at))
            {
                return (Heading | (IsOnArrow(group, block.Head, at) ? Arrow : 0), group.Id);
            }
            if (at.Y >= block.Foot)
            {
                return (Footer, group.Id);
            }
            // A row is pressed as far as its columns go.
            bool isRow = Kind == ListViewStyle.Details && Layout.Under(at) >= 0 && at.X < Layout.Left + Layout.Cell.Width;
            return !isRow && Hits(at).Item < 0 ? (Ground, -1) : null;
        }
        return null;
    }

    private bool IsOnLink(Group group, Rect head, Point at) =>
        group.Link.Length > 0 && EndsOf(group, head) is var (end, link) && at.X >= link && at.X < end && at.Y >= head.Top + OverWords && at.Y < head.Top + OverWords + HeadingLine;

    private void DrawGroup(DeviceContext context, Group? group, ListViewLayout.Block block)
    {
        const uint Center = 0x2, Right = 0x4, FooterCenter = 0x10, FooterRight = 0x20;
        if (group is null)
        {
            return;
        }
        Rect head = block.Head;
        bool dark = Window.HasDarkTheme, isMiddle = (group.Stands & Center) != 0, isRight = (group.Stands & Right) != 0;
        (SKColor ink, uint line) = dark ? (new SKColor(DarkParts.GroupInk), DarkParts.GroupLine) : (GroupColor, 0xFFB2C1E0);
        SKColor plain = SKColors.Black, linked = new(0xFF4465A2);
        int high = HeadingLine, top = head.Top + OverWords, across = top + ((high - 1) / 2);
        (int end, int link) = EndsOf(group, head);
        ImageList? pictures = HeadingPictures is { } held && held.Holds(group.Picture) ? held : null;
        int begins = BesideHeading + (pictures is not null && !isMiddle && !isRight ? pictures.Width : 0), room = link - BesideHeading;
        // In the middle Windows begins the picture there, over which the words go.
        SKPoint corner = new(isMiddle ? BesideHeading + (room / 2) : BesideHeading, head.Top + OverWords);
        if (pictures is not null)
        {
            context.Draw(canvas => pictures.Draw(canvas, group.Picture, SKRect.Create(corner, new SKSize(pictures.Width, pictures.Height))));
        }
        int words = Themed.Width(group.Heading, kerned: true), under = Themed.Width(group.Subtitle, kerned: true), from = Begins(words);
        Say(group.Heading, new Rect(from, top, Math.Max(from, Math.Min(from + words + 1, link)), top + high), ink);
        if (group.Subtitle.Length > 0)
        {
            Say(group.Subtitle, new Rect(Begins(under), top + high, Math.Min(Begins(under) + under + 1, link), top + (2 * high)), plain);
        }
        if (group.Link.Length > 0)
        {
            Say(group.Link, new Rect(link, top, end + 1, top + high), linked);
        }
        int after = from + words + BesideWords, left = BesideHeading + (pictures?.Width ?? 0);
        context.Draw(canvas =>
        {
            // None beside words in the middle that have a picture.
            if (!isRight && !(isMiddle && pictures is not null) && after < link)
            {
                Shapes.Box(canvas, new SKRect(after, across, link, across + 1), line);
            }
            if ((isRight || (isMiddle && pictures is null)) && from - BesideWords > left)
            {
                Shapes.Box(canvas, new SKRect(left, across, from - BesideWords, across + 1), line);
            }
            if (group.Link.Length > 0)
            {
                Shapes.Box(canvas, new SKRect(link, top + high - 2, end, top + high - 1), (uint)linked);
            }
            if (group.CanFold)
            {
                DrawFold(canvas, head.Right - ArrowRoom + 2, across, group.IsFolded, dark);
            }
        });
        if (group.Footer.Length > 0)
        {
            int wide = Themed.Width(group.Footer, kerned: true), least = BesideHeading + BeforeWords;
            int x = (group.Stands & FooterRight) != 0 ? head.Right - wide : (group.Stands & FooterCenter) != 0 ? least + ((head.Right - least - wide) / 2) : least;
            Say(group.Footer, new Rect(x, block.Ends - HeadingLine, head.Right + 1, block.Ends - HeadingLine + high), plain);
        }

        void Say(string words, Rect at, SKColor color)
        {
            SKColor before = context.State.TextColor;
            context.State.TextColor = color;
            new Lines(Themed, words, at, TextFormat.SingleLine | TextFormat.NoPrefix | TextFormat.EndEllipsis | ReadsAs).Draw(context);
            context.State.TextColor = before;
        }

        int Begins(int wide) => isMiddle ? BesideHeading + ((room - wide) / 2) : isRight ? link - BeforeWords - wide : begins + BeforeWords;
    }

    /// <summary>The arrow at a heading's end, around its middle: up where the group is open and down where it is folded, in a dark app down and to the right.</summary>
    private static void DrawFold(SKCanvas canvas, int x, int y, bool isFolded, bool dark)
    {
        if (dark)
        {
            const uint Opened = 0xFF5E5E5E, Folded = 0xFF7A7A7A;
            Shapes.Line(canvas, isFolded ? Folded : Opened, 1.1f, isFolded ? [new(x - 1.5f, y - 4.5f), new(x + 3, y + 0.5f), new(x - 1.5f, y + 5.5f)] : [new(x - 4.5f, y - 1.5f), new(x + 0.5f, y + 3.5f), new(x + 5.5f, y - 1.5f)]);
            return;
        }
        // Five rows of whole pixels, each as Windows fills it.
        ReadOnlySpan<byte> rows = [0b0001000, 0b0011100, 0b0111110, 0b1110111, 0b1100011];
        for (int row = 0; row < rows.Length; row++)
        {
            byte filled = rows[isFolded ? rows.Length - 1 - row : row];
            for (int column = 0; column < 7; column++)
            {
                if ((filled & (1 << column)) != 0)
                {
                    Shapes.Box(canvas, new SKRect(x - 3 + column, y - 2 + row, x - 2 + column, y - 1 + row), (uint)GroupColor);
                }
            }
        }
    }

    /// <summary>What a press on a heading that can be folded comes to once it can be no double click's first any more.</summary>
    private Action? pressed;

    /// <summary>A heading was pressed and let go of: on its link that is told of, on its arrow nothing is chosen, as the program folds it, and else all under it is chosen.</summary>
    private void PressHeading(Group group, Rect head, Point at, int[] items, bool shift)
    {
        if (IsOnArrow(group, head, at))
        {
            Desk.Send(Window, Wm.LeftButtonUp, 0, WindowKeeper.Pair(at.X, at.Y));
            return;
        }
        pressed = IsOnLink(group, head, at) ? () => TellOfLink(group) : () => ChooseHeading(group, items.Length > 0, shift);
        if (group.CanFold)
        {
            Desk.Mine.Start(Window.Handle, HeadingTimer, ThreadInput.DoubleClickTime, 0);
            return;
        }
        pressed();
        pressed = null;
    }

    /// <summary>As the keys choose it that come to it, and nothing where one may be chosen.</summary>
    private void ChooseHeading(Group group, bool chooses, bool shift)
    {
        ListViewLayout at = Layout;
        if (chooses && at.BlockOf(Groups.IndexOf(group)) is >= 0 and int block)
        {
            ChooseHeaded(at, block, shift, control: false);
        }
    }

    /// <summary>NMLVLINK, of which Windows Forms reads the group's number.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct LinkPressed
    {
        private const int Link = 4280;

        public Notice Header;
        public fixed byte About[Link];
        public int Item, Group;
    }

    private void TellOfLink(Group group)
    {
        const int LinkPressedOn = -184;
        LinkPressed told = new() { Item = Groups.IndexOf(group), Group = group.Id };
        Send(LinkPressedOn, ref told.Header);
    }

    private void Fold(Group group, bool folds)
    {
        if (!group.CanFold || group.IsFolded == folds)
        {
            return;
        }
        group.State = folds ? group.State | Group.IsFoldedNow : group.State & ~Group.IsFoldedNow;
        Changed();
    }
}
