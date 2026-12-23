using Passenger.Text;
using Passenger.Xaml;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Features;
using Passenger.Xaml.Syntax;

namespace Passenger.UnitTests.Xaml;

/// <summary>Reformat Code's one layout of XAML and XML: each indented as the file's indent says, XAML by its code style, XML
/// changing whitespace alone between its tags, and left as it is, saying where, wherever its layout would change more.</summary>
public class XmlFormatterTests
{
    /// <summary>A tab-indented .editorconfig's indent, four columns to a tab.</summary>
    private static readonly IndentOptions Tabs = new(4, true, 4);

    [Fact]
    public void Xaml_and_xml_are_indented_by_the_files_indent_and_xml_keeps_all_it_holds_but_the_whitespace_between_tags() => Cases.Each<(string Name, string Text, bool Xaml, string Laid)>(
    [
        ("XAML's elements take a tab each", "<Window>\n  <StackPanel>\n    <Button />\n  </StackPanel>\n</Window>\n", true,
            "<Window>\n\t<StackPanel>\n\t\t<Button />\n\t</StackPanel>\n</Window>\n"),
        ("a NuGet.config's elements take a tab each, no blank line put after its declaration", "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<configuration>\n"
            + "  <packageSources>\n    <clear/>\n      <add key=\"a\" value=\"b\" />\n  </packageSources>\n</configuration>\n", false,
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<configuration>\n\t<packageSources>\n\t\t<clear />\n\t\t<add key=\"a\" value=\"b\" />\n\t</packageSources>\n</configuration>\n"),
        ("an attribute on a line of its own is aligned with the first and blank lines are kept to two", "<Project>\n\n\n\n  <Target Name=\"A\"\n      DependsOnTargets=\"B\" />\n</Project>", false,
            "<Project>\n\n\n\t<Target Name=\"A\"\n\t\t\tDependsOnTargets=\"B\" />\n</Project>"),
        ("an XML element's text, its whitespace alone, a comment's lines and CDATA stay as written", "<root>\n    <value>  two\n  lines </value>\n    <empty> </empty>\n"
            + "    <blank>\n</blank>\n        <!-- a\n   comment -->\n  <code><![CDATA[ x < y ]]></code>\n</root>", false,
            "<root>\n\t<value>  two\n  lines </value>\n\t<empty> </empty>\n\t<blank>\n</blank>\n\t<!-- a\n   comment -->\n\t<code><![CDATA[ x < y ]]></code>\n</root>"),
        ("XML's tags that touch stay touching and those a space apart stay apart", "<a><b/><c>  <d/> </c></a>", false, "<a><b /><c>  <d /> </c></a>"),
        ("what xml:space preserve keeps stays as written", "<root>\n  <data xml:space=\"preserve\">\n      <value>x</value>\n  </data>\n</root>", false,
            "<root>\n\t<data xml:space=\"preserve\">\n      <value>x</value>\n  </data>\n</root>"),
        ("a WPF window written on one line has each child of a panel on a line of its own",
            "<Window xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><Grid><Grid.RowDefinitions><RowDefinition/><RowDefinition/></Grid.RowDefinitions>"
            + "<TextBlock Text=\"One\"/><Button Grid.Row=\"1\" Content=\"Go\"/></Grid></Window>", true,
            "<Window xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">\n\t<Grid>\n\t\t<Grid.RowDefinitions>\n\t\t\t<RowDefinition />\n\t\t\t<RowDefinition />\n"
            + "\t\t</Grid.RowDefinitions>\n\t\t<TextBlock Text=\"One\" />\n\t\t<Button Grid.Row=\"1\" Content=\"Go\" />\n\t</Grid>\n</Window>"),
        ("an Avalonia window's elements written side by side each take a line of their own",
            "<Window xmlns=\"https://github.com/avaloniaui\">\n  <StackPanel Grid.Row=\"1\">\n    <TextBlock Text=\"One\" /><Button Content=\"Go\" Click=\"OnGo\" Margin=\"4\" />\n  </StackPanel>\n</Window>", true,
            "<Window xmlns=\"https://github.com/avaloniaui\">\n\t<StackPanel Grid.Row=\"1\">\n\t\t<TextBlock Text=\"One\" />\n\t\t<Button Content=\"Go\" Click=\"OnGo\" Margin=\"4\" />\n\t</StackPanel>\n</Window>"),
        ("a MAUI page written on one line has each child of a layout on a line of its own",
            "<ContentPage xmlns=\"http://schemas.microsoft.com/dotnet/2021/maui\"><VerticalStackLayout><Label Text=\"One\" /> <Button Text=\"Go\" /></VerticalStackLayout></ContentPage>", true,
            "<ContentPage xmlns=\"http://schemas.microsoft.com/dotnet/2021/maui\">\n\t<VerticalStackLayout>\n\t\t<Label Text=\"One\" />\n\t\t<Button Text=\"Go\" />\n\t</VerticalStackLayout>\n</ContentPage>"),
        ("a comment written beside an element stays beside it as the next element takes a line of its own",
            "<StackPanel><Button /><!-- go --><TextBlock /></StackPanel>", true, "<StackPanel>\n\t<Button /><!-- go -->\n\t<TextBlock />\n</StackPanel>"),
        ("a text block's inlines and what xml:space preserve keeps stay side by side as written, where a line break would be a space a reader sees",
            "<StackPanel><TextBlock><Run Text=\"a\"/><Bold>b</Bold> <Run Text=\"c\"/></TextBlock><WrapPanel xml:space=\"preserve\"><TextBlock /><Button /></WrapPanel></StackPanel>", true,
            "<StackPanel>\n\t<TextBlock>\n\t\t<Run Text=\"a\" /><Bold>b</Bold> <Run Text=\"c\" />\n\t</TextBlock>\n\t<WrapPanel xml:space=\"preserve\"><TextBlock /><Button /></WrapPanel>\n</StackPanel>"),
    ], row =>
    {
        string laid = Laid(row.Text, row.Xaml, row.Xaml ? new XamlFormatSettings() : XmlFormatter.XmlDefaults);
        Assert.Equal(row.Laid, laid);
        Assert.True(Laid(laid, row.Xaml, row.Xaml ? new XamlFormatSettings() : XmlFormatter.XmlDefaults) == laid, "A second Reformat changed the file again");
    }, row => row.Name);

