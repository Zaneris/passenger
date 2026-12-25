using Passenger.Roslyn.Extension;

namespace Passenger.UnitTests.Roslyn;

/// <summary>The start tags a Razor file writes, each with its attributes' names, whatever C# their values hold; none in a
/// comment or in <c>@code</c>.</summary>
public sealed class RazorTagsTests
{
    private static readonly (string Text, string Tags)[] Written =
    [
        ("<Plate Title=\"Soup\" Depth=2 Flat />", "Plate(Title,Depth,Flat)"),
        ("<p>a</p><br><Shop.Plate\n  @key=\"@one\"\n  @onclick=\"() => a > b\"></Shop.Plate>", "p() br() Shop.Plate(@key,@onclick)"),
        ("<Plate Title=\"@Words[\"a > b\"]\" Depth=\"@(Deep(\")\") ? 1 : 2)\"/>", "Plate(Title,Depth)"),
        ("<Plate Title='@($\"{x} >\")' />", "Plate(Title)"),
        ("@* <Plate Titel=\"x\" /> *@<!-- <Plate /> --><b>", "b()"),
        ("<Plate />\n@code {\n    List<Plate> all = [];\n    string s = \"<Plate Titel=1>}\";\n}\n<i>", "Plate() i()"),
        ("<Plate Title=\"open\n<b class=\"x\">", "b(class)"),
        ("a < b <Plate", ""),
    ];

    [Fact]
    public void A_tag_is_read_with_its_attributes_past_any_code_in_them() => Cases.Each(Written,
        row => Assert.Equal(row.Tags, string.Join(' ', RazorTags.In(row.Text).Select(t => $"{t.Name}({string.Join(',', t.Attributes.Select(a => a.Name))})"))), row => row.Text);

    [Fact]
    public void A_tag_still_being_written_holds_the_place_after_it()
    {
        const string Text = "<Plate Title=\"a\" \n<div>";
        Assert.Equal("Plate", RazorTags.At(Text, Text.IndexOf('\n'))?.Name);
        Assert.Null(RazorTags.At("<Plate /> a", "<Plate />".Length));
    }
}
