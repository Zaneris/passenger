using Microsoft.CodeAnalysis.CSharp;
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
        namespace System.Collections { public interface ICollection { } }
        namespace System.Web.UI
        {
            public interface ITemplate { }
            public interface IAttributeAccessor { }
            public class Control : System.Object { public string ID { get; set; } public bool Visible { get; set; } public event System.EventHandler Load; [Browsable(false)] public string UniqueID { get; } }
            public class UserControl : Control, IAttributeAccessor { }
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
            [ControlBuilder(typeof(object))] public class Holder : System.Web.UI.Control { }
        }
        """;

    private const string Site = """
        namespace Shop { public class Card : System.Web.UI.UserControl { public int Days { get; set; } } }
        namespace Shop.Controls { public class Star : System.Web.UI.Control { public int Points { get; set; } } public class Half : Vendor.Missing { } }
        """;

    private const string Config = """
        <configuration><system.web>
          <compilation defaultLanguage="vb" />
          <pages><controls><add tagPrefix="shop" namespace="Shop.Controls" assembly="Shop" /><add tagPrefix="out" namespace="Vendor" assembly="Vendor" /></controls></pages>
        </system.web></configuration>
        """;

    private static readonly string Root = Path.Combine(Path.GetTempPath(), $"passenger-pages-{Guid.NewGuid():N}");

    private static readonly TypeSystem Types = new([], [SourceTypes.Read("web.cs", SystemWeb, "System.Web", CSharpParseOptions.Default), SourceTypes.Read("site.cs", Site, "Shop", CSharpParseOptions.Default)], "Shop");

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
}