    [Fact]
    public void A_controls_touching_children_stay_touching_where_its_type_says_the_white_space_between_them_shows()
    {
        const string Code = "namespace App;\n\n[System.Windows.Markup.WhitespaceSignificantCollection]\npublic class Lines : System.Collections.Generic.List<object> { }\n\n"
            + "public class MoreLines : Lines { }\n\n[System.Windows.Markup.ContentProperty(\"Inlines\")]\npublic class Note { public MoreLines Inlines { get; set; } = new(); }\n\n"
            + "public class RichNote : Note { }\n\n[System.Windows.Markup.ContentProperty(\"Children\")]\npublic class Board { public System.Collections.Generic.List<object> Children { get; set; } = new(); }\n";
        const string Text = "<local:Board xmlns:local=\"clr-namespace:App\"><local:RichNote><Run Text=\"a\"/><Run Text=\"b\"/></local:RichNote>"
            + "<local:Note><local:Note.Inlines><Run Text=\"c\"/><Run Text=\"d\"/></local:Note.Inlines></local:Note></local:Board>";
        XamlFile file = XamlFiles.Read("Notes.xaml", Text, WpfDialect.Instance, ("Notes.cs", Code));
        XmlFormatted laid = XmlFormatter.Format(Text, new XamlFormatSettings(), Tabs, "\n", keepsWhitespace: file.KeepingWhitespace());
        Assert.True(laid.Problem is null, $"Reformat Code refused: {laid.Problem?.English}");
        Assert.Equal("<local:Board xmlns:local=\"clr-namespace:App\">\n\t<local:RichNote>\n\t\t<Run Text=\"a\" /><Run Text=\"b\" />\n\t</local:RichNote>\n"
            + "\t<local:Note>\n\t\t<local:Note.Inlines>\n\t\t\t<Run Text=\"c\" /><Run Text=\"d\" />\n\t\t</local:Note.Inlines>\n\t</local:Note>\n</local:Board>", TextEdit.Applied(Text, laid.Edits));
    }

