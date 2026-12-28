using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>A Web Forms page in the editor: its markup, its directives and the C# in it each in their colours, its tags ended by
/// its markup alone, and HTML's completion, problems and folds from HTML's server, which is told the page with its code
/// blanked out, so none of it is said to be wrong.</summary>
public sealed class WebFormsPagesTests : FileColoursFolder
{
    private const string Page = """
        <%@ Page Title="Orders" Language="C#" AutoEventWireup="true" CodeBehind="Orders.aspx.cs" Inherits="Shop.Orders" %>
        <%-- What is still open. --%>
        <!DOCTYPE html>
        <html>
        <head runat="server">
          <title><%= Title %></title>
          <style>
            .late { width: <%= Wide %>; colr: red; }
          </style>
          <script>
            var count = <%= Orders.Count %>;
            function late(days) {
              return days > <%: Limit %>;
            }
          </script>
          <script runat="server">
            private int Limit => 14;
          </script>
        </head>
        <body>
          <form runat="server">
            <% foreach (Order order in Orders.Where(o => o.Days < 90)) { // the open ones %>
              <asp:Label Text='<%# Eval("Name") %>' CssClass="late" runat="server" />
              <asp:GridView runat="server"><Columns><asp:BoundField DataField="Days" /></Columns></asp:GridView>
            <% } %>
          </form>
        </body>
        </html>

        """;

    [AvaloniaFact]
    public void A_page_is_worked_on_as_the_HTML_and_the_C_sharp_it_is()
    {
        MainWindow window = Window();
        CodeEditor editor = Open(window, "Orders.aspx", Page);
        Flow.Step("its markup, directive and code are each in their colours", () =>
        {
            Assert.All((IEnumerable<(string Text, TokenKind Kind)>)
            [
                ("Page", TokenKind.Keyword), ("AutoEventWireup", TokenKind.AttributeName), ("\"Orders\"", TokenKind.AttributeValue), ("What is still open.", TokenKind.Comment),
                ("<html", TokenKind.Tag), ("var", TokenKind.Keyword), ("private", TokenKind.Keyword), ("foreach", TokenKind.Keyword), ("// the open ones", TokenKind.Comment),
                ("90", TokenKind.Number), ("\"Name\"", TokenKind.String), ("CssClass", TokenKind.AttributeName), ("</form>", TokenKind.Tag),
                // A brace the loop opens is closed two lines on: what stands between is the page's all the same.
                ("<asp:Label", TokenKind.Tag), ("<Columns>", TokenKind.Tag), ("DataField", TokenKind.AttributeName),
            ], each => Assert.True(KindOf(editor, each.Text) == each.Kind, $"{each.Text} is {KindOf(editor, each.Text)}, not {each.Kind}"));
        });
        Flow.Step("a handler is its directive and the C# after it", () =>
        {
            CodeEditor handler = Open(window, "Export.ashx", "<%@ WebHandler Language=\"C#\" Class=\"Export\" %>\nusing System.Web;\n\npublic class Export : IHttpHandler\n{\n}\n");
            Assert.Equal((TokenKind.Keyword, TokenKind.AttributeName, TokenKind.Keyword), (KindOf(handler, "WebHandler"), KindOf(handler, "Class"), KindOf(handler, "public")));
        });
        Flow.Step("a page whose directive says Visual Basic holds it, but for a script that says C#", () =>
        {
            CodeEditor basic = Open(window, "Basic.aspx", "<%@ Page Language=\"VB\" %>\n<p><%= Total %><% If Open Then ' still open %><b title=\"<%# Eval(1) %>\">x</b><% End If %></p>\n"
                + "<script runat=\"server\">\n  Dim Total As Integer\n</script>\n<script language=\"C#\" runat=\"server\">\n  readonly int limit;\n</script>\n<script>var a;</script>\n<i>end</i>\n");
            Assert.All((IEnumerable<(string Text, TokenKind Kind)>)
            [
                ("If", TokenKind.Keyword), ("' still open ", TokenKind.Comment), ("<b", TokenKind.Tag), ("End If", TokenKind.Keyword), ("</p>", TokenKind.Tag),
                ("Dim", TokenKind.Keyword), ("readonly", TokenKind.Keyword), ("var", TokenKind.Keyword), ("<i>", TokenKind.Tag),
            ], each => Assert.True(KindOf(basic, each.Text) == each.Kind, $"{each.Text} is {KindOf(basic, each.Text)}, not {each.Kind}"));
            CodeEditor service = Open(window, "Basic.asmx", "<%@ WebService Language=\"VB\" Class=\"Shop\" %>\n' The shop.\nPublic Class Shop\nEnd Class\n");
            Assert.Equal((TokenKind.Comment, TokenKind.Keyword), (KindOf(service, "' The shop."), KindOf(service, "End Class")));
            window.OpenFile(Path.Combine(folder, "Orders.aspx"));
            Ui.Settle();
        });
        Flow.Step("a tag typed is ended, what its code compares opening none, and Reformat Code greys saying why", () =>
        {
            Ui.PlaceAfter(editor, "// the open ones %>");
            window.KeyTextInput("<asp:Panel runat=\"server\"");
            window.KeyTextInput(">");
            Ui.Settle();
            Assert.Contains("<asp:Panel runat=\"server\"></asp:Panel>", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
            for (int undone = 0; undone < 5 && editor.Document.Snapshot.ToString() != Page; undone++)
            {
                Ui.Run(window, EditorActions.Undo);
            }
            Assert.Equal(Page, editor.Document.Snapshot.ToString());
            Assert.Equal(Refusals.PageNotLaidOut.Shown, window.Actions.WhyNot(AppActions.Reformat, window.Actions.Context())?.Shown);
        });
        Flow.Step("HTML's server completes it, marks the page's one mistake at its place and none of its code, and folds it", () =>
        {
            WebLanguagesTests.SkipWithoutNode();
            // A file with no folder open starts no server.
            window.Close();
            window = Ui.OpenFolder(folder, languageServer: false, autosaves: false);
            window.OpenFile(Path.Combine(folder, "Orders.aspx"));
            Ui.Settle();
            editor = window.EditorArea.CodeEditor;
            OpenDocument page = window.EditorArea.Active!;
            Ui.WaitFor(() => page.Markers.Any(), () => $"the unknown property to be marked: {window.LanguageShown}; {window.Status}", TimeSpan.FromMinutes(1));
            Marker mistake = Assert.Single(page.Markers);
            Assert.Equal("colr", editor.Document.Snapshot.GetText(mistake.Range.Start, mistake.Range.Length));
            int form = Line("<form"), script = Line("<script>");
            Ui.WaitFor(() => Folded(form, Line("</form>")) && Folded(script, Line("</script>")), () => $"the page to fold: {string.Join(", ", editor.FoldRegions.Select(r => (r.Start, r.End, r.Placeholder)))}");
            Ui.PlaceAfter(editor, "// the open ones %>");
            foreach (char key in "<fiel")
            {
                window.KeyTextInput(key.ToString());
            }
            Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("fieldset"), () => $"HTML's elements as one is typed: {string.Join(", ", window.Assist.CompletionLabels)}");
        });
        window.Close();

        int Line(string text) => editor.Document.Snapshot.GetLineFromOffset(editor.Document.Snapshot.ToString().IndexOf(text, StringComparison.Ordinal));

        bool Folded(int first, int last) => editor.FoldRegions.Any(r => editor.Document.Snapshot.GetLineFromOffset(r.Start) == first && editor.Document.Snapshot.GetLineFromOffset(r.End) == last);
    }
}
