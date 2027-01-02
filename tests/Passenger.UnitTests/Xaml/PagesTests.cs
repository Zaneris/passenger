using Microsoft.CodeAnalysis.CSharp;
using Passenger.Text;
using Passenger.Xaml.Features;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Pages;

namespace Passenger.UnitTests.Xaml;

/// <summary>A Web Forms page's directives and server controls, over a small System.Web of the test's own and a site's: what is offered
/// where, what is wrong, and that nothing is said to be where what a tag names isn't all known.</summary>
public sealed class PagesTests
{
    private const string SystemWeb = """
        namespace System { public class Object { } public struct Boolean { } public struct Int32 { } public class String { } public class Enum { } public delegate void EventHandler(object sender, object e); }
        namespace System.Collections { public interface ICollection { } public interface IEnumerable<T> { } }
        namespace System.Web.UI
        {
            public interface ITemplate { }
            public interface IAttributeAccessor { }
            public interface INamingContainer { }
            public class Control : System.Object { public string ID { get; set; } public bool Visible { get; set; } public event System.EventHandler Load; [Browsable(false)] public string UniqueID { get; } }
            public class UserControl : Control, IAttributeAccessor { }
            public class Page : Control { protected void Render(object sender, object e) { } }
        }
        namespace System.Web.UI.HtmlControls
        {
            public class HtmlInputText : System.Web.UI.Control, System.Web.UI.IAttributeAccessor { public string Value { get; set; } public event System.EventHandler ServerChange; }
        }
        namespace System.Web.UI.WebControls
        {
            public enum Side { Left, Right }
            public class Font : System.Object { public bool Bold { get; set; } }
            public class Style : System.Object { public string CssClass { get; set; } }
            [ParseChildren(true)] public class WebControl : System.Web.UI.Control, System.Web.UI.IAttributeAccessor { public Font Font { get; } public Side Side { get; set; } }
            [ParseChildren(false)] public class Label : WebControl { public string Text { get; set; } }
            public class Button : WebControl { public string Text { get; set; } public event System.EventHandler Click; }
            public class Column : System.Object { public string Field { get; set; } }
            public class LinkColumn : Column { }
            public class Columns : System.Object, System.Collections.ICollection { public void Add(Column column) { } }
            public class Grid : WebControl
            {
                [PersistenceMode(PersistenceMode.InnerProperty)] public Columns Columns { get; }
                [PersistenceMode(PersistenceMode.InnerProperty)] public Style RowStyle { get; }
                public System.Web.UI.ITemplate Empty { get; set; }
                public Columns Shown { get; }
            }
            [ParseChildren(true, "Items")] public class Choice : WebControl { public Columns Items { get; } }
            public class Check : WebControl { [IDReferenceProperty] public string For { get; set; } }
            public class Bare : System.Web.UI.Control { public int Size { get; set; } }
            public abstract class Base : WebControl { }
            public class Content : System.Web.UI.Control { }
            [ParseChildren(true)] public class Panel : System.Web.UI.Control { [TemplateInstance(TemplateInstance.Single)] public System.Web.UI.ITemplate Once { get; set; } public System.Web.UI.ITemplate Each { get; set; } }
            [ControlBuilder(typeof(object))] public class Holder : System.Web.UI.Control { }
        }
        """;

    private const string Site = """
        namespace Shop { public class Card : System.Web.UI.UserControl { public int Days { get; set; } } public partial class Bill : System.Web.UI.Page { } public class Whole : System.Web.UI.Page { } public class Buyer { public string Name { get; set; } } public class Order { public Buyer Buyer { get; set; } public int Days { get; set; } } }
        namespace Shop.Controls { public class Star : System.Web.UI.Control { public int Points { get; set; } } public class Half : Vendor.Missing { } }
        """;

    private const string Shelves = """
        using Placed = Shop.Rows.Row;
        namespace Shop.Rows
        {
            public class Row : System.Web.UI.Control, System.Web.UI.INamingContainer { public int Index { get; set; } }
            public class Of<T> : System.Web.UI.Control { }
        }
        namespace Shop.Controls
        {
            using Shop.Rows;
            [ParseChildren(true)] public class Shelf : System.Web.UI.Control
            {
                public class Seat : System.Web.UI.Control { }
                [TemplateContainer(typeof(Row))] public System.Web.UI.ITemplate Each { get; set; }
                [TemplateContainer(typeof(Seat))] public System.Web.UI.ITemplate Seats { get; set; }
                [System.Web.UI.TemplateContainerAttribute(typeof(Placed))] public System.Web.UI.ITemplate Renamed { get; set; }
                [TemplateContainer(typeof(Gone))] public System.Web.UI.ITemplate Lost { get; set; }
                [TemplateContainer(typeof(Of<int>))] public System.Web.UI.ITemplate Many { get; set; }
                public System.Web.UI.ITemplate Plain { get; set; }
            }
            public class Nest : System.Web.UI.Control, System.Web.UI.INamingContainer { public string Title { get; set; } }
        }
        """;

    private const string Code = """
        namespace Shop
        {
            public partial class Orders : System.Web.UI.Page
            {
                protected void Pay_Click(object sender, object e)
                {
                }

                protected void Reset(int day) { }

                public System.Collections.IEnumerable<Order> Late() { return null; }
            }
        }

        """;

    private const string Config = """
        <configuration><system.web>
          <compilation defaultLanguage="vb" />
          <pages><controls><add tagPrefix="shop" namespace="Shop.Controls" assembly="Shop" /><add tagPrefix="out" namespace="Vendor" assembly="Vendor" /></controls></pages>
        </system.web></configuration>
        """;

