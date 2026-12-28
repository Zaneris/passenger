using Passenger.Text;

namespace Passenger.UnitTests.Text;

/// <summary>A Web Forms page with its code blanked out: what is left is its markup, each character where it stood.</summary>
public sealed class PageCodeTests
{
    [Fact]
    public void A_pages_code_is_blanked_and_its_markup_stays_in_its_place() => Assert.All((IEnumerable<(string Page, string Markup)>)
    [
        ("<%@ Page Title=\"A > B\" %><p>x</p>", "                         <p>x</p>"),
        ("<%-- <b> %> --%><i>", "                <i>"),
        ("<p><% if (a < b) { %><b></b><% } %></p>", "<p>                  <b></b>       </p>"),
        ("<a href='<%= Url(\"x\") %>'>", "<a href='xxxxxxxxxxxxxxx'>"),
        ("<%: N %>|<%# E %>|<%#: E %>|<%$ A:B %>", "xxxxxxxx|xxxxxxxx|xxxxxxxxx|xxxxxxxxxx"),
        // Its lines stay its lines, and one not ended yet goes to the page's end.
        ("<% a();\r\n b(); %>\n<p><%= c", "       \r\n        \n<p>xxxxx"),
        ("<script runat=\"server\">int a = 1 < 2;</script><br>", "<script runat=\"server\">              </script><br>"),
        ("<SCRIPT Language='C#' RunAt = server>\nX();\n</SCRIPT>", "<SCRIPT Language='C#' RunAt = server>\n    \n</SCRIPT>"),
        // The browser's own, a name that only begins so, and one that holds nothing.
        ("<script>a();</script>", "<script>a();</script>"),
        ("<scripts runat=\"server\">a</scripts>", "<scripts runat=\"server\">a</scripts>"),
        ("<script runat=\"server\" src=\"a.cs\" /><p>", "<script runat=\"server\" src=\"a.cs\" /><p>"),
        ("a < b", "a < b"), ("<", "<"), ("", ""),
    ], each =>
    {
        string blanked = PageCode.Blanked(new TextDocument(each.Page).Snapshot);
        Assert.Equal(each.Markup, blanked);
        Assert.Equal(each.Page.Length, blanked.Length);
    });
}
