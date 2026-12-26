using SkiaSharp;

namespace Passenger.Win32;

/// <summary>What stands in a window's own menu while it is open: a row for each of its items, the system's signs before them and their keys at the right, one of
/// them lit by the mouse or the arrows (tests/Win32Asks' mdi-menus).</summary>
internal sealed class MenuRows(Window window) : SystemControl(window)
{
    public const string ClassName = "MenuRows";

    private const int RowHeight = 22, LineHeight = 9, LineAt = 4, LineInset = 6, WordsAt = 35, SignAt = 11, KeysAfter = 34, AtRight = 23, Inset = 3;

    /// <summary>A sign's ink is not quite black.</summary>
    private const uint SignInk = 0xFF1A1A1A;

    /// <summary>How round the ground of the lit row is, and the line round one that the arrows lit.</summary>
    private const float Round = 4;

    private readonly List<(SystemMenu.Item Item, Rect Place, Face Face)> rows = [];
    private readonly Face plain = Face.Of("Segoe UI", -12, 400, italic: false), bold = Face.Of("Segoe UI", -12, 700, italic: false);

    protected override bool TakesKeys => false;

    /// <summary>Its colors: its ground, the line round it, the lit row's ground, the line between rows, and its words, those that are off paler.</summary>
    public (uint Ground, uint Edge, uint Lit, uint Line, uint Ink, uint Off) Look { get; private set; } = (0xFFF9F9F9, 0xFFE5E5E5, 0xFFF0F0F0, 0xFFD7D7D7, 0xFF000000, 0xFF999999);

    /// <summary>The row that is lit; none as it opens by the mouse, the first by the keys.</summary>
    public int Lit { get; private set; } = -1;

    /// <summary>Whether it was opened by the keys, which has the letters in its words marked.</summary>
    private bool byKeys;

    /// <summary>Whether the arrows lit a row, which has a line round it.</summary>
    private bool isStepped;

    /// <summary>Told of the item a person takes, and of the one that is lit now, and whether it was with the mouse.</summary>
    public Action<SystemMenu.Item, bool>? Taken { get; set; }

    public Action<SystemMenu.Item, bool>? Told { get; set; }

    /// <summary>Lays the items out; how much room they take.</summary>
    public Size Begin(SystemMenu menu, bool byKeys)
    {
        this.byKeys = byKeys;
        (Face Face, string[] Words)[] items = [.. menu.Items.Select(item => (FaceOf(menu, item), item.Text.Split('\t')))];
        int keys = items.Max(each => each.Words.Length > 1 ? each.Face.Width(each.Words[1], kerned: true) + KeysAfter : 0);
        int width = WordsAt + items.Max(each => new Lines(each.Face, each.Words[0], default, TextFormat.SingleLine).WordsWidth) + keys + AtRight, top = 0;
        foreach (SystemMenu.Item item in menu.Items)
        {
            int height = IsLine(item) ? LineHeight : RowHeight;
            rows.Add((item, new Rect(0, top, width, top + height), FaceOf(menu, item)));
            top += height;
        }
        return new Size(width, top);
    }

    /// <summary>The one a double click on the title or the icon is stands in bold: to close where none is said to be it.</summary>
    private Face FaceOf(SystemMenu menu, SystemMenu.Item item) => (item.How & SystemMenu.ByItself) != 0 || (item.Id == SystemCommand.Close && menu.Items.TrueForAll(each => (each.How & SystemMenu.ByItself) == 0)) ? bold : plain;

    private static bool IsLine(SystemMenu.Item item) => (item.How & SystemMenu.Line) != 0;

    private static bool IsOff(SystemMenu.Item item) => (item.How & (SystemMenu.Gray | SystemMenu.Off)) != 0;

    /// <summary>The keys that opened it have its first row lit.</summary>
    public void LightFirst() => Light(0);

    private void Light(int row, bool steps = false, bool byMouse = false)
    {
        if (row != Lit || steps != isStepped)
        {
            (Lit, isStepped) = (row, steps);
            Repaint();
            if (row >= 0)
            {
                Told?.Invoke(rows[row].Item, byMouse);
            }
        }
    }

    /// <summary>Goes on to the next row, or back, round the ends and over the lines.</summary>
    public void Step(int by)
    {
        int at = Lit < 0 && by < 0 ? 0 : Lit;
        do
        {
            at = (at + by + rows.Count) % rows.Count;
        }
        while (IsLine(rows[at].Item));
        Light(at, steps: true);
    }

