using SkiaSharp;

namespace Passenger.Win32;

internal sealed unsafe partial class ListView
{
    /// <summary>The room before a cell's words from its side, a check box's size, and the colors of its lines and a tile's second.</summary>
    private const int CellText = 6, FirstText = 2, CheckSize = ListViewLayout.CheckSize;

    private const uint GridColor = 0xFFF0F0F0;

    private static readonly SKColor SecondLine = new(0xFF808080), GroupColor = new(0xFF003399);

    protected override void Draw(DeviceContext context)
    {
        // What the program has may be other than it was.
        asked.Clear();
        Scroll();
        ListViewLayout at = Layout;
        context.Fill(Client, Window.IsEnabled ? CustomDrawing.ColorOf(back, SystemColor.Window) ?? SystemColors.Of(SystemColor.Window) : SystemColors.Of(SystemColor.ButtonFace));
        CustomDrawing told = new() { Context = context.Handle, Area = Client };
        nint wants = CustomDrawing.Tell(Window, ref told, CustomDrawing.Before);
        if ((wants & CustomDrawing.Skips) != 0)
        {
            return;
        }
        int saved = context.Save();
        context.ClipTo(new Rect(0, at.Header, Client.Width, Client.Height));
        foreach ((string heading, Rect place) in at.Headings)
        {
            DrawHeading(context, heading, place);
        }
        if (Window.HasDarkTheme && Kind == ListViewStyle.Details)
        {
            context.Draw(canvas => DrawColumnEnds(canvas, at.Header, Client.Height, DarkParts.ColumnEnd, DarkParts.BesideColumn));
        }
        (int from, int to) = at.Between(at.Header, Client.Height);
        TellSoon(from, to);
        for (int place = from; place < to; place++)
        {
            int i = at.At(place);
            Rect whole = at.Of(i).Whole;
            Steps++;
            if (whole.Bottom > at.Header && whole.Top < Client.Height && whole.Left < Client.Width)
            {
                DrawItem(context, i, (wants & CustomDrawing.TellsItems) != 0);
            }
        }
        if (Kind == ListViewStyle.Details && (extended & ListViewStyle.GridLines) != 0)
        {
            DrawGrid(context, at);
        }
        DrawFrame(context, at);
        context.Restore(saved);
    }

    /// <summary>The lines a dark list shows where each of its columns ends.</summary>
    private void DrawColumnEnds(SKCanvas canvas, int top, int bottom, uint end, uint beside)
    {
        foreach (int column in Shows)
        {
            int x = LeftOf(column) + Columns[column].Width;
            Shapes.Box(canvas, new SKRect(x - 2, top, x - 1, bottom), end);
            Shapes.Box(canvas, new SKRect(x - 1, top, x, bottom), beside);
        }
    }

    /// <summary>One chosen in a dark list: a box with an edge, round its column, its whole row, or all of it as an icon; its words keep their ink.</summary>
    private void DrawChosen(DeviceContext context, int index, bool hasKeys)
    {
        (Rect whole, _, Rect label) = Layout.Of(index);
        bool isWhole = (extended & ListViewStyle.FullRow) != 0;
        int right = Columns.Count > 0 ? LeftOf(0) + Columns[0].Width - 2 : label.Right;
        Rect box = Kind switch { ListViewStyle.Details when !isWhole => label with { Right = right }, _ => whole };
        (uint ground, uint edge) = DarkParts.Chosen(inTree: false, hasKeys);
        context.Draw(canvas =>
        {
            Shapes.Box(canvas, box, ground, edge);
            if (Kind == ListViewStyle.Details && isWhole)
            {
                DrawColumnEnds(canvas, box.Top + 1, box.Bottom - 1, DarkParts.ColumnInChosen, 0);
            }
        });
    }

    private void DrawGrid(DeviceContext context, ListViewLayout at) => context.Draw(canvas =>
    {
        for (int y = at.Header + at.Cell.Height; y <= Client.Height; y += at.Cell.Height)
        {
            Shapes.Box(canvas, new SKRect(0, y - 1, Client.Width, y), GridColor);
        }
        int x = at.Left;
        foreach (int column in Shows)
        {
            x += Columns[column].Width;
            Shapes.Box(canvas, new SKRect(x, at.Header, x + 1, Client.Height), GridColor);
        }
    });

    private static uint StandsAs(int format) => (format & 3) switch { 1 => TextFormat.Right, 2 => TextFormat.Center, _ => 0 };

    private void DrawHeading(DeviceContext context, string heading, Rect at)
    {
        const int Left = 12, Beside = 4;
        Rect words = new(Left, at.Top, at.Right, at.Bottom - 2);
        (SKColor ink, uint line) = Window.HasDarkTheme ? (new SKColor(DarkParts.GroupInk), DarkParts.GroupLine) : (GroupColor, 0xFFB2C1E0);
        Write(context, heading, words, TextFormat.SingleLine | TextFormat.VerticalCenter | TextFormat.NoPrefix | TextFormat.EndEllipsis, ink);
        int x = Left + Face.Width(heading, kerned: true) + Beside;
        context.Draw(canvas => Shapes.Box(canvas, new SKRect(x, at.Top + (words.Height / 2), at.Right - Left, at.Top + (words.Height / 2) + 1), line));
    }

