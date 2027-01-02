using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The small window with a control's own help in it, as F1 brings it (HelpProvider): its words over the mouse, until a key, a press or another window takes it away.</summary>
internal sealed class HelpText : SystemControl
{
    private const int Beside = 4, Over = 5, Widest = 356;

    private static readonly Face Words = Face.Of("Segoe UI", -12, 400, italic: false);

    private readonly string words;
    private readonly nint before;
    private readonly bool isDark;

    private HelpText(Window window, string words, nint before) : base(window)
    {
        (this.words, this.before, isDark) = (words, before, Desk.Of(before)?.Top.IsDark == true);
        window.State = this;
    }

    protected override Face Face => Words;

    /// <summary>Shows words with the middle of their upper edge at a place on the screen, as near to it as the screen allows; its window.</summary>
    public static nint Show(string words, Point at)
    {
        const int Lifted = 7, ShownAsItself = 1;
        const uint IsTool = 0x80, IsOverAll = 0x8;
        nint before = Desk.Focus;
        words = words.ReplaceLineEndings("\n");
        Lines laid = new(Words, words, new Rect(0, 0, Widest, int.MaxValue), TextFormat.WordBreak | TextFormat.NoPrefix | TextFormat.CalculateOnly);
        int wide = laid.WordsWidth + (2 * Beside), high = laid.Height + (2 * Over) - 1;
        Rect screen = Screen.All[Screen.IndexOf(new Rect(at.X, at.Y, at.X + 1, at.Y + 1))].Work;
        int left = Math.Clamp(at.X - (wide / 2), screen.Left, Math.Max(screen.Left, screen.Right - wide)), top = Math.Clamp(at.Y - Lifted, screen.Top, Math.Max(screen.Top, screen.Bottom - high));
        Window window = SystemDialog.Named("#32770", string.Empty, new Creating { Style = Style.Popup | Style.ClipSiblings, ExtendedStyle = IsTool | IsOverAll, Parent = Desk.Active });
        HelpText shown = new(window, words, before);
        WindowKeeper.Put(window, 0, new Rect(left, top, left + wide, top + high), Place.NoZOrder);
        WindowCalls.ShowWindow(window.Handle, ShownAsItself);
        Desk.FocusOn(shown.Window.Handle);
        return window.Handle;
    }

    protected override nint? Answer(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Wm.KeyDown or Wm.SystemKeyDown or Wm.Help or Wm.LeftButtonDown or Wm.RightButtonDown:
                Desk.FocusOn(before);
                Go();
                return 0;
            case Wm.Activate when (w & 0xFFFF) == 0:
                Go();
                return 0;
            default:
                return null;
        }
    }

    private void Go()
    {
        if (!Window.Destroyed)
        {
            WindowKeeper.Destroy(Window);
        }
    }

    protected override void Draw(DeviceContext context)
    {
        const uint Edge = 0xFF767676, DarkPage = 0xFF2B2B2B;
        SKColor page = isDark ? new SKColor(DarkPage) : SystemColors.Of(SystemColor.Window);
        context.Draw(canvas => Shapes.Box(canvas, Client, (uint)page, Edge));
        context.State.TextColor = isDark ? SKColors.White : SystemColors.Of(SystemColor.WindowText);
        new Lines(Words, words, new Rect(Beside, Over - 1, Client.Right - Beside, Client.Bottom), TextFormat.WordBreak | TextFormat.NoPrefix).Draw(context);
    }
}