    public void TakeLit(bool byMouse = false)
    {
        if (Lit >= 0 && (rows[Lit].Item.How & SystemMenu.Within) != 0)
        {
            Failures.Tell("a menu the program puts within a window's own menu is listed there but doesn't open");
        }
        else if (Lit >= 0 && !IsOff(rows[Lit].Item))
        {
            Taken?.Invoke(rows[Lit].Item, byMouse);
        }
    }

    /// <summary>Takes the item a letter stands for, the one marked in its words; whether there is one.</summary>
    public bool Letter(char letter)
    {
        int at = rows.FindIndex(row => MarkOf(row.Item.Text) is { } mark && char.ToUpperInvariant(mark) == char.ToUpperInvariant(letter));
        if (at < 0)
        {
            return false;
        }
        Light(at);
        TakeLit();
        return true;
    }

    private static char? MarkOf(string text) => text.IndexOf('&', StringComparison.Ordinal) is >= 0 and int at && at + 1 < text.Length ? text[at + 1] : null;

    private int RowAt(nint at)
    {
        Point point = new((short)at, (short)(at >> 16));
        return rows.FindIndex(row => row.Place.Holds(point) && !IsLine(row.Item));
    }

    protected override nint? Answer(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Wm.MouseMove:
                Light(RowAt(l), byMouse: true);
                return 0;
            case Wm.LeftButtonUp or Wm.RightButtonUp:
                Light(RowAt(l), byMouse: true);
                TakeLit(byMouse: true);
                return 0;
            default:
                return null;
        }
    }

    protected override void Draw(DeviceContext context)
    {
        (uint ground, _, uint lit, uint line, uint ink, uint off) = Look;
        context.Fill(Client, new SKColor(ground));
        for (int i = 0; i < rows.Count; i++)
        {
            (SystemMenu.Item item, Rect place, Face face) = rows[i];
            if (IsLine(item))
            {
                context.Fill(new Rect(LineInset, place.Top + LineAt, place.Right - LineInset, place.Top + LineAt + 1), new SKColor(line));
                continue;
            }
            if (i == Lit)
            {
                SKRect whole = new(Inset, place.Top, place.Right - Inset, place.Bottom);
                (uint within, uint round) = isStepped ? (ground, ink) : (lit, lit);
                context.Draw(canvas => Shapes.Rounded(canvas, whole, Round, within, round, round));
            }
            uint color = IsOff(item) ? off : ink;
            context.Draw(canvas => Sign(canvas, (int)item.Id, place.Top, color == ink ? color | SignInk : color));
            context.State.TextColor = new SKColor(color);
            string[] words = item.Text.Split('\t');
            const uint Row = TextFormat.SingleLine | TextFormat.VerticalCenter;
            new Lines(face, words[0], new Rect(WordsAt, place.Top, place.Right, place.Bottom), Row | (byKeys ? 0 : TextFormat.HidePrefix)).Draw(context);
            if (words.Length > 1)
            {
                new Lines(face, words[1], new Rect(WordsAt, place.Top, place.Right - AtRight, place.Bottom), Row | TextFormat.Right).Draw(context);
            }
        }
    }

    /// <summary>What Windows 11 shows before an item, in lines a little thicker than a pixel.</summary>
    private static void Sign(SKCanvas canvas, int command, int top, uint ink)
    {
        const float Thick = 1.25f, Round = 1;
        using SKPaint paint = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = Thick, Color = new SKColor(ink) };
        switch (command)
        {
            case SystemCommand.Minimize:
                Shapes.Line(canvas, ink, Thick, [At(0, 10.625f), At(9, 10.625f)]);
                break;
            case SystemCommand.Maximize:
                canvas.DrawRoundRect(Between(1.125f, 7.625f, 7.875f, 14.375f), Round, Round, paint);
                break;
            case SystemCommand.Restore:
                canvas.DrawRoundRect(Between(1.125f, 9.125f, 6.375f, 14.375f), Round, Round, paint);
                Shapes.Line(canvas, ink, Thick, [At(2.6f, 7.625f), At(6.9f, 7.625f), At(7.875f, 8.6f), At(7.875f, 12.7f)]);
                break;
            case SystemCommand.Close:
                Shapes.Line(canvas, ink, Thick, [At(0.5f, 7), At(8.5f, 15)]);
                Shapes.Line(canvas, ink, Thick, [At(8.5f, 7), At(0.5f, 15)]);
                break;
        }

        SKPoint At(float x, float y) => new(SignAt + x, top + y);

        SKRect Between(float left, float upper, float right, float lower) => new(SignAt + left, top + upper, SignAt + right, top + lower);
    }
}
