using SkiaSharp;

namespace Passenger.Win32;

internal sealed unsafe partial class ListView
{
    /// <summary>The room before a cell's words from its side, a check box's size, and the colors of its lines and a tile's second.</summary>
    private const int CellText = 6, FirstText = 2, CheckSize = 13;

    private const uint HeadingLine = 0xFFE5E5E5, GridColor = 0xFFF0F0F0;

    private static readonly SKColor SecondLine = new(0xFF6D6D6D), GroupColor = new(0xFF003399);

    protected override void Draw(DeviceContext context)
    {
        Scroll();
        ListViewLayout at = Layout;
        context.Fill(Client, Window.IsEnabled ? CustomDrawing.ColorOf(back, SystemColor.Window) ?? SystemColors.Of(SystemColor.Window) : SystemColors.Of(SystemColor.ButtonFace));
        CustomDrawing told = new() { Context = context.Handle, Area = Client };
        nint asked = CustomDrawing.Tell(Window, ref told, CustomDrawing.Before);
        if ((asked & CustomDrawing.Skips) != 0)
        {
            return;
        }
        int saved = context.Save();
        context.ClipTo(new Rect(0, at.Header, Client.Width, Client.Height));
        foreach ((string heading, Rect place) in at.Headings)
        {
            DrawHeading(context, heading, place);
        }
        for (int i = 0; i < Items.Count; i++)
        {
            Rect whole = at.Of(i).Whole;
            if (whole.Bottom > at.Header && whole.Top < Client.Height && whole.Left < Client.Width)
            {
                DrawItem(context, i, (asked & CustomDrawing.TellsItems) != 0);
            }
        }
        if (Kind == ListViewStyle.Details && (extended & ListViewStyle.GridLines) != 0)
        {
            DrawGrid(context, at);
        }
        context.Restore(saved);
        if (HasHeader)
        {
            DrawHeader(context, at.Header);
        }
    }

    private void DrawGrid(DeviceContext context, ListViewLayout at) => context.Draw(canvas =>
    {
        for (int y = at.Header + at.Cell.Height; y <= Client.Height; y += at.Cell.Height)
        {
            Shapes.Box(canvas, new SKRect(0, y - 1, Client.Width, y), GridColor);
        }
        int x = at.Left;
        foreach (Column column in Columns)
        {
            x += column.Width;
            Shapes.Box(canvas, new SKRect(x, at.Header, x + 1, Client.Height), GridColor);
        }
    });

    private static uint StandsAs(int format) => (format & 3) switch { 1 => TextFormat.Right, 2 => TextFormat.Center, _ => 0 };

    private void DrawHeader(DeviceContext context, int height)
    {
        context.Fill(new Rect(0, 0, Client.Width, height), Window.HasDarkTheme ? new SKColor(DarkParts.Titles) : SKColors.White);
        int x = Layout.Left;
        foreach (Column column in Columns)
        {
            Rect at = new(x, 0, x + column.Width, height);
            context.Draw(canvas => Shapes.Box(canvas, new SKRect(at.Right - 1, 0, at.Right, height), Window.HasDarkTheme ? DarkParts.TitlesLine : HeadingLine));
            Write(context, column.Text, new Rect(at.Left + CellText, 0, Math.Max(at.Left + CellText, at.Right - CellText), height), TextFormat.SingleLine | TextFormat.VerticalCenter | TextFormat.NoPrefix | TextFormat.EndEllipsis | StandsAs(column.Format),
                Window.HasDarkTheme ? new SKColor(DarkParts.Ink) : SystemColors.Of(SystemColor.WindowText));
            x = at.Right;
        }
    }

    private void DrawHeading(DeviceContext context, string heading, Rect at)
    {
        const int Left = 12, Beside = 4;
        Rect words = new(Left, at.Top, at.Right, at.Bottom - 2);
        Write(context, heading, words, TextFormat.SingleLine | TextFormat.VerticalCenter | TextFormat.NoPrefix | TextFormat.EndEllipsis, GroupColor);
        int x = Left + Face.Width(heading, kerned: true) + Beside;
        context.Draw(canvas => Shapes.Box(canvas, new SKRect(x, at.Top + (words.Height / 2), at.Right - Left, at.Top + (words.Height / 2) + 1), 0xFFB2C1E0));
    }

    /// <summary>Draws an item as its holder has its colors and font, or not where its holder drew it.</summary>
    private void DrawItem(DeviceContext context, int index, bool tells)
    {
        Item item = Items[index];
        bool chosen = (item.State & Selected) != 0 && Desk.Focus == Window.Handle;
        uint state = (chosen ? CustomDrawing.Selected : 0) | (Window.IsEnabled ? 0 : CustomDrawing.Disabled);
        int saved = context.Save();
        CustomDrawing told = new() { Context = context.Handle, Area = Layout.Of(index).Whole, Spec = index, State = state, Data = item.Data, Color = ink, Back = back };
        nint asked = tells ? CustomDrawing.Tell(Window, ref told, CustomDrawing.Item | CustomDrawing.Before) : 0;
        if ((asked & CustomDrawing.Skips) == 0)
        {
            (Rect _, Rect icon, Rect label) = Layout.Of(index);
            if (Kind == ListViewStyle.Details)
            {
                DrawCells(context, index, told, (asked & CustomDrawing.TellsItems) != 0, chosen);
            }
            else
            {
                DrawLabel(context, item, label, told, chosen);
            }
            DrawIcon(context, item, icon, label);
        }
        context.Restore(saved);
    }