    private static readonly string Root = Path.Combine(Path.GetTempPath(), $"passenger-pages-{Guid.NewGuid():N}");

    private static readonly TypeSystem Types = new([], [SourceTypes.Read("web.cs", SystemWeb, "System.Web", CSharpParseOptions.Default), SourceTypes.Read("site.cs", Site, "Shop", CSharpParseOptions.Default), SourceTypes.Read("Shelf.cs", Shelves, "Shop", CSharpParseOptions.Default),
        SourceTypes.Read("Orders.aspx.designer.cs", "namespace Shop { public partial class Orders { protected global::System.Web.UI.WebControls.Button Pay; } }", "Shop", CSharpParseOptions.Default), SourceTypes.Read("Orders.aspx.cs", Code, "Shop", CSharpParseOptions.Default)], "Shop");

    /// <summary>A page read with a caret at its '|', where it has one.</summary>
    private static (PageFile Page, int Caret, PageControls Controls) Read(string text, params string[] unread)
    {
        const string Registers = "<%@ Register TagPrefix=\"uc\" TagName=\"Card\" Src=\"Card.ascx\" %><%@ Register TagPrefix=\"uc\" TagName=\"Lost\" Src=\"~/Lost.ascx\" %>"
            + "<%@ Register TagPrefix=\"uc\" TagName=\"Plain\" Src=\"~/Plain.ascx\" %>";
        int caret = Registers.Length + text.IndexOf('|');
        PageFile page = PageFile.Read(Registers + text.Replace("|", string.Empty, StringComparison.Ordinal));
        string path = Path.Combine(Root, "Page.aspx");
        PageConfig config = new(null, [.. PageConfig.Read(Config, Root, Root)!.Prefixes, new PagePrefix("asp", "System.Web.UI.WebControls", "System.Web", null, null, null)], true);
        return (page, caret, new PageControls(Types, config.With(page, path, Root), file => Path.GetFileName(file) switch { "Card.ascx" => "<%@ Control Inherits=\"Shop.Card\" %>", "Plain.ascx" => "<%@ Control %>", _ => null }, true,
            new HashSet<string>(((string[])["System.Web", "Shop"]).Except(unread), StringComparer.OrdinalIgnoreCase)));
    }

    private static string[] Offered(string text)
    {
        (PageFile page, int caret, PageControls controls) = Read(text);
        return [.. (PageItems.At(page, caret, controls, extension => ["~/Site" + extension])?.Items ?? []).Select(i => i.Label)];
    }

    [Fact]
    public void Each_place_of_a_page_offers_what_may_go_there() => Assert.All((IEnumerable<(string Text, string[] Has, string[] Lacks)>)
    [
        ("<%@ | %>", ["Page", "Register"], []),
        ("<%@ | Page %>", ["Page"], []),
        ("<%@ Pa|", ["Page"], []),
        ("<%@ Page %><%@ | %>", ["Register", "Import"], ["Page", "Control"]),
        ("<%@ Page Language=\"C#\" | %>", ["Title", "MasterPageFile"], ["Language"]),
        ("<%@ Page Debug=\"|\" %>", ["true", "false"], []),
        ("<%@ Page MasterPageFile=\"|\" %>", ["~/Site.master"], []),
        ("<%@ Register Src=\"~/|", ["~/Site.ascx"], []),
        ("<%@ Import Namespace=\"Sh|\" %>", ["Shop.Controls"], []),
        ("<p><|", ["asp:Label", "asp:Grid", "shop:Star", "uc:Card", "uc:Lost"], ["asp:Base", "asp:Column", "asp:Font"]),
        ("<asp:La|", ["asp:Label"], []),
        ("<asp:Label |", ["Text", "Side", "Font-Bold", "OnLoad", "ID", "runat"], ["UniqueID", "Font"]),
        ("<asp:Label Text=\"a\" runat=\"server\" |></asp:Label>", ["Side"], ["Text", "runat"]),
        ("<asp:Button On|", ["OnClick"], []),
        ("<asp:Label Side=\"|\"", ["Left", "Right"], []),
        ("<asp:Label Visible='|'", ["true", "false"], []),
        ("<asp:Label runat=\"|\"", ["server"], []),
        ("<asp:Button ID=\"go\" runat=\"server\" /><asp:Check For=\"|\"", ["go"], []),
        ("<asp:Grid runat=\"server\"><|", ["Columns", "RowStyle", "Empty"], ["asp:Label", "Shown"]),
        ("<asp:Grid runat=\"server\"><Columns><|", ["asp:Column", "asp:LinkColumn"], ["asp:Label"]),
        ("<asp:Grid runat=\"server\"><Empty><|", ["asp:Label"], ["Columns"]),
        ("<asp:Choice runat=\"server\"><|", ["asp:LinkColumn"], ["asp:Label", "Items"]),
        ("<asp:Label runat=\"server\"><|", ["asp:Label"], ["Font"]),
        ("<uc:Card |", ["Days"], []),
        ("<div |>", ["runat"], ["Text"]),
        ("<% if (a <| b) %>", [], ["asp:Label"]),
        ("<asp:Label Text='<%# | %>' />", [], ["Text"]),
        ("text |", [], ["asp:Label"]),
    ], each =>
    {
        string[] offered = Offered(each.Text);
        Assert.True(each.Has.All(offered.Contains), $"{each.Text} lacks {string.Join(", ", each.Has.Except(offered))} of {string.Join(", ", offered)}");
        Assert.True(!each.Lacks.Any(offered.Contains), $"{each.Text} offers {string.Join(", ", each.Lacks.Intersect(offered))}");
    });

