using Passenger.Text;
using Passenger.Xaml;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Features;

namespace Passenger.UnitTests.Xaml;

/// <summary>What an Avalonia page's bindings lack in its preview, the design-time data written for them, and that data found
/// in a page and left out of it.</summary>
public class DesignDataTests
{
    private const string Models = """
        namespace App;

        public class Shop
        {
            public string Name { get; set; } = "";
        }

        public class Needing(string name)
        {
            public string Name { get; } = name;
        }

        public abstract class Kind
        {
            public string Name { get; set; } = "";
        }
        """;

    private static string Page(string data, string inner, string more = "") =>
        $"<UserControl xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" xmlns:vm=\"using:App\"{data}{more}>{inner}</UserControl>";

    private static DesignData? Missing(string text, XamlDialect? dialect = null) =>
        DesignData.Missing(XamlFiles.Read("View.axaml", text, dialect ?? AvaloniaDialect.Instance, ("Models.cs", Models)));

    [Fact]
    public void Data_is_missing_where_bindings_name_their_type_and_no_data_context_is_set() => Cases.Each<(string Text, string? Type, bool Offered)>(
    [
        (Page(" x:DataType=\"vm:Shop\"", "\n  <TextBlock Text=\"{Binding Name}\" />\n"), "Shop", true),
        (Page(" x:DataType=\"{x:Type vm:Shop}\"", "\n  <TextBlock Text=\"{CompiledBinding Name}\" />\n"), "Shop", true),
        (Page(" x:DataType=\"vm:Needing\"", "\n  <TextBlock Text=\"{Binding Name}\" />\n"), "Needing", false),
        (Page(" x:DataType=\"vm:Kind\"", "\n  <TextBlock Text=\"{Binding Name}\" />\n"), "Kind", false),
        (Page("", "\n  <TextBlock Text=\"{Binding Name}\" />\n"), null, false),
        (Page(" x:DataType=\"vm:Shop\"", "\n  <TextBlock Text=\"Name\" />\n"), null, false),
        (Page(" x:DataType=\"vm:Shop\"", "\n  <TextBlock Text=\"{Binding #Other.Text}\" />\n"), null, false),
        (Page(" x:DataType=\"vm:Shop\"", "\n  <TextBlock Text=\"{Binding Name}\" />\n", " DataContext=\"{x:Null}\""), null, false),
        (Page(" x:DataType=\"vm:Shop\"", "\n  <TextBlock Text=\"{Binding Name}\" />\n", " Design.DataContext=\"{x:Null}\""), null, false),
        (Page(" x:DataType=\"vm:Shop\"", "\n  <Design.DataContext><vm:Shop /></Design.DataContext>\n  <TextBlock Text=\"{Binding Name}\" />\n"), null, false),
        (Page(" x:DataType=\"vm:Shop\"", "\n  <UserControl.DataContext><vm:Shop /></UserControl.DataContext>\n  <TextBlock Text=\"{Binding Name}\" />\n"), null, false),
    ], c =>
    {
        DesignData? missing = Missing(c.Text);
        Assert.True(missing?.Type == c.Type && missing?.Add is not null == c.Offered, $"{c.Text} lacks {missing}");
    });

    [Fact]
    public void The_data_is_written_as_the_pages_first_child_at_its_childrens_indent() => Cases.Each<(string Inner, string Written)>(
    [
        ("\n  <TextBlock Text=\"{Binding Name}\" />\n", "\n  <Design.DataContext>\n    <vm:Shop />\n  </Design.DataContext>\n  <TextBlock Text=\"{Binding Name}\" />\n"),
        ("\n\t<Panel>\n\t\t<TextBlock Text=\"{Binding Name}\" />\n\t</Panel>\n", "\n\t<Design.DataContext>\n\t\t<vm:Shop />\n\t</Design.DataContext>\n\t<Panel>\n\t\t<TextBlock Text=\"{Binding Name}\" />\n\t</Panel>\n"),
        ("<TextBlock Text=\"{Binding Name}\" />", "\n    <Design.DataContext>\n        <vm:Shop />\n    </Design.DataContext>\n    <TextBlock Text=\"{Binding Name}\" />"),
    ], c =>
    {
        string text = Page(" x:DataType=\"vm:Shop\"", c.Inner);
        string written = XamlFiles.Applied(text, [Missing(text)!.Add!.Value]);
        Assert.Equal(Page(" x:DataType=\"vm:Shop\"", c.Written), written);
        Assert.Null(Missing(written));
        Assert.Equal("Shop", DesignData.In(written)?.Type);
    });

    [Fact]
    public void A_page_without_its_data_keeps_every_other_place()
    {
        string text = Page("", "\r\n  <Design.DataContext>\r\n    <vm:Shop />\r\n  </Design.DataContext>\r\n  <TextBlock Text=\"{Binding Name}\" />\r\n");
        (TextRange range, string type) = DesignData.In(text)!.Value;
        string without = DesignData.Without(text, range);
        Assert.Equal("Shop", type);
        Assert.Null(DesignData.In(without));
        Assert.True(without.Length == text.Length && without.Count(c => c == '\n') == text.Count(c => c == '\n') && without.IndexOf("<TextBlock", StringComparison.Ordinal) == text.IndexOf("<TextBlock", StringComparison.Ordinal));
        Assert.Null(DesignData.In(Page("", "<TextBlock Text=\"Design.DataContext\" />")));
    }
}
