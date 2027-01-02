using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Xaml.Pages;

namespace Passenger.Tests;

/// <summary>A Web Forms page and its code-behind in the window: its controls are fields of the class as the page is saved, its events'
/// methods are offered, made and gone to, and one that is none is marked with what makes it.</summary>
public sealed class WebFormsCodeBehindTests : FileColoursFolder
{
    private const string Page = "<%@ Page Language=\"C#\" CodeBehind=\"Orders.aspx.cs\" Inherits=\"Shop.Orders\" %>\n<form id=\"main\" runat=\"server\">\n  \n</form>\n";

    private const string Code = "using System;\n\nnamespace Shop\n{\n    public partial class Orders : System.Web.UI.Page\n    {\n        protected void Page_Load(object sender, EventArgs e)\n        {\n        }\n    }\n}\n";

    private const string Designer = "namespace Shop\n{\n\n\n    public partial class Orders\n    {\n\n        /// <summary>\n        /// main control.\n        /// </summary>\n        /// <remarks>\n        /// Auto-generated field.\n"
        + "        /// To modify move field declaration from designer file to code-behind file.\n        /// </remarks>\n        protected global::System.Web.UI.HtmlControls.HtmlForm main;\n    }\n}\n";

    [AvaloniaFact]
    public void A_page_and_its_code_behind_follow_each_other()
    {
        _ = WebFormsFrameworkTests.ReferenceAssemblies();
        TestFolders.Write(folder, "Web.config", "<configuration><system.web><compilation targetFramework=\"4.8\" /></system.web></configuration>\n");
        TestFolders.Write(folder, "Orders.aspx", Page);
        TestFolders.Write(folder, "Orders.aspx.cs", Code);
        TestFolders.Write(folder, "Orders.aspx.designer.cs", Designer);
        string designer = Path.Combine(folder, "Orders.aspx.designer.cs"), code = PathNames.Canonical(Path.Combine(folder, "Orders.aspx.cs"));
        MainWindow window = Ui.OpenFolder(PathNames.Canonical(folder), languageServer: false, autosaves: false);
        try
        {
            window.OpenFile(PathNames.Canonical(Path.Combine(folder, "Orders.aspx")));
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            OpenDocument page = window.EditorArea.Active!;
            Flow.Step("a control given an ID is a field of the class once the page is saved, and the fields before it are as they were", () =>
            {
                Ui.PlaceAfter(editor, "runat=\"server\">\n  ");
                Typing.Replace(window, "runat=\"server\">\n  ", "runat=\"server\">\n  <asp:Button ID=\"Pay\" runat=\"server\" />");
                Ui.Run(window, AppActions.Save);
                Ui.WaitFor(() => File.ReadAllText(designer).Contains("protected global::System.Web.UI.WebControls.Button Pay;", StringComparison.Ordinal), () => $"the field: {File.ReadAllText(designer)}", TimeSpan.FromMinutes(1));
                Assert.StartsWith(Designer[..Designer.IndexOf("    }", StringComparison.Ordinal)], File.ReadAllText(designer), StringComparison.Ordinal);
            });
            Flow.Step("an event offers a new method first, made in the code as it is chosen, the person staying in the page", () =>
            {
                Ui.PlaceAfter(editor, "ID=\"Pay\"");
                foreach (char key in " OnCli")
                {
                    window.KeyTextInput(key.ToString());
                }
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("OnClick"), () => $"the event: {string.Join(", ", window.Assist.CompletionLabels)}");
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => window.Assist.CompletionLabels.SequenceEqual(["Pay_Click", "Page_Load"]), () => $"the event's methods: {string.Join(", ", window.Assist.CompletionLabels)}");
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => CodeNow().Contains("        protected void Pay_Click(object sender, EventArgs e)\n        {\n\n        }\n", StringComparison.Ordinal), () => $"the method: {CodeNow()}");
                Assert.Equal((page, true), (window.EditorArea.Active, page.Text.Snapshot.ToString().Contains("<asp:Button ID=\"Pay\" OnClick=\"Pay_Click\" runat=\"server\" />", StringComparison.Ordinal)));
            });
            Flow.Step("Go to Declaration goes from an event's method to the code, and Go to Related File back", () =>
            {
                Ui.PlaceAfter(editor, "OnClick=\"Pay_");
                Ui.Run(window, AppActions.GoToDeclaration);
                Ui.WaitFor(() => window.EditorArea.Active?.Path == code, "the page's code");
                Ui.WaitFor(() => LineAtCaret().Contains("Pay_Click", StringComparison.Ordinal), () => $"the method's line: {LineAtCaret()}");
                Ui.Run(window, AppActions.GoToRelated);
                Ui.WaitFor(() => window.EditorArea.Active == page, "the page again");
            });
            Flow.Step("a method the code lacks is marked, and its fix makes it and goes there", () =>
            {
                Typing.Replace(window, "OnClick=\"Pay_Click\"", "OnClick=\"PayAll\"");
                Ui.WaitFor(() => page.Markers.Select(m => page.Text.Snapshot.GetText(m.Range.Start, m.Range.Length)).SequenceEqual(["PayAll"]), () => $"the page's one mistake: {string.Join(", ", page.Markers.Select(m => m.Message))}\n{page.Text.Snapshot}");
                Ui.PlaceAfter(editor, "OnClick=\"PayA");
                Ui.Run(window, AppActions.QuickFix);
                Ui.WaitFor(() => window.Assist.Offered.FirstOrDefault() == PageWords.CreateHandlerFix(name: "PayAll", file: "Orders.aspx.cs").Shown, () => $"the fix: {string.Join(", ", window.Assist.Offered)}");
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => window.EditorArea.Active?.Path == code && CodeNow().Contains("protected void PayAll(object sender, EventArgs e)", StringComparison.Ordinal), () => $"the method made and gone to: {CodeNow()}");
                window.OpenFile(page.Path);
                Ui.WaitFor(() => page.Markers.Count == 0, () => $"nothing marked: {string.Join(", ", page.Markers.Select(m => m.Message))}");
            });

            string CodeNow() => window.EditorArea.Find(code)?.Text.Snapshot.ToString() ?? File.ReadAllText(code);

            string LineAtCaret()
            {
                TextSnapshot text = window.EditorArea.CodeEditor.Document.Snapshot;
                return text.GetLineText(text.GetLineFromOffset(window.EditorArea.CodeEditor.Selections.Primary.Caret));
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Rename and Find Usages see a page's names and its code's as one: a method renamed in the code goes with the event it is given
    /// to, and a control renamed in the page with its field, its designer's and the code's.</summary>
    [AvaloniaFact]
    public void Renames_and_usages_reach_from_the_code_into_its_page_and_back()
    {
        TestFolders.Write(folder, "Shop.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n    <Reference Include=\"System.Web\" />\n  </ItemGroup>\n</Project>\n");
        TestFolders.Write(folder, "Web.config", "<configuration><system.web><compilation targetFramework=\"4.8\" /></system.web></configuration>\n");
        TestFolders.Write(folder, "Shelf.cs", """
            using System.Web.UI;

            namespace Stock
            {
                public class Row : Control, INamingContainer
                {
                    public int Index { get; set; }
                    public int Price { get; set; }
                }

                [ParseChildren(true)]
                public class Shelf : Control
                {
                    [TemplateContainer(typeof(Row)), PersistenceMode(PersistenceMode.InnerProperty)]
                    public ITemplate Each { get; set; }

                    [PersistenceMode(PersistenceMode.InnerProperty)]
                    public ITemplate Plain { get; set; }
                }
            }

            """);
        TestFolders.Write(folder, "Shelves.aspx", """
            <%@ Page Language="C#" %>
            <%@ Register TagPrefix="s" Namespace="Stock" Assembly="Shop" %>
            <s:Shelf ID="Own" runat="server">
              <Each><b><%# Container.Index %></b> <%# Container.Gone %></Each>
              <Plain><%# Container.Any %></Plain>
            </s:Shelf>
            <asp:Repeater ID="Given" runat="server">
              <ItemTemplate><%# Container.ItemIndex %> <%# Container.Lost %></ItemTemplate>
            </asp:Repeater>

            """);
        TestFolders.Write(folder, "Terms.aspx", "<%@ Page Language=\"C#\" %>\n<%@ Import Namespace=\"Shop\" %>\n<p><%= typeof(Orders).Name %></p>\n");
        TestFolders.Write(folder, "Orders.aspx", Page.Replace("  \n", "  <asp:Button ID=\"Pay\" OnClick=\"Pay_Click\" runat=\"server\" />\n", StringComparison.Ordinal));
        TestFolders.Write(folder, "Orders.aspx.cs", Code.Replace("        {\n        }\n", "        {\n            Pay.Text = \"Pay\";\n        }\n\n        protected void Pay_Click(object sender, EventArgs e)\n        {\n        }\n", StringComparison.Ordinal));
        TestFolders.Write(folder, "Orders.aspx.designer.cs", Designer.Replace("HtmlForm main;\n", "HtmlForm main;\n\n        /// <summary>\n        /// Pay control.\n        /// </summary>\n        /// <remarks>\n        /// Auto-generated field.\n"
            + "        /// To modify move field declaration from designer file to code-behind file.\n        /// </remarks>\n        protected global::System.Web.UI.WebControls.Button Pay;\n", StringComparison.Ordinal));
        MainWindow window = Ui.OpenFolder(PathNames.Canonical(folder), autosaves: false);
        try
        {
            string page = PathNames.Canonical(Path.Combine(folder, "Orders.aspx")), code = page + ".cs", designer = page + ".designer.cs";
            window.OpenFile(code);
            Ui.WaitFor(() => window.CSharpService?.IsReady == true, "the site's code to be read", TimeSpan.FromMinutes(3));
            Flow.Step("a method's usages have the event it is given to, and its rename takes the page with it", () =>
            {
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "void Pay_");
                Ui.FindUsagesAtCaret(window);
                Ui.WaitFor(() => window.Find.Rows.Any(r => r.Usage is not null && r.Label.Contains("OnClick=", StringComparison.Ordinal)), () => $"the page's event among the usages: {string.Join("; ", window.Find.Rows.Select(r => r.Label))}", TimeSpan.FromMinutes(1));
                window.OpenFile(code);
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "void Pay_");
                CodeEditsTests.AsksBeforeDeleting(window, "Orders.aspx");
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "void Pay_");
                Rename("Pay_Click", "Send_Click");
                Ui.WaitFor(() => Now(page).Contains("OnClick=\"Send_Click\"", StringComparison.Ordinal) && Now(code).Contains("void Send_Click(", StringComparison.Ordinal), () => $"the page with its code: {Now(page)}\n{Now(code)}", TimeSpan.FromMinutes(1));
            });
            Flow.Step("a control renamed in the page is renamed in its designer's field and the code", () =>
            {
                window.OpenFile(page);
                Ui.Settle();
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "ID=\"Pa");
                Rename("Pay", "Send");
                Ui.WaitFor(() => Now(page).Contains("ID=\"Send\"", StringComparison.Ordinal) && Now(code).Contains("            Send.Text = \"Pay\";", StringComparison.Ordinal)
                    && Now(designer).Contains("WebControls.Button Send;", StringComparison.Ordinal), () => $"the control's name everywhere: {Now(page)}\n{Now(code)}\n{Now(designer)}\n{window.Status}", TimeSpan.FromMinutes(1));
            });
            Flow.Step("the page saved, its designer's comment names it too", () =>
            {
                Ui.Run(window, AppActions.SaveAll);
                Ui.WaitFor(() => Now(designer).Contains("/// Send control.", StringComparison.Ordinal), () => $"the designer's words: {Now(designer)}", TimeSpan.FromMinutes(1));
            });

            Flow.Step("the page's own C# is checked and completed as part of the page's class", () =>
            {
                OpenDocument shown = window.EditorArea.Active!;
                Typing.Replace(window, "</form>", "<%= Send.Text + Sen.Text %>\n</form>");
                Ui.WaitFor(() => shown.Markers.Select(m => shown.Text.Snapshot.GetText(m.Range.Start, m.Range.Length)).SequenceEqual(["Sen"]), () => $"the page's one mistake: {string.Join("; ", shown.Markers.Select(m => m.Message))}", TimeSpan.FromMinutes(1));
                Typing.Replace(window, "+ Sen.Text %>", "+ %>");
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "Send.Text + ");
                Typed("Se");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Send_Click") && window.Assist.CompletionLabels.Contains("Send"), () => $"the class's members: {string.Join(", ", window.Assist.CompletionLabels.Take(20))}", TimeSpan.FromMinutes(1));
                Ui.Press(window, "ESCAPE");
                Typed("nd.");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Text"), () => $"the control's members: {string.Join(", ", window.Assist.CompletionLabels.Take(20))}", TimeSpan.FromMinutes(1));
                Typed("Text");
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => shown.Markers.Count == 0, () => $"nothing marked: {string.Join("; ", shown.Markers.Select(m => m.Message))}", TimeSpan.FromMinutes(1));
            });
            Flow.Step("a template's Container has the members of what its control says it is made in, and no other", () =>
            {
                string shelves = PathNames.Canonical(Path.Combine(folder, "Shelves.aspx"));
                window.OpenFile(shelves);
                OpenDocument shown = window.EditorArea.Active!;
                // The template that names no container, and the one in another, say nothing of what can't be known.
                Ui.WaitFor(() => shown.Markers.Select(m => shown.Text.Snapshot.GetText(m.Range.Start, m.Range.Length)).SequenceEqual(["Gone", "Lost"]), () => $"the two mistakes: {string.Join("; ", shown.Markers.Select(m => m.Message))}", TimeSpan.FromMinutes(1));
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "Container.Index");
                Typed(" + Container.");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Index") && window.Assist.CompletionLabels.Contains("Price"), () => $"the container's members: {string.Join(", ", window.Assist.CompletionLabels.Take(20))}", TimeSpan.FromMinutes(1));
                Ui.Press(window, "ESCAPE");
                Typed("Index");
                Ui.Press(window, "ESCAPE");
                window.OpenFile(page);
            });
            Flow.Step("a rename reaches the C# in the page", () =>
            {
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "<%= Sen");
                Rename("Send", "Pay");
                Ui.WaitFor(() => Now(page).Contains("ID=\"Pay\"", StringComparison.Ordinal) && Now(page).Contains("<%= Pay.Text + Pay.Text%>", StringComparison.Ordinal) && Now(code).Contains("            Pay.Text", StringComparison.Ordinal),
                    () => $"the control's name everywhere again: {Now(page)}\n{Now(code)}\n{window.Status}", TimeSpan.FromMinutes(1));
            });
            Flow.Step("the class moved to another namespace, the pages that name it follow, and one Undo takes all of it back", () =>
            {
                string terms = PathNames.Canonical(Path.Combine(folder, "Terms.aspx"));
                window.Confirm = (_, _, _) => Task.FromResult(true);
                window.OpenFile(code);
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "partial class Ord");
                (string Page, string Code, string Designer, string Terms) before = (Now(page), Now(code), Now(designer), Now(terms));
                Ui.Run(window, AppActions.Move);
                Ui.Press(window, "DOWN");
                Ui.Press(window, "ENTER");
                MoveTypeDialog dialog = RefactoringDialogsTests.Shown<MoveTypeDialog>(window, "Move to Namespace");
                dialog.TargetBox.Focus();
                dialog.TargetBox.SelectAll();
                dialog.KeyTextInput("Sales.Web");
                RefactoringDialogsTests.Next(dialog);
                Ui.WaitFor(() => Now(code).Contains("namespace Sales.Web", StringComparison.Ordinal) && Now(designer).Contains("namespace Sales.Web", StringComparison.Ordinal), () => $"the class moved: {Now(code)}\n{Now(designer)}\n{window.Status}");
                Assert.Equal(before.Page.Replace("\"Shop.Orders\"", "\"Sales.Web.Orders\"", StringComparison.Ordinal), Now(page));
                Assert.Equal(before.Terms.Replace("\"Shop\"", "\"Sales.Web\"", StringComparison.Ordinal), Now(terms));
                window.EditorArea.CodeEditor.Focus();
                Ui.Run(window, EditorActions.Undo);
                Ui.WaitFor(() => (Now(page), Now(code), Now(designer), Now(terms)) == before, () => $"everything as it was: {Now(page)}\n{Now(code)}\n{Now(designer)}\n{Now(terms)}\n{window.Status}");
            });

            string Now(string path) => window.EditorArea.Find(path)?.Text.Snapshot.ToString() ?? File.ReadAllText(path);

            void Typed(string keys)
            {
                foreach (char key in keys)
                {
                    window.KeyTextInput(key.ToString());
                }
            }

            void Rename(string old, string name)
            {
                Ui.Run(window, AppActions.Rename);
                Ui.WaitFor(() => window.Assist.Renaming == old, () => $"the rename box on {old}: {window.Status}", TimeSpan.FromMinutes(1));
                window.KeyTextInput(name);
                Ui.Press(window, "ENTER");
            }
        }
        finally
        {
            window.Close();
        }
    }
}