    [Fact]
    public void What_is_wrong_is_marked_and_nothing_whose_type_isnt_known() => Assert.All((IEnumerable<(string Text, string[] Marked)>)
    [
        ("<%@ Pge %>", ["Pge"]),
        ("<asp:Labl runat=\"server\" />", ["asp:Labl"]),
        ("<ASP:label RUNAT=\"Server\" text=\"a\" />", []),
        ("<no:Such runat=\"server\" /><svg:rect />", ["no"]),
        ("<asp:Label Text=\"a\" />", ["asp:Label"]),
        ("<asp:Label Text=\"a\"", []),
        ("<asp:Labl", []),
        ("<asp:Holder runat=\"server\"><asp:Label Text=\"a\" /></asp:Holder>", ["asp:Label"]),
        ("<asp:Label Side=\"Top\" Visible=\"yes\" Font-Bold=\"true\" runat=\"server\" />", ["Top", "yes"]),
        ("<asp:Label Side=\"right\" Visible='<%# On %>' data-a=\"1\" Other=\"x\" runat=\"server\" />", []),
        ("<asp:Bare Size=\"big\" Other=\"x\" runat=\"server\" />", ["big", "Other"]),
        ("<asp:Grid runat=\"server\"><Colums /><Columns><asp:Column Field=\"a\" Fild=\"a\" /></Columns></asp:Grid>", ["Colums", "Fild"]),
        ("<asp:Choice runat=\"server\"><asp:Column /><Any /></asp:Choice>", []),
        ("<shop:Star Points=\"4\" runat=\"server\" /><shop:Moon runat=\"server\" />", ["shop:Moon"]),
        ("<uc:Card Days=\"x\" Else=\"1\" runat=\"server\" />", ["x"]),
        // A base, an assembly or a user control's class that isn't read: nothing of it is wrong.
        ("<shop:Half Any=\"1\" runat=\"server\"><Thing /></shop:Half><out:Any Of=\"it\" runat=\"server\" /><uc:Lost Days=\"x\" runat=\"server\" />", []),
        ("<!-- <asp:Labl runat=\"server\" /> --><%-- <asp:Labl runat=\"server\" /> --%><script>\"<asp:Labl runat='server' />\"</script>", []),
    ], each =>
    {
        (PageFile page, _, PageControls controls) = Read(each.Text);
        Assert.Equal(each.Marked, PageDiagnostics.Of(page, controls).Select(p => page.Text.Substring(p.Range.Start, p.Range.Length)));
    });

    /// <summary>A project of another language than C# is known as of its last build: a control it lacks may be one written since.</summary>
    [Fact]
    public void A_control_missing_from_a_last_build_is_not_wrong()
    {
        (PageFile page, _, PageControls controls) = Read("<shop:Moon runat=\"server\" /><asp:Labl runat=\"server\" />", "Shop");
        Assert.Equal("asp:Labl", page.Text.Substring(Assert.Single(PageDiagnostics.Of(page, controls)).Range.Start, "asp:Labl".Length));
    }

    [Fact]
    public void A_names_card_tells_its_declaration_or_that_it_isnt_known() => Assert.All((IEnumerable<(string Text, string? Code, bool Says)>)
    [
        ("<asp:La|bel runat=\"server\" />", "class System.Web.UI.WebControls.Label", false),
        ("<asp:Label Te|xt=\"a\" />", "string Label.Text", false),
        ("<asp:Button On|Click=\"a\" />", "event System.EventHandler Button.Click", false),
        ("<asp:Grid runat=\"server\"><Col|umns />", "Columns Grid.Columns", false),
        ("<uc:Ca|rd />", "class Shop.Card", true),
        ("<uc:Lo|st />", null, true),
        ("<uc:Pla|in />", "class System.Web.UI.UserControl", true),
        ("<out:Th|ing />", null, true),
    ], each =>
    {
        (PageFile page, int caret, PageControls controls) = Read(each.Text);
        PageNamed named = PageNamed.At(page, caret, controls)!;
        Assert.Equal((each.Code, each.Says), (named.Code, named.Said is not null));
    });

    [Fact]
    public void A_pages_language_is_its_directives_else_its_sites()
    {
        PageConfig config = PageConfig.Read(Config, Root, Root)!;
        Assert.True(config.IsVisualBasic(PageFile.Read("<%@ Page %>")));
        Assert.False(config.IsVisualBasic(PageFile.Read("<%@ Page Title=\"a\"\n  Language=\"C#\" %>")));
        Assert.True((config with { DefaultLanguage = null }).IsVisualBasic(PageFile.Read("<%-- a --%><%@ Page\n Language=\"vb\" %>")));
        Assert.Null(PageConfig.Read("<configuration><system.web>", Root, Root));
    }

    private const string OrdersPage = "<%@ Page CodeBehind=\"Orders.aspx.cs\" Inherits=\"Shop.Orders\" %>";

