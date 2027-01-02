using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A button that is a link (BS_COMMANDLINK): an arrow, or a shield where it asks for more rights, its words large, and a note under them; and the shield any
/// button may have.</summary>
internal sealed partial class PushButton
{
    /// <summary>Its messages (BCM_).</summary>
    public const uint SetNote = 0x1609, GetNote = 0x160A, GetNoteLength = 0x160B, SetShield = 0x160C;

    private const int ShieldSize = 16, ShieldRoom = 20;

    /// <summary>What stands round a link's words, and between its sign and them.</summary>
    private const int LinkEdge = 10, LinkSign = 8, ArrowSize = 20, BesideSign = 5, AboveNote = 1;

    private static readonly Face Large = Face.Of("Segoe UI", -16, 400, italic: false), Small = Face.Of("Segoe UI", -12, 400, italic: false);

    private string note = string.Empty;
    private bool hasShield;
    private bool isUnder;

    /// <summary>What stands under a link's words.</summary>
    public string Note => note;

    private bool IsLink => Kind is ButtonStyle.Link or ButtonStyle.DefaultLink;

    private int WordsAt => LinkSign + (hasShield ? ShieldSize : ArrowSize) + BesideSign;

    private unsafe nint? Linked(uint message, nint w, nint l)
    {
        switch (message)
        {
            case SetNote:
                note = l == 0 ? string.Empty : new string((char*)l);
                Repaint();
                return IsLink ? 1 : 0;
            case GetNoteLength:
                return note.Length;
            case GetNote when w != 0 && l != 0:
                int room = *(int*)w;
                *(int*)w = note.Length + 1;
                if (room <= note.Length)
                {
                    return 0;
                }
                note.AsSpan().CopyTo(new Span<char>((void*)l, room));
                ((char*)l)[note.Length] = '\0';
                return 1;
            case SetShield:
                hasShield = l != 0;
                Repaint();
                return 1;
            case Wm.MouseMove when IsLink && !isUnder:
                isUnder = true;
                Desk.Mine.Input.Track(Window, leaving: true, resting: false, after: 0);
                Repaint();
                return 0;
            case Wm.MouseLeave when isUnder:
                isUnder = false;
                Repaint();
                return 0;
            default:
                return null;
        }
    }

    private const uint LinkFormat = TextFormat.WordBreak | TextFormat.EditControl;

    /// <summary>How wide the longer of a link's words and its note is.</summary>
    public static int WidthOf(string text, string note) => Math.Max(Widest(Large, text.Replace("&", string.Empty, StringComparison.Ordinal)), Widest(Small, note));

    private static int Widest(Face face, string words) => words.Split('\n').Max(line => face.Width(line, kerned: true));

    /// <summary>How high a link of so many dots across is, whose words and note are these.</summary>
    public static int HeightOf(string text, string note, bool hasShield, int width)
    {
        int room = Math.Max(1, width - LinkSign - (hasShield ? ShieldSize : ArrowSize) - BesideSign - LinkEdge);
        return (2 * LinkEdge) + High(Large, text) + (note.Length == 0 ? 0 : AboveNote + High(Small, note, TextFormat.NoPrefix));

        int High(Face face, string words, uint more = 0) => new Lines(face, words, new Rect(0, 0, room, int.MaxValue), LinkFormat | TextFormat.CalculateOnly | more).Height;
    }

    private void DrawLink(DeviceContext context)
    {
        const uint Rest = 0xFF0078D7, Hot = 0xFF074AE5, Down = 0xFF062073, Off = 0xFF7E859C, RestDark = 0xFF4CC2FF, OffDark = 0xFF9A9A9A;
        const uint Edge = 0xFFBFDDF5, Lit = 0xFFE5F1FB, LitEdge = 0xFF99C9EF, Pressed = 0xFFCCE4F7, EdgeDark = 0xFF5A5A5A, LitDark = 0xFF3A3A3A;
        bool isDark = Window.HasDarkTheme, isLit = Window.IsEnabled && (isUnder || isPressed);
        SKColor ink = new((Window.IsEnabled, isDark) switch { (false, true) => OffDark, (false, false) => Off, (true, true) => RestDark, _ => isPressed ? Down : isUnder ? Hot : Rest });
        if (isLit || Kind == ButtonStyle.DefaultLink)
        {
            context.Draw(canvas => Shapes.Box(canvas, Client, isLit ? isDark ? LitDark : isPressed ? Pressed : Lit : 0, isDark ? EdgeDark : isLit ? LitEdge : Edge));
        }
        int from = WordsAt, y = LinkEdge;
        Rect words = new(from, y, Client.Width - LinkEdge, Client.Height);
        Lines title = new(Large, Window.Text, words, LinkFormat | LettersAs | ReadsAs), under = new(Small, note, words with { Top = y + title.Height + AboveNote }, LinkFormat | TextFormat.NoPrefix | ReadsAs);
        SKColor before = context.State.TextColor;
        context.State.TextColor = ink;
        title.Draw(context);
        if (note.Length > 0)
        {
            under.Draw(context);
        }
        context.State.TextColor = before;
        if (hasShield)
        {
            DrawShield(context, LinkSign, y + 2);
        }
        else
        {
            context.Draw(canvas => DrawArrow(canvas, LinkSign, y + 1 + ((Large.Height - ArrowSize) / 2), ink));
        }
        if (MarksFocus)
        {
            const int Within = 3;
            MarkFocus(context, new Rect(Within, Within, Client.Width - Within, Client.Height - Within));
        }
    }

    private static void DrawArrow(SKCanvas canvas, float x, float y, SKColor ink)
    {
        const float Middle = 10.5f, Tip = 17.5f, Barb = 6, Thick = 1.25f;
        using SKPaint line = new() { IsAntialias = true, Color = ink, Style = SKPaintStyle.Stroke, StrokeWidth = Thick };
        using SKPathBuilder shape = new();
        shape.MoveTo(x, y + Middle);
        shape.LineTo(x + Tip, y + Middle);
        shape.MoveTo(x + Tip - Barb, y + Middle - Barb);
        shape.LineTo(x + Tip, y + Middle);
        shape.LineTo(x + Tip - Barb, y + Middle + Barb);
        using SKPath path = shape.Detach();
        canvas.DrawPath(path, line);
    }

    private static readonly Lazy<GdiIcon> Shield = new(() => IconCalls.OfSystem(IconCalls.ShieldName));

    private static void DrawShield(DeviceContext context, int x, int y) => Shield.Value.Draw(context, SKRect.Create(x, y, ShieldSize, ShieldSize));
}
