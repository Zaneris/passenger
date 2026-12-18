using Passenger.Text;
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
    ], row =>
    {
        string laid = Laid(row.Text, row.Xaml, row.Xaml ? new XamlFormatSettings() : XmlFormatter.XmlDefaults);
        Assert.Equal(row.Laid, laid);
        Assert.True(Laid(laid, row.Xaml, row.Xaml ? new XamlFormatSettings() : XmlFormatter.XmlDefaults) == laid, "A second Reformat changed the file again");
    }, row => row.Name);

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

    /// <summary>#3193: XAML written on one line has each element on a line of its own, in WPF, Avalonia and MAUI alike, but
    /// where the white space between them shows (a TextBlock's runs that touch) or is kept (<c>xml:space="preserve"</c>).</summary>
    [Fact]
    public void Xaml_elements_written_side_by_side_each_take_a_line_but_where_the_white_space_between_them_shows() => Cases.Each<(string Name, string Text, string Laid)>(
    [
        ("a WPF window", "<Window xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><Grid><Grid.RowDefinitions><RowDefinition /><RowDefinition />"
            + "</Grid.RowDefinitions><StackPanel Grid.Row=\"1\"><TextBlock Text=\"One\" /><Button Content=\"Go\" Click=\"OnGo\" Margin=\"4\" /></StackPanel></Grid></Window>",
            "<Window xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">\n\t<Grid>\n\t\t<Grid.RowDefinitions>\n\t\t\t<RowDefinition />\n\t\t\t<RowDefinition />\n"
            + "\t\t</Grid.RowDefinitions>\n\t\t<StackPanel Grid.Row=\"1\">\n\t\t\t<TextBlock Text=\"One\" />\n\t\t\t<Button Content=\"Go\" Click=\"OnGo\" Margin=\"4\" />\n"
            + "\t\t</StackPanel>\n\t</Grid>\n</Window>"),
        ("an Avalonia window", "<Window xmlns=\"https://github.com/avaloniaui\"><StackPanel><TextBlock Text=\"One\" /><Button Content=\"Go\" /></StackPanel></Window>",
            "<Window xmlns=\"https://github.com/avaloniaui\">\n\t<StackPanel>\n\t\t<TextBlock Text=\"One\" />\n\t\t<Button Content=\"Go\" />\n\t</StackPanel>\n</Window>"),
        ("a MAUI page", "<ContentPage xmlns=\"http://schemas.microsoft.com/dotnet/2021/maui\"><VerticalStackLayout><Label Text=\"One\" /><Button Text=\"Go\" />"
            + "</VerticalStackLayout></ContentPage>",
            "<ContentPage xmlns=\"http://schemas.microsoft.com/dotnet/2021/maui\">\n\t<VerticalStackLayout>\n\t\t<Label Text=\"One\" />\n\t\t<Button Text=\"Go\" />\n"
            + "\t</VerticalStackLayout>\n</ContentPage>"),
        ("a TextBlock's inlines that touch stay touching and a space between two stays one", "<StackPanel><TextBlock><Run Text=\"Fish\" /><Bold>and</Bold> <Run Text=\"chips\" />"
            + "</TextBlock><TextBlock.Inlines><Run /><Run /></TextBlock.Inlines></StackPanel>",
            "<StackPanel>\n\t<TextBlock>\n\t\t<Run Text=\"Fish\" /><Bold>and</Bold> <Run Text=\"chips\" />\n\t</TextBlock>\n\t<TextBlock.Inlines>\n\t\t<Run /><Run />\n"
            + "\t</TextBlock.Inlines>\n</StackPanel>"),
        ("what xml:space preserve keeps stays as written", "<StackPanel xml:space=\"preserve\"><TextBlock /><Button /></StackPanel>",
            "<StackPanel xml:space=\"preserve\"><TextBlock /><Button /></StackPanel>"),
        ("a comment written after an element stays beside it", "<StackPanel><Button /><!-- go --><TextBlock /></StackPanel>",
            "<StackPanel>\n\t<Button /><!-- go -->\n\t<TextBlock />\n</StackPanel>"),
    ], row =>
    {
        string laid = Laid(row.Text, xaml: true, new XamlFormatSettings());
        Assert.Equal(row.Laid, laid);
        Assert.True(Laid(laid, xaml: true, new XamlFormatSettings()) == laid, "A second Reformat changed the file again");
    }, row => row.Name);

    [Fact]
    public void Elements_stay_side_by_side_where_their_type_holds_text_or_the_setting_is_off() => Cases.All(
        ("an element whose type says its children are text keeps two that touch touching", () =>
        {
            const string Text = "<StackPanel><local:Note><local:A /><local:B /></local:Note></StackPanel>";
            HashSet<int> text = [Text.IndexOf("<local:Note>", StringComparison.Ordinal)];
            Assert.Equal("<StackPanel>\n\t<local:Note>\n\t\t<local:A /><local:B />\n\t</local:Note>\n</StackPanel>",
                TextEdit.Applied(Text, XmlFormatter.Format(Text, new XamlFormatSettings(), Tabs, "\n", keepsWhitespace: text).Edits));
            Assert.Equal("<StackPanel>\n\t<local:Note>\n\t\t<local:A />\n\t\t<local:B />\n\t</local:Note>\n</StackPanel>", Laid(Text, xaml: true, new XamlFormatSettings()));
        }),
        ("Place single-line elements on a new line parts no TextBlock's runs that touch", () =>
            Assert.Equal("<TextBlock>\n\t<Run /><Run />\n</TextBlock>", Laid("<TextBlock><Run /><Run /></TextBlock>", xaml: true, new XamlFormatSettings { SinglelineElementsOnNewLine = true }))),
        ("off in Settings or the .editorconfig, elements written side by side stay so", () =>
        {
            XamlFormatSettings off = new XamlFormatSettings().Over(key => key == "xaml_each_element_on_own_line" ? "false" : null);
            Assert.False(off.ElementsOnOwnLines);
            Assert.Equal("<StackPanel>\n\t<TextBlock /><Button />\n</StackPanel>", Laid("<StackPanel><TextBlock /><Button /></StackPanel>", xaml: true, off));
        }));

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
