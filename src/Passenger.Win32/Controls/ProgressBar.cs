using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A progress bar: how far it is, filled; one without end has a block run along it.</summary>
internal sealed unsafe class ProgressBar(Window window) : SystemControl(window)
{
    protected override bool TakesKeys => false;

    /// <summary>One that rises (PBS_VERTICAL), and one that runs without end (PBS_MARQUEE).</summary>
    private const uint Upright = 4, Endless = 8;

    private const uint Trough = 0xFFE6E6E6, Edging = 0xFFBCBCBC, Bar = 0xFF0F7B0F, Failed = 0xFFC42B1C, Held = 0xFF9D5D00;

    /// <summary>How what it tells of goes (PBST_).</summary>
    private const int Normal = 1, Error = 2, Paused = 3;

    /// <summary>A color it was not given (CLR_DEFAULT).</summary>
    private const uint Default = 0xFF000000;

    /// <summary>The colors it was given, which one drawn by a theme passes over.</summary>
    private uint bar = Default;
    private uint back = Default;
    private int least;
    private int most = 100;
    private int at;
    private int step = 10;
    private int state = Normal;

    /// <summary>One without end: since when it runs, and how long each step takes, in milliseconds; none while it stands.</summary>
    private (long Since, int Each)? runs;

    /// <summary>The timer that has its block go on.</summary>
    private const int Runner = 0x5052;

    public int Percent => SystemSays.Percent(least, most, at);

    protected override nint? Answer(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Common.ProgressSetPos:
                return To((int)w);
            case Common.ProgressMove:
                return To(at + (int)w);
            case Common.ProgressStep:
                // Past its end it begins again.
                return To(at + step > most ? least + ((at + step - least) % Math.Max(1, most - least)) : at + step);
            case Common.ProgressGetPos:
                return at;
            case Common.ProgressSetRange or Common.ProgressSetRangeInOne:
                nint range = WindowKeeper.Pair(least, most);
                (least, most) = message == Common.ProgressSetRange ? ((int)w, (int)l) : ((ushort)l, (ushort)(l >> 16));
                at = Math.Clamp(at, least, Math.Max(least, most));
                Repaint();
                return range;
            case Common.ProgressGetRange:
                if (l != 0)
                {
                    (((int*)l)[0], ((int*)l)[1]) = (least, most);
                }
                return w != 0 ? least : most;
            case Common.ProgressSetState:
                int stateBefore = state;
                if ((int)w is not (>= Normal and <= Paused))
                {
                    return 0;
                }
                state = (int)w;
                Repaint();
                return stateBefore;
            case Common.ProgressGetState:
                return state;
            case Common.ProgressSetBarColor or Common.ProgressSetBackColor:
                ref uint color = ref message == Common.ProgressSetBarColor ? ref bar : ref back;
                uint last = color;
                color = (uint)l;
                Repaint();
                return (nint)last;
            case Common.ProgressSetStep:
                (int stepBefore, step) = (step, (int)w);
                return stepBefore;
            case Common.ProgressGetStep:
                return step;
            case Common.ProgressSetMarquee:
                Run(w != 0, (int)l);
                return 0;
            case Wm.Timer when w == Runner:
                if (Window.IsShown)
                {
                    Repaint();
                }
                return 0;
            default:
                return null;
        }
    }

    /// <summary>Has the block of one without end run, faster the less it is given, or stand.</summary>
    private void Run(bool isRunning, int speed)
    {
        const int Least = 16, Usual = 30, Part = 4;
        int each = Math.Max(Least, (speed <= 0 ? Usual : speed) / Part);
        runs = !isRunning ? null : runs is { } before ? before with { Each = each } : (Ticks.Now, each);
        if (isRunning)
        {
            MessageCalls.SetTimer(Window.Handle, Runner, (uint)each, 0);
        }
        else
        {
            MessageCalls.KillTimer(Window.Handle, Runner);
        }
        Repaint();
    }

    /// <summary>Where the block of one without end is now, along a bar so long: it comes in at one end by steps, goes out at the other and begins anew.</summary>
    private (float From, float To) BlockIn(float along)
    {
        const int Long = 126, Step = 6;
        if (runs is not { } running)
        {
            return (0, 0);
        }
        long steps = (Ticks.Now - running.Since) / running.Each, round = (long)MathF.Ceiling((along + Long) / Step) + 1;
        float ends = (steps % round) * Step;
        return (Math.Clamp(ends - Long, 1, along - 1), Math.Clamp(ends, 1, along - 1));
    }

    /// <summary>How far it was before it went to a place, held within its range.</summary>
    private int To(int place)
    {
        (int before, at) = (at, Math.Clamp(place, least, Math.Max(least, most)));
        Repaint();
        return before;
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
        // In the system's own dark dialog it is dark; in an app's window it is as Windows draws it there.
        const uint DarkTrough = 0xFF3A3A3A, DarkEdging = 0xFF5A5A5A, DarkBar = 0xFF6CCB5F;
        bool isDark = Window.Parent?.State is TaskDialog { IsDark: true };
        Shapes.Box(canvas, whole, isDark ? DarkTrough : Trough, isDark ? DarkEdging : Edging);
        if (Window.Has(Endless) && BlockIn(Window.Has(Upright) ? whole.Height : whole.Width) is var (from, to) && to > from)
        {
            Shapes.Box(canvas, Window.Has(Upright) ? new SKRect(1, whole.Bottom - to, whole.Right - 1, whole.Bottom - from) : new SKRect(from, 1, to, whole.Bottom - 1), isDark ? DarkBar : Bar);
        }
        if (part > 0)
        {
            // A full one reaches its border, any other what it is of four pixels less.
            const int Less = 4;
            float along = Window.Has(Upright) ? whole.Height : whole.Width, length = part >= 1 ? along - 2 : MathF.Floor((along - Less) * part);
            SKRect full = Window.Has(Upright) ? new SKRect(1, whole.Bottom - 1 - length, whole.Right - 1, whole.Bottom - 1) : new SKRect(1, 1, 1 + length, whole.Bottom - 1);
            Shapes.Box(canvas, full, state switch { Error => Failed, Paused => Held, _ => isDark ? DarkBar : Bar });
        }
    });
}
