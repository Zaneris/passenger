using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Xaml.Pages;

namespace Passenger.UnitTests.Text;

/// <summary>A .NET Framework view told apart as it is typed: its C# from its markup, each at its place, and what its configuration makes it.</summary>
public sealed class ViewCodeTests
{
    /// <summary>What is left of a view for HTML's server, a value's place shown by x's.</summary>
    [Fact]
    public void A_views_code_is_blanked_out_of_its_markup() => Assert.All((IEnumerable<(string View, string Html)>)
    [
        ("<p>@Model.Name</p>", "<p>xxxxxxxxxxx</p>"),
        ("<p>@Model.Name.</p>", "<p>xxxxxxxxxxx.</p>"),
        ("<p>@(1 + \")\".Length) b</p>", "<p>xxxxxxxxxxxxxxxxx b</p>"),
        ("me@shop.example @@home", "me@shop.example  @home"),
        ("@Html.Raw(\"<b>\")[0].X?.Y !", "xxxxxxxxxxxxxxxxxxxxxxxx !"),
        ("@* <b> *@<i></i>", "         <i></i>"),
        ("@model Shop.Order\n<b></b>", "                 \n<b></b>"),
        ("@using Shop\n@using (a) { <b></b> }", "           \n             <b></b>  "),
        ("@if (a < b) { <p>@c</p> } else if (d) { <i></i> } e", "              <p>xx</p>                 <i></i>   e"),
        ("@foreach (var x in y) { var z = \"}\"; <br> <b class=\"@x\"></b> }", "                                     <br> <b class=\"xx\"></b>  "),
        ("@{ var a = 1 < 2; @: b <c\n }d", "                     b <c\n  d"),
        ("@section Side { <p>{ }</p> }<b>", "                <p>{ }</p>  <b>"),
        ("@helper Show(int a) { <b>@a</b> }<i>", "                      <b>xx</b>  <i>"),
        ("@functions { int A() { return 1; } }<i>", "                                    <i>"),
        ("@do { <b></b> } while (a); while", "      <b></b>              while"),
        ("@if (a) { } while", "            while"),
        ("@{ <div><div>a</div>@b</div> var c = 1; }", "   <div><div>a</div>xx</div>             "),
        ("@if (a) { <p>", "          <p>"),
        ("@", "@"),
    ], each => Assert.Equal(each.Html, ViewCode.Blanked(TextSnapshot.From(each.View))));

    [Fact]
    public void A_place_is_in_a_views_code_where_a_name_may_be_written() => Assert.All((IEnumerable<(string View, bool Is)>)
    [
        ("<p>@|</p>", true), ("<p>@Mo|</p>", true), ("<p>@Model.|</p>", true), ("<p>@Model| a</p>", true), ("<p>|@Model</p>", false), ("<p>@Model a|</p>", false),
        ("@{ | }", true), ("@{ <b>|</b> }", false), ("@{ } |", false), ("@* | *@", false), ("a@|", false), ("<p>@(a).|</p>", false), ("@model Shop.|\n", true),
    ], each => Assert.Equal(each.Is, ViewCode.IsCode(each.View.Replace("|", string.Empty, StringComparison.Ordinal), each.View.IndexOf('|'))));

    /// <summary>A text nested as deep as one likes is read to its end.</summary>
    [Fact]
    public void A_view_nested_without_end_is_read() => Assert.NotEmpty(ViewCode.Read(string.Concat(Enumerable.Repeat("@if (a) { <b>", 20_000))));

    /// <summary>An element is named in the outline by the classes and ids it has in the view, never by what stands in for its code.</summary>
    [Fact]
    public void An_elements_name_holds_nothing_of_what_stands_in_for_its_code()
    {
        const string View = "<tr class=\"wide @Model.Kind\" id=\"row@(1)\"><td class=\"@a.B\"></td></tr>";
        LspRange anywhere = new(new LspPosition(0, 0), new LspPosition(0, 1));
        DocumentSymbol told = new("tr.wide.xxxxxxxxxxx#rowxxxx", null, SymbolKind.Field, anywhere, anywhere, [new("td.xxxx", null, SymbolKind.Field, anywhere, anywhere)]);
        DocumentSymbol written = DocumentSymbol.AsWritten([told], View)[0];
        Assert.Equal(("tr.wide", "td"), (written.Name, written.Children![0].Name));
    }

    [Fact]
    public void A_views_class_is_as_its_configuration_says()
    {
        string root = Directory.CreateTempSubdirectory("views-").FullName, views = Directory.CreateDirectory(Path.Combine(root, "Views", "Home")).FullName;
        try
        {
            string view = Path.Combine(views, "Index.cshtml");
            Assert.False(FrameworkViews.Holds(view));
            Assert.Equal(("System.Web.WebPages.WebPage", false), Of(view));
            File.WriteAllText(Path.Combine(root, "Views", "Web.config"), """
                <configuration><system.web.webPages.razor><pages pageBaseType="Shop.View, Shop"><namespaces><add namespace="Shop.Models" /><remove namespace="System.IO" /></namespaces></pages></system.web.webPages.razor></configuration>
                """);
            FrameworkViews.Forget();
            Assert.True(FrameworkViews.Holds(view));
            Assert.Equal(("Shop.View", true), Of(view));
            Assert.Equal(("System.Web.Mvc.ViewStartPage", false), Of(Path.Combine(root, "Views", "_ViewStart.cshtml")));
            IReadOnlyList<string> used = ViewConfig.Of(view, root, File.ReadAllText).Namespaces;
            Assert.Equal((true, false), (used.Contains("Shop.Models"), used.Contains("System.IO")));
            // An app moved to ASP.NET Core with its old configuration left there.
            File.WriteAllText(Path.Combine(root, "Views", "_ViewImports.cshtml"), "@using Shop\n");
            FrameworkViews.Forget();
            Assert.False(FrameworkViews.Holds(view));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            FrameworkViews.Forget();
        }

        (string, bool) Of(string path) => ViewConfig.Of(path, root, File.ReadAllText) is var config ? (config.Base, config.TakesModel) : default;
    }
}