    [Fact]
    public void A_pages_names_lead_to_files_types_members_and_handlers() => Assert.All((IEnumerable<(string Text, string? Leads)>)
    [
        ("<%@ Page CodeBehind=\"Orders.as|px.cs\" %>", "file Orders.aspx.cs"),
        ("<%@ Page MasterPageFile=\"~/Gone.ma|ster\" %>", null),
        ("<%@ Page Inherits=\"Shop.Or|ders\" %>", "Shop.Orders"),
        ("<%@ Page Title=\"Or|ders\" %>", null),
        ("<uc:Ca|rd runat=\"server\" />", "file Card.ascx"),
        ("<uc:Lo|st runat=\"server\" />", null),
        ("<asp:But|ton runat=\"server\" />", "System.Web.UI.WebControls.Button"),
        ("<asp:Button Te|xt=\"Pay\" />", "Button.Text"),
        ("<asp:Button Text=\"Pa|y\" />", null),
        (OrdersPage + "<asp:Button OnClick=\"Pay|_Click\" runat=\"server\" />", "Orders.Pay_Click"),
        (OrdersPage + "<asp:Button OnClick=\"G|one\" runat=\"server\" />", null),
        (OrdersPage + "<input type=\"text\" onserverchange=\"Pay|_Click\" runat=\"server\" />", "Orders.Pay_Click"),
        (OrdersPage + "<asp:Button ID=\"Pa|y\" runat=\"server\" />", "Orders.Pay"),
        (OrdersPage + "<asp:Check For=\"Pa|y\" runat=\"server\" />", "Orders.Pay"),
        ("<inp|ut type=\"text\" runat=\"server\" />", "System.Web.UI.HtmlControls.HtmlInputText"),
        ("<inp|ut type=\"text\" />", null),
    ], each =>
    {
        (PageFile page, int caret, PageControls controls) = Read(each.Text);
        XamlTarget? target = PageNavigation.At(page, caret, controls, Path.Combine(Root, "Page.aspx"), Root, f => Path.GetFileName(f) is "Orders.aspx.cs" or "Card.ascx")?.Targets.Single();
        Assert.Equal(each.Leads, target is { Path: { } file } ? "file " + Path.GetFileName(file) : target?.Name);
    });

    /// <summary>An event takes the methods of the page's class that fit it, and a new one named as Visual Studio names it, made in the
    /// class's own file, never its designer's.</summary>
    [Fact]
    public void An_event_offers_its_methods_and_makes_a_new_one()
    {
        (PageFile page, int caret, PageControls controls) = Read(OrdersPage + "<asp:Button ID=\"Send\" OnClick=\"|\" runat=\"server\" />");
        PageItems offered = PageItems.At(page, caret, controls, _ => [])!;
        Assert.Equal(["Send_Click", "Pay_Click"], offered.Items.Select(i => i.Label));
        Assert.Equal("Orders.aspx.cs", offered.Creates!.Path);
        string made = TextEdit.Applied(Code, offered.Creates.Edits(Code));
        Assert.Contains("""
                    public System.Collections.IEnumerable<Order> Late() { return null; }

                    protected void Send_Click(object sender, object e)
                    {

                    }
                }
            """.ReplaceLineEndings("\n"), made, StringComparison.Ordinal);
        (page, caret, controls) = Read(OrdersPage + "<asp:Button ID=\"Pay\" OnClick=\"|\" runat=\"server\" />");
        Assert.Null(PageItems.At(page, caret, controls, _ => [])!.Creates);
    }

    /// <summary>A method no code of the page's has is marked, with a fix that makes it, only where all its code is read.</summary>
    [Fact]
    public void An_event_given_no_method_is_wrong_where_the_code_is_known() => Assert.All((IEnumerable<(string Text, bool Marked)>)
    [
        (OrdersPage + "<asp:Button OnClick=\"Gone\" runat=\"server\" />", true),
        (OrdersPage + "<asp:Button OnClick=\"Pay_Click\" runat=\"server\" />", false),
        (OrdersPage + "<asp:Button OnClick=\"\" runat=\"server\" />", false),
        (OrdersPage + "<script runat=\"server\">void Gone(object a, object b) { }</script><asp:Button OnClick=\"Gone\" runat=\"server\" />", false),
        ("<asp:Button OnClick=\"Gone\" runat=\"server\" />", false),
        ("<%@ Page Inherits=\"Vendor.Unread\" %><asp:Button OnClick=\"Gone\" runat=\"server\" />", false),
    ], each =>
    {
        (PageFile page, _, PageControls controls) = Read(each.Text);
        IReadOnlyList<XamlDiagnostic> found = PageDiagnostics.Of(page, controls);
        Assert.Equal(each.Marked, found.Count == 1);
        Assert.Equal(each.Marked ? 1 : 0, found.Sum(d => d.Fixes.Count));
    });

    [Fact]
    public void A_designer_file_has_a_field_for_each_control_outside_a_template()
    {
        const string Markup = "<asp:Content ID=\"Main\" runat=\"server\"><asp:Button ID=\"Pay\" runat=\"server\" /><input id=\"Name\" type=\"text\" runat=\"server\" /><p id=\"plain\"></p>"
            + "<asp:Panel ID=\"Box\" runat=\"server\"><Once><asp:Label ID=\"Kept\" runat=\"server\" /></Once><Each><asp:Label ID=\"Row\" runat=\"server\" /></Each></asp:Panel><uc:Card ID=\"Card\" runat=\"server\" /></asp:Content>";
        (PageFile page, _, PageControls controls) = Read(Markup);
        IReadOnlyList<PageDesigner.Field> fields = PageDesigner.FieldsOf(page, controls)!;
        Assert.Equal(["System.Web.UI.WebControls.Button Pay", "System.Web.UI.HtmlControls.HtmlInputText Name", "System.Web.UI.WebControls.Panel Box", "System.Web.UI.WebControls.Label Kept", "Shop.Card Card"],
            fields.Select(f => $"{f.Type} {f.Name}"));
        (page, _, controls) = Read(Markup + "<out:Thing ID=\"Unread\" runat=\"server\" />");
        Assert.Null(PageDesigner.FieldsOf(page, controls));
    }

