using SkiaSharp;

namespace Passenger.Win32;

/// <summary>What the color dialog draws itself: a part a person points in, or goes through with the arrows once it has the keys.</summary>
internal abstract class ColorPart(Window window) : SystemControl(window)
{
    protected ColorChooser? Chooser => Window.Parent?.State as ColorChooser;

    protected bool HasKeys => Desk.Focus == Window.Handle;

    /// <summary>A point of it was pressed, or the mouse moved there with the button held.</summary>
    protected virtual void Pointed(int x, int y)
    {
    }

    /// <summary>One of the arrows was pressed: so far across and so far down.</summary>
    protected virtual void Moved(int across, int down)
    {
    }

    protected override nint? Answer(uint message, nint w, nint l)
    {
        const int WantsArrows = 1;
        switch (message)
        {
            case Wm.GetDialogCode:
                return WantsArrows;
            case Wm.SetFocus or Wm.KillFocus:
                Repaint();
                return 0;
            case Wm.LeftButtonDown or Wm.LeftButtonDoubleClick:
                Desk.CaptureBy(Window.Handle);
                Pointed((short)l, (short)(l >> 16));
                return 0;
            case Wm.MouseMove when Desk.Capture == Window.Handle:
                Pointed((short)l, (short)(l >> 16));
                return 0;
            case Wm.LeftButtonUp when Desk.Capture == Window.Handle:
                Desk.CaptureBy(0);
                return 0;
            case Wm.KeyDown when (int)w is VirtualKey.Left or VirtualKey.Right or VirtualKey.Up or VirtualKey.Down:
                Moved((int)w switch { VirtualKey.Left => -1, VirtualKey.Right => 1, _ => 0 }, (int)w switch { VirtualKey.Up => -1, VirtualKey.Down => 1, _ => 0 });
                return 0;
            default:
                return null;
        }
    }

    protected void Ground(DeviceContext context) => context.Fill(Client, Ground(context, Wm.ColorStatic, SystemColor.ButtonFace));

    /// <summary>A line round a place, in the color words have here.</summary>
    protected static void Round(DeviceContext context, Rect at, SKColor color, float wide = 1)
    {
        using SKPaint line = new() { Color = color, Style = SKPaintStyle.Stroke, StrokeWidth = wide, IsAntialias = true };
        SKRect inside = at;
        inside.Inflate(-wide / 2, -wide / 2);
        context.Draw(canvas => canvas.DrawRoundRect(inside, 3, 3, line));
    }
}

/// <summary>Colors to pick from, eight in a row: the ones always there, or the program's own.</summary>
internal sealed class ColorSwatches(Window window) : ColorPart(window)
{
    public const int Across = 8, Wide = 22, High = 18, Beside = 5, Below = 6;

    /// <summary>The one a person went to last, by its number.</summary>
    private int at;

    /// <summary>Whether the one gone to is chosen: a color typed or mixed after it is none of these.</summary>
    public bool IsChosen { get; private set; }

    public int At => at;

    private IReadOnlyList<uint> Colors => Chooser?.ColorsOf(Window) ?? [];

    public static (int Width, int Height) SizeOf(int count) => ((Across * (Wide + Beside)) - Beside, (count / Across * (High + Below)) - Below);

    /// <summary>Marks the first of a color as chosen, or none where it isn't here.</summary>
    public bool Mark(uint? color)
    {
        int found = color is { } asked ? Colors.ToList().IndexOf(asked) : -1;
        (at, IsChosen) = (found < 0 ? at : found, found >= 0);
        Repaint();
        return found >= 0;
    }

    private static Rect PlaceOf(int number)
    {
        int left = number % Across * (Wide + Beside), top = number / Across * (High + Below);
        return new Rect(left, top, left + Wide, top + High);
    }

    protected override void Pointed(int x, int y)
    {
        int number = (Math.Clamp(y / (High + Below), 0, (Colors.Count / Across) - 1) * Across) + Math.Clamp(x / (Wide + Beside), 0, Across - 1);
        Take(number);
    }

    protected override void Moved(int across, int down)
    {
        int to = at + across + (down * Across);
        if (to >= 0 && to < Colors.Count)
        {
            Take(to);
        }
    }

    protected override nint? Answer(uint message, nint w, nint l)
    {
        if (message == Wm.KeyDown && w == VirtualKey.Space)
        {
            Take(at);
            return 0;
        }
        return base.Answer(message, w, l);
    }

    private void Take(int number)
    {
        (at, IsChosen) = (number, true);
        Repaint();
        Chooser?.Picked(this, Colors[number]);
    }

    protected override void Draw(DeviceContext context)
    {
        Ground(context);
        SKColor ink = context.State.TextColor;
        IReadOnlyList<uint> colors = Colors;
        for (int i = 0; i < colors.Count; i++)
        {
            Rect place = PlaceOf(i);
            context.Fill(new Rect(place.Left + 2, place.Top + 2, place.Right - 2, place.Bottom - 2), Contexts.ColorOf(colors[i]));
            Round(context, new Rect(place.Left + 1, place.Top + 1, place.Right - 1, place.Bottom - 1), ink.WithAlpha(110));
            if (i == at && (IsChosen || HasKeys))
            {
                Round(context, place, HasKeys ? SystemColors.Of(SystemColor.Highlight) : ink, wide: 2);
            }
        }
    }
}

