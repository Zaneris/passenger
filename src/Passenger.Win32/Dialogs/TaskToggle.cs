using SkiaSharp;

namespace Passenger.Win32;

/// <summary>What shows more of a dialog of tasks, or hides it again: an arrow that points where it goes, and its words.</summary>
internal sealed class TaskToggle(Window window, Func<bool> isDark) : SystemControl(window)
{
    private const int MarkSize = 19;

    /// <summary>Where its words begin, and those of the box to tick under it.</summary>
    public const int WordsAt = 27;

    private bool isUnder;

    public bool IsOpen { get; private set; }

    protected override Face Face => TaskLayout.Body;

    public void Say(bool isOpen, string words)
    {
        IsOpen = isOpen;
        Window.Text = words;
        Repaint();
    }

    protected override nint? Answer(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Wm.GetDialogCode:
                return DialogCode.Button | DialogCode.DefaultButton;
            case Bm.Click or Wm.LeftButtonUp or Wm.LeftButtonDoubleClick:
            case Wm.KeyUp when w == VirtualKey.Space:
                Tell(0);
                return 0;
            case Wm.MouseMove when !isUnder:
                isUnder = true;
                Desk.Mine.Input.Track(Window, leaving: true, resting: false, after: 0);
                Repaint();
                return 0;
            case Wm.MouseLeave:
                isUnder = false;
                Repaint();
                return 0;
            case Wm.SetFocus or Wm.KillFocus:
                Repaint();
                return 0;
            default:
                return null;
        }
    }

    protected override void Draw(DeviceContext context)
    {
        const uint Mark = 0xFF5C5C5C, MarkDark = 0xFFC8C8C8, Lit = 0xFFE0E0E0, LitDark = 0xFF3A3A3A;
        const float Half = 4, Deep = 2, Thick = 1.25f;
        context.Fill(Client, Ground(context, Wm.ColorButton, SystemColor.ButtonFace));
        float middle = Client.Height / 2f, x = MarkSize / 2f, down = IsOpen ? -Deep : Deep;
        context.Draw(canvas =>
        {
            if (isUnder)
            {
                Shapes.Rounded(canvas, new Rect(0, 1, MarkSize, 1 + MarkSize), 3, isDark() ? LitDark : Lit, 0, 0);
            }
            using SKPaint line = new() { IsAntialias = true, Color = new SKColor(isDark() ? MarkDark : Mark), Style = SKPaintStyle.Stroke, StrokeWidth = Thick };
            using SKPathBuilder shape = new();
            shape.MoveTo(x - Half, middle - down);
            shape.LineTo(x, middle + down);
            shape.LineTo(x + Half, middle - down);
            using SKPath path = shape.Detach();
            canvas.DrawPath(path, line);
        });
        uint format = TextFormat.WordBreak | LettersAs;
        int high = new Lines(Face, Window.Text, new Rect(WordsAt, 0, Client.Width, Client.Height), format | TextFormat.CalculateOnly).Height, top = Math.Max(0, (Client.Height - high) / 2 - 1);
        Rect words = new(WordsAt, top, Client.Width, top + high);
        Write(context, Window.Text, words, format, context.State.TextColor);
        if (MarksFocus)
        {
            MarkFocus(context, new Rect(WordsAt - 1, Math.Max(0, top - 1), Client.Width - 1, top + high + 1));
        }
    }
}