    /// <summary>A designer file is written in its own style, whichever Visual Studio's, holds what else its class does, and stays the very
    /// text it is where its fields are the page's already.</summary>
    [Fact]
    public void A_designer_file_is_written_in_its_own_style()
    {
        const string Old = "namespace Shop\r\n{\r\n    \r\n    public partial class Orders\r\n    {\r\n        \r\n        /// <summary>\r\n        /// Gone control.\r\n        /// </summary>\r\n"
            + "        protected global::System.Web.UI.WebControls.Label Gone;\r\n        \r\n        public new Shop.Gone Master { get { return null; } }\r\n        \r\n        public void Own() { }\r\n    }\r\n}\r\n";
        PageDesigner.Members members = new([new("Pay", "System.Web.UI.WebControls.Button"), new("Mine", "System.Web.UI.WebControls.Label")], [new("Master", "Shop.Site")]);
        string made = PageDesigner.Written(Old, "Shop.Orders", members, name => name == "Mine", basic: false)!;
        Assert.Equal("namespace Shop\r\n{\r\n    \r\n    public partial class Orders\r\n    {\r\n        \r\n        /// <summary>\r\n        /// Pay control.\r\n        /// </summary>\r\n"
            + "        /// <remarks>\r\n        /// Auto-generated field.\r\n        /// To modify move field declaration from designer file to code-behind file.\r\n        /// </remarks>\r\n"
            + "        protected global::System.Web.UI.WebControls.Button Pay;\r\n        \r\n        /// <summary>\r\n        /// Master property.\r\n        /// </summary>\r\n        /// <remarks>\r\n        /// Auto-generated property.\r\n        /// </remarks>\r\n"
            + "        public new Shop.Site Master {\r\n            get {\r\n                return ((Shop.Site)(base.Master));\r\n            }\r\n        }\r\n        \r\n        public void Own() { }\r\n    }\r\n}\r\n", made);
        Assert.Same(made, PageDesigner.Written(made, "Shop.Orders", members, name => name == "Mine", basic: false));
        Assert.Null(PageDesigner.Written(Old, "Shop.Other", members, _ => false, basic: false));
    }

    /// <summary>A page of a web application project whose designer file isn't there lacks it where its class can take one.</summary>
    [Fact]
    public void A_page_lacks_its_designer_file_where_its_class_may_take_one() => Assert.All((IEnumerable<(string Directive, bool Lacks)>)
    [
        ("<%@ Page CodeBehind=\"Page.aspx.cs\" Inherits=\"Shop.Bill\" %>", true),
        ("<%@ Page CodeFile=\"Page.aspx.cs\" Inherits=\"Shop.Bill\" %>", false),
        ("<%@ Page CodeBehind=\"Page.aspx.cs\" Inherits=\"Shop.Whole\" %>", false),
    ], each =>
    {
        (PageFile page, _, PageControls controls) = Read(each.Directive + "<asp:Button ID=\"Pay\" runat=\"server\" />");
        string path = Path.Combine(Root, "Page.aspx");
        (string Path, string Text)? lacking = PageDesigner.Lacking(page, controls, path, Root, file => Path.GetFileName(file) == "site.cs" ? Site : null);
        Assert.Equal(each.Lacks ? path + ".designer.cs" : null, lacking?.Path);
        if (lacking is { Text: { } text })
        {
            Assert.Contains("the code is regenerated. \n", text, StringComparison.Ordinal);
            Assert.Contains("\n\nnamespace Shop\n{\n\n\n    public partial class Bill\n    {\n\n        /// <summary>\n        /// Pay control.\n", text, StringComparison.Ordinal);
            Assert.EndsWith("        protected global::System.Web.UI.WebControls.Button Pay;\n    }\n}\n", text, StringComparison.Ordinal);
        }
    });

    [Fact]
    public void A_visual_basic_designer_file_is_written_as_its_own()
    {
        const string Field = "\n    '''<summary>\n    '''Pay control.\n    '''</summary>\n    '''<remarks>\n    '''Auto-generated field.\n    '''To modify move field declaration from designer file to code-behind file.\n    '''</remarks>\n"
            + "    Protected WithEvents Pay As Global.System.Web.UI.WebControls.Button\n";
        const string Master = "\n    '''<summary>\n    '''Master property.\n    '''</summary>\n    '''<remarks>\n    '''Auto-generated property.\n    '''</remarks>\n"
            + "    Public Shadows ReadOnly Property Master() As Shop.Site\n        Get\n            Return CType(MyBase.Master, Shop.Site)\n        End Get\n    End Property\n";
        const string Opens = "Option Strict On\n\nPartial Public Class Orders\n", Closes = "End Class\n";
        PageDesigner.Members members = new([new("Pay", "System.Web.UI.WebControls.Button")], [new("Master", "Shop.Site")]);
        string whole = Opens + Field + Master + Closes;
        Assert.Equal(whole, PageDesigner.Written(Opens + Closes, "Shop.Orders", members, _ => false, basic: true));
        Assert.Same(whole, PageDesigner.Written(whole, "Shop.Orders", members, _ => false, basic: true));
        Assert.Equal(Opens + Field + Closes, PageDesigner.Written(whole, "Shop.Orders", members with { Properties = [] }, _ => false, basic: true));
        // What no designer writes is the person's: the file is left as it is.
        Assert.Null(PageDesigner.Written(Opens + "    Private days As Integer = 4\n" + Closes, "Shop.Orders", members, _ => false, basic: true));
    }

