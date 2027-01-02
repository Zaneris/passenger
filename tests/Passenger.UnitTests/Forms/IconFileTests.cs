using Passenger.Win32;
using SkiaSharp;

namespace Passenger.UnitTests.Forms;

/// <summary>An icon a Windows Forms program saves, as a file every reader of icons takes (src/Passenger.Win32's GdiIcon).</summary>
public sealed class IconFileTests
{
    [Theory]
    [InlineData(16, 16)]
    [InlineData(33, 20)]
    [InlineData(256, 256)]
    public void An_icon_is_read_from_the_file_it_is_written_to_as_it_was(int width, int height)
    {
        using SKBitmap drawn = GdiIcon.Blank(width, height);
        for (int i = 0; i < width * height; i++)
        {
            // Solid colors, and one that lets half of what is behind it through.
            drawn.SetPixel(i % width, i / width, (i % 4) switch { 0 => SKColors.Transparent, 1 => new SKColor(200, 100, 50, 128), 2 => SKColors.Red, _ => SKColors.Navy });
        }
        byte[] file = new GdiIcon(drawn).ToFile();
        GdiIcon read = GdiIcon.FromFile(file)!;
        Assert.Equal(new Size(width, height), new Size(read.Picture.Width, read.Picture.Height));
        Assert.Equal(drawn.Pixels, read.Picture.Pixels);
        Assert.Equal((byte)width, file[6]);
    }
}