    private void DrawCells(DeviceContext context, int index, CustomDrawing told, bool tells, bool chosen)
    {
        int x = Layout.Left;
        for (int cell = 0; cell < Columns.Count; x += Columns[cell++].Width)
        {
            (Rect whole, _, Rect label) = Layout.CellOf(index, cell);
            CustomDrawing each = told;
            (each.Place, each.Area) = (cell, whole);
            int saved = context.Save();
            if (tells && (CustomDrawing.Tell(Window, ref each, CustomDrawing.Item | CustomDrawing.Cell | CustomDrawing.Before) & CustomDrawing.Skips) != 0)
            {
                context.Restore(saved);
                continue;
            }
            bool lit = chosen && (cell == 0 || (extended & ListViewStyle.FullRow) != 0);
            Rect ground = new(cell == 0 ? label.Left : x, whole.Top, x + Columns[cell].Width, whole.Bottom);
            if (lit)
            {
                context.Fill(cell == 0 ? label : ground, SystemColors.Of(SystemColor.Highlight));
            }
            else if (each.Back != back && CustomDrawing.ColorOf(each.Back, SystemColor.Window) is { } own)
            {
                context.Fill(ground, own);
            }
            uint stands = StandsAs(cell == 0 ? 0 : Columns[cell].Format);
            Rect words = new(cell == 0 ? label.Left + FirstText : whole.Left + CellText, whole.Top, Math.Max(whole.Left, x + Columns[cell].Width - (stands == 0 ? FirstText : CellText)), whole.Bottom);
            new Lines(context.Font.Face, Items[index].Text(cell), words, TextFormat.SingleLine | TextFormat.VerticalCenter | TextFormat.NoPrefix | TextFormat.EndEllipsis | stands).Draw(InInk(context, each.Color, lit));
            context.Restore(saved);
        }
    }

    private DeviceContext InInk(DeviceContext context, uint color, bool chosen)
    {
        context.State.TextColor = chosen ? SystemColors.Of(SystemColor.HighlightText) : CustomDrawing.ColorOf(color, SystemColor.WindowText) ?? SKColors.Black;
        return context;
    }

    private void DrawLabel(DeviceContext context, Item item, Rect at, CustomDrawing told, bool chosen)
    {
        if (chosen)
        {
            context.Fill(at, SystemColors.Of(SystemColor.Highlight));
        }
        else if (told.Back != back && CustomDrawing.ColorOf(told.Back, SystemColor.Window) is { } own)
        {
            context.Fill(at, own);
        }
        InInk(context, told.Color, chosen);
        Face face = context.Font.Face;
        Rect words = new(at.Left + FirstText, at.Top, at.Right, at.Bottom);
        switch (Kind)
        {
            case ListViewStyle.LargeIcons:
                new Lines(face, item.Cells[0], new Rect(at.Left, at.Top, at.Right, at.Top + (2 * face.Height)), TextFormat.WordBreak | TextFormat.Center | TextFormat.NoPrefix | TextFormat.EndEllipsis | TextFormat.EditControl).Draw(context);
                break;
            case ListViewStyle.Tiles:
                bool hasSecond = item.Cells.Count > 1 && Columns.Count > 1;
                int top = at.Top + ((at.Height - (face.Height * (hasSecond ? 2 : 1))) / 2);
                new Lines(face, item.Cells[0], new Rect(at.Left, top, words.Right, top + face.Height), TextFormat.SingleLine | TextFormat.NoPrefix | TextFormat.EndEllipsis).Draw(context);
                if (hasSecond)
                {
                    context.State.TextColor = chosen ? context.State.TextColor : SecondLine;
                    new Lines(face, item.Cells[1], new Rect(at.Left, top + face.Height, words.Right, top + (2 * face.Height)), TextFormat.SingleLine | TextFormat.NoPrefix | TextFormat.EndEllipsis).Draw(context);
                }
                break;
            default:
                new Lines(face, item.Cells[0], words, TextFormat.SingleLine | TextFormat.VerticalCenter | TextFormat.NoPrefix | TextFormat.EndEllipsis).Draw(context);
                break;
        }
    }

    private void DrawIcon(DeviceContext context, Item item, Rect icon, Rect label)
    {
        if (HasChecks)
        {
            DrawCheck(context, item, Kind == ListViewStyle.Details ? icon.Left - CheckSize - 3 : label.Left - CheckSize - 3, icon.Top + ((Layout.Cell.Height - CheckSize) / 2));
        }
        if (Pictures is { } pictures && pictures.Holds(item.Picture))
        {
            int x = Kind == ListViewStyle.LargeIcons ? icon.Left + ((icon.Width - pictures.Width) / 2) : icon.Left;
            int y = Kind == ListViewStyle.LargeIcons ? icon.Top + 2 : icon.Top + ((icon.Height - pictures.Height) / 2);
            context.Draw(canvas => pictures.Draw(canvas, item.Picture, SKRect.Create(x, y, pictures.Width, pictures.Height)));
        }
    }

    /// <summary>An item's check box: one of its own pictures where it has some, else the theme's.</summary>
    private void DrawCheck(DeviceContext context, Item item, int x, int y)
    {
        const int StateShift = 12, Unchecked = 1, Checked = 5, CheckPart = 3;
        int state = Math.Max(Unchecked, (int)((item.State & StateMask) >> StateShift));
        if (ImageList.Of(states) is { } own && own.Holds(state - 1))
        {
            context.Draw(canvas => own.Draw(canvas, state - 1, SKRect.Create(x, y, own.Width, own.Height)));
            return;
        }
        context.Draw(canvas => PartDrawing.Draw(canvas, "BUTTON", CheckPart, state > 1 ? Checked : Unchecked, SKRect.Create(x, y, CheckSize, CheckSize), Window.HasDarkTheme));
    }
}