    /// <summary>A '&lt;' that begins no tag is a page's text, and keeps its controls no fields; a tag begun and not ended yet may hide others.</summary>
    [Fact]
    public void Text_that_begins_no_tag_leaves_the_designer_file_written() => Assert.All((IEnumerable<(string Text, bool IsKnown)>)
    [
        ("<a><< Previous</a> 1 < 2 <b>a <= b</b><asp:Button ID=\"Send\" runat=\"server\" />", true),
        ("<asp:Button ID=\"Send\" runat=\"server\" /> <", true),
        ("<asp:Butt <asp:Button ID=\"Send\" runat=\"server\" />", false),
        ("<asp:Button ID=\"Send\" runat=\"server\" /><asp:But", false),
    ], each =>
    {
        (PageFile page, _, PageControls controls) = Read(OrdersPage + each.Text);
        Assert.Equal(each.IsKnown, PageDesigner.MembersOf(page, controls, _ => null)?.Fields.Any(f => f.Name == "Send") == true);
    });

    /// <summary>A control may have a word of the code's language for its ID, whose field is that word as the language takes it for a name: one in the
    /// file already is that field, and a control added beside it gets its own.</summary>
    [Fact]
    public void A_control_named_by_a_word_of_the_language_has_a_field_that_compiles() => Assert.All((IEnumerable<(bool Basic, string Word, string Written, string Opens, string Closes)>)
    [
        (false, "continue", "protected global::System.Web.UI.WebControls.Button @continue;", "namespace Shop\n{\n    public partial class Orders\n    {\n", "    }\n}\n"),
        (true, "Next", "Protected WithEvents [Next] As Global.System.Web.UI.WebControls.Button", "Partial Public Class Orders\n", "End Class\n"),
        (true, "stop", "Protected WithEvents [stop] As Global.System.Web.UI.WebControls.Button", "Partial Public Class Orders\n", "End Class\n"),
    ], each =>
    {
        PageDesigner.Field word = new(each.Word, "System.Web.UI.WebControls.Button"), pay = new("Pay", "System.Web.UI.WebControls.Button");
        string first = Of(each.Opens + each.Closes, word)!;
        Assert.Contains(each.Written, first, StringComparison.Ordinal);
        Assert.Same(first, Of(first, word));
        string? both = Of(each.Opens + "        " + each.Written + "\n" + each.Closes, word, pay);
        Assert.NotNull(both);
        Assert.Contains(each.Written, both, StringComparison.Ordinal);
        Assert.Contains(each.Basic ? "Protected WithEvents Pay As" : "Button Pay;", both, StringComparison.Ordinal);

        string? Of(string text, params PageDesigner.Field[] fields) => PageDesigner.Written(text, "Shop.Orders", new PageDesigner.Members(fields, []), _ => false, each.Basic);
    });

    /// <summary>Where a page names a symbol of the code, written over with each '^' as a rename writes it: its own name, and nothing else's.</summary>
    [Fact]
    public void A_page_names_a_symbol_of_the_code_where_a_rename_reaches() => Assert.All((IEnumerable<(string Symbol, string Text, string Renamed)>)
    [
        ("M:Shop.Orders.Pay_Click(System.Object,System.Object)", "<asp:Button ID=\"Pay_Click\" Text=\"Pay_Click\" OnClick=\"Pay_Click\" runat=\"server\" />", "<asp:Button ID=\"Pay_Click\" Text=\"Pay_Click\" OnClick=\"^\" runat=\"server\" />"),
        ("F:Shop.Orders.Pay", "<asp:Button ID=\"Pay\" Text=\"Pay\" runat=\"server\" /><asp:Check For=\"Pay\" runat=\"server\" /><p id=\"Pay\"></p>", "<asp:Button ID=\"^\" Text=\"Pay\" runat=\"server\" /><asp:Check For=\"^\" runat=\"server\" /><p id=\"Pay\"></p>"),
        ("F:Shop.Other.Pay", "<asp:Button ID=\"Pay\" runat=\"server\" />", "<asp:Button ID=\"Pay\" runat=\"server\" />"),
        ("P:Shop.Controls.Star.Points", "<shop:Star Points=\"4\" runat=\"server\" />", "<shop:Star ^=\"4\" runat=\"server\" />"),
        ("P:Shop.Card.Days", "<uc:Card Days=\"4\" runat=\"server\" />", "<uc:Card ^=\"4\" runat=\"server\" />"),
        ("T:Shop.Controls.Star", "<shop:Star runat=\"server\"><b>Star</b></shop:Star>", "<shop:^ runat=\"server\"><b>Star</b></shop:^>"),
        ("T:Shop.Orders", "<p>Orders</p>", "<p>Orders</p>"),
    ], each =>
    {
        (PageFile page, _, PageControls controls) = Read(OrdersPage + each.Text);
        string renamed = TextEdit.Applied(page.Text, PageUses.Of(page, controls, PageSymbol.Of(each.Symbol)!).Select(r => new TextEdit(r.Start, r.Length, "^")));
        Assert.EndsWith((each.Symbol == "T:Shop.Orders" ? OrdersPage.Replace("Shop.Orders", "Shop.^", StringComparison.Ordinal) : OrdersPage) + each.Renamed, renamed, StringComparison.Ordinal);
    });

