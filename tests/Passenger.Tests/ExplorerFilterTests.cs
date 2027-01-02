using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>The Explorer's filter: Find's keys give it the keys, its text narrows the tree to the files whose names hold
/// it with their folders, in the Solution view and the Files view, the Solution view's taking the files its projects hold
/// from outside the folder, Down takes the keys into the tree, and Escape empties it and gives the tree its keys back, the
/// rows open again as they were.</summary>
[SameOnEverySystem]
public sealed class ExplorerFilterTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("explorer-filter-"));

    public ExplorerFilterTests()
    {
        TestFolders.Write(folder, "Shop.App/Shop.App.csproj", TestProjects.Console());
        TestFolders.Write(folder, "Shop.App/Program.cs", "System.Console.WriteLine(\"Shop\");\n");
        TestFolders.Write(folder, "Shop.App/Models/Order.cs", "namespace Shop.App.Models;\n\npublic class Order\n{\n}\n");
        TestFolders.Write(folder, "Shop.App/Models/OrderLine.cs", "namespace Shop.App.Models;\n\npublic class OrderLine\n{\n}\n");
        TestFolders.Write(folder, "Shop.App/Models/Customer.cs", "namespace Shop.App.Models;\n\npublic class Customer\n{\n}\n");
        TestFolders.Write(folder, "Shop.Core/Shop.Core.csproj", TestProjects.Library());
        TestFolders.Write(folder, "Shop.Core/Catalog/Product.cs", "namespace Shop.Core.Catalog;\n\npublic class Product\n{\n}\n");
        TestFolders.Write(folder, "Shop.Core/Catalog/Orders.cs", "namespace Shop.Core.Catalog;\n\npublic static class Orders\n{\n}\n");
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Shop.App/Shop.App.csproj\" />\n  <Project Path=\"Shop.Core/Shop.Core.csproj\" />\n</Solution>\n");
        TestFolders.Write(folder, "README.md", "# Shop\n");
    }

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>A filter shows the files named with their folders in either view, says where it names none, opens one by
    /// Enter, takes what is typed on the tree and gives the tree back on Escape, matches in the Solution view what a project
    /// links in from outside the folder and a package's file where the project shows them, and one letter over twenty
    /// thousand files costs what it shows, as one flow, each step the check one test made in an instance of its own.</summary>
    [AvaloniaFact]
    public void The_Explorers_filter_shows_the_files_named_and_gives_the_tree_back()
    {
        Flow.StepApart<ExplorerFilterTests>("a filter shows the files named with their folders opens one and escape gives back the tree as it was", t => t.A_filter_shows_the_files_named_with_their_folders_opens_one_and_escape_gives_back_the_tree_as_it_was());
        Flow.StepApart<ExplorerFilterTests>("the files view is filtered too and a filter naming no file says so", t => t.The_files_view_is_filtered_too_and_a_filter_naming_no_file_says_so());
        Flow.StepApart<ExplorerFilterTests>("a file linked in from outside the folder and a packages file are matched where the solution view shows them", t => t.A_file_linked_in_from_outside_the_folder_and_a_packages_file_are_matched_where_the_solution_view_shows_them());
        Flow.StepApart<ExplorerFilterTests>("a filter over a solution of a shared project reads that project once, however many files beside it match", t => t.A_filter_over_a_solution_of_a_shared_project_reads_that_project_once_however_many_files_beside_it_match());
        Flow.StepApart<ExplorerFilterTests>("a one letter filter over twenty thousand files shows the first of them and costs the window what it shows", t => t.A_one_letter_filter_over_twenty_thousand_files_shows_the_first_of_them_and_costs_the_window_what_it_shows());
    }

    private void A_filter_shows_the_files_named_with_their_folders_opens_one_and_escape_gives_back_the_tree_as_it_was()
    {
        MainWindow window = Open();
        ExplorerView explorer = window.ExplorerView;
        // Order.cs's folders open, as a person left them, and Shop.Core closed.
        Row(window, At("Shop.App/Models/Order.cs"));
        if (explorer.Tree.Rows.First(r => r is { Kind: NodeKind.Project, Name: "Shop.Core" }) is { IsExpanded: true } core)
        {
            explorer.Tree.Collapse(core);
        }
        Ui.ClickRow(window, Row(window, At("Shop.App/Program.cs")));
        string[] before = Shown(explorer);
        Assert.DoesNotContain("    Catalog", before);

        Ui.Run(window, AppActions.Find);
        Assert.True(Filter(window).IsKeyboardFocusWithin, $"Find in the Explorer gave the keys to {window.FocusManager?.GetFocusedElement()?.GetType().Name}, not its filter");
        window.KeyTextInput("order");
        Ui.Settle();
        Assert.Equal(["Shop", "  Shop.App", "    Models", "      Order.cs", "      OrderLine.cs", "  Shop.Core", "    Catalog", "      Orders.cs"], Shown(explorer));

        Ui.Press(window, "DOWN");
        Assert.True(explorer.Rows().IsKeyboardFocusWithin && explorer.Selected?.Name == "Order.cs",
            $"Down in the filter left {explorer.Selected?.Name} chosen and the keys with {window.FocusManager?.GetFocusedElement()?.GetType().Name}, where the tree takes them on the first file");
        Ui.Click(Filter(window));
        Ui.Press(window, "ENTER");
        Assert.True(window.EditorArea.Active?.Path == At("Shop.App/Models/Order.cs"),
            $"Enter in the filter opened {window.EditorArea.Active?.Path}, where it does what Enter on the tree's first file does, opening Order.cs");

        Ui.Click(Filter(window));
        Ui.Press(window, "ESCAPE");
        Assert.True(explorer.FilterText.Length == 0 && explorer.Rows().IsKeyboardFocusWithin,
            $"Escape in the filter left \"{explorer.FilterText}\" in it and the keys with {window.FocusManager?.GetFocusedElement()?.GetType().Name}");
        Assert.Equal(before, Shown(explorer));
        Assert.Equal("Order.cs", explorer.Selected?.Name);

        // Words typed on the tree go on in its filter, which takes the keys, and Escape gives them back.
        window.KeyTextInput("line");
        Ui.Settle();
        Assert.True(explorer.FilterText == "line" && Filter(window).IsKeyboardFocusWithin && Shown(explorer).Any(r => r.Trim() == "OrderLine.cs") && !Shown(explorer).Any(r => r.Trim() == "Orders.cs"),
            $"Typing on the tree left \"{explorer.FilterText}\" in the filter, the keys with {window.FocusManager?.GetFocusedElement()?.GetType().Name} and the rows {string.Join(", ", Shown(explorer))}");
        Ui.Press(window, "ESCAPE");
        Assert.True(explorer.FilterText.Length == 0 && explorer.Rows().IsKeyboardFocusWithin, $"Escape after typing on the tree left \"{explorer.FilterText}\" in the filter");
        window.Close();
    }

    private void The_files_view_is_filtered_too_and_a_filter_naming_no_file_says_so()
    {
        MainWindow window = Open();
        ExplorerView explorer = window.ExplorerView;
        Ui.SwitchExplorerView(window);
        Assert.False(explorer.Tree.IsSolutionView, "The view switch left the Solution view shown");
        string root = Path.GetFileName(folder);

        Ui.Click(Filter(window));
        window.KeyTextInput("readme");
        Ui.Settle();
        Assert.Equal([root, "  README.md"], Shown(explorer));
        Ui.Press(window, "ESCAPE");
        Ui.Click(Filter(window));
        window.KeyTextInput("product");
        Ui.Settle();
        Assert.Equal([root, "  Shop.Core", "    Catalog", "      Product.cs"], Shown(explorer));

        window.KeyTextInput("zzz");
        Ui.Settle();
        Passenger.App.ToolWindows.EmptyState hint = explorer.GetVisualDescendants().OfType<Passenger.App.ToolWindows.EmptyState>().Single(t => t.Name == "Hint");
        Assert.True(hint.IsEffectivelyVisible && hint.Text == "No file matches", $"A filter naming no file shows the hint {(hint.IsEffectivelyVisible ? hint.Text : "hidden")}");
        Ui.Press(window, "ESCAPE");
        Assert.False(hint.IsEffectivelyVisible, "The hint that no file matches stayed once the filter was emptied");
        window.Close();
    }

    /// <summary>A file Shop.Core links in from a folder outside the open one, and a file of a NuGet package outside it that the
    /// package's targets place in Shop.Core by a Link, are matched by the Solution view's filter as the folder's own files are,
    /// each shown under the folders its Link makes in Shop.Core; the Files view, which shows the folder as it is on disk,
    /// matches neither.</summary>
    private void A_file_linked_in_from_outside_the_folder_and_a_packages_file_are_matched_where_the_solution_view_shows_them()
    {
        string outside = PathNames.Canonical(TestFolders.Create("explorer-filter-outside-"));
        try
        {
            string book = Path.Combine(outside, "Ledger", "OrderBook.cs");
            string rules = Path.Combine(outside, "packages", "kit", "1.0.0", "docs", "order-rules.md");
            TestFolders.Write(outside, "Ledger/OrderBook.cs", "namespace Ledger;\n\npublic class OrderBook\n{\n}\n");
            TestFolders.Write(outside, "packages/kit/1.0.0/.nupkg.metadata", "{ \"version\": 2 }\n");
            TestFolders.Write(outside, "packages/kit/1.0.0/build/Kit.targets",
                "<Project>\n  <ItemGroup>\n    <None Include=\"$(MSBuildThisFileDirectory)../docs/order-rules.md\" Link=\"Docs/order-rules.md\" />\n  </ItemGroup>\n</Project>\n");
            TestFolders.Write(outside, "packages/kit/1.0.0/docs/order-rules.md", "# Kit's rules for orders\n");
            TestFolders.Write(folder, "Shop.Core/Shop.Core.csproj", TestProjects.Library($"<NuGetPackageRoot>{Path.Combine(outside, "packages")}/</NuGetPackageRoot>")
                .With($"  <ItemGroup>\n    <Compile Include=\"{book}\" Link=\"Ledger/OrderBook.cs\" />\n  </ItemGroup>\n  <Import Project=\"{Path.Combine(outside, "packages", "kit", "1.0.0", "build", "Kit.targets")}\" />\n"));
            MainWindow window = Open();
            ExplorerView explorer = window.ExplorerView;
            Ui.WaitFor(() => window.Projects.Any(p => p.Name == "Shop.Core" && p.Evaluated?.Items.Any(i => i.Link == "Docs/order-rules.md") == true),
                "MSBuild to evaluate Shop.Core with the order book it links in and the package's rules");

            Ui.Click(Filter(window));
            window.KeyTextInput("order");
            Ui.Settle();
            Assert.Equal(["Shop", "  Shop.App", "    Models", "      Order.cs", "      OrderLine.cs", "  Shop.Core", "    Catalog", "      Orders.cs",
                "    Docs", "      order-rules.md", "    Ledger", "      OrderBook.cs"], Shown(explorer));
            Assert.True(explorer.Tree.Rows.Any(r => r.Path == book) && explorer.Tree.Rows.Any(r => r.Path == rules),
                $"The filter's rows stand for [{string.Join(", ", explorer.Tree.Rows.Where(r => r.IsFile).Select(r => r.Path))}], not the order book and the package's rules where they lie");
            Ui.Press(window, "ESCAPE");

            Ui.SwitchExplorerView(window);
            Ui.Click(Filter(window));
            window.KeyTextInput("order");
            Ui.Settle();
            string root = Path.GetFileName(folder);
            Assert.Equal([root, "  Shop.App", "    Models", "      Order.cs", "      OrderLine.cs", "  Shop.Core", "    Catalog", "      Orders.cs"], Shown(explorer));
            window.Close();
        }
        finally
        {
            TestFolders.Delete(outside);
        }
    }

    /// <summary>A shared project, which is never evaluated, is read once as the filter asks where the files that lie in no project
    /// show: 300 of them cost the window no more reads of its items file, 256 KB here, than 10 do (#4123).</summary>
    private void A_filter_over_a_solution_of_a_shared_project_reads_that_project_once_however_many_files_beside_it_match()
    {
        long few = 0;
        MainWindow window = new() { Width = 1000, Height = 700, StartsLanguageServer = false };
        window.Show();
        foreach (int notes in (int[])[10, 300])
        {
            string root = PathNames.Canonical(TestFolders.Create("explorer-filter-shared-"));
            try
            {
                ShprojTests.Write(root);
                string items = Path.Combine(root, "Shop.Shared", "Shop.Shared.projitems");
                File.WriteAllText(items, File.ReadAllText(items).Replace("</Project>", $"  <!-- {new string('x', 256 * 1024)} -->\n</Project>", StringComparison.Ordinal));
                for (int i = 0; i < notes; i++)
                {
                    TestFolders.Write(root, $"docs/note{i}.md", "# Note\n");
                }
                (long bytes, _, _) = OneLetter(window, root, notes, "n");
                Assert.True(few == 0 || bytes - few < 8 * 1024 * 1024,
                    $"A filter {notes} files beside the projects match allocated {bytes / 1024} KB on the UI thread, against {few / 1024} KB for 10: the shared project is read again for each");
                few = bytes;
            }
            finally
            {
                TestFolders.Delete(root);
            }
        }
        window.Close();
    }

    /// <summary>What a letter typed in the filter costs the window doesn't go by the number of files: over 20,000 it
    /// allocates as much as over 2,000, whether the rest lie in other folders or beside those shown, within 2 bytes for each
    /// file more, a quarter of what one list of them takes. The folders are alike in all that shows, so the same rows leave
    /// the screen and come: 40 folders, more than fill it, then the same first few hundred files, with how many more match.</summary>
    private void A_one_letter_filter_over_twenty_thousand_files_shows_the_first_of_them_and_costs_the_window_what_it_shows()
    {
        (string Where, int First, int Each)[] folders = [("in all", 600, 35), ("over other folders", 600, 500), ("in the folder of those shown", 18_735, 35)];
        MainWindow window = new() { Width = 1000, Height = 700 };
        window.Show();
        (long Bytes, int Files)? few = null;
        foreach ((string where, int first, int each) in folders)
        {
            string root = PathNames.Canonical(TestFolders.Create("explorer-filter-"));
            try
            {
                int files = Areas(root, first, each);
                (long bytes, int shown, string? more) = OneLetter(window, root, files);
                TestContext.Current.TestOutputHelper?.WriteLine($"A one-letter filter allocated {bytes / 1024} KB over {files} files {where}");
                Assert.True(shown == ExplorerFilter.Most, $"A filter every one of {files} files matches showed {shown}, where the tree shows the first {ExplorerFilter.Most}");
                Assert.Equal(ExplorerWords.MoreMatch(files - ExplorerFilter.Most).Shown, more);
                few ??= (bytes, files);
                Assert.True(bytes - few.Value.Bytes <= 2 * (files - few.Value.Files),
                    $"A letter in the filter allocated {bytes / 1024} KB on the UI thread over {files} files, the rest of them {where}, against {few.Value.Bytes / 1024} KB over {few.Value.Files}: it goes by the number of files");
            }
            finally
            {
                TestFolders.Delete(root);
            }
        }
        window.Close();
    }

    /// <summary>The least a one-letter filter every file matches allocates on the UI thread of three tries, from Find's
    /// keys to its rows drawn, each emptied after; and the files it shows and what it says of the rest.</summary>
    private static (long Bytes, int Shown, string? More) OneLetter(MainWindow window, string root, int files, string letter = "x")
    {
        window.OpenFolder(root);
        Ui.WaitFor(() => window.FileIndex.Count >= files && !window.FileIndex.IsWalking && window.ExplorerView.Tree.Root is not null,
            $"the folder's {files} files indexed and shown");
        long least = long.MaxValue;
        int shown = 0;
        string? more = null;
        for (int time = 0; time < 3; time++)
        {
            Ui.Click(Filter(window));
            Ui.Settle();
            long before = GC.GetAllocatedBytesForCurrentThread();
            window.KeyTextInput(letter);
            Ui.Settle();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            shown = window.ExplorerView.Tree.Rows.Count(r => r.IsFile);
            more = window.ExplorerView.MoreMatched;
            Ui.Press(window, "ESCAPE");
            Ui.Settle();
            Assert.True(window.ExplorerView.MoreMatched is null, $"The line under the rows still says \"{window.ExplorerView.MoreMatched}\" once the filter was emptied");
        }
        return (least, shown, more);
    }

    /// <summary>40 areas of empty files, every name holding an x: the first of so many files, of which those past 600 come
    /// after the others by name, and the rest of so many each; how many files that makes.</summary>
    private static int Areas(string root, int first, int each)
    {
        const int Count = 40;
        for (int area = 0; area < Count; area++)
        {
            string dir = Path.Combine(root, $"Area{area}", "Features");
            Directory.CreateDirectory(dir);
            for (int i = 0; i < (area == 0 ? first : each); i++)
            {
                File.WriteAllText(Path.Combine(dir, $"{(i < 600 ? "Controller" : "zController")}{area}x{i}.cs"), string.Empty);
            }
        }
        return first + ((Count - 1) * each);
    }

    private static TextBox Filter(MainWindow window) =>
        window.ExplorerView.GetVisualDescendants().OfType<TextBox>().Single(t => t.PlaceholderText?.EndsWith("to filter", StringComparison.Ordinal) == true);

    /// <summary>The rows as the Explorer shows them, each by its name indented two spaces a level.</summary>
    private static string[] Shown(ExplorerView explorer) => [.. explorer.Tree.Rows.Select(r => new string(' ', r.Depth * 2) + r.Name)];

    /// <summary>Opens the Explorer's folders down to a file, as a person does to get to it, and gives its row.</summary>
    private static ExplorerNode Row(MainWindow window, string path)
    {
        window.ExplorerView.Reveal(path);
        Ui.Settle();
        return window.ExplorerView.Tree.Rows.FirstOrDefault(r => r.Path == path)
            ?? throw new InvalidOperationException($"The Explorer does not show {path}: [{string.Join(", ", window.ExplorerView.Tree.Rows.Select(r => r.Name))}]");
    }

    private string At(string relative) => Path.GetFullPath(Path.Combine(folder, relative));

    private MainWindow Open()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        Ui.WaitFor(() => window.ExplorerView.Tree.IsSolutionView && window.ExplorerView.Tree.Rows.Any(r => r.Kind == NodeKind.Project)
            && window.FileIndex.Count > 0 && !window.FileIndex.IsWalking, "the Solution view's projects and the folder's files indexed");
        return window;
    }
}
