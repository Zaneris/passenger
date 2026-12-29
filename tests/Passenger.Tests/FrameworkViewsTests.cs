using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>A view of ASP.NET MVC 5 in the window: told from ASP.NET Core's by its configuration, its C# checked and completed as part of the
/// class its configuration and its model make it, and renamed with the folder's.</summary>
public sealed class FrameworkViewsTests : FileColoursFolder
{
    /// <summary>What a view here uses of ASP.NET's own, by the names it has there.</summary>
    private const string Mvc = """
        namespace System.Web.WebPages
        {
            public class HelperResult { public HelperResult(System.Action<System.IO.TextWriter> action) { } }
            public abstract class WebPageBase { public string Layout { get; set; } public void DefineSection(string name, System.Action section) { } }
        }
        namespace System.Web.Mvc
        {
            public abstract class ControllerBase { }
            public abstract class Controller : ControllerBase { public string View() { return ""; } public string View(string viewName) { return ""; } public string RedirectToAction(string actionName) { return ""; } }
            public class NonActionAttribute : System.Attribute { }
            public class ActionNameAttribute : System.Attribute { public ActionNameAttribute(string name) { } }
            public abstract class ActionMethodSelectorAttribute : System.Attribute { }
            public class HttpPostAttribute : ActionMethodSelectorAttribute { }
            public class HtmlHelper<TModel>
            {
                public string Raw(string value) { return value; }
                public string ActionLink(string linkText, string actionName) { return ""; }
                public string ActionLink(string linkText, string actionName, string controllerName) { return ""; }
                public string Partial(string partialViewName) { return ""; }
                public System.IDisposable BeginForm(string actionName, string controllerName) { return null; }
            }
            public abstract class WebViewPage<TModel> : System.Web.WebPages.WebPageBase { public TModel Model { get; set; } public HtmlHelper<TModel> Html { get; set; } }
        }
        """;

    private const string Order = "namespace Shop\n{\n    public class Order\n    {\n        public string Buyer { get; set; }\n        public int Days { get; set; }\n        public string[] Lines { get; set; }\n    }\n}\n";

    private const string View = """
        @model Order
        @using System.Linq
        @helper Late(int days) { <b>@days</b> }
        @functions { int Twice(int a) { return a * 2; } }
        @{
            Layout = "~/Views/Shared/_Layout.cshtml";
            var late = Model.Days > 3;
        }
        <h1 class="@Model.Buyer">@Model.Buyer.ToUpper()</h1>
        @if (late)
        {
            <p>@Model.Gone and @Twice(Model.Days)</p>
        }
        else
        {
            foreach (var line in Model.Lines.Where(l => l != "<p>"))
            {
                <li>@Html.Raw(line)</li>
                @: @line, <br />
            }
        }
        @Late(Model.Days)
        @section Scripts { <script>var buyer = "@Model.Buyer";</script> }
        me@shop.example

        """;

    private const string Config = "<configuration>\n  <system.web.webPages.razor>\n    <pages pageBaseType=\"System.Web.Mvc.WebViewPage\"><namespaces><add namespace=\"Shop\" /></namespaces></pages>\n  </system.web.webPages.razor>\n</configuration>\n";

    private const string Controllers = """
        namespace Shop.Controllers
        {
            public class HomeController : System.Web.Mvc.Controller
            {
                public string Index() { return View(); }

                public string Pay() { return View(); }

                public string Pay(int id) { return RedirectToAction("Pay"); }

                public string Bill() { return View("Pay"); }

                [System.Web.Mvc.NonAction]
                public string Sum() { return ""; }
            }

            public class OrdersController : System.Web.Mvc.Controller
            {
                public string List() { return View(); }
            }
        }

        """;

