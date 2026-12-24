using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A progress bar: how far it is, filled.</summary>
internal sealed class ProgressBar(Window window) : SystemControl(window)
{
    protected override bool TakesKeys => false;

    /// <summary>One that rises (PBS_VERTICAL), and one that runs without end (PBS_MARQUEE).</summary>
    private const uint Upright = 4, Endless = 8;

    private const uint Trough = 0xFFE6E6E6, Edging = 0xFFBCBCBC, Bar = 0xFF0F7B0F;

    /// <summary>A color it was not given (CLR_DEFAULT).</summary>
    private const uint Default = 0xFF000000;

    /// <summary>The colors it was given, which one drawn by a theme passes over.</summary>
    private uint bar = Default;
    private uint back = Default;
    private int least;
    private int most = 100;
    private int at;

    protected override nint? Answer(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Common.ProgressSetPos:
                int before = at;
                at = Math.Clamp((int)w, least, most);
                Repaint();
                return before;
            case Common.ProgressSetRange:
                (least, most) = ((int)w, (int)l);
                at = Math.Clamp(at, least, Math.Max(least, most));
                Repaint();
                return 0;
            case Common.ProgressSetBarColor or Common.ProgressSetBackColor:
                ref uint color = ref message == Common.ProgressSetBarColor ? ref bar : ref back;
                uint last = color;
                color = (uint)l;
                Repaint();
                return (nint)last;
            case Common.ProgressSetStep or Common.ProgressSetMarquee:
                // Its step moves nothing until asked.
                return 0;
            default:
                return null;
        }
    }

    protected override void Draw(DeviceContext context) => context.Draw(canvas =>
    {
        SKRect whole = Client;
        float part = Window.Has(Endless) || most <= least ? 0 : (at - least) / (float)(most - least);
        if (Window.HasNoTheme)
        {
            Shapes.Box(canvas, whole, (uint)(back == Default ? SystemColors.Of(SystemColor.ButtonFace) : Contexts.ColorOf(back)));
            whole.Inflate(-1, -1);
            uint filled = (uint)(bar == Default ? SystemColors.Of(SystemColor.Highlight) : Contexts.ColorOf(bar));
            Shapes.Box(canvas, Window.Has(Upright) ? new SKRect(whole.Left, whole.Bottom - MathF.Round(whole.Height * part), whole.Right, whole.Bottom) : new SKRect(whole.Left, whole.Top, whole.Left + MathF.Round(whole.Width * part), whole.Bottom), filled);
            return;
        }
        Shapes.Box(canvas, whole, Trough, Edging);
        if (part > 0)
        {
            SKRect full = Window.Has(Upright) ? new SKRect(1, whole.Bottom - MathF.Round(whole.Height * part), whole.Right - 1, whole.Bottom) : new SKRect(0, 1, MathF.Round(whole.Width * part), whole.Bottom - 1);
            Shapes.Box(canvas, full, Bar);
        }
    });
}