    /// <summary>Draws an item as its holder has its colors and font, or not where its holder drew it.</summary>
    private void DrawItem(DeviceContext context, int index, bool tells)
    {
        Item item = At(index);
        bool hasKeys = Desk.Focus == Window.Handle || writing is not null, isChosen = IsChosen(index), dark = Window.HasDarkTheme, chosen = isChosen && hasKeys && !dark;
        uint state = (isChosen && hasKeys ? CustomDrawing.Selected : 0) | (Window.IsEnabled ? 0 : CustomDrawing.Disabled);
        int saved = context.Save();
        // One chosen while the keys are elsewhere has a grey ground, where the list keeps it shown, whatever color the program gives the item.
        SKColor? lit = chosen ? SystemColors.Of(SystemColor.Highlight) : isChosen && !dark && Window.Has(ListViewStyle.KeepsChosen) ? SystemColors.Of(SystemColor.ButtonFace) : null;
        CustomDrawing told = new() { Context = context.Handle, Area = Layout.Of(index).Whole, Spec = index, State = state, Data = item.Data, Color = ink, Back = back };
        nint asked = tells ? CustomDrawing.Tell(Window, ref told, CustomDrawing.Item | CustomDrawing.Before) : 0;
        if ((asked & CustomDrawing.Skips) == 0)
        {
            (Rect _, Rect icon, Rect label) = Layout.Of(index);
            bool shines = dark && isChosen && (hasKeys || Window.Has(ListViewStyle.KeepsChosen));
            if (shines)
            {
                DrawChosen(context, index, hasKeys);
            }
            if (Kind == ListViewStyle.Details)
            {
                DrawCells(context, index, told, (asked & CustomDrawing.TellsItems) != 0, chosen, lit);
            }
            else
            {
                DrawLabel(context, index, label, told, chosen, lit);
            }
            // In columns an icon is the first one's: none shows where there is none.
            if (Kind != ListViewStyle.Details || Columns.Count > 0)
            {
                DrawIcon(context, item, icon, label, lit is null ? 0 : hasKeys ? 0.5f : 0.25f);
            }
            if (index == focused && MarksFocus && !shines)
            {
                // In a dark app a tile is marked whole, a little in from its side.
                const int DarkInset = 2;
                Rect words = Layout.Shines(index);
                MarkFocus(context, Kind == ListViewStyle.Details && (extended & ListViewStyle.FullRow) != 0 ? Layout.Of(index).Whole with { Left = label.Left }
                    : dark && Kind == ListViewStyle.Tiles ? words with { Left = icon.Left + DarkInset, Right = label.Right } : words);
            }
        }
        context.Restore(saved);
    }

    private void DrawCells(DeviceContext context, int index, CustomDrawing told, bool tells, bool chosen, SKColor? shines)
    {
        for (int cell = 0; cell < Columns.Count; cell++)
        {
            int x = LeftOf(cell);
            (Rect whole, _, Rect label) = Layout.CellOf(index, cell);
            CustomDrawing each = told;
            (each.Place, each.Area) = (cell, whole);
            int saved = context.Save();
            if (tells && (CustomDrawing.Tell(Window, ref each, CustomDrawing.Item | CustomDrawing.Cell | CustomDrawing.Before) & CustomDrawing.Skips) != 0)
            {
                context.Restore(saved);
                continue;
            }
            bool isWhole = (extended & ListViewStyle.FullRow) != 0, isOf = cell == 0 || isWhole, lit = chosen && isOf;
            Rect ground = new(cell == 0 ? label.Left : x, whole.Top, x + Columns[cell].Width, whole.Bottom);
            if (isOf && shines is { } shown)
            {
                context.Fill(cell != 0 ? ground : isWhole ? label : Layout.Shines(index), shown);
            }
            else if (each.Back != back && CustomDrawing.ColorOf(each.Back, SystemColor.Window) is { } own)
            {
                context.Fill(ground, own);
            }
            // Its words are the box's while they are written there.
            if (cell == 0 && index == writes)
            {
                context.Restore(saved);
                continue;
            }
            uint stands = StandsAs(cell == 0 ? 0 : Columns[cell].Format);
            int shifted = DrawCellPicture(context, At(index), cell, whole);
            Rect words = new(cell == 0 ? label.Left + FirstText : whole.Left + shifted + CellText, whole.Top, Math.Max(whole.Left, x + Columns[cell].Width - (stands == 0 ? FirstText : CellText)), whole.Bottom);
            new Lines(context.Font.Face, At(index).Text(cell), words, TextFormat.SingleLine | TextFormat.VerticalCenter | TextFormat.NoPrefix | TextFormat.EndEllipsis | stands | ReadsAs).Draw(InInk(context, each.Color, lit));
            context.Restore(saved);
        }
    }

