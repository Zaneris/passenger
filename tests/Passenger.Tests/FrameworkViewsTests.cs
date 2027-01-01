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
            public abstract class Controller : ControllerBase { public string View() { return ""; } public string View(string viewName) { return ""; } public string RedirectToAction(string actionName) { return ""; }
                public bool TryUpdateModel<TModel>(TModel model, string[] includeProperties) where TModel : class { return true; }
                public bool TryUpdateModel<TModel>(TModel model, string prefix, string[] includeProperties, string[] excludeProperties) where TModel : class { return true; }
                public void UpdateModel<TModel>(TModel model, string[] includeProperties) where TModel : class { } }
            public class NonActionAttribute : System.Attribute { }
            public sealed class BindAttribute : System.Attribute { public string Include { get; set; } public string Exclude { get; set; } public string Prefix { get; set; } }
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

    private const string Models = """
        namespace Microsoft.AspNetCore.Mvc { public class BindAttribute : System.Attribute { public BindAttribute(params string[] include) { } public string Prefix { get; set; } } }

        public abstract class Item { public abstract string Title { get; set; } }

        [System.Web.Mvc.Bind(Exclude = "Price")]
        public class Order : Item { public override string Title { get; set; } public int Price { get; set; } }

        public class Other { public string Title { get; set; } }

        public record Note(string Text, int Stars);

        public static class Fields { public const string Edited = "Price, Title"; public const string Sized = "Depth"; }

        public class Crate { public string Depth { get; set; } }

        public class Barrel { public string Depth { get; set; } }

        """;

    private const string Binding = """
        using System.Collections.Generic;
        using System.Web.Mvc;

        public class OrdersController : Controller
        {
            public string Create([Bind(Include = "Id,title , Price")] Order order) { return ""; }

            public string Edit([Bind(Include = Fields.Edited, Prefix = "Title")] Order order) { return ""; }

            public string All([Bind(Include = "Price," + "Title")] List<Order> orders) { return ""; }

            public string Else([Bind(Include = "Title")] Other other) { return ""; }

            public string Core([Microsoft.AspNetCore.Mvc.Bind("Text,text", "Stars")] Note note) { return ""; }

            public string Pack([Bind(Include = Fields.Sized)] Crate crate, [Bind(Include = Fields.Sized)] Barrel barrel) { return ""; }
        }

        """;

    /// <summary>A model's property renamed takes along the names that let a form fill it in (#3846), which build as well when they
    /// are left behind; and a name there that fills in nothing is marked.</summary>
    [AvaloniaFact]
    public void A_models_property_is_renamed_in_what_a_form_may_fill_in_too()
    {
        string missing = AssistWords.BoundNameMissing(model: Words.Verbatim("Order"), name: Words.Verbatim("Id")).English;
        string cased = AssistWords.BoundNameCased(name: Words.Verbatim("text"), property: Words.Verbatim("Text")).English;
        using BoundSite site = Bound(Models, Binding);
        Flow.Step("a name the model has no property of is marked, one of another letter case only where ASP.NET tells it apart", () => site.Marked(site.Controller, missing, cased));
        Flow.Step("the property renamed takes its names along: whatever their letter case, in a constant, for a collection, and none of another model's", () =>
        {
            site.Renames("override string Ti", "Title", "Name");
            site.Holds(Models.Replace("override string Title", "override string Name", StringComparison.Ordinal).Replace("abstract string Title", "abstract string Name", StringComparison.Ordinal).Replace("Price, Title", "Price, Name", StringComparison.Ordinal),
                Binding.Replace("Id,title , Price", "Id,Name , Price", StringComparison.Ordinal).Replace("+ \"Title\"", "+ \"Name\"", StringComparison.Ordinal));
            site.Marked(site.Controller, missing, cased);
        });
        Flow.Step("one Undo puts all of it back", () => site.Undone(Models, Binding));
        Flow.Step("a record's property is renamed so from its parameter, a name of another letter case left as ASP.NET Core leaves it", () =>
        {
            site.Renames("Note(string Te", "Text", "Body");
            site.Holds(Models.Replace("string Text", "string Body", StringComparison.Ordinal), Binding.Replace("\"Text,text\"", "\"Body,text\"", StringComparison.Ordinal));
            site.Marked(site.Controller, missing, AssistWords.BoundNameMissing(model: Words.Verbatim("Note"), name: Words.Verbatim("text")).English);
        });
        Flow.Step("a constant that two models are bound by stays for the other, and is said (#4293)", () =>
        {
            string models = site.Now(site.Model), code = site.Now(site.Controller);
            site.Renames("Crate { public string De", "Depth", "Width");
            site.Holds(models.Replace("Crate { public string Depth", "Crate { public string Width", StringComparison.Ordinal), code);
            site.Left("Depth", "Sized = ", "Barrel");
        });
    }

    private const string Spoken = """
        using System.ComponentModel.DataAnnotations;

        namespace Microsoft.AspNetCore.Mvc { public class ModelMetadataTypeAttribute : System.Attribute { public ModelMetadataTypeAttribute(System.Type type) { } } }

        [MetadataType(typeof(GoodMetadata))]
        public class Good { public string Title { get; set; } public int Price { get; set; } }

        public class GoodMetadata
        {
            [Required] public object Title { get; set; }

            [Required] public object Gone;

            internal object Kept { get; set; }
        }

        [Microsoft.AspNetCore.Mvc.ModelMetadataType(typeof(PartMetadata))]
        public class Part { public string Label { get; set; } }

        public class PartMetadata { [Required] public object Label; }

        public interface ISeatMetadata { [Required] string Row { get; set; } }

        [MetadataType(typeof(ISeatMetadata))]
        public class Seat : ISeatMetadata { public string Row { get; set; } }

        public abstract class DeskMetadata { [Required] public abstract string Wood { get; set; } }

        [MetadataType(typeof(DeskMetadata))]
        public class Desk : DeskMetadata { public override string Wood { get; set; } }

        public class SizeMetadata { [Required] public object Height; }

        [MetadataType(typeof(SizeMetadata))]
        public class Box { public string Height { get; set; } }

        [MetadataType(typeof(SizeMetadata))]
        public class Bin { public string Height { get; set; } }

        public class Person { [Required] public string Mail { get; set; } public static Person Of(string mail) => new Person { Mail = mail }; }

        [Microsoft.AspNetCore.Mvc.ModelMetadataType(typeof(Person))]
        public class PersonView { public string Mail { get; set; } }

        """;

    private const string Updating = """
        using System.Web.Mvc;

        public class GoodsController : Controller
        {
            private static readonly string[] Edited = { "Title" };

            public string Save(Good good) { TryUpdateModel(good, new[] { "title", "Price" }); return ""; }

            public string Edit(Good good) { TryUpdateModel(good, "Title", Edited, new string[] { "Pric" }); return ""; }

            public string Both(Good good) { UpdateModel(good, new[] { "Title, Price" }); return ""; }
        }

        """;

    /// <summary>The class that holds a model's attributes has its members renamed with the model's properties, from either of the two, and the
    /// names TryUpdateModel and UpdateModel are given follow (#3884); one of either that the model has no property of is marked.</summary>
    [AvaloniaFact]
    public void A_models_property_is_renamed_in_the_class_of_its_attributes_and_in_an_updates_names_too()
    {
        const string Uses = "public class Uses\n{\n    public string Of(Seat seat, Desk desk) => seat.Row + desk.Wood;\n}\n";
        string uses = TestFolders.Write(folder, "Models/Uses.cs", Uses);
        using BoundSite site = Bound(Spoken, Updating);
        Flow.Step("a name of neither is passed over: an update takes each string whole, and a member for no property is marked at the model", () =>
        {
            site.Marked(site.Controller, [.. ((string[])["Pric", "Title, Price"]).Select(name => AssistWords.BoundNameMissing(model: Words.Verbatim("Good"), name: Words.Verbatim(name)).English)]);
            site.Opened(site.Model);
            site.Marked(site.Model, AssistWords.BoundTwinMissing(metadata: Words.Verbatim("GoodMetadata"), model: Words.Verbatim("Good"), name: Words.Verbatim("Gone")).English);
        });
        Flow.Step("renamed from the model, the member that holds its attributes and its names follow, a prefix of the same word left", () =>
        {
            site.Renames("Good { public string Ti", "Title", "Name");
            site.Holds(Spoken.Replace("string Title", "string Name", StringComparison.Ordinal).Replace("object Title", "object Name", StringComparison.Ordinal),
                Updating.Replace("{ \"Title\" }", "{ \"Name\" }", StringComparison.Ordinal).Replace("\"title\"", "\"Name\"", StringComparison.Ordinal));
        });
        Flow.Step("one Undo puts all of it back", () => site.Undone(Spoken, Updating));
        Flow.Step("renamed from the member that holds the attributes, a field here, the model's property is what is renamed", () =>
        {
            site.Renames("PartMetadata { [Required] public object La", "Label", "Caption");
            site.Holds(Spoken.Replace("string Label", "string Caption", StringComparison.Ordinal).Replace("object Label", "object Caption", StringComparison.Ordinal), Updating);
        });
        // What C#'s own rename takes along, the member holding the attributes takes once: implemented, then overridden (#4292).
        foreach ((string at, string old, string name) in ((string, string, string)[])[("class Seat : ISeatMetadata { public string Ro", "Row", "Line"), ("class Desk : DeskMetadata { public override string Wo", "Wood", "Timber")])
        {
            Flow.Step($"{old}, which the model has from the type that holds its attributes, is renamed once in each place, the file open or not", () =>
            {
                string models = site.Now(site.Model), code = File.ReadAllText(uses);
                site.Renames(at, old, name);
                site.Holds(models.Replace($"string {old}", $"string {name}", StringComparison.Ordinal), Updating);
                Ui.WaitFor(() => File.ReadAllText(uses) == code.Replace($".{old}", $".{name}", StringComparison.Ordinal), () => $"the use in a file not open renamed once: {File.ReadAllText(uses)}");
            });
        }
        foreach ((string what, string at, string old, string name, string place, string other) in ((string, string, string, string, string, string)[])[
            ("the member that holds the attributes of two models", "Box { public string He", "Height", "Tall", "object Height", "Bin"),
            ("a property of a class used for itself, whose attributes a view's model takes", "PersonView { public string Ma", "Mail", "Address", "Person { [Required] public string Mail", "Person")])
        {
            Flow.Step($"{what} stays as it is for the other, and is said (#4293)", () =>
            {
                string models = site.Now(site.Model);
                site.Renames(at, old, name);
                site.Holds(models.Replace(at[..^2] + old, at[..^2] + name, StringComparison.Ordinal), Updating);
                site.Left(old, place, other);
            });
        }
    }

    /// <summary>A site open at its controller, with a file of models.</summary>
    private BoundSite Bound(string models, string controller)
    {
        WriteSite("<p></p>\n");
        TestFolders.Write(folder, "Models/Models.cs", models);
        TestFolders.Write(folder, "Controllers/BoundController.cs", controller);
        MainWindow window = Ui.OpenFolder(PathNames.Canonical(folder), autosaves: false);
        BoundSite site = new(window, PathNames.Canonical(Path.Combine(folder, "Models", "Models.cs")), PathNames.Canonical(Path.Combine(folder, "Controllers", "BoundController.cs")));
        site.Opened(site.Controller);
        Ui.WaitFor(() => window.CSharpService?.IsReady == true, "the site's code to be read", TimeSpan.FromMinutes(3));
        return site;
    }

    private sealed class BoundSite(MainWindow window, string model, string controller) : IDisposable
    {
        public string Model => model;

        public string Controller => controller;

        public void Dispose() => window.Close();

        public void Opened(string file) => window.OpenFile(file);

        public void Renames(string after, string old, string name)
        {
            Opened(model);
            Ui.PlaceAfter(window.EditorArea.CodeEditor, after);
            Ui.Run(window, AppActions.Rename);
            Ui.WaitFor(() => window.Assist.Renaming == old, () => $"the rename box: {window.Status}", TimeSpan.FromMinutes(1));
            window.KeyTextInput(name);
            Ui.Press(window, "ENTER");
        }

        public void Holds(string models, string code) =>
            Ui.WaitFor(() => Now(model) == models && Now(controller) == code, () => $"the model and what names it:\n{Now(model)}\n{Now(controller)}\n{window.Status}", TimeSpan.FromMinutes(1));

        /// <summary>The status bar says that a name stays on the line of the models that holds <paramref name="at"/>, another's too.</summary>
        public void Left(string name, string at, string other)
        {
            int line = Now(model).Split('\n').ToList().FindIndex(l => l.Contains(at, StringComparison.Ordinal)) + 1;
            string left = AssistWords.BoundNameShared(name: Words.Verbatim(name), places: Words.Verbatim($"{Path.GetFileName(model)}:{line}"), models: Words.Verbatim(other)).Shown;
            Ui.WaitFor(() => window.Status?.Contains(left, StringComparison.Ordinal) == true, () => $"what stays said, as \"{left}\": {window.Status}");
        }

        /// <summary>A change over several files is taken back only once the person says so, and here at once.</summary>
        public void Undone(string models, string code)
        {
            int asked = 0;
            window.Confirm = (_, _, _) => Task.FromResult(++asked > 0);
            window.EditorArea.CodeEditor.Focus();
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Holds(models, code);
            Assert.True(asked == 1, $"The rename took {asked} steps of Undo to be taken back whole");
            Ui.ResetPrompts(window);
        }

        /// <summary>Passenger's own marks, which alone are worded; .NET's analyzers have theirs in the file too.</summary>
        public void Marked(string file, params string[] said)
        {
            string[] Own() => [.. window.EditorArea.Find(file)!.Markers.Where(m => m.Worded is not null).Select(m => m.Message).Order()];
            Ui.WaitFor(() => Own().SequenceEqual(said.Order()), () => $"what names no property marked: {string.Join("; ", Own())}", TimeSpan.FromMinutes(1));
        }

        public string Now(string path) => window.EditorArea.Find(path)?.Text.Snapshot.ToString() ?? File.ReadAllText(path);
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