    /// <summary>A type moved from Shop to Sales.Web is named by its new name wherever a page names it in full, and by its name alone where the
    /// page is given the new namespace beside the old, or in its place where nothing is left in that; each use is between ‹ and ›.</summary>
    [Fact]
    public void A_type_moved_to_another_namespace_is_found_from_every_page_that_names_it() => Assert.All((IEnumerable<(bool Gone, string Text, string Moved, int Left)>)
    [
        (false, "<%@ Page Inherits=\"Shop.‹Star›\" %>", "<%@ Page Inherits=\"Sales.Web.Star\" %>", 0),
        (false, "<%@ WebHandler Class=\" Shop.‹Star›, App\" %>", "<%@ WebHandler Class=\" Sales.Web.Star, App\" %>", 0),
        (false, "<%@ Page %>\n<%= global::Shop.‹Star›.One + Shop.‹Star›.Two %>", "<%@ Page %>\n<%= global::Sales.Web.Star.One + Sales.Web.Star.Two %>", 0),
        (false, "<%@ Page %>\n<%= My.Shop.‹Star›.One %>", "<%@ Page %>\n<%= My.Shop.Star.One %>", 1),
        (false, "<%@ Page %>\r\n<%= ‹Star›.One + ‹Star›.Two %>", "<%@ Page %>\r\n<%@ Import Namespace=\"Sales.Web\" %>\r\n<%= Star.One + Star.Two %>", 0),
        (false, "<%@ Page %>\n<%@ Import Namespace=\"Sales.Web\" %>\n<%= ‹Star›.One %>", "<%@ Page %>\n<%@ Import Namespace=\"Sales.Web\" %>\n<%= Star.One %>", 0),
        (false, "<%@ Page %>\n<%@ Register TagPrefix=\"s\" Namespace=\"Shop\" Assembly=\"App\" %>\n<s:‹Star› runat=\"server\"></s:‹Star›><s:Moon runat=\"server\" />",
            "<%@ Page %>\n<%@ Register TagPrefix=\"s\" Namespace=\"Shop\" Assembly=\"App\" %>\n<%@ Register TagPrefix=\"s\" Namespace=\"Sales.Web\" Assembly=\"App\" %>\n<s:Star runat=\"server\"></s:Star><s:Moon runat=\"server\" />", 0),
        (true, "<%@ Page %>\n<%@ Register TagPrefix=\"s\" Namespace=\"Shop\" Assembly=\"App\" %>\n<%@ Import Namespace=\"Shop\" %>\n<s:‹Star› runat=\"server\" /><%= ‹Star›.One %>",
            "<%@ Page %>\n<%@ Register TagPrefix=\"s\" Namespace=\"Sales.Web\" Assembly=\"App\" %>\n<%@ Import Namespace=\"Sales.Web\" %>\n<s:Star runat=\"server\" /><%= Star.One %>", 0),
        (false, "<%@ Page %>\n<s:‹Star› runat=\"server\"></s:‹Star›>", "<%@ Page %>\n<s:Star runat=\"server\"></s:Star>", 1),
        (true, "<%@ Page %>\n<%@ Import Namespace=\"Shop\" %>\n<%@ Import Namespace=\"Shop.More\" %>\n", "<%@ Page %>\n<%@ Import Namespace=\"Sales.Web\" %>\n<%@ Import Namespace=\"Shop.More\" %>\n", 0),
    ], each =>
    {
        List<TextRange> uses = [];
        string[] parts = each.Text.Split('‹', '›');
        string text = string.Concat(parts);
        for (int i = 0, at = 0; i < parts.Length; at += parts[i++].Length)
        {
            if (i % 2 == 1)
            {
                uses.Add(new TextRange(at, parts[i].Length));
            }
        }
        PageMoves.Moved moved = PageMoves.OfPage(text, uses, "Shop", "Sales.Web", each.Gone, () => (text.IndexOf('\n', StringComparison.Ordinal) + 1, "<%@ Import Namespace=\"Sales.Web\" %>"));
        Assert.Equal(each.Moved, TextEdit.Applied(text, moved.Edits));
        Assert.Equal(each.Left, moved.Left.Count);
    });

    /// <summary>As a page is, so are a view of .NET Framework's Razor and a site's configuration.</summary>
    [Fact]
    public void A_type_moved_to_another_namespace_is_found_from_a_view_and_the_configuration()
    {
        const string View = "@model Shop.Star\n@using Shop\n@Star.One\n";
        IReadOnlyList<TextRange> uses = [new TextRange(View.IndexOf("Star", StringComparison.Ordinal), 4), new TextRange(View.LastIndexOf("Star", StringComparison.Ordinal), 4)];
        Assert.Equal("@model Sales.Star\n@using Shop\n@using Sales\n@Star.One\n", Moved(gone: false));
        Assert.Equal("@model Sales.Star\n@using Sales\n@Star.One\n", Moved(gone: true));

        const string Configuration = "<pages>\n  <namespaces><add namespace=\"Shop\" /><add namespace=\"Shop.More\" /></namespaces>\n  <controls><add tagPrefix=\"s\" namespace='Shop' assembly=\"App\" /></controls>\n</pages>";
        Assert.Equal(Configuration.Replace("\"Shop\"", "\"Sales\"", StringComparison.Ordinal).Replace("'Shop'", "'Sales'", StringComparison.Ordinal), TextEdit.Applied(Configuration, PageMoves.OfConfiguration(Configuration, "Shop", "Sales")));

        string Moved(bool gone) => TextEdit.Applied(View, PageMoves.OfView(View, uses, "Shop", "Sales", gone, () => (View.IndexOf("@Star", StringComparison.Ordinal), "@using Sales")).Edits);
    }