    /// <summary>The picture a cell beside the first has of its own, at its left end; how far its words stand in for it.</summary>
    private int DrawCellPicture(DeviceContext context, Item item, int cell, Rect at)
    {
        const int Beside = 2;
        if (cell == 0 || !HasCellPictures || Pictures is not { } pictures || item.Of(cell) is var (picture, state) && !pictures.Holds(picture))
        {
            return 0;
        }
        int saved = context.Save();
        context.ClipTo(at);
        DrawPicture(context, pictures, item.Of(cell).Picture, at.Left, at.Top + ((at.Height - pictures.Height) / 2), (item.Of(cell).State & Selected) != 0 ? 0.5f : 0);
        context.Restore(saved);
        return pictures.Width + Beside;
    }

    private DeviceContext InInk(DeviceContext context, uint color, bool chosen)
    {
        context.State.TextColor = chosen ? SystemColors.Of(SystemColor.HighlightText) : CustomDrawing.ColorOf(color, SystemColor.WindowText) ?? SKColors.Black;
        return context;
    }

    private void DrawLabel(DeviceContext context, int index, Rect at, CustomDrawing told, bool chosen, SKColor? shines)
    {
        if (shines is { } shown)
        {
            context.Fill(Layout.Shines(index), shown);
        }
        else if (told.Back != back && CustomDrawing.ColorOf(told.Back, SystemColor.Window) is { } own)
        {
            context.Fill(at, own);
        }
        if (index == writes)
        {
            return;
        }
        InInk(context, told.Color, chosen);
        (Item item, Face face) = (At(index), context.Font.Face);
        Rect words = new(at.Left + FirstText, at.Top, at.Right, at.Bottom);
        switch (Kind)
        {
            case ListViewStyle.LargeIcons:
                new Lines(face, item.Cells[0], new Rect(at.Left, at.Top, at.Right, at.Top + (2 * face.Height)), TextFormat.WordBreak | TextFormat.Center | TextFormat.NoPrefix | TextFormat.EndEllipsis | TextFormat.EditControl | ReadsAs).Draw(context);
                break;
            case ListViewStyle.Tiles:
                (int down, int name, int under) = Layout.LinesOf(index);
                Rect line = new(at.Left, at.Top + down, at.Right - ListViewLayout.TileEnd, at.Top + down + (name * face.Height));
                new Lines(face, item.Cells[0], line, (name > 1 ? TextFormat.WordBreak | TextFormat.EditControl : TextFormat.SingleLine) | TextFormat.NoPrefix | TextFormat.EndEllipsis | ReadsAs).Draw(context);
                context.State.TextColor = shines is null && !Window.HasDarkTheme ? SecondLine : context.State.TextColor;
                for (int cell = 1; cell <= under; cell++)
                {
                    line = line with { Top = line.Bottom, Bottom = line.Bottom + face.Height };
                    new Lines(face, item.Cells[cell], line, TextFormat.SingleLine | TextFormat.NoPrefix | TextFormat.EndEllipsis | ReadsAs).Draw(context);
                }
                break;
            default:
                new Lines(face, item.Cells[0], words, TextFormat.SingleLine | TextFormat.VerticalCenter | TextFormat.NoPrefix | TextFormat.EndEllipsis | ReadsAs).Draw(context);
                break;
        }
    }

    /// <param name="tint">How much of the color of what is chosen lies over its picture.</param>
    private void DrawIcon(DeviceContext context, Item item, Rect icon, Rect label, float tint)
    {
        const int TileInset = 2;
        if (HasChecks)
        {
            bool isOver = Kind == ListViewStyle.LargeIcons;
            DrawCheck(context, item, isOver ? icon.Left + ((icon.Width - (Pictures?.Width ?? 0) - Layout.Box) / 2) : icon.Left - ListViewLayout.CheckRoom, icon.Top + (isOver ? (icon.Height - CheckSize) / 2 : ((Layout.Cell.Height - CheckSize) / 2) - 1));
        }
        if (Pictures is { } pictures && pictures.Holds(item.Picture))
        {
            int x = icon.Left + (Kind switch { ListViewStyle.LargeIcons => (icon.Width - pictures.Width + Layout.Box) / 2, ListViewStyle.Tiles => TileInset, _ => 0 });
            int y = Kind == ListViewStyle.LargeIcons ? icon.Top + 2 : icon.Top + ((icon.Height - pictures.Height) / 2);
            DrawPicture(context, pictures, item.Picture, x, y, tint);
        }
    }

    private static void DrawPicture(DeviceContext context, ImageList pictures, int picture, int x, int y, float tint) => context.Draw(canvas =>
    {
        SKRect at = SKRect.Create(x, y, pictures.Width, pictures.Height);
        using SKColorFilter? over = tint > 0 ? SKColorFilter.CreateBlendMode(SystemColors.Of(SystemColor.Highlight).WithAlpha((byte)(tint * byte.MaxValue)), SKBlendMode.SrcATop) : null;
        using SKPaint paint = new() { ColorFilter = over };
        int saved = tint > 0 ? canvas.SaveLayer(at, paint) : canvas.Save();
        pictures.Draw(canvas, picture, at);
        canvas.RestoreToCount(saved);
    });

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
