using Passenger.Win32;
using SkiaSharp;

namespace Passenger.UnitTests.Forms;

/// <summary>What is drawn in part of a Windows Forms program's window leaves the rest of it to be drawn on.</summary>
[Collection(FailuresTests.Hearing)]
public sealed class SurfaceTests
{
    private const int Wide = 60, High = 20, Base = 15;

    /// <summary>A grid's column made narrower is drawn again in a strip a few pixels wide, wherever that crosses its words.</summary>
    [Theory]
    [InlineData(SKFontEdging.Antialias)]
    [InlineData(SKFontEdging.SubpixelAntialias)]
    [InlineData(SKFontEdging.Alias)]
    public void Words_drawn_in_strips_are_those_drawn_whole(SKFontEdging edging)
    {
        Face face = Face.Of("Segoe UI", -12, 400, italic: false);
        using SKPaint paint = new() { Color = SKColors.Black };
        using Surface whole = Blank(), strips = Blank();
        SKFontEdging before = face.Font.Edging;
        whole.Draw(null, 0, 0, Write);
        Assert.True(face.Font.Edging == before, "a drawing changes the font every other thread draws with, whose words come out with this one's edges");
        for (int x = 0; x < Wide; x++)
        {
            using SKRegion strip = new(new SKRectI(x, 0, x + 1, High));
            strips.Draw(strip, 0, 0, Write);
        }
        Assert.True(whole.Bitmap.Bytes.Any(each => each != byte.MaxValue), "nothing is written at all");
        Assert.True(whole.Bitmap.Bytes.AsSpan().SequenceEqual(strips.Bitmap.Bytes), "words drawn strip by strip are not those drawn at once");

        void Write(SKCanvas canvas) => face.Draw(canvas, "Coffee", 4, Base, paint, kerned: true, edging);
    }

    /// <summary>Whatever the reason, and whatever it had made of the canvas by then.</summary>
    [Fact]
    public void A_drawing_that_fails_leaves_the_rest_to_be_drawn_on_as_before()
    {
        using Surface surface = Blank();
        using SKRegion corner = new(new SKRectI(0, 0, 2, 2));
        Assert.Throws<InvalidOperationException>(() => surface.Draw(corner, 5, 5, canvas =>
        {
            canvas.Save();
            canvas.Scale(3);
            canvas.ClipRect(new SKRect(0, 0, 1, 1));
            throw new InvalidOperationException();
        }));
        using SKPaint black = new() { Color = SKColors.Black };
        surface.Draw(null, 0, 0, canvas => canvas.DrawRect(new SKRect(Wide - 2, High - 2, Wide, High), black));
        Assert.True(surface.Bitmap.GetPixel(Wide - 1, High - 1) == SKColors.Black, "the window shows nothing more past where one drawing failed");
        Assert.True(surface.Bitmap.GetPixel(Wide - 3, High - 1) == SKColors.White && surface.Bitmap.GetPixel(0, 0) == SKColors.White, "what is drawn after one that failed stands elsewhere");
    }

    [Fact]
    public void An_answer_that_breaks_is_told_of_once_for_each_place()
    {
        Action<string, Exception>? before = Failures.Broke;
        List<string> told = [];
        string function = $"Asked{Guid.NewGuid():N}";
        Failures.Broke = (name, _) =>
        {
            if (name == function)
            {
                told.Add(name);
            }
        };
        try
        {
            for (int i = 0; i < 3; i++)
            {
                Failures.Of(function, Assert.Throws<InvalidOperationException>((Action)(() => throw new InvalidOperationException($"{i}"))));
            }
        }
        finally
        {
            Failures.Broke = before;
        }
        Assert.Single(told);
    }

    /// <summary>A font whose own face isn't here is drawn in another's letters, and has to stay as high as an app laid it out for: a letter in a small round button is cut in half by a
    /// line a few pixels higher.</summary>
    [Fact]
    public void Every_family_a_windows_has_is_as_high_here_as_there()
    {
        const int Small = 20;
        string[] unmeasured = [.. Typefaces.Windows.Where(family => Metrics.Of(family, bold: false, italic: false)?.At(Small) is null)];
        Assert.True(unmeasured.Length == 0, $"An app may name these, and they are as high as whatever stands in for them: {string.Join(", ", unmeasured)}");
    }

    private static Surface Blank()
    {
        Surface made = Surface.Of(Wide, High, 1, opaque: true);
        made.Canvas.Clear(SKColors.White);
        return made;
    }
}