    [Fact]
    public void Xamls_own_rules_are_not_xmls() => Cases.All(
        ("attributes on lines of their own in order and an empty element closed in its start tag are XAML's alone", () =>
        {
            XamlFormatSettings asked = XmlFormatter.XmlDefaults with { AttributeStyle = XamlAttributeStyle.OnDifferentLines, ReorderAttributes = true, CollapseEmptyElements = true };
            const string Text = "<Grid>\n  <Item Width=\"1\" x:Name=\"a\"></Item>\n</Grid>";
            Assert.Equal("<Grid>\n\t<Item Width=\"1\" x:Name=\"a\"></Item>\n</Grid>", Laid(Text, xaml: false, asked));
            Assert.Equal("<Grid>\n\t<Item\n\t\tx:Name=\"a\"\n\t\tWidth=\"1\" />\n</Grid>", Laid(Text, xaml: true, asked with { AttributeIndent = XamlAttributeIndent.SingleIndent }));
        }),
        ("an XML text's lines are not indented as XAML's are", () =>
            Assert.Equal("<a>\n\t<b>\n  one\n  two\n</b>\n</a>", Laid("<a>\n  <b>\n  one\n  two\n</b>\n</a>", xaml: false, XmlFormatter.XmlDefaults))));

    [Fact]
    public void Xml_whose_layout_would_change_more_than_whitespace_or_that_does_not_read_is_left_saying_where() => Cases.All(
        ("whitespace XML does not count as whitespace", () =>
            Assert.Equal("laying it out would change more than whitespace on line 1", Refused("<a>\n  <b/>\n</a>"))),
        ("markup that is not well-formed", () => Assert.Equal("the file is not well-formed: Element 'b' is not closed on line 2", Refused("<a>\n<b></a>"))));

    [Fact]
    public void Xml_content_differs_only_where_more_than_whitespace_between_tags_does() => Cases.Each<(string Name, string Was, string Now, int? Change)>(
    [
        ("the whitespace between tags and in tags differs", "<?xml version=\"1.0\"?>\n<a>\n  <b  x = \"1\"/>\n</a>\n", "<?xml version=\"1.0\"?>\n\n<a>\n\t<b x=\"1\" />\n</a>", null),
        ("whitespace put where tags touched", "<a><b/></a>", "<a>\n<b/></a>", 3),
        ("whitespace taken away between tags", "<a> <b/></a>", "<a><b/></a>", 3),
        ("an element's text", "<a>\n<b> x</b></a>", "<a>\n<b>x</b></a>", 7),
        ("whitespace xml:space preserve keeps", "<a xml:space=\"preserve\">\n  <b/></a>", "<a xml:space=\"preserve\">\n\t<b/></a>", 24),
        ("a comment's lines", "<a>\n<!-- x\n  y --></a>", "<a>\n<!-- x\n\ty --></a>", 4),
        ("an attribute's quotes", "<a b=\"1\"/>", "<a b='1'/>", 0),
        ("an internal subset's declarations", "<!DOCTYPE a [\n  <!ENTITY e \"x\">\n]>\n<a/>", "<!DOCTYPE a [\n<!ENTITY e \"x\">\n]>\n<a/>", 0),
    ], row => Assert.Equal(row.Change, XmlContent.FirstChange(row.Was, row.Now)), row => row.Name);

    /// <summary>A text laid out in <see cref="Tabs"/>, failing with why where it is refused.</summary>
    private static string Laid(string text, bool xaml, XamlFormatSettings settings)
    {
        XmlFormatted laid = XmlFormatter.Format(text, settings, Tabs, "\n", xaml: xaml);
        Assert.True(laid.Problem is null, $"Reformat Code refused: {laid.Problem?.English}");
        return TextEdit.Applied(text, laid.Edits);
    }

    /// <summary>Why an XML text is left as it is, in English; a failure where it is laid out.</summary>
    private static string Refused(string text) =>
        XmlFormatter.Format(text, XmlFormatter.XmlDefaults, Tabs, "\n", xaml: false).Problem?.English ?? throw new Xunit.Sdk.XunitException($"Reformat Code laid out {text}");
}
