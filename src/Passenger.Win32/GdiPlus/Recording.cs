using SkiaSharp;

namespace Passenger.Win32;

/// <summary>Drawing kept as steps, which are done again at whatever size it is drawn in: a page as a preview has it. How large a pixel is is known only then, so what
/// goes by that, as a line that is never thinner than one, is worked out anew each time.</summary>
internal sealed class Recording
{
    private readonly SKPictureRecorder recorder = new();

    /// <summary>What is worked out late: held here, as Skia holds only its own half of each.</summary>
    private readonly List<Step> late = [];

    private SKDrawable? whole;

    /// <summary>How many pixels each unit has of the surface it is drawn on now.</summary>
    private float fine = 1;

    /// <summary>What is drawn, kept: its paints and paths may be gone afterwards.</summary>
    public static SKPicture Of(Action<SKCanvas> draw)
    {
        const float Far = 1e7f;
        using SKPictureRecorder one = new();
        draw(one.BeginRecording(new SKRect(-Far, -Far, Far, Far)));
        return one.EndRecording();
    }

    public SKCanvas Begin(int width, int height) => recorder.BeginRecording(SKRect.Create(width, height));

    /// <summary>Draws on a canvas of this recording by a step that is done once it is drawn again, told then how many pixels one of its
    /// units has, and how many of the surface's own each of those has.</summary>
    public void Late(SKCanvas canvas, Action<SKCanvas, float, float> draw)
    {
        Step step = new(this, draw);
        late.Add(step);
        canvas.DrawDrawable(step, 0, 0);
    }

    /// <summary>Does all its steps again; from the first time on nothing more is recorded.</summary>
    public void Play(SKCanvas canvas, float finer = 1)
    {
        End();
        fine = finer;
        canvas.DrawDrawable(whole, 0, 0);
    }

    /// <summary>Records nothing more; whether it did till now.</summary>
    public bool End()
    {
        if (whole is not null)
        {
            return false;
        }
        whole = recorder.EndRecordingAsDrawable();
        recorder.Dispose();
        return true;
    }

    private sealed class Step(Recording of, Action<SKCanvas, float, float> draw) : SKDrawable
    {
        protected override void OnDraw(SKCanvas canvas)
        {
            SKMatrix matrix = canvas.TotalMatrix;
            draw(canvas, MathF.Sqrt(MathF.Abs((matrix.ScaleX * matrix.ScaleY) - (matrix.SkewX * matrix.SkewY))) / of.fine, of.fine);
        }
    }
}
