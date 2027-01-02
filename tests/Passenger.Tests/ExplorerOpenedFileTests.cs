using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Settings;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>The Explorer and the file shown: Select Opened File chooses it again, by its key or its header's button,
/// however the rows were chosen since, in the Files view where the solution does not hold it; Always Select Opened File,
/// in its options, has it follow the file shown or keep its row; Open Files with Single Click opens a file on a plain
/// click, the keys kept on its row; Settings | Explorer holds the same options.</summary>
[AboutMacOS]
public sealed class ExplorerOpenedFileTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("explorer-opened-"));

    public ExplorerOpenedFileTests()
    {
        TestFolders.Write(folder, "Shop.App/Shop.App.csproj", TestProjects.Console());
        TestFolders.Write(folder, "Shop.App/Program.cs", "System.Console.WriteLine(\"Shop\");\n");
        TestFolders.Write(folder, "Shop.App/Models/Order.cs", "namespace Shop.App.Models;\n\npublic class Order\n{\n}\n");
        TestFolders.Write(folder, "Shop.Core/Shop.Core.csproj", TestProjects.Library());
        TestFolders.Write(folder, "Shop.Core/Catalog/Product.cs", "namespace Shop.Core.Catalog;\n\npublic class Product\n{\n}\n");
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Shop.App/Shop.App.csproj\" />\n  <Project Path=\"Shop.Core/Shop.Core.csproj\" />\n</Solution>\n");
        TestFolders.Write(folder, "README.md", "# Shop\n");
        TestFolders.Write(folder, "Shop.App/appsettings.json", "{\n}\n");
        TestFolders.Write(folder, "Shop.App/appsettings.Development.json", "{\n}\n");
    }

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>Select Opened File chooses the file shown by its key or button, Always Select Opened File keeps or
    /// follows the row, a single click opens a file where asked, each keeping the keys where they were, and a
    /// double-click on a project opens its project file, as one flow, each step the check one test made in an instance of
    /// its own.</summary>
    [AvaloniaFact]
    public void The_Explorer_chooses_the_file_shown_or_keeps_its_row_as_its_options_say()
    {
        Flow.StepApart<ExplorerOpenedFileTests>("Select opened file chooses the file shown again by its key with the keys and by its button leaving them", t => t.Select_opened_file_chooses_the_file_shown_again_by_its_key_with_the_keys_and_by_its_button_leaving_them());
        Flow.StepApart<ExplorerOpenedFileTests>("with always select opened file off the explorer keeps its row and turned on it chooses the file shown", t => t.With_always_select_opened_file_off_the_explorer_keeps_its_row_and_turned_on_it_chooses_the_file_shown());
        Flow.StepApart<ExplorerOpenedFileTests>("a file the solution view leaves out opens no project again that was closed, and one it comes to show is chosen then", t => t.A_file_the_solution_view_leaves_out_opens_no_project_again_that_was_closed_and_one_it_comes_to_show_is_chosen_then());
        Flow.StepApart<ExplorerOpenedFileTests>("with open files with single click a plain click opens a file keeping the keys and no other click does", t => t.With_open_files_with_single_click_a_plain_click_opens_a_file_keeping_the_keys_and_no_other_click_does());
        Flow.StepApart<ExplorerOpenedFileTests>("a file with an error waves its name and every row holding it until the error is gone", t => t.A_file_with_an_error_waves_its_name_and_every_row_holding_it_until_the_error_is_gone());
        Flow.StepApart<ExplorerOpenedFileTests>("a double click on a project's row opens its project file and with the setting off expands it", t => t.A_double_click_on_a_projects_row_opens_its_project_file_and_with_the_setting_off_expands_it());
        Flow.StepApart<ExplorerOpenedFileTests>("two projects of one name a project references are two rows told apart and kept as it is evaluated again", t => t.Two_projects_of_one_name_a_project_references_are_two_rows_told_apart_and_kept_as_it_is_evaluated_again());
    }

    /// <summary>An error in an open file waves the name of its row and of its folder's, its project's and the solution's,
    /// leaving the rows that hold no error plain, and the error taken away takes every wave with it; one in a file a project
    /// links from outside its folder waves that project's row.</summary>
    private void A_file_with_an_error_waves_its_name_and_every_row_holding_it_until_the_error_is_gone()
    {
        string order = At("Shop.App/Models/Order.cs");
        string linked = At("Shared/Linked.cs");
        TestFolders.Write(folder, "Shared/Linked.cs", "namespace Shop.Core;\n\npublic class Linked\n{\n}\n");
        TestFolders.Write(folder, "Shop.Core/Shop.Core.csproj",
            TestProjects.Library().Replace("</Project>", "  <ItemGroup>\n    <Compile Include=\"../Shared/Linked.cs\" Link=\"Linked.cs\" />\n  </ItemGroup>\n</Project>", StringComparison.Ordinal));
        MainWindow window = Ui.OpenFolder(folder);
        Ui.WaitFor(() => window.ExplorerView.Tree.IsSolutionView && window.ExplorerView.Tree.Rows.Any(r => r.Kind == NodeKind.Project), "the Solution view's projects");
        window.OpenFile(order);
        Ui.WaitFor(() => window.CSharpService is { IsReady: true }, "the language server");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        Ui.PlaceAfter(editor, "public class Order\n{");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("int total = \"none\";");
        OpenDocument document = window.EditorArea.Active!;
        Ui.WaitFor(() => document.Markers.Any(m => m.Kind == MarkerKind.Error), "the error typed marked");
        Ui.Settle();
        string[] waved = [.. Waved(window)];
        Assert.True(waved.SequenceEqual(["Shop", "Shop.App", "Models", "Order.cs"]),
            $"An error in Order.cs waved [{string.Join(", ", waved)}], where its name and its folder's, project's and solution's tell where it is");
        Row(window, order);
        Assert.True(NameOf(window, order).HasErrors, "Order.cs's row holds the error but its name draws no wave");

        Ui.Press(window, Ui.Shortcut(Passenger.Editor.EditorActions.Undo));
        Ui.WaitFor(() => !document.Markers.Any(m => m.Kind == MarkerKind.Error), "the error undone unmarked");
        Ui.Settle();
        Assert.True(!Waved(window).Any(), $"With its error undone the Explorer still waves [{string.Join(", ", Waved(window))}]");

        window.OpenFile(linked);
        Ui.PlaceAfter(editor, "public class Linked\n{");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("int total = \"none\";");
        OpenDocument shared = window.EditorArea.Active!;
        Ui.WaitFor(() => shared.Markers.Any(m => m.Kind == MarkerKind.Error), "the error typed in the linked file marked");
        Ui.Settle();
        string[] linking = [.. Waved(window)];
        Assert.True(linking.Contains("Shop.Core") && !linking.Contains("Shop.App"),
            $"An error in Linked.cs, which Shop.Core links from outside its folder, waved [{string.Join(", ", linking)}], where Shop.Core holds it");
    }

    /// <summary>The names the Explorer's rows wave, in their order.</summary>
    private static IEnumerable<string> Waved(MainWindow window) => window.ExplorerView.Tree.Rows.Where(r => r.HasErrors).Select(r => r.Name);

    /// <summary>The name drawn on a file's row.</summary>
    private static ErrorName NameOf(MainWindow window, string path) =>
        window.ExplorerView.GetVisualDescendants().OfType<ErrorName>().First(n => n.Text == Path.GetFileName(path));

    private void Select_opened_file_chooses_the_file_shown_again_by_its_key_with_the_keys_and_by_its_button_leaving_them()
    {
        string order = At("Shop.App/Models/Order.cs");
        MainWindow window = Open();
        window.OpenFile(order);
        Ui.Settle();
        Assert.True(Chosen(window) == order, $"Opening Order.cs left the Explorer on {Chosen(window)}");

        Ui.ClickRow(window, Row(window, At("Shop.App/Program.cs")));
        Ui.Click(HeaderButton(window, AppActions.CollapseAll));
        Assert.DoesNotContain(window.ExplorerView.Tree.Rows, r => r.Path == order);
        Assert.True(window.Perform(AppActions.FocusEditor));
        Ui.Settle();
        Ui.Run(window, AppActions.SelectOpenedFile);
        Assert.True(Chosen(window) == order && window.ExplorerView.Rows().IsKeyboardFocusWithin,
            $"Select Opened File's key left {Chosen(window)} chosen, the keys with {window.FocusManager?.GetFocusedElement()?.GetType().Name}, where Order.cs's row takes them");

        Ui.ClickRow(window, Row(window, At("Shop.Core/Catalog/Product.cs")));
        Assert.True(window.Perform(AppActions.FocusEditor));
        Ui.Settle();
        Button button = HeaderButton(window, AppActions.SelectOpenedFile);
        Assert.StartsWith("Select Opened File", Ui.WordsOf(button, ToolTip.TipProperty), StringComparison.Ordinal);
        Ui.Click(button);
        Assert.True(Chosen(window) == order && window.EditorArea.CodeEditor.IsKeyboardFocusWithin,
            $"Select Opened File's button left {Chosen(window)} chosen and the keys with {window.FocusManager?.GetFocusedElement()?.GetType().Name}, where Order.cs is chosen and the editor keeps them");

        string readme = At("README.md");
        window.OpenFile(readme);
        Ui.Settle();
        Assert.True(window.ExplorerView.Tree.IsSolutionView, "Opening a file the solution does not hold switched the Explorer's view by itself");
        Ui.Run(window, AppActions.SelectOpenedFile);
        Assert.True(!window.ExplorerView.Tree.IsSolutionView && Chosen(window) == readme,
            $"Select Opened File on README.md, which only the folder holds, left the {(window.ExplorerView.Tree.IsSolutionView ? "Solution" : "Files")} view on {Chosen(window)}");
        window.Close();
    }

    private void With_always_select_opened_file_off_the_explorer_keeps_its_row_and_turned_on_it_chooses_the_file_shown()
    {
        string program = At("Shop.App/Program.cs");
        string order = At("Shop.App/Models/Order.cs");
        string product = At("Shop.Core/Catalog/Product.cs");
        MainWindow window = Open();
        try
        {
            window.OpenFile(program);
            window.OpenFile(order);
            Ui.Settle();
            Assert.True(Chosen(window) == order, $"Opening Order.cs left the Explorer on {Chosen(window)}");

            ChooseOption(window, "Always Select Opened File");
            Assert.False(window.Settings.AlwaysSelectOpenedFile, "Always Select Opened File in the Explorer's options left it on");
            Ui.Run(window, AppActions.NextTab);
            window.OpenFile(product);
            Ui.Settle();
            Assert.True(window.EditorArea.Active?.Path == product && Chosen(window) == order,
                $"With Always Select Opened File off, showing Program.cs and opening Product.cs moved the Explorer to {Chosen(window)}");

            ChooseOption(window, "Always Select Opened File");
            Assert.True(window.Settings.AlwaysSelectOpenedFile && Chosen(window) == product,
                $"Always Select Opened File turned on again left the Explorer on {Chosen(window)}, where the file shown is Product.cs");
        }
        finally
        {
            window.ApplySettings(window.Settings with { AlwaysSelectOpenedFile = true });
            window.Close();
        }
    }

    /// <summary>A file of a project's obj, which its rows leave out, opens none of them, and Shop.App closed after it stays
    /// closed as Shop.Core is evaluated again; a file its project comes to hold by that is chosen as its row comes (#4127).</summary>
    private void A_file_the_solution_view_leaves_out_opens_no_project_again_that_was_closed_and_one_it_comes_to_show_is_chosen_then()
    {
        string made = PathNames.Canonical(TestFolders.Write(folder, "Shop.App/obj/made.txt", "made\n"));
        string app = At("Shop.App/Shop.App.csproj");
        MainWindow window = Open();
        ExplorerTree tree = window.ExplorerView.Tree;
        ExplorerNode App() => tree.Rows.First(r => r.Kind == NodeKind.Project && r.Path == app);
        Ui.Settle();
        window.OpenFile(made);
        Ui.Settle();
        tree.Collapse(App());
        Links("One.cs");
        Assert.False(App().IsExpanded, "Shop.App, closed after a file of its obj was opened, opened again as Shop.Core was evaluated");

        string two = PathNames.Canonical(TestFolders.Write(folder, "Shared/Two.cs", "class Two { }\n"));
        window.OpenFile(two);
        Ui.Settle();
        Assert.NotEqual(two, Chosen(window));
        Links("Two.cs");
        Ui.WaitFor(() => Chosen(window) == two, () => $"Two.cs chosen once Shop.Core shows it, where the Explorer is on {Chosen(window)}");
        window.Close();

        void Links(string name)
        {
            string linked = PathNames.Canonical(TestFolders.Write(folder, $"Shared/{name}", $"class {Path.GetFileNameWithoutExtension(name)} {{ }}\n"));
            TestFolders.Write(folder, "Shop.Core/Shop.Core.csproj", TestProjects.Library().Replace("</Project>",
                $"  <ItemGroup>\n    <Compile Include=\"../Shared/{name}\" Link=\"{name}\" />\n  </ItemGroup>\n</Project>", StringComparison.Ordinal));
            Ui.WaitFor(() => window.ProjectOf(At("Shop.Core/Catalog/Product.cs"))?.HeldItems.Any(i => PathNames.Same(i.Path, linked)) == true, $"Shop.Core evaluated with {name}, which it links");
            Ui.Settle();
        }
    }

    private void With_open_files_with_single_click_a_plain_click_opens_a_file_keeping_the_keys_and_no_other_click_does()
    {
        string program = At("Shop.App/Program.cs");
        string order = At("Shop.App/Models/Order.cs");
        string product = At("Shop.Core/Catalog/Product.cs");
        string settings = At("Shop.App/appsettings.json");
        MainWindow window = Open();
        try
        {
            window.OpenFile(program);
            Ui.Settle();
            Ui.ClickRow(window, Row(window, order));
            Shown(window, program, "A click on Order.cs with Open Files with Single Click off");

            ChooseOption(window, "Open Files with Single Click");
            Assert.True(window.Settings.OpenFilesWithSingleClick, "Open Files with Single Click in the Explorer's options left it off");
            Ui.Click(Ui.Row(window.ExplorerView, Row(window, order)));
            Assert.True(window.EditorArea.Active?.Path == order && Chosen(window) == order && window.ExplorerView.Rows().IsKeyboardFocusWithin,
                $"A click on Order.cs showed {window.EditorArea.Active?.Name} with {Chosen(window)} chosen and the keys with {window.FocusManager?.GetFocusedElement()?.GetType().Name}, "
                + "where it opens Order.cs and the Explorer keeps the keys on its row");
            Ui.Press(window, "UP");
            Shown(window, order, "Up to the row above Order.cs");

            RawInputModifiers command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
            Ui.Click(Ui.Row(window.ExplorerView, Row(window, product)), modifiers: RawInputModifiers.Shift);
            Shown(window, order, "A Shift-click on Product.cs, choosing a range of rows,");
            Ui.Click(Ui.Row(window.ExplorerView, Row(window, product)), modifiers: command);
            Shown(window, order, "A Cmd (Ctrl) click on Product.cs, choosing it beside the rest,");
            ExplorerNode models = Row(window, At("Shop.App/Models"));
            Ui.Click(Ui.Row(window.ExplorerView, models));
            Assert.True(models.IsExpanded, "A click on the Models folder's row closed it");
            Shown(window, order, "A click on the Models folder");
            ExplorerNode nesting = Row(window, settings);
            Ui.Click(Ui.Row(window.ExplorerView, nesting).GetVisualDescendants().OfType<RowGlyphs>().Single(), new Point(9, ListRow.Height / 2));
            Assert.True(nesting.IsExpanded, "A click on appsettings.json's chevron left the file nested under it hidden");
            Shown(window, order, "A click on appsettings.json's chevron");
            Point from = Ui.Centre(Ui.Row(window.ExplorerView, Row(window, product)), window);
            Ui.Drag(window, from, from + new Vector(40, 0), MouseButton.Left, RawInputModifiers.None);
            Assert.True(File.Exists(product), "A drag of Product.cs along its own row moved it");
            Shown(window, order, "A drag of Product.cs");

            Ui.DoubleClick(Ui.Row(window.ExplorerView, Row(window, product)));
            Assert.True(window.EditorArea.Active?.Path == product && window.EditorArea.CodeEditor.IsKeyboardFocusWithin,
                $"A double-click on Product.cs showed {window.EditorArea.Active?.Name}, the keys with {window.FocusManager?.GetFocusedElement()?.GetType().Name}, where the editor takes them");
        }
        finally
        {
            window.ApplySettings(window.Settings with { OpenFilesWithSingleClick = false });
            window.Close();
        }

        static void Shown(MainWindow window, string path, string what) => Assert.True(window.EditorArea.Active?.Path == path,
            $"{what} showed {window.EditorArea.Active?.Name}, where it opens nothing and {Path.GetFileName(path)} stays shown");
    }

    /// <summary>A double-click on Shop.Core's row opens Shop.Core.csproj, the row left as it was; with Open a Project's File
    /// on Double-Click off, a double-click expands or collapses it.</summary>
    private void A_double_click_on_a_projects_row_opens_its_project_file_and_with_the_setting_off_expands_it()
    {
        MainWindow window = Open();
        try
        {
            string project = At("Shop.Core/Shop.Core.csproj");
            ExplorerNode row = window.ExplorerView.Tree.Rows.First(r => r.Kind == NodeKind.Project && r.Path == project);
            bool expanded = row.IsExpanded;
            Ui.DoubleClick(Ui.Row(window.ExplorerView, row));
            Assert.True(window.EditorArea.Active?.Path == project && row.IsExpanded == expanded,
                $"A double-click on Shop.Core's row showed {window.EditorArea.Active?.Name} and left it {(row.IsExpanded ? "expanded" : "collapsed")}, "
                + $"where it opens Shop.Core.csproj and leaves the row {(expanded ? "expanded" : "collapsed")}");
            window.ApplySettings(window.Settings with { OpenProjectFileOnDoubleClick = false });
            Ui.DoubleClick(Ui.Row(window.ExplorerView, row));
            Assert.True(row.IsExpanded != expanded, $"With the setting off a double-click on Shop.Core's row left it {(row.IsExpanded ? "expanded" : "collapsed")}, where it toggles the row");
        }
        finally
        {
            window.ApplySettings(window.Settings with { OpenProjectFileOnDoubleClick = true });
            window.Close();
        }
    }

    /// <summary>Billing's Domain and Shipping's, and two shared projects named Common, under Shop.App's Dependencies: a row
    /// each, saying its folder, each the same row once Shop.App was evaluated again (#4122).</summary>
    private void Two_projects_of_one_name_a_project_references_are_two_rows_told_apart_and_kept_as_it_is_evaluated_again()
    {
        string references = string.Empty;
        foreach (string part in (string[])["Billing", "Shipping"])
        {
            TestFolders.Write(folder, $"{part}/Domain.csproj", TestProjects.Library($"<AssemblyName>{part}.Domain</AssemblyName>"));
            TestFolders.Write(folder, $"{part}.Shared/Common.projitems", "<Project xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">\n</Project>\n");
            references += $"  <ItemGroup>\n    <ProjectReference Include=\"../{part}/Domain.csproj\" />\n  </ItemGroup>\n  <Import Project=\"../{part}.Shared/Common.projitems\" Label=\"Shared\" />\n";
        }
        TestFolders.Write(folder, "Shop.App/Shop.App.csproj", TestProjects.Console().With(references));
        MainWindow window = Open();
        ExplorerTree tree = window.ExplorerView.Tree;
        string app = At("Shop.App/Shop.App.csproj");
        Ui.WaitFor(() => window.ProjectOf(At("Shop.App/Program.cs")) is { IsEvaluated: true }, "Shop.App evaluated");
        Row(window, At("Shop.App/Program.cs"));
        tree.Expand(tree.Rows.First(r => r.Kind == NodeKind.Dependencies && r.Owner == app));
        Ui.Settle();
        ExplorerNode[] Named() => [.. tree.Rows.Where(r => r.Kind is NodeKind.ProjectReference or NodeKind.SharedProject && r.Owner == app)];
        ExplorerNode[] rows = Named();
        Assert.Equal([("Domain", "Billing"), ("Domain", "Shipping"), ("Common", Clauses.Beside("Billing.Shared", ExplorerWords.Shared).English), ("Common", Clauses.Beside("Shipping.Shared", ExplorerWords.Shared).English)],
            rows.Select(r => (r.Name, r.Detail?.English ?? string.Empty)));

        TestFolders.Write(folder, "Shop.App/Shop.App.csproj", TestProjects.Console("<Nullable>enable</Nullable>").With(references));
        Ui.WaitFor(() => window.ProjectOf(At("Shop.App/Program.cs"))?.Property(Passenger.Host.CarriedProperties.Nullable) == "enable", "Shop.App evaluated again");
        Ui.Settle();
        Assert.True(rows.SequenceEqual(Named()), $"Shop.App evaluated again shows other rows: [{string.Join(", ", Named().Select(r => $"{r.Name} {r.Detail?.English}"))}]");
        window.Close();
    }

    /// <summary>An item of the Explorer's options in its header, chosen as a person chooses it.</summary>
    internal static void ChooseOption(MainWindow window, string item)
    {
        OpenOptions(window);
        Ui.Choose(window.DockHost.OpenOptions, item);
    }

    private static void OpenOptions(MainWindow window)
    {
        Control pane = window.ExplorerView.GetVisualAncestors().OfType<Control>().First(a => a.GetType().Name == "ToolPane");
        Ui.Click(pane.GetVisualDescendants().OfType<Button>().First(b => ToolTip.GetTip(b) as string == "Options"));
    }

    /// <summary>A button of the Explorer's header, by the action it runs.</summary>
    private static Button HeaderButton(MainWindow window, string action) =>
        window.ExplorerView.GetVisualAncestors().OfType<DockPanel>().First(p => p.Classes.Contains(StyleClasses.ToolPane))
            .GetVisualDescendants().OfType<Button>().First(b => b.Name == action);

    private static string? Chosen(MainWindow window) => window.ExplorerView.Selected?.Path;

    /// <summary>Opens the Explorer's folders down to a file, as a person does to get to it, and gives its row.</summary>
    private static ExplorerNode Row(MainWindow window, string path)
    {
        window.ExplorerView.Reveal(path);
        Ui.Settle();
        return window.ExplorerView.Tree.Rows.FirstOrDefault(r => r.Path == path)
            ?? throw new InvalidOperationException($"The Explorer does not show {path}: [{string.Join(", ", window.ExplorerView.Tree.Rows.Select(r => r.Name))}]");
    }

    private string At(string relative) => Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));

    private MainWindow Open()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        Ui.WaitFor(() => window.ExplorerView.Tree.IsSolutionView && window.ExplorerView.Tree.Rows.Any(r => r.Kind == NodeKind.Project), "the Solution view's projects");
        return window;
    }
}