    /// <summary>The actions, controllers and views a view names in strings: completed, gone to and back, renamed with their code, and marked where
    /// there is surely none of the name.</summary>
    [AvaloniaFact]
    public void A_view_leads_to_the_actions_and_views_it_names()
    {
        WriteSite("""
            @{ Layout = "~/Views/Shared/_Layout.cshtml"; }
            @Html.ActionLink("Pay", "Pay")
            @Html.ActionLink("All", "List", "Orders")
            @Html.ActionLink("None", "Lost", "Orders")
            @Html.ActionLink("None", "List", "Nowhere")
            @Html.ActionLink("None", "Sum")
            @Html.Partial("_Row")

            """);
        TestFolders.Write(folder, "Controllers/HomeController.cs", Controllers);
        TestFolders.Write(folder, "Views/Shared/_Layout.cshtml", "<html></html>\n");
        TestFolders.Write(folder, "Views/Shared/_Row.cshtml", "<b></b>\n");
        TestFolders.Write(folder, "Views/Home/Pay.cshtml", "<b></b>\n");
        TestFolders.Write(folder, "Views/Home/Pay.Mobile.cshtml", "<i></i>\n");
        MainWindow window = Ui.OpenFolder(PathNames.Canonical(folder), autosaves: false);
        try
        {
            string view = At("Views", "Home", "Index.cshtml"), controllers = At("Controllers", "HomeController.cs");
            window.OpenFile(view);
            OpenDocument shown = window.EditorArea.Active!;
            Flow.Step("an action or a controller there is none of is marked, and nothing else", () =>
                Ui.WaitFor(() => shown.Markers.OrderBy(m => m.Range.Start).Select(m => shown.Text.Snapshot.GetText(m.Range.Start, m.Range.Length)).SequenceEqual(["Lost", "Nowhere", "Sum"]),
                    () => $"the names of nothing: {string.Join("; ", shown.Markers.Select(m => m.Message))}", TimeSpan.FromMinutes(3)));
            Flow.Step("a name leads to its action, its controller, its partial view and its layout", () => Assert.All((IEnumerable<(string At, string To)>)
            [
                ("\"Pay\", \"P", controllers), ("\"List\", \"Or", controllers), ("Partial(\"_R", At("Views", "Shared", "_Row.cshtml")), ("Layout = \"~/Vi", At("Views", "Shared", "_Layout.cshtml")),
            ], each =>
            {
                window.OpenFile(view);
                Ui.PlaceAfter(window.EditorArea.CodeEditor, each.At);
                Ui.Run(window, AppActions.GoToDeclaration);
                Ui.WaitFor(() => window.EditorArea.Active?.Path == each.To, () => $"{each.To}: {window.Status}", TimeSpan.FromMinutes(1));
            }));
            Flow.Step("the names there are complete in the string", () =>
            {
                window.OpenFile(view);
                Typing.Replace(window, "\"Lost\"", "\"\"");
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "@Html.ActionLink(\"None\", \"");
                Ui.Run(window, AppActions.Complete);
                Ui.WaitFor(() => window.Assist.CompletionLabels.SequenceEqual(["List"]), () => $"the controller's actions: {string.Join(", ", window.Assist.CompletionLabels.Take(20))}", TimeSpan.FromMinutes(1));
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => shown.Text.Snapshot.ToString().Contains("\"None\", \"List\", \"Orders\"", StringComparison.Ordinal) && shown.Markers.Count == 2, () => $"the action's name: {shown.Text.Snapshot}", TimeSpan.FromMinutes(1));
            });
            Flow.Step("a view and its action lead to one another", () =>
            {
                Ui.Run(window, AppActions.GoToRelated);
                Ui.WaitFor(() => window.EditorArea.Active?.Path == controllers && window.EditorArea.CodeEditor.Document.Snapshot.GetLineText(window.EditorArea.CodeEditor.CaretPosition.Line).Contains("Index()", StringComparison.Ordinal), () => $"the view's action: {window.Status}");
                Ui.Run(window, AppActions.GoToRelated);
                Ui.WaitFor(() => window.EditorArea.Active?.Path == view, () => $"the action's view: {window.Status}");
            });
            Flow.Step("an action renamed takes along its other method, what names it and the views it shows", () =>
            {
                window.OpenFile(controllers);
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "string Pa");
                Ui.Run(window, AppActions.Rename);
                Ui.WaitFor(() => window.Assist.Renaming == "Pay", () => $"the rename box: {window.Status}", TimeSpan.FromMinutes(1));
                window.KeyTextInput("Settle");
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => shown.Text.Snapshot.ToString().Contains("ActionLink(\"Pay\", \"Settle\")", StringComparison.Ordinal), () => $"the link renamed: {shown.Text.Snapshot}\n{window.Status}", TimeSpan.FromMinutes(1));
                string code = window.EditorArea.Find(controllers)!.Text.Snapshot.ToString();
                Assert.True(!code.Contains("Pay", StringComparison.Ordinal) && code.Contains("RedirectToAction(\"Settle\")", StringComparison.Ordinal) && code.Contains("View(\"Settle\")", StringComparison.Ordinal), code);
                Ui.WaitFor(() => File.Exists(At("Views", "Home", "Settle.cshtml")) && File.Exists(At("Views", "Home", "Settle.Mobile.cshtml")), () => $"the action's views: {window.Status}", TimeSpan.FromMinutes(1));
            });
        }
        finally
        {
            window.Close();
        }

        string At(params string[] parts) => PathNames.Canonical(Path.Combine([folder, .. parts]));
    }

    /// <summary>A controller as MVC's own scaffolding writes one: the POST is a method of another name that answers by the action's.</summary>
    private const string Scaffolded = """
        using System.Web.Mvc;

        public class ItemsController : Controller
        {
            public string Index() { return View(); }

            public string Delete(int? id) { return View(); }

            [HttpPost, ActionName("Delete")]
            public string DeleteConfirmed(int id) { return RedirectToAction("Delete"); }

            [NonAction]
            public string Delete(string kept) { return kept; }

            private string Delete(int first, int second) { return Delete("x"); }
        }

        """;

    /// <summary>An action is renamed with all that answers by its name, from wherever it is named, and nothing else with it.</summary>
    [AvaloniaFact]
    public void An_action_is_renamed_whole_from_its_method_its_attribute_or_a_link()
    {
        WriteSite("<p></p>\n");
        TestFolders.Write(folder, "Controllers/ItemsController.cs", Scaffolded);
        TestFolders.Write(folder, "Views/Items/Delete.cshtml", "@using (Html.BeginForm(\"Delete\", \"Items\"))\n{\n    <input type=\"submit\" />\n}\n@Html.ActionLink(\"All\", \"Index\")\n");
        MainWindow window = Ui.OpenFolder(PathNames.Canonical(folder), autosaves: false);
        string controller = PathNames.Canonical(Path.Combine(folder, "Controllers", "ItemsController.cs"));
        try
        {
            window.OpenFile(controller);
            Ui.WaitFor(() => window.CSharpService?.IsReady == true, "the site's code to be read", TimeSpan.FromMinutes(3));
            Flow.Step("from its method: the POST keeps its name, what its attribute says follows, and the view with its form", () =>
            {
                Renames(controller, "string Del", "Delete", "Remove");
                Holds("Remove", "DeleteConfirmed");
            });
            Flow.Step("from the form that names it", () =>
            {
                Renames(ViewOf("Remove"), "BeginForm(\"Rem", "Remove", "Drop");
                Holds("Drop", "DeleteConfirmed");
            });
            Flow.Step("from the string its attribute holds", () =>
            {
                Renames(controller, "ActionName(\"Dr", "Drop", "Take");
                Holds("Take", "DeleteConfirmed");
            });
            Flow.Step("the POST's own method is no action by its own name, and its rename changes nothing else", () =>
            {
                Renames(controller, "string DeleteCon", "DeleteConfirmed", "Confirm");
                Holds("Take", "Confirm");
            });
            Flow.Step("a name another action has already is refused before anything is written", () =>
            {
                Renames(controller, "string Ta", "Take", "Index");
                string why = AssistWords.ActionTaken(controller: Words.Verbatim("Items"), name: Words.Verbatim("Index")).Shown;
                Ui.WaitFor(() => window.Status?.Contains(why, StringComparison.Ordinal) == true, () => $"why the name is refused: {window.Status}", TimeSpan.FromMinutes(1));
                Holds("Take", "Confirm");
            });
        }
        finally
        {
            window.Close();
        }

        string ViewOf(string action) => PathNames.Canonical(Path.Combine(folder, "Views", "Items")) + Path.DirectorySeparatorChar + action + RazorFiles.Page;

        void Renames(string file, string after, string old, string name)
        {
            window.OpenFile(file);
            Ui.PlaceAfter(window.EditorArea.CodeEditor, after);
            Ui.Run(window, AppActions.Rename);
            Ui.WaitFor(() => window.Assist.Renaming == old, () => $"the rename box: {window.Status}", TimeSpan.FromMinutes(1));
            window.KeyTextInput(name);
            Ui.Press(window, "ENTER");
        }

        void Holds(string action, string post)
        {
            string code = Scaffolded.Replace("Delete(int? id)", action + "(int? id)", StringComparison.Ordinal).Replace("\"Delete\"", $"\"{action}\"", StringComparison.Ordinal).Replace("DeleteConfirmed", post, StringComparison.Ordinal);
            Ui.WaitFor(() => Now(controller) == code && File.Exists(ViewOf(action)) && Now(ViewOf(action)).StartsWith($"@using (Html.BeginForm(\"{action}\", \"Items\"))", StringComparison.Ordinal),
                () => $"{action} and {post}: {Now(controller)}\n{window.Status}", TimeSpan.FromMinutes(1));
            Assert.Single(Directory.GetFiles(Path.GetDirectoryName(ViewOf(action))!));
        }

        string Now(string path) => window.EditorArea.Find(path)?.Text.Snapshot.ToString() ?? File.ReadAllText(path);
    }

    private void WriteSite(string view)
    {
        TestFolders.Write(folder, "Shop.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(folder, "Mvc.cs", Mvc);
        TestFolders.Write(folder, "Order.cs", Order);
        TestFolders.Write(folder, "Views/Web.config", Config);
        TestFolders.Write(folder, "Views/Home/Index.cshtml", view);
    }

    [AvaloniaFact]
    public void A_views_code_is_its_configurations_and_its_models()
    {
        WriteSite(View);
        MainWindow window = Ui.OpenFolder(PathNames.Canonical(folder), autosaves: false);
        try
        {
            string view = PathNames.Canonical(Path.Combine(folder, "Views", "Home", "Index.cshtml")), order = PathNames.Canonical(Path.Combine(folder, "Order.cs"));
            window.OpenFile(view);
            OpenDocument shown = window.EditorArea.Active!;
            Flow.Step("it is no view of ASP.NET Core's, and the one member its model lacks is marked", () =>
            {
                Assert.Equal(Language.RazorView, shown.Language);
                Ui.WaitFor(() => Marked().SequenceEqual(["Gone"]), () => $"the view's one mistake: {string.Join("; ", shown.Markers.Select(m => m.Message))}", TimeSpan.FromMinutes(3));
            });
            Flow.Step("all Razor's own parser takes for C# is code to the editor too", () =>
            {
                string text = shown.Text.Snapshot.ToString();
                Roslyn.Extension.XamlCode read = Ui.Await(window.CSharpService!.Session!.RazorViewAsync(new Roslyn.Extension.RazorViewAsked(text, "System.Web.Mvc.WebViewPage", true, ["System", "Shop"], null)), "the view's code")!;
                (int Start, int End)[] pieces = [.. read.Blocks.Where(b => b.Code.Length > 0).Select(b => (b.WrittenOf[0], b.WrittenOf[^1]))];
                Assert.NotEmpty(pieces);
                IReadOnlyList<ViewPiece> code = ViewCode.Read(text);
                Assert.All(pieces, piece => Assert.True(Enumerable.Range(piece.Start, piece.End - piece.Start).All(at => char.IsWhiteSpace(text[at]) || code.Any(c => c.Kind != ViewPieceKind.Comment && c.Start <= at && at < c.End)),
                    $"C# taken for markup: {text[piece.Start..piece.End]}"));
            });
            Flow.Step("its model's members are completed after a dot", () =>
            {
                Typing.Replace(window, "@Model.Gone and", "and");
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "    <p>");
                Typed("@Model.");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Buyer") && window.Assist.CompletionLabels.Contains("Days"), () => $"the model's members: {string.Join(", ", window.Assist.CompletionLabels.Take(20))}", TimeSpan.FromMinutes(1));
                Typed("Bu");
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => shown.Text.Snapshot.ToString().Contains("<p>@Model.Buyerand", StringComparison.Ordinal) && shown.Markers.Count == 1, () => $"the member written: {shown.Text.Snapshot}", TimeSpan.FromMinutes(1));
                Typed(" ");
                Ui.WaitFor(() => shown.Markers.Count == 0, () => $"nothing marked: {string.Join("; ", shown.Markers.Select(m => m.Message))}", TimeSpan.FromMinutes(1));
            });
            Flow.Step("C#'s own fix is offered, the namespace it uses imported as a view imports one", () =>
            {
                Typing.Replace(window, "@Late(Model.Days)", "@Late(new System.Text.StringBuilder().Length)");
                Typing.Replace(window, "new System.Text.StringBuilder", "new StringBuilder");
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "@Late(new String");
                Ui.Run(window, AppActions.QuickFix);
                Ui.WaitFor(() => window.Assist.Offered.Contains("using System.Text;"), () => $"the namespace's fix: {string.Join("; ", window.Assist.Offered)}", TimeSpan.FromMinutes(1));
                for (int i = window.Assist.Offered.ToList().IndexOf("using System.Text;"); i > 0; i--)
                {
                    Ui.Press(window, "DOWN");
                }
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => Now(view).StartsWith("@model Order\n@using System.Linq\n@using System.Text\n@helper", StringComparison.Ordinal) && shown.Markers.Count == 0, () => $"the view's own import: {Now(view)}\n{window.Status}", TimeSpan.FromMinutes(1));
                Typing.Replace(window, "new StringBuilder().Length", "Model.Days");
            });
            Flow.Step("a helper of the view's own is renamed where it is made and called", () =>
            {
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "@helper La");
                Ui.Run(window, AppActions.Rename);
                Ui.WaitFor(() => window.Assist.Renaming == "Late", () => $"the rename box: {window.Status}", TimeSpan.FromMinutes(1));
                window.KeyTextInput("Slow");
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => Now(view).Contains("@helper Slow(int days)", StringComparison.Ordinal) && Now(view).Contains("@Slow(Model.Days)", StringComparison.Ordinal), () => $"the helper's name: {Now(view)}\n{window.Status}", TimeSpan.FromMinutes(1));
            });
            Flow.Step("a member renamed in the view is renamed in its class, and Go to Declaration goes there", () =>
            {
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "class=\"@Model.Bu");
                Ui.Run(window, AppActions.Rename);
                Ui.WaitFor(() => window.Assist.Renaming == "Buyer", () => $"the rename box: {window.Status}", TimeSpan.FromMinutes(1));
                window.KeyTextInput("Client");
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => !Now(view).Contains("Buyer", StringComparison.Ordinal) && Now(order).Contains("string Client", StringComparison.Ordinal), () => $"the member's name everywhere: {Now(view)}\n{Now(order)}\n{window.Status}", TimeSpan.FromMinutes(1));
                window.OpenFile(view);
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "class=\"@Model.Cl");
                Ui.Run(window, AppActions.GoToDeclaration);
                Ui.WaitFor(() => window.EditorArea.Active?.Path == order, () => $"the model's class: {window.Status}", TimeSpan.FromMinutes(1));
            });

            string[] Marked() => [.. shown.Markers.OrderBy(m => m.Range.Start).Select(m => shown.Text.Snapshot.GetText(m.Range.Start, m.Range.Length))];

            string Now(string path) => window.EditorArea.Find(path)?.Text.Snapshot.ToString() ?? File.ReadAllText(path);

            void Typed(string keys)
            {
                foreach (char key in keys)
                {
                    window.KeyTextInput(key.ToString());
                }
            }
        }
        finally
        {
            window.Close();
        }
    }
}
