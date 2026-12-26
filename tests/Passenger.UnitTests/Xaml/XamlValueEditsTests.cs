using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Features;
using Passenger.Xaml.Syntax;

namespace Passenger.UnitTests.Xaml;

/// <summary>A XAML element's properties set and reset in its file: each comes back byte for byte but for the one value, and a
/// text the framework can't read, or a slip in a markup extension, is refused.</summary>
public class XamlValueEditsTests
{
    private const string Framework = """
        [assembly: Avalonia.Metadata.XmlnsDefinition("https://github.com/avaloniaui", "Avalonia.Controls")]
        namespace Avalonia.Controls;

        public enum Way { Start, End }

        [System.Flags]
        public enum Sides { None, Left, Right }

        public class Binding { public Binding(string path) { } public object ProvideValue(System.IServiceProvider services) => this; }

        public class Panel { }

        public class BoxTemplate { }

        public class Grid : Panel
        {
            public static readonly Avalonia.AttachedProperty<int> RowProperty = null;
            public static int GetRow(Box box) => 0;
            public static void SetRow(Box box, int value) { }
        }

        public class Box
        {
            [Avalonia.Metadata.Content] public object Content { get; set; }
            public string Text { get; set; }
            public double Width { get; set; }
            public double Height { get; set; }
            public bool Shown { get; set; }
            public Way Way { get; set; }
            public Sides Sides { get; set; }
            public static readonly Avalonia.DirectProperty<Box, double> ReadProperty = null;
            public double Read { get; }
            public BoxTemplate Look { get; set; }
        }
        """;

    private static XamlFile File(string text) => XamlFiles.Read("View.axaml", text, AvaloniaDialect.Instance, ("Framework.cs", Framework));

    private static string Page(string inner) => $"<Grid xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">{inner}</Grid>";

    private static XmlElement BoxOf(XamlFile file) => file.Tree.Elements.First(e => e.Name == "Box");

    /// <summary>A page's box as its text stands once a property is set, or reset (null); the refusal's words for one refused.</summary>
    private static (string? Text, Words? Refused) Set(string box, string property, string? text)
    {
        string page = Page(box);
        XamlFile file = File(page);
        XamlValueEdit made = text is null ? new XamlValueEdit(XamlValueEdits.Reset(file, BoxOf(file), property)) : XamlValueEdits.Set(file, BoxOf(file), property, text);
        string after = made.Edit is { } edit ? XamlFiles.Applied(page, [edit]) : page;
        int start = Page(string.Empty).IndexOf("</Grid>", StringComparison.Ordinal);
        return (after[start..^"</Grid>".Length], made.Refused);
    }