    /// <summary>A page's C# as ASP.NET compiles it: its scripts are members, its statements and values a method in the page's order, each
    /// template's one of its own with what it is made for; no directive, comment, configuration's value or two-way binding.</summary>
    [Fact]
    public void A_pages_code_is_a_class_deriving_from_its_own()
    {
        (PageFile page, _, PageControls controls) = Read("<%@ Page Inherits=\"Shop.Orders\" %><%@ Import Namespace=\"Shop.Controls\" %><%@ Import Namespace=\"Not.There\" %><%-- none --%><% if (Pay != null) { %><b><%= Pay.Text %></b><% } %>"
            + "<asp:Panel runat=\"server\"><Each><%#: Item %><%# Bind(\"Name\") %></Each></asp:Panel><asp:Label Text='<%$ Resources: Title %>' runat=\"server\" /><script runat=\"server\">int days;</script><%: 1 %>");
        PageScript script = PageScript.Of(page, controls, ["Shop"])!;
        Assert.Equal("Shop.Orders", script.Base);
        Assert.Equal(["System", "System.Collections", "System.Web.UI", "System.Web.UI.WebControls", "System.Web.UI.HtmlControls", "Shop", "Shop.Controls"], script.Usings);
        string whole = string.Concat(script.Pieces.Select(p => p.Before + page.Text.Substring(p.Start, p.Length) + p.After)) + script.Ends;
        Assert.Equal("int days; void __Render(System.Web.UI.HtmlTextWriter __w) { if (Pay != null) { __written = ( Pay.Text ); } __written = ( 1 ); } "
            + "void __Template0(dynamic Container, dynamic Item) { __written = ( Item ); } object __written;", string.Join(' ', whole.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
        Assert.Null(PageScript.Of(PageFile.Read("<%@ Page Inherits=\"Shop.Orders\" %><p></p>"), controls, []));
        Assert.Null(PageScript.Of(PageFile.Read("<%@ Page Inherits=\"Shop.Gone\" %><%= 1 %>"), controls, []));
    }

    /// <summary>A template's Container is what its property says it is made in, its name read as the control's own file reads it; where the
    /// property says nothing, or something that isn't known, and where some of its code stands in another container, it is nothing known.</summary>
    [Fact]
    public void A_templates_container_is_what_its_property_names() => Assert.All((IEnumerable<(string Template, string Container)>)
    [
        ("<Each><%# Container.Index %></Each>", "global::Shop.Rows.Row"),
        ("<Seats><%# Container.ID %></Seats>", "global::Shop.Controls.Shelf.Seat"),
        ("<Renamed><%# Container.Index %></Renamed>", "global::Shop.Rows.Row"),
        ("<Each><asp:Label Text='<%# Container.Index %>' runat=\"server\" /><b><%# 1 %></b></Each>", "global::Shop.Rows.Row"),
        ("<Plain><%# Container.Index %></Plain>", "dynamic"),
        ("<Lost><%# Container.Index %></Lost>", "dynamic"),
        ("<Many><%# Container.Index %></Many>", "dynamic"),
        // What a container's own tag binds is bound outside it, and what stands in it to it.
        ("<Each><shop:Nest Title='<%# Container.Index %>' runat=\"server\" /></Each>", "global::Shop.Rows.Row"),
        ("<Each><shop:Nest runat=\"server\"><%# Container.Title %></shop:Nest></Each>", "dynamic"),
        ("<Each><shop:Half runat=\"server\"><%# Container.Index %></shop:Half></Each>", "dynamic"),
        ("<Each><shop:Nest runat=\"server\"></shop:Nest><%# Container.Index %></Each>", "global::Shop.Rows.Row"),
    ], row =>
    {
        (PageFile page, _, PageControls controls) = Read($"<%@ Page Inherits=\"Shop.Orders\" %><shop:Shelf runat=\"server\">{row.Template}</shop:Shelf>");
        string opened = Assert.Single(PageScript.Of(page, controls, [])!.Pieces.Select(p => p.Before.Trim().Split('\n')[0]), b => b.Contains("__Template", StringComparison.Ordinal));
        Assert.Equal($"void __Template0({row.Container} Container, dynamic Item)", opened);
    });

    /// <summary>A data binding's names are the properties of what it is bound to, through its dots, where that is known.</summary>
    [Fact]
    public void A_bindings_names_are_its_items_properties() => Assert.All((IEnumerable<(string Text, string[]? Names)>)
    [
        ("<asp:Panel ItemType=\"Shop.Order\" runat=\"server\"><Each><%# Bind(\"|\") %></Each></asp:Panel>", ["Buyer", "Days"]),
        ("<asp:Panel ItemType=\"Shop.Order\" runat=\"server\"><Each><asp:Label Text='<%# Eval(\"Buyer.Na|\") %>' runat=\"server\" /></Each></asp:Panel>", ["Name"]),
        ("<asp:Panel SelectMethod=\"Late\" runat=\"server\"><Each><%# Eval(\"D|\") %></Each></asp:Panel>", ["Buyer", "Days"]),
        ("<asp:Panel runat=\"server\"><Each><%# Eval(\"|\") %></Each></asp:Panel>", null),
        ("<asp:Panel ItemType=\"Shop.Order\" runat=\"server\"></asp:Panel><%# Eval(\"|\") %>", null),
        ("<asp:Panel ItemType=\"Shop.Order\" runat=\"server\"><Each><%# Eval(\"Days\") + \"|\" %></Each></asp:Panel>", null),
    ], each =>
    {
        (PageFile page, int caret, PageControls controls) = Read(OrdersPage + each.Text);
        Assert.Equal(each.Names, PageBinding.At(page, caret, controls)?.Items.Select(i => i.Label));
    });
}
