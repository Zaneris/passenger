using Passenger.Inspector;

namespace Passenger.UnitTests.LiveTree;

/// <summary>What a picture of an app's window keeps, the one rule Avalonia's, WPF's, WinUI's and Windows Forms' inspectors
/// draw by (<see cref="Serving.PictureOf"/>, <see cref="Serving.PartOf"/>): a part off the rule would picture another part of
/// the window than an agent asked for, an element too small to read, or a window too large to draw.</summary>
public sealed class PicturePartsTests
{
    /// <summary>A picture asked for with no part or scale named.</summary>
    private static readonly Request Asked = new(1, Wire.Capture);

    [Fact]
    public void A_picture_keeps_the_part_asked_at_the_windows_scaling_short_of_1600_pixels_and_refuses_one_outside_its_window() => Cases.All(
        ("an elements picture is its box at the windows scaling its longer side kept to 1600 pixels", An_elements_picture_is_its_box_at_the_windows_scaling_its_longer_side_kept_to_1600_pixels),
        ("a scale asked is lowered where the whole window would pass 25 million pixels", A_scale_asked_is_lowered_where_the_whole_window_would_pass_25_million_pixels),
        ("a part outside the window is refused naming the window's size", A_part_outside_the_window_is_refused_naming_the_windows_size),
        ("a part in pixels takes every pixel it touches within the drawing", A_part_in_pixels_takes_every_pixel_it_touches_within_the_drawing));

    private void An_elements_picture_is_its_box_at_the_windows_scaling_its_longer_side_kept_to_1600_pixels()
    {
        Assert.Equal((new Box(10, 20, 100, 40), 2.0), Serving.PictureOf(Asked, new Box(10, 20, 100, 40), "Button", 800, 600, 2));
        // The scale is the part's, not the window's: an element of a large window is pictured at its own size, as the window is.
        Assert.Equal((new Box(0, 0, 3200, 1000), 0.5), Serving.PictureOf(Asked, null, "Window", 3200, 1000, 2));
        Assert.Equal((new Box(0, 0, 400, 100), 2.0), Serving.PictureOf(Asked, new Box(0, 0, 400, 100), "Panel", 3200, 1000, 2));
        // An element partly out of its window is pictured as far as its window shows it.
        Assert.Equal((new Box(700, 500, 100, 100), 1.0), Serving.PictureOf(Asked, new Box(700, 500, 300, 300), "List", 800, 600, 1));
    }

    private void A_scale_asked_is_lowered_where_the_whole_window_would_pass_25_million_pixels()
    {
        (Box _, double scale) = Serving.PictureOf(Asked with { Scale = 8 }, null, "Window", 1000, 1000, 1);
        Assert.Equal(5, scale, 3);
        Assert.Equal(0.05, Serving.PictureOf(Asked with { Scale = 0.001 }, null, "Window", 100, 100, 1).Scale);
    }

    private void A_part_outside_the_window_is_refused_naming_the_windows_size()
    {
        Refusal asked = Assert.Throws<Refusal>(() => Serving.PictureOf(Asked with { Area = new Box(900, 0, 50, 50) }, null, "Button", 800, 600, 1));
        Assert.Equal("That part is outside the window, which is 800 by 600", asked.Message);
        Refusal element = Assert.Throws<Refusal>(() => Serving.PictureOf(Asked, new Box(10, 650, 50, 20), "Button \"OK\"", 800, 600, 1));
        Assert.Equal("Button \"OK\" is outside its window, which is 800 by 600", element.Message);
    }

    private void A_part_in_pixels_takes_every_pixel_it_touches_within_the_drawing()
    {
        Assert.Equal(new PicturePart(20, 40, 200, 80, 2), Serving.PartOf(new Box(10, 20, 100, 40), 2, 1600, 1200));
        // From half a pixel to a pixel and a half, both pixels touched are taken.
        Assert.Equal(new PicturePart(0, 0, 2, 2, 1), Serving.PartOf(new Box(0.5, 0.5, 1, 1), 1, 10, 10));
        Assert.Equal(new PicturePart(1598, 0, 2, 1200, 2), Serving.PartOf(new Box(799, 0, 10, 600), 2, 1600, 1200));
        Assert.Equal(new Box(5, 10, 50, 20), new PicturePart(10, 20, 100, 40, 2).Area);
    }
}
