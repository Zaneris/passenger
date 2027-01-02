using Passenger.App.Containers;
using Passenger.App.LiveTree;
using Passenger.App.Mcp;
using Passenger.Inspector;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>What an agent is told of an app that shows a secret: its words masked wherever they stand in a text, and its
/// place in a picture painted over.</summary>
[Collection(Beside.Name)]
public sealed class AppSecretsTests
{
    private const string Kept = "hunter2secret";

    private const string Connection = $"Server=db;User Id=shop;Password={Kept}";

    private static readonly Func<string, string> Masking = ContainerSecrets.Masking();

    [Fact]
    public void An_app_that_shows_a_secret_tells_an_agent_neither_it_nor_half_of_it() => Cases.All(
        ("a connection string's password is masked and its element known", A_connection_strings_password_is_masked_and_its_element_known),
        ("a secret past what a line carries is known too", A_secret_past_what_a_line_carries_is_known_too),
        ("a text longer than was read is taken to hold one", A_text_longer_than_was_read_is_taken_to_hold_one),
        ("a property named as a secret hides its text and no other value", A_property_named_as_a_secret_hides_its_text_and_no_other_value),
        ("only what a person sees is painted over never a windows title", Only_what_a_person_sees_is_painted_over_never_a_windows_title));

    /// <summary>A place given in a window's units is painted at the picture's scale, from the part it shows, and nothing else.</summary>
    [Fact]
    public void A_place_is_painted_over_where_the_picture_shows_it_and_nothing_beside_it()
    {
        using SKBitmap white = new(200, 100);
        white.Erase(SKColors.White);
        using SKData png = white.Encode(SKEncodedImageFormat.Png, 100);
        // The window from 50,20 at two pixels a unit: 60,30 20x10 is the pixels 20,20 to 60,40.
        using SKBitmap covered = SKBitmap.Decode(AppSecrets.Cover(png.ToArray(), 50, 20, 2, [new Box(60, 30, 20, 10)]));
        Assert.Equal((200, 100), (covered.Width, covered.Height));
        Assert.All([(20, 20), (59, 39), (40, 30)], at => Assert.NotEqual(SKColors.White, covered.GetPixel(at.Item1, at.Item2)));
        Assert.All([(10, 30), (70, 30), (40, 10), (40, 50)], at => Assert.Equal(SKColors.White, covered.GetPixel(at.Item1, at.Item2)));
    }

    private static void A_connection_strings_password_is_masked_and_its_element_known()
    {
        ToldTree told = AppSecrets.Told(new AppTree([Made(1, "Shop", [Made(2, Connection), Made(3, "Save")])]), Masking);
        Element[] shown = [.. AppTree.Walk(told.Tree.Roots).Select(e => e.Element)];
        Assert.Equal([1, 2, 3], shown.Select(e => e.Id));
        Assert.Equal([2], told.Secret);
        Assert.DoesNotContain(Kept, shown[1].Text, StringComparison.Ordinal);
        Assert.StartsWith("Server=db;", shown[1].Text, StringComparison.Ordinal);
        Assert.Equal("Save", shown[2].Text);
    }

    private static void A_secret_past_what_a_line_carries_is_known_too()
    {
        ToldTree told = AppSecrets.Told(new AppTree([Made(1, "Log", [Made(2, new string('x', 400) + "\n" + Connection)])]), Masking);
        Assert.Equal([2], told.Secret);
        Assert.Equal(AppSecrets.LongestShown, told.Tree.Roots[0].Children[0].Text!.Length);
    }

    private static void A_text_longer_than_was_read_is_taken_to_hold_one() =>
        Assert.Equal([2], AppSecrets.Told(new AppTree([Made(1, "Log", [Made(2, new string('x', Element.LongestText))])]), Masking).Secret);

    private static void A_property_named_as_a_secret_hides_its_text_and_no_other_value()
    {
        Assert.Equal($"\"{ContainerSecrets.Masked}\"", AppSecrets.Value("Password", $"\"{Kept}\"", Masking));
        Assert.Equal($"\"{ContainerSecrets.Masked}\"", AppSecrets.Value("Settings.ApiKey", $"\"{Kept}\"", Masking));
        Assert.Equal($"\"{ContainerSecrets.Masked}\"", AppSecrets.Value("Token", $"\"{new string('k', 300)}…", Masking));
        Assert.Equal("False", AppSecrets.Value("RevealPassword", "False", Masking));
        Assert.Equal("\"\"", AppSecrets.Value("Password", "\"\"", Masking));
        Assert.DoesNotContain(Kept, AppSecrets.Value("Text", $"\"{Connection}\"", Masking), StringComparison.Ordinal);
    }

    private static void Only_what_a_person_sees_is_painted_over_never_a_windows_title()
    {
        ToldTree told = AppSecrets.Told(new AppTree([Made(1, Connection,
            [Made(2, Connection), Made(3, Connection) with { Visible = false }, Made(4, Connection) with { OutOfView = true }])]), Masking);
        Assert.Equal([1, 2, 3, 4], told.Secret.Order());
        Assert.Equal([2], AppSecrets.Shown(told).Select(node => node.Element.Id));
    }

    private static Element Made(long id, string text, params IReadOnlyList<Element> children) =>
        new(id, "TextBlock", null, [], false, false, true, children) { Text = text, Bounds = new Box(0, 0, 10, 10) };
}