/// <summary>Every hue across and every saturation from below, at the middle of light, with a mark where the color chosen lies.</summary>
internal sealed class ColorField(Window window) : ColorPart(window)
{
    private const int Cells = 60;

    private static SKImage? drawn;

    protected override void Pointed(int x, int y)
    {
        int hue = Math.Clamp(x * ColorTones.Steps / Math.Max(1, Client.Width - 1), 0, ColorTones.Steps - 1), saturation = ColorTones.Steps - Math.Clamp(y * ColorTones.Steps / Math.Max(1, Client.Height - 1), 0, ColorTones.Steps);
        Chooser?.Toned(tones => tones with { Hue = hue, Saturation = saturation });
    }

    protected override void Moved(int across, int down) =>
        Chooser?.Toned(tones => tones with { Hue = Math.Clamp(tones.Hue + across, 0, ColorTones.Steps - 1), Saturation = Math.Clamp(tones.Saturation - down, 0, ColorTones.Steps) });

    protected override void Draw(DeviceContext context)
    {
        const int Arm = 9, Gap = 3;
        SKImage field = drawn ??= Made();
        context.Draw(canvas => canvas.DrawImage(field, Client, new SKSamplingOptions(SKFilterMode.Linear)));
        Round(context, Client, HasKeys ? SystemColors.Of(SystemColor.Highlight) : context.State.TextColor.WithAlpha(110), HasKeys ? 2 : 1);
        if (Chooser is not { } chooser)
        {
            return;
        }
        float x = chooser.Tones.Hue * (Client.Width - 1f) / ColorTones.Steps, y = (ColorTones.Steps - chooser.Tones.Saturation) * (Client.Height - 1f) / ColorTones.Steps;
        using SKPaint under = new() { Color = SKColors.White, StrokeWidth = 4, IsAntialias = true }, cross = new() { Color = SKColors.Black, StrokeWidth = 2, IsAntialias = true };
        context.Draw(canvas =>
        {
            foreach (SKPaint paint in new[] { under, cross })
            {
                foreach ((int across, int down) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    canvas.DrawLine(x + (across * Gap), y + (down * Gap), x + (across * Arm), y + (down * Arm), paint);
                }
            }
        });
    }

    private static SKImage Made()
    {
        using SKBitmap cells = new(new SKImageInfo(Cells, Cells, SKColorType.Bgra8888, SKAlphaType.Opaque));
        for (int y = 0; y < Cells; y++)
        {
            for (int x = 0; x < Cells; x++)
            {
                cells.SetPixel(x, y, ColorChooser.Shown(new ColorTones(x * ColorTones.Steps / Cells, ColorTones.Steps - (y * ColorTones.Steps / (Cells - 1)), ColorTones.Steps / 2)));
            }
        }
        return SKImage.FromBitmap(cells);
    }
}

/// <summary>The color chosen in every light, the lightest above, with an arrow at its own.</summary>
internal sealed class ColorBar(Window window) : ColorPart(window)
{
    /// <summary>The room its arrow has beside it, and above and below it for half of the arrow.</summary>
    public const int ArrowRoom = 12, Half = 6;

    private Rect Bar => new(0, Half, Client.Width - ArrowRoom, Client.Height - Half);

    protected override void Pointed(int x, int y) => Chooser?.Toned(tones => tones with { Light = ColorTones.Steps - Math.Clamp((y - Half) * ColorTones.Steps / Math.Max(1, Bar.Height - 1), 0, ColorTones.Steps) });

    protected override void Moved(int across, int down) => Chooser?.Toned(tones => tones with { Light = Math.Clamp(tones.Light - down + across, 0, ColorTones.Steps) });

    protected override void Draw(DeviceContext context)
    {
        Ground(context);
        if (Chooser is not { } chooser)
        {
            return;
        }
        Rect bar = Bar;
        for (int y = bar.Top; y < bar.Bottom; y++)
        {
            context.Fill(new Rect(bar.Left, y, bar.Right, y + 1), ColorChooser.Shown(chooser.Tones with { Light = ColorTones.Steps - ((y - bar.Top) * ColorTones.Steps / Math.Max(1, bar.Height - 1)) }));
        }
        SKColor ink = context.State.TextColor;
        Round(context, bar, ink.WithAlpha(110));
        float at = bar.Top + ((ColorTones.Steps - chooser.Tones.Light) * (bar.Height - 1f) / ColorTones.Steps);
        using SKPathBuilder sides = new();
        sides.MoveTo(bar.Right + 3, at);
        sides.LineTo(Client.Width, at - Half);
        sides.LineTo(Client.Width, at + Half);
        sides.Close();
        using SKPath arrow = sides.Detach();
        using SKPaint paint = new() { Color = HasKeys ? SystemColors.Of(SystemColor.Highlight) : ink, IsAntialias = true };
        context.Draw(canvas => canvas.DrawPath(arrow, paint));
    }
}

/// <summary>The color as it is now, to look at.</summary>
internal sealed class ColorShown(Window window) : ColorPart(window)
{
    protected override bool TakesKeys => false;

    protected override void Draw(DeviceContext context)
    {
        Ground(context);
        if (Chooser is { } chooser)
        {
            context.Fill(new Rect(1, 1, Client.Width - 1, Client.Height - 1), Contexts.ColorOf(chooser.Color));
            Round(context, Client, context.State.TextColor.WithAlpha(110));
        }
    }
}
