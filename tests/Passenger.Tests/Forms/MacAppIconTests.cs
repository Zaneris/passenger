using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Passenger.Core;
using Passenger.FormsWindows;
using SkiaSharp;

namespace Passenger.Tests.Forms;

/// <summary>The picture a Windows Forms app started without a bundle has in a Mac's Dock: the one macOS makes of a bundle's icon, which since macOS 26 is a rounded plate with room around it,
/// whatever the icon's own shape (#4313). Nothing is shown: macOS is asked for a picture alone.</summary>
[AboutMacOS]
[Collection(Beside.Name)]
public sealed class MacAppIconTests
{
    private const int Side = 256;
    private static readonly SKColor Green = new(0, 230, 64), Red = new(220, 30, 30);

    [Fact]
    public void An_app_without_a_bundle_has_the_picture_macOS_makes_of_one()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOSVersionAtLeast(26), "The Dock is a Mac's, and macOS shapes every icon since 26 alone");
        // An app with windows has it already.
        NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit");
        Cases.All(
        [
            ("an icon that fills its square", () =>
            {
                using SKBitmap picture = Made((_, _) => Green);
                Assert.True(Like(Green, At(picture, 0.5)), $"the icon's own color isn't in the middle, but {At(picture, 0.5)}");
                Assert.True(Like(Green, At(picture, 0.2)), $"the plate isn't the icon's own out to its edges, but {At(picture, 0.2)}");
            }),
            ("one that lets the ground through", () =>
            {
                using SKBitmap picture = Made((x, y) => ((x - 128) * (x - 128)) + ((y - 128) * (y - 128)) < 100 * 100 ? Red : SKColors.Empty);
                Assert.True(Like(Red, At(picture, 0.5)), $"the icon's own color isn't in the middle, but {At(picture, 0.5)}");
                Assert.True(At(picture, 0.15).Alpha == byte.MaxValue && !Like(Red, At(picture, 0.15)), $"no plate stands below it: {At(picture, 0.15)}");
            }),
            ("no icon", () =>
            {
                using SKBitmap picture = Shaped(MacAppIcon.Of(null));
                Assert.Equal(byte.MaxValue, At(picture, 0.5).Alpha);
            }),
            ("a file that holds none", () =>
            {
                using SKBitmap picture = Shaped(MacAppIcon.Of([1, 2, 3]));
                Assert.Equal(byte.MaxValue, At(picture, 0.5).Alpha);
            }),
        ]);
    }

    private static SKBitmap Made(Func<int, int, SKColor> colors)
    {
        byte[] pixels = [.. Enumerable.Range(0, Side * Side).Select(at => colors(at % Side, at / Side)).SelectMany(color => new[] { color.Blue, color.Green, color.Red, color.Alpha })];
        byte[] png = PngFiles.OfBgra(pixels, Side, Side, Side * 4), head = [0, 0, 1, 0, 1, 0, 0, 0, 0, 0, 1, 0, 32, 0, 0, 0, 0, 0, 22, 0, 0, 0];
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(14), png.Length);
        return Shaped(MacAppIcon.Of([.. head, .. png]));
    }

    /// <summary>A picture sharp at the switcher's size on a screen of two pixels a point, with nothing in its corners and in the room around the plate.</summary>
    private static SKBitmap Shaped(byte[] png)
    {
        SKBitmap? picture = SKBitmap.Decode(png);
        Assert.NotNull(picture);
        Assert.True(picture.Width >= 512 && picture.Width == picture.Height, $"macOS gave one of {picture.Width}x{picture.Height}");
        Assert.Equal((0, 0), (picture.GetPixel(1, 1).Alpha, picture.GetPixel(picture.Width / 100, picture.Height / 2).Alpha));
        return picture;
    }

    /// <summary>A point so far along a picture, halfway down.</summary>
    private static SKColor At(SKBitmap picture, double across) => picture.GetPixel((int)(picture.Width * across), picture.Height / 2);

    /// <summary>A color as another, for what the screen's own profile and the plate's shine do to it.</summary>
    private static bool Like(SKColor one, SKColor other) => Math.Abs(one.Red - other.Red) + Math.Abs(one.Green - other.Green) + Math.Abs(one.Blue - other.Blue) < 200;
}