    [Fact]
    public void A_property_is_set_and_reset_with_the_rest_of_the_page_left_as_it_is_written() => Cases.Each<(string Box, string Property, string? Text, string Written)>(
    [
        ("<Box  Width = \"1\"\tHeight='2' />", "Width", "3", "<Box  Width = \"3\"\tHeight='2' />"),
        ("<Box  Width = \"1\"\tHeight='2' />", "Height", "3.5", "<Box  Width = \"1\"\tHeight='3.5' />"),
        ("<Box Text='a'/>", "Text", "it's <b> & \"c\"", "<Box Text='it&apos;s &lt;b> &amp; \"c\"'/>"),
        ("<Box Text=\"a&#10;b\"/>", "Text", "a\nc", "<Box Text=\"a&#10;c\"/>"),
        ("<Box/>", "Width", "3", "<Box Width=\"3\"/>"),
        ("<Box Width=\"1\" />", "Height", "3", "<Box Width=\"1\" Height=\"3\" />"),
        ("<!-- a > b --><Box Width=\"1\"\r\n       Shown=\"True\"  >\r\n  <!-- \"in\" -->\r\n</Box>", "Height", "3",
            "<!-- a > b --><Box Width=\"1\"\r\n       Shown=\"True\"\n       Height=\"3\"  >\r\n  <!-- \"in\" -->\r\n</Box>"),
        ("<Box\n\t\tWidth=\"1\"\n>x</Box>", "Grid.Row", "1", "<Box\n\t\tWidth=\"1\"\n\t\tGrid.Row=\"1\"\n>x</Box>"),
        ("<Box Width=\"1\" Height=\"2\" />", "Width", null, "<Box Height=\"2\" />"),
        ("<Box Width=\"1\" Height=\"2\" />", "Height", null, "<Box Width=\"1\" />"),
        ("<Box Width=\"1\"\n     Height=\"2\"\n     Text=\"a\" />", "Width", null, "<Box Height=\"2\"\n     Text=\"a\" />"),
        ("<Box Width=\"1\"\n     Height=\"2\"\n     Text=\"a\" />", "Height", null, "<Box Width=\"1\"\n     Text=\"a\" />"),
        ("<Box Width=\"1\" />", "Width", "", "<Box />"),
        ("<Box Text=\"a\" />", "Text", "", "<Box Text=\"\" />"),
        ("<Box Text=\"a\" />", "Text", "a", "<Box Text=\"a\" />"),
        ("<Box Text=\"a\" />", "Text", "{Binding Name}", "<Box Text=\"{Binding Name}\" />"),
        ("<Box Text=\"a\" />", "Text", "{0:N2}", "<Box Text=\"{}{0:N2}\" />"),
        ("<Box Text=\"a\" />", "Text", "{}{0:N2}", "<Box Text=\"{}{0:N2}\" />"),
        ("<Box Text=\"{Binding Name}\" />", "Text", "{Binding Other}", "<Box Text=\"{Binding Other}\" />"),
        ("<Box Text=\"{Binding Name}\" />", "Text", "plain", "<Box Text=\"plain\" />"),
        ("<Box Width=\"1\" />", "Way", "End", "<Box Width=\"1\" Way=\"End\" />"),
    ], c =>
    {
        (string? text, Words? refused) = Set(c.Box, c.Property, c.Text);
        Assert.Null(refused?.English);
        Assert.Equal(c.Written, text);
    });

    [Fact]
    public void A_value_that_cannot_be_read_is_refused_and_the_page_left_alone() => Cases.Each<(string Box, string Property, string Text)>(
    [
        ("<Box Width=\"1\" />", "Width", "wide"),
        ("<Box Width=\"1\" />", "Height", "{0}"),
        ("<Box Way=\"Start\" />", "Way", "Middle"),
        ("<Box Way=\"Start\" />", "Look", "round"),
        ("<Box Shown=\"True\" />", "Shown", "perhaps"),
        ("<Box Text=\"{Binding Name}\" />", "Text", "{Bindin Name}"),
        ("<Box Text=\"{Binding Name}\" />", "Text", "{Binding Name"),
        ("<Box Text=\"a\" />", "Text", "{Binding Name} more"),
        ("<Box>words</Box>", "Content", "other"),
        ("<Box><Box.Text>words</Box.Text></Box>", "Text", "other"),
    ], c =>
    {
        (string? text, Words? refused) = Set(c.Box, c.Property, c.Text);
        Assert.Equal(c.Box, text);
        Assert.NotNull(refused);
    });

    [Fact]
    public void An_elements_properties_are_those_it_sets_then_the_rest_with_what_each_is_chosen_from()
    {
        XamlFile file = File(Page("<Box Width=\"{Binding Wide}\" Way=\"End\">words</Box>"));
        IReadOnlyList<XamlElementProperty> all = XamlProperties.Of(file, BoxOf(file));
        Assert.Equal(["Width", "Way", "Content", "Grid.Row", "Height", "Look", "Shown", "Sides", "Text"], all.Select(p => p.Name));
        Assert.Equal(["Width", "Way", "Content"], all.Where(p => p.Set is not null).Select(p => p.Name));
        Assert.True(all.Single(p => p.Name == "Content").IsElement, "The box's text between its tags would be written over by an attribute");
        Assert.Equal(["Start", "End"], all.Single(p => p.Name == "Way").Choices);
        Assert.Equal(["Left", "Right"], all.Single(p => p.Name == "Sides").Flags);
        Assert.Equal(2, all.Single(p => p.Name == "Shown").Choices?.Count);
    }
}
