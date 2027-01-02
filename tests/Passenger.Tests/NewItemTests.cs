using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Settings;
using Passenger.App.Templates;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>Add, New Item, from the item templates dotnet new has in the run's own template home and Passenger's own:
/// an API Controller in a web project's Controllers folder takes the folder's namespace and builds, a Razor Component goes
/// into a Blazor project's pages, Razor's templates listed first there, a .gitignore at the solution's folder, which lists
/// only the templates of no language; each is opened once made, and one Undo takes it away. The Add menu makes a folder's
/// .gitignore, .gitattributes and .editorconfig, opening one already there, and a .gitattributes is read as git reads it.
/// New Project's Web API offers Use controllers, which makes its Controllers folder.</summary>
public sealed class NewItemTests : IDisposable
{
    private readonly string place = TestFolders.Create("item-");

    public void Dispose() => TestFolders.Delete(place);

    /// <summary>New Item puts an API controller, a Razor component and a .gitignore where their project keeps them,
    /// building, one Undo taking each away, as one flow, each step the check one test made in an instance of its
    /// own.</summary>
    [AvaloniaFact]
    public void New_Item_puts_each_template_where_its_project_keeps_it_one_Undo_taking_it_away()
    {
        Flow.StepApart<NewItemTests>("an API Controller goes into a web projects Controllers folder in its namespace builds and one Undo takes it away, from New Item and Adds New", t => t.An_API_Controller_goes_into_a_web_projects_Controllers_folder_in_its_namespace_builds_and_one_Undo_takes_it_away_from_New_Item_and_Adds_New());
        Flow.StepApart<NewItemTests>("a Razor Component goes into a Blazor projects pages Razor templates listed first and one Undo takes it away", t => t.A_Razor_Component_goes_into_a_Blazor_projects_pages_Razor_templates_listed_first_and_one_Undo_takes_it_away());
        Flow.StepApart<NewItemTests>("a gitignore goes into the solutions folder from its New Item and one Undo takes it away", t => t.A_gitignore_goes_into_the_solutions_folder_from_its_New_Item_and_one_Undo_takes_it_away());
        Flow.StepApart<NewItemTests>("the Add menu makes a gitignore and a gitattributes in the folder and opens the editorconfig already there", t => t.The_Add_menu_makes_a_gitignore_and_a_gitattributes_in_the_folder_and_opens_the_editorconfig_already_there());
        Flow.StepApart<NewItemTests>("a project listing its files one by one is given an item for what New Item Adds New and a pasted copy make one Undo taking both back and a project taking its files by wildcard none", t => t.A_project_listing_its_files_one_by_one_is_given_an_item_for_what_New_Item_Adds_New_and_a_pasted_copy_make_one_Undo_taking_both_back_and_a_project_taking_its_files_by_wildcard_none());
        Flow.StepApart<NewItemTests>("a Windows Forms projects form and a WPF projects window come first in their own projects alone every way of making a form writes its designer file and one Undo takes each away", t => t.A_Windows_Forms_projects_form_and_a_WPF_projects_window_come_first_in_their_own_projects_alone_every_way_of_making_a_form_writes_its_designer_file_and_one_Undo_takes_each_away());
        Flow.StepApart<NewItemTests>("an Avalonia item stays listed in a console apps New Item greyed saying why dotnet new refuses it there with no Create", t => t.An_Avalonia_item_stays_listed_in_a_console_apps_New_Item_greyed_saying_why_dotnet_new_refuses_it_there_with_no_Create());
        Flow.StepApart<NewItemTests>("a Windows Forms projects New Item lists its own kind first then Code Files and MSBuild then every other kind under its heading", t => t.A_Windows_Forms_projects_New_Item_lists_its_own_kind_first_then_Code_Files_and_MSBuild_then_every_other_kind_under_its_heading());
        Flow.StepApart<NewItemTests>("one row holds Passengers C# types its end naming its forms a search for one choosing it and dotnet news twin under More options", t => t.One_row_holds_Passengers_C_sharp_types_its_end_naming_its_forms_a_search_for_one_choosing_it_and_dotnet_news_twin_under_More_options());
        Flow.StepApart<NewItemTests>("a name typed as New Item opens and Enter make a class and its search goes on to the name chosen whole", t => t.A_name_typed_as_New_Item_opens_and_Enter_make_a_class_and_its_search_goes_on_to_the_name_chosen_whole());
        Flow.StepApart<NewItemTests>("New Item says the files Create makes by path before it is pressed and the code of Passengers own", t => t.New_Item_says_the_files_Create_makes_by_path_before_it_is_pressed_and_the_code_of_Passengers_own());
        Flow.StepApart<NewItemTests>("a row of one template gives its name the whole row its short name in its tip", t => t.A_row_of_one_template_gives_its_name_the_whole_row_its_short_name_in_its_tip());
        Flow.StepApart<NewItemTests>("New Item opens on the template made last in the project its form chosen", t => t.New_Item_opens_on_the_template_made_last_in_the_project_its_form_chosen());
        Flow.StepApart<NewItemTests>("a Create dotnet new refuses is said in one sentence all it said behind Details", t => t.A_Create_dotnet_new_refuses_is_said_in_one_sentence_all_it_said_behind_Details());
        Flow.StepApart<NewItemTests>("in a folder not trusted New Item runs no dotnet new of a template its Create greyed saying why and Passengers own still made", t => t.In_a_folder_not_trusted_New_Item_runs_no_dotnet_new_of_a_template_its_Create_greyed_saying_why_and_Passengers_own_still_made());
    }

    /// <summary>A console app whose project file holds a property dotnet new could not evaluate, opened without trusting:
    /// MSTest's test class, whose constraint has dotnet new evaluate the project, is listed greyed saying why in its tip
    /// beside Passenger's Class offered, and chosen is shown with its command line alone,
    /// Create greyed and the footer saying the folder is not trusted, Create refused if pressed all the same, and no dotnet new
    /// of an item starts; Passenger's own Class is still made, as it writes text alone.</summary>
    private void In_a_folder_not_trusted_New_Item_runs_no_dotnet_new_of_a_template_its_Create_greyed_saying_why_and_Passengers_own_still_made()
    {
        string root = PathNames.Canonical(place);
        string project = TestFolders.Write(root, "Shop.Tool/Shop.Tool.csproj", TestProjects.Console("<Telltale>$([System.Int32]::Parse('telltale-evaluated'))</Telltale>"));
        string folder = Path.GetDirectoryName(project)!;
        TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine();\n");
        List<string> ran = [];
        EventHandler<ChildStart> started = (_, child) =>
        {
            if (child.Command.Contains("--output", StringComparison.Ordinal))
            {
                lock (ran)
                {
                    ran.Add(child.Command);
                }
            }
        };
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        ChildProcesses.Started += started;
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.AskingTrust is { IsVisible: true }, "the trust question");
            Ui.ClickButton(window.AskingTrust!, WindowWords.OpenWithoutTrusting.English);
            Ui.Run(window, AppActions.NewItem);
            NewItemDialog dialog = Opened(window);
            (bool greyed, string tip) = Listed(dialog, "mstest-class");
            Assert.True(greyed && tip == Refusals.Untrusted.Shown && !Listed(dialog, "class").Greyed,
                $"In a folder not trusted New Item lists MSTest's test class {(greyed ? "greyed" : "offered")}, its tip '{tip}', not greyed saying the folder is not trusted beside Passenger's Class offered");
            Ui.Click(dialog.Row("mstest-class") ?? throw new Xunit.Sdk.XunitException("New Item lists no MSTest test class"));
            dialog.ItemName = "OrderTests";
            Ui.Settle();
            Assert.True(!dialog.CreateButton.IsEnabled && ToolButtons.WhyGreyed(dialog.CreateButton)?.Shown == Refusals.Untrusted.Shown && dialog.Problem == Refusals.Untrusted.Shown
                && dialog.Makes.Length == 0 && dialog.Command.StartsWith("dotnet new mstest-class ", StringComparison.Ordinal),
                $"MSTest's test class in a folder not trusted leaves Create {(dialog.CreateButton.IsEnabled ? "offered" : "greyed")}, saying '{dialog.Problem}', Makes '{dialog.Makes}', not its command line alone, refused as untrusted");
            Ui.Await(dialog.CreateAsync(), "Create pressed all the same");
            Assert.True(dialog.IsVisible && dialog.Problem == Refusals.Untrusted.Shown, $"Create in a folder not trusted {(dialog.IsVisible ? "said" : "closed the dialog, saying")} '{dialog.Problem}'");
            lock (ran)
            {
                Assert.True(ran.Count == 0, $"New Item in a folder not trusted ran [{string.Join(" | ", ran)}]");
            }
            Ui.Click(dialog.Row("class")!);
            dialog.ItemName = "Order";
            Ui.Settle();
            Created(window, dialog, "the class");
            Assert.True(File.Exists(Path.Combine(folder, "Order.cs")), "Passenger's own Class was not made in a folder not trusted");
        }
        finally
        {
            ChildProcesses.Started -= started;
            window.Close();
        }
    }

    /// <summary>dotnet new's API Controller named Ping where Ping.cs is already, which its dry run refuses, greys Create and
    /// says why in the footer in one line, all dotnet new said, its --force advice among it, shown by the Details link.</summary>
    private void A_Create_dotnet_new_refuses_is_said_in_one_sentence_all_it_said_behind_Details() =>
        InFormsNewItem((window, dialog) =>
        {
            File.WriteAllText(Path.Combine(window.Folder!, "Ping.cs"), "namespace Shop.Forms;\n\npublic class Ping\n{\n}\n");
            Ui.Click(dialog.Row("apicontroller")!);
            dialog.ItemName = "Ping";
            Ui.Settle();
            Assert.True(!dialog.CreateButton.IsEnabled && dialog.Problem is { Length: > 0 } said && !said.Contains('\n', StringComparison.Ordinal) && dialog.DetailsLink.IsEffectivelyVisible,
                $"dotnet new's dry run over Ping.cs leaves Create {(dialog.CreateButton.IsEnabled ? "offered" : "greyed")}, the footer saying '{dialog.Problem}', not one line with its details behind a link");
            Ui.Click(dialog.DetailsLink);
            Assert.Contains("--force", dialog.Details ?? string.Empty, StringComparison.Ordinal);
        });

    /// <summary>In a window keeping its state, a record made in a console app from New Item has the next New Item there open
    /// on Record, chosen in Class's row.</summary>
    private void New_Item_opens_on_the_template_made_last_in_the_project_its_form_chosen()
    {
        string settings = TestFolders.Create("settings-");
        string project = TestFolders.Write(PathNames.Canonical(place), "Shop.Tool/Shop.Tool.csproj", TestProjects.Console());
        TestFolders.Write(place, "Shop.Tool/Program.cs", "System.Console.WriteLine();\n");
        MainWindow window = Ui.Keeping(Path.GetDirectoryName(project)!, settings);
        try
        {
            Ui.WaitFor(() => window.Projects is [{ Evaluated: not null }], "the console app evaluated", TimeSpan.FromMinutes(3));
            Ui.ClickRow(window, Row(window, NodeKind.Project, "Shop.Tool"));
            Ui.Run(window, AppActions.NewItem);
            NewItemDialog dialog = Opened(window);
            Ui.Click(dialog.Row("class")!);
            dialog.TypeChooser.SelectedItem = dialog.Listed.First(t => t is { Own: not null, Name: "Record" });
            dialog.ItemName = "Order";
            Ui.Settle();
            Created(window, dialog, "the record");
            Ui.Run(window, AppActions.NewItem);
            dialog = Opened(window);
            Assert.True(dialog.Chosen is { Own: not null, Name: "Record" } && dialog.TypeChooser.SelectedItem is ProjectTemplate { Name: "Record" },
                $"The next New Item in the console app opened on {dialog.Chosen?.Name}, not on the record made last");
            dialog.Cancel();
        }
        finally
        {
            window.Close();
            TestFolders.Delete(settings);
        }
    }

    /// <summary>New Item's row of one template says nothing at its end, dotnet new's short name and Passenger's own name
    /// in its tip, whose words say who makes it.</summary>
    private void A_row_of_one_template_gives_its_name_the_whole_row_its_short_name_in_its_tip() =>
        InFormsNewItem((_, dialog) =>
        {
            foreach ((string shortName, Words tip) in new[] { ("apicontroller", TemplateWords.DotnetNewTip("API Controller", "apicontroller")), ("text", TemplateWords.OwnTip(TemplateWords.OwnItemName("TextFile"))) })
            {
                string shown = Listed(dialog, shortName).Tip;
                Assert.True(RowEnd(dialog, shortName).Length == 0 && shown == tip.Shown,
                    $"New Item's row of {shortName} ends in '{RowEnd(dialog, shortName)}', its tip '{shown}', not its name alone with '{tip.Shown}' in its tip");
            }
        });

    /// <summary>New Item says what Create will make before it is pressed: a class Order its file and code as the folder's
    /// style writes it, a form its two files as tabs, and dotnet new's API controller the file its dry run names, under
    /// its command line. A form beside Form1.cs is offered Form2.</summary>
    private void New_Item_says_the_files_Create_makes_by_path_before_it_is_pressed_and_the_code_of_Passengers_own() =>
        InFormsNewItem((window, dialog) =>
        {
            File.WriteAllText(Path.Combine(window.Folder!, "Form1.cs"), "namespace Shop.Forms;\n\npublic partial class Form1\n{\n}\n");
            Ui.Click(dialog.Row("class")!);
            Ui.Click(dialog.Row("winforms-form")!);
            Assert.True(dialog.ItemName == "Form2", $"New Item offers a form the name {dialog.ItemName} beside Form1.cs, not the next number, Form2");
            Ui.Click(dialog.Row("class")!);
            dialog.ItemName = "Order";
            Ui.Settle();
            string said = TemplateWords.Makes(Plural.Listed(Words.Names(["Order.cs"]))).Shown;
            Assert.True(dialog.Makes == said && dialog.CodeShown?.Contains("public class Order", StringComparison.Ordinal) == true && dialog.FileTabs.Count == 0,
                $"New Item's Class named Order says '{dialog.Makes}' with the code '{dialog.CodeShown}', not '{said}' and its class");
            Ui.Click(dialog.Row("winforms-form")!);
            dialog.ItemName = "OrderForm";
            Ui.Settle();
            Assert.True(dialog.FileTabs.SequenceEqual(["OrderForm.cs", "OrderForm.Designer.cs"]) && dialog.Makes == TemplateWords.Makes(Plural.Listed(Words.Names(dialog.FileTabs))).Shown,
                $"New Item's form says '{dialog.Makes}', its tabs [{string.Join(", ", dialog.FileTabs)}], not its code and designer file");
            Ui.Click(dialog.Row("text")!);
            dialog.ItemName = "Notes";
            Ui.Settle();
            Assert.True(dialog.CodeShown is null && dialog.SaysEmpty, $"New Item's text file shows the code '{dialog.CodeShown}' where it says nothing of starting empty");
            Ui.Click(dialog.Row("apicontroller")!);
            dialog.ItemName = "PingController";
            Ui.Settle();
            said = TemplateWords.Makes(Plural.Listed(Words.Names(["PingController.cs"]))).Shown;
            Assert.True(dialog.Makes == said && dialog.CodeShown is null && dialog.Command.StartsWith("dotnet new apicontroller ", StringComparison.Ordinal),
                $"New Item's API Controller named PingController says '{dialog.Makes}' under '{dialog.Command}', not '{said}' from dotnet new's dry run");
        });

    /// <summary>New Item opens with the keys in its name, the one offered chosen whole: Weekday typed, then Enter, makes the class
    /// Weekday (#3608). Down there moves to the next template and Up back; Shift+Tab goes to the search, where rec, then Enter,
    /// chooses Record and goes on to the name, making nothing; Order typed over it, then Enter, makes the record Order.</summary>
    private void A_name_typed_as_New_Item_opens_and_Enter_make_a_class_and_its_search_goes_on_to_the_name_chosen_whole()
    {
        string project = TestFolders.Write(PathNames.Canonical(place), "Shop.Tool/Shop.Tool.csproj", TestProjects.Console());
        TestFolders.Write(place, "Shop.Tool/Program.cs", "System.Console.WriteLine();\n");
        MainWindow window = Ui.OpenFolder(Path.GetDirectoryName(project)!, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Projects is [{ Evaluated: not null }], "the console app evaluated", TimeSpan.FromMinutes(3));
            Ui.ClickRow(window, Row(window, NodeKind.Project, "Shop.Tool"));
            Ui.Run(window, AppActions.NewItem);
            NewItemDialog dialog = Opened(window);
            Assert.True(dialog.Chosen is { Own: not null, Name: "Class" } && dialog.FocusManager?.GetFocusedElement() is TextBox { Text: { } offered } first && offered == dialog.ItemName && first.SelectedText == offered,
                $"New Item opened on {dialog.Chosen?.Name} with the keys in {dialog.FocusManager?.GetFocusedElement()}, not on Class with its name chosen whole");
            dialog.KeyTextInput("Weekday");
            Ui.Press(dialog, "ENTER");
            string weekday = Path.Combine(Path.GetDirectoryName(project)!, "Weekday.cs");
            Ui.WaitFor(() => File.Exists(weekday) && window.ItemAdded is { IsCompleted: true }, () => $"a name and Enter to make Weekday.cs: {window.Status}");

            Ui.ClickRow(window, Row(window, NodeKind.Project, "Shop.Tool"));
            Ui.Run(window, AppActions.NewItem);
            dialog = Opened(window);
            string opened = dialog.Chosen!.Name;
            Ui.Press(dialog, "DOWN");
            Assert.True(dialog.Chosen!.Name != opened, $"Down in New Item's name left {opened} chosen");
            Ui.Press(dialog, "UP");
            Assert.Equal(opened, dialog.Chosen!.Name);
            // Past the Type, which comes before the name.
            Ui.Press(dialog, "shift TAB");
            Ui.Press(dialog, "shift TAB");
            dialog.KeyTextInput("rec");
            Assert.Equal("rec", dialog.Query);
            Ui.Press(dialog, "ENTER");
            Assert.True(dialog.IsVisible && dialog.Chosen is { Own: not null, Name: "Record" }
                && dialog.FocusManager?.GetFocusedElement() is TextBox { Text: { } named } box && named == dialog.ItemName && box.SelectedText == named,
                $"rec and Enter in New Item's search left {(dialog.IsVisible ? "it open" : "it closed")} on {dialog.Chosen?.Name}, the keys in {dialog.FocusManager?.GetFocusedElement()}, not on Record's name chosen whole");
            dialog.KeyTextInput("Order");
            Ui.Press(dialog, "ENTER");
            string order = Path.Combine(Path.GetDirectoryName(project)!, "Order.cs");
            Ui.WaitFor(() => File.Exists(order) && window.ItemAdded is { IsCompleted: true }, () => $"Enter in the name to make Order.cs: {window.Status}");
            Assert.Contains("record Order", File.ReadAllText(order), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A Windows Forms project's New Item stands its templates under headings: its own kind's first (its form and user
    /// control), then Code (Passenger's class first), Files and MSBuild, then each other kind dotnet new has (Web among them),
    /// what was under one heading never under another; no row the list holds goes.</summary>
    private void A_Windows_Forms_projects_New_Item_lists_its_own_kind_first_then_Code_Files_and_MSBuild_then_every_other_kind_under_its_heading() =>
        InFormsNewItem((_, dialog) =>
        {
            string[] headings = [.. dialog.Headings];
            Assert.True(headings.Take(4).SequenceEqual(["Windows Forms", TemplateWords.ItemsCode.Shown, TemplateWords.ItemsFiles.Shown, "MSBuild"])
                && headings.Contains(TemplateWords.FamilyWeb.Shown) && headings.Distinct().Count() == headings.Length,
                $"A Windows Forms project's New Item stands its templates under [{string.Join(", ", headings)}], not its own kind first, then Code, Files and MSBuild, then each other kind once");
            Assert.True(dialog.Listed.Take(2).Select(t => t.ShortName).SequenceEqual(OwnTemplates.WindowsFormsItems)
                && dialog.Listed.Skip(2).First() is { Own: not null, Name: "Class" },
                $"A Windows Forms project's New Item lists [{string.Join(", ", dialog.Listed.Take(4).Select(t => t.ShortName))}] first, not its form, its user control, then Passenger's class");
            Assert.Contains(dialog.Listed, t => t.ShortName == "apicontroller");
        });

    /// <summary>A Windows Forms project's New Item has one row for Passenger's five C# types, Class, its end naming the
    /// others, and none of dotnet new's own five, which More options offers to make each instead; a search for interface
    /// lists that row with Interface chosen, its end naming Interface alone; the Type row chooses another form. So it does in
    /// every language, the row never naming itself.</summary>
    private void One_row_holds_Passengers_C_sharp_types_its_end_naming_its_forms_a_search_for_one_choosing_it_and_dotnet_news_twin_under_More_options() =>
        InFormsNewItem((_, dialog) =>
        {
            string[] types = [.. MainWindow.TypeKinds.Select(k => TemplateWords.OwnItemName(k).Shown)];
            Ui.Click(dialog.Row("class") ?? throw new Xunit.Sdk.XunitException("New Item lists no Class"));
            Assert.True(dialog.TypeNames.SequenceEqual(types) && dialog.Listed.Count(t => t.ShortNames.Contains("class")) == 1 && RowEnd(dialog, "class") == string.Join(", ", types.Skip(1)),
                $"New Item's Class row offers [{string.Join(", ", dialog.TypeNames)}], its end saying '{RowEnd(dialog, "class")}', not Passenger's five types alone in one row naming the others");
            dialog.Query = "interface";
            Ui.Settle();
            Assert.True(dialog.Chosen is { Own: not null, Name: "Interface" } && RowEnd(dialog, "class") == types[1],
                $"A search for interface chose {dialog.Chosen?.Name} ({(dialog.Chosen?.Own is null ? "dotnet new's" : "Passenger's")}), the row's end saying '{RowEnd(dialog, "class")}', not Passenger's Interface named alone");
            dialog.Query = "class";
            Ui.Settle();
            Assert.True(!RowEnd(dialog, "class").Split(", ").Contains(types[0]), $"A search for class lists {types[0]}'s row naming itself at its end: '{RowEnd(dialog, "class")}'");
            dialog.Query = "interface";
            Ui.Settle();
            dialog.TypeChooser.SelectedItem = dialog.Listed.First(t => t is { Own: not null, Name: "Struct" });
            Ui.Settle();
            Assert.Equal("Struct", dialog.Chosen?.Name);
            Ui.Click(dialog.MoreOptions);
            dialog.MadeBy.SelectedIndex = 1;
            Ui.Settle();
            Assert.True(dialog.Chosen is { Own: null, ShortName: "struct" } && dialog.Command.StartsWith("dotnet new struct ", StringComparison.Ordinal),
                $"Made by dotnet new left {dialog.Chosen?.ShortName} chosen, running '{dialog.Command}', not dotnet new's struct");
        }, [UiLanguage.English, .. ((string[])["de", "fr"]).Select(tag => UiLanguage.Of(tag, LanguageSetting.Carried)!)]);

    /// <summary>A Windows Forms project of its own, restored, its New Item open on it for <paramref name="check"/>, then closed, in
    /// each of these <paramref name="languages"/> in turn, or in English alone.</summary>
    private void InFormsNewItem(Action<MainWindow, NewItemDialog> check, params UiLanguage[] languages)
    {
        string forms = Path.Combine(PathNames.Canonical(place), "Shop.Forms");
        Directory.CreateDirectory(forms);
        string project = WpfApp.Project(forms, "Shop.Forms", forms: true, "<EnableWindowsTargeting>true</EnableWindowsTargeting>");
        TestFolders.Write(forms, "Program.cs", "namespace Shop.Forms;\n\ninternal static class Program\n{\n    [STAThread]\n    private static void Main() => Application.Run(new Form());\n}\n");
        Restore.Run(project);
        MainWindow window = Ui.OpenFolder(forms, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Projects is [{ Evaluated: not null }], "the project evaluated", TimeSpan.FromMinutes(3));
            foreach (UiLanguage language in languages.DefaultIfEmpty(UiLanguage.English))
            {
                UiLanguage.Put(language);
                Ui.ClickRow(window, Row(window, NodeKind.Project, "Shop.Forms"));
                Ui.Run(window, AppActions.NewItem);
                NewItemDialog dialog = Opened(window);
                try
                {
                    check(window, dialog);
                }
                finally
                {
                    dialog.Cancel();
                    Ui.Settle();
                }
            }
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
            window.Close();
        }
    }

    /// <summary>What New Item's row holding a template says at its end.</summary>
    private static string RowEnd(NewItemDialog dialog, string shortName)
    {
        Control row = dialog.Row(shortName) ?? throw new Xunit.Sdk.XunitException($"New Item lists no {shortName}");
        Border item = row.GetVisualDescendants().OfType<Border>().First(b => ToolTip.GetTip(b) is not null);
        return item.GetVisualDescendants().OfType<TextBlock>().Skip(1).First().Text ?? string.Empty;
    }

    /// <summary>A console app's New Item, its templates read with Avalonia's installed, lists Avalonia's window, whose template
    /// asks for the Avalonia project capability, greyed, its tip and Create's saying why dotnet new refuses it: in an app
    /// restored, that it lacks the capability; in one not restored, that it needs a restore. MSTest's test class, which asks
    /// for the C# capability the restored app has, is offered there as before.</summary>
    private void An_Avalonia_item_stays_listed_in_a_console_apps_New_Item_greyed_saying_why_dotnet_new_refuses_it_there_with_no_Create()
    {
        string root = PathNames.Canonical(place);
        string tool = TestFolders.Write(root, "Shop.Tool/Shop.Tool.csproj", TestProjects.Console());
        string raw = TestFolders.Write(root, "Shop.Raw/Shop.Raw.csproj", TestProjects.Console());
        TestFolders.Write(root, "Shop.Tool/Program.cs", "System.Console.WriteLine();\n");
        TestFolders.Write(root, "Shop.Raw/Program.cs", "System.Console.WriteLine();\n");
        TestFolders.Write(root, "Shop.slnx", "<Solution>\n  <Project Path=\"Shop.Raw/Shop.Raw.csproj\" />\n  <Project Path=\"Shop.Tool/Shop.Tool.csproj\" />\n</Solution>\n");
        Restore.Run(tool);
        string? hive = ProjectTemplates.Hive;
        ProjectTemplates.Hive = Ui.AwaitPumped(Waiting.Apart(AvaloniaApp.HiveAsync), "Avalonia's templates installed into the run's hive", Restore.Limit + TestFolders.Spare);
        MainWindow window = Ui.OpenFolder(place, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Projects.Count == 2 && window.Projects.All(p => p.Evaluated is not null), "the two console apps evaluated", TimeSpan.FromMinutes(3));
            Refused(window, "Shop.Tool", TemplateWords.MadeWithCapability(Words.Code("Avalonia")), mstest: true);
            Refused(window, "Shop.Raw", TemplateWords.MadeOnceRestored(Path.GetFileName(raw)), mstest: false);
        }
        finally
        {
            window.Close();
            ProjectTemplates.Hive = hive;
        }
    }

    /// <summary>New Item on a project lists Avalonia's window greyed, its tip the refusal, and chosen, Create greyed saying it
    /// beside it, no dry run of it asked, which could only fail; MSTest's test class listed as one dotnet new makes there
    /// where <paramref name="mstest"/> says.</summary>
    private static void Refused(MainWindow window, string project, Words refusal, bool mstest)
    {
        Ui.ClickRow(window, Row(window, NodeKind.Project, project));
        Ui.Run(window, AppActions.NewItem);
        NewItemDialog dialog = Opened(window);
        List<string> dryRuns = [];
        EventHandler<ChildStart> started = (_, child) =>
        {
            if (child.Command.Contains("--dry-run", StringComparison.Ordinal))
            {
                lock (dryRuns)
                {
                    dryRuns.Add(child.Command);
                }
            }
        };
        ChildProcesses.Started += started;
        try
        {
            (bool greyed, string tip) = Listed(dialog, "avalonia.window");
            Assert.True(dialog.Headings[^1] == TemplateWords.ItemsRefused.Shown && dialog.Under(dialog.Headings.Count - 1).Any(t => t.ShortName == "avalonia.window"),
                $"{project}'s New Item stands Avalonia's window elsewhere than its last heading, [{string.Join(", ", dialog.Headings)}]");
            Assert.True(greyed && tip == refusal.Shown && RowEnd(dialog, "avalonia.window").Length == 0,
                $"{project}'s New Item lists Avalonia's window {(greyed ? "greyed" : "offered")}, its tip '{tip}', its end '{RowEnd(dialog, "avalonia.window")}', not greyed saying '{refusal.Shown}' in its tip alone");
            Assert.True(!mstest || !Listed(dialog, "mstest-class").Greyed, $"{project}'s New Item greys MSTest's test class, whose C# capability it has");
            Ui.Click(dialog.Row("avalonia.window")!);
            Assert.True(!dialog.CreateButton.IsEnabled && ToolButtons.WhyGreyed(dialog.CreateButton)?.Shown == refusal.Shown && dialog.Problem == refusal.Shown,
                $"Avalonia's window chosen in {project} leaves Create {(dialog.CreateButton.IsEnabled ? "offered" : "greyed")}, saying '{dialog.Problem}', not greyed saying '{refusal.Shown}'");
            dialog.ItemName = "OrderWindow";
            Ui.Settle();
            lock (dryRuns)
            {
                Assert.True(!dryRuns.Any(r => r.Contains("avalonia.window", StringComparison.Ordinal)), $"New Item asked a dry run of Avalonia's window, which it refuses in {project}: [{string.Join(" | ", dryRuns)}]");
            }
        }
        finally
        {
            ChildProcesses.Started -= started;
            dialog.Cancel();
            Ui.Settle();
        }
    }

    /// <summary>Whether New Item's row of a template is greyed, and its tip.</summary>
    private static (bool Greyed, string Tip) Listed(NewItemDialog dialog, string shortName)
    {
        Control row = dialog.Row(shortName) ?? throw new Xunit.Sdk.XunitException($"New Item lists no {shortName}: [{string.Join(", ", dialog.Listed.Select(t => t.ShortName))}]");
        Border item = row.GetVisualDescendants().OfType<Border>().First(b => ToolTip.GetTip(b) is not null);
        TextBlock name = item.GetVisualDescendants().OfType<TextBlock>().First();
        return (name.Classes.Contains(StyleClasses.Muted), Ui.WordsOf(item, ToolTip.TipProperty));
    }

    /// <summary>A project naming each of its C# files (<c>EnableDefaultCompileItems</c> off) is given an item, after those
    /// it has, for a record New Item makes, an interface Add makes, and a form and its designer file pasted in as copies,
    /// the designer file depending on its form as Visual Studio writes it; it compiles each, and one Undo takes back the file
    /// and its item together; deleted, they go from its items. A project taking its files by wildcard is given none.</summary>
    private void A_project_listing_its_files_one_by_one_is_given_an_item_for_what_New_Item_Adds_New_and_a_pasted_copy_make_one_Undo_taking_both_back_and_a_project_taking_its_files_by_wildcard_none()
    {
        string listing = TestProjects.Library("<EnableDefaultCompileItems>false</EnableDefaultCompileItems>").With("  <ItemGroup>\n    <Compile Include=\"Program.cs\" />\n  </ItemGroup>\n");
        string root = PathNames.Canonical(place);
        string old = TestFolders.Write(root, "Old/Old.csproj", listing);
        string program = TestFolders.Write(root, "Old/Program.cs", "class Program { }\n");
        string lib = TestFolders.Write(root, "Lib/Lib.csproj", TestProjects.Library());
        TestFolders.Write(root, "Lib/Thing.cs", "class Thing { }\n");
        string form = TestFolders.Write(root, "Shared/Form1.cs", "partial class Form1 { }\n");
        string designer = TestFolders.Write(root, "Shared/Form1.Designer.cs", "partial class Form1 { }\n");
        File.WriteAllText(Path.Combine(root, "Shop.slnx"), "<Solution>\n  <Project Path=\"Old/Old.csproj\" />\n  <Project Path=\"Lib/Lib.csproj\" />\n</Solution>\n");
        MainWindow window = Ui.OpenFolder(place, languageServer: false);
        try
        {
            window.Confirm = (_, _, _) => Task.FromResult(true);
            string into = Path.GetDirectoryName(old)!;
            Ui.WaitFor(() => Holds(window, program), "MSBuild to evaluate Old");

            Ui.ChooseFromRowMenu(window, Row(window, NodeKind.Project, "Old"), "Add", "New Item…");
            NewItemDialog dialog = Opened(window);
            ProjectTemplate record = dialog.Listed.First(t => t is { Own: not null, Name: "Record" });
            Ui.Click(dialog.Row(record.ShortNames[0]) ?? throw new Xunit.Sdk.XunitException("New Item lists no Record"));
            dialog.TypeChooser.SelectedItem = record;
            Ui.Settle();
            dialog.ItemName = "Order";
            Ui.Settle();
            Created(window, dialog, "the record");
            string order = Path.Combine(into, "Order.cs");
            Listed(window, old, listing, [order], "<Compile Include=\"Order.cs\" />", "New Item's record");
            Undone(window, order);
            Assert.Equal(listing, File.ReadAllText(old));

            Ui.ChooseFromRowMenu(window, Row(window, NodeKind.Project, "Old"), "Add", WindowWords.KindInMenu("Interface").Shown);
            window.KeyTextInput("IShipping");
            Ui.Press(window, "ENTER");
            string shipping = Path.Combine(into, "IShipping.cs");
            Listed(window, old, listing, [shipping], "<Compile Include=\"IShipping.cs\" />", "Add's interface");
            Undone(window, shipping);
            Assert.Equal(listing, File.ReadAllText(old));

            Ui.Await(window.PutAsync([form, designer], into, copy: true), "the form's copy");
            string copied = Path.Combine(into, "Form1.cs");
            Listed(window, old, listing, [copied, Path.Combine(into, "Form1.Designer.cs")],
                "<Compile Include=\"Form1.cs\" />\n    <Compile Include=\"Form1.Designer.cs\" DependentUpon=\"Form1.cs\" />", "the form pasted with its designer file");
            string pasted = File.ReadAllText(old);
            Assert.True(Ui.Await(window.DeleteAsync([copied, Path.Combine(into, "Form1.Designer.cs")]), "the form's delete"), $"The form was not deleted: {window.Status}");
            Assert.Equal(listing, File.ReadAllText(old));
            Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Kind == NodeKind.Solution));
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => File.Exists(copied) && File.ReadAllText(old) == pasted, () => $"one Undo to bring the form deleted back with its items: {window.Status}");
            Undone(window, copied);
            Assert.Equal(listing, File.ReadAllText(old));

            Ui.ChooseFromRowMenu(window, Row(window, NodeKind.Project, "Lib"), "Add", WindowWords.KindInMenu("Interface").Shown);
            window.KeyTextInput("IStock");
            Ui.Press(window, "ENTER");
            string stock = Path.Combine(Path.GetDirectoryName(lib)!, "IStock.cs");
            Ui.WaitFor(() => Holds(window, stock), () => $"Lib to compile IStock.cs by its wildcard: {window.Status}");
            Assert.Equal(TestProjects.Library(), File.ReadAllText(lib));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A project listing its files one by one given items for the files made, after its Program.cs, and compiling them.</summary>
    private static void Listed(MainWindow window, string project, string listing, IReadOnlyList<string> made, string items, string what)
    {
        string expected = listing.Replace("<Compile Include=\"Program.cs\" />", "<Compile Include=\"Program.cs\" />\n    " + items, StringComparison.Ordinal);
        Ui.WaitFor(() => made.All(m => Holds(window, m)), () => $"{Path.GetFileName(project)}, which names each of its C# files, to compile {what}: {window.Status}\n{File.ReadAllText(project)}");
        Assert.Equal(expected, File.ReadAllText(project));
    }

    /// <summary>Whether a project's evaluation holds a file.</summary>
    private static bool Holds(MainWindow window, string file) => window.Projects.Any(p => p.Evaluated?.Items.Any(i => PathNames.Same(i.Path, file)) == true);

    /// <summary>An API Controller added to a web project's Controllers folder from the folder's Add menu: the web project's
    /// controllers lead the list, the namespace offered is the folder's, the file made is an [ApiController] in it, opened,
    /// and the project builds; one Undo in the Solution view takes the file away. Add offers the same controllers after
    /// the C# kinds and the text file, and makes one from its name alone, in the folder's namespace, one Undo taking it away.</summary>
    private void An_API_Controller_goes_into_a_web_projects_Controllers_folder_in_its_namespace_builds_and_one_Undo_takes_it_away_from_New_Item_and_Adds_New()
    {
        string api = WebProject(controllers: true);
        MainWindow window = Ui.OpenFolder(place, languageServer: false);
        try
        {
            string controllers = PathNames.Canonical(Path.Combine(api, "Controllers"));
            window.ExplorerView.Reveal(Path.Combine(controllers, "PingController.cs"));
            Ui.Settle();
            Ui.ChooseFromRowMenu(window, Row(window, NodeKind.Folder, "Controllers"), "Add", "New Item…");
            NewItemDialog dialog = Opened(window);
            Assert.True(dialog.Listed.Take(2).Select(t => t.ShortName).SequenceEqual(["apicontroller", "mvccontroller"]),
                $"A web project's New Item does not lead with its controllers: [{string.Join(", ", dialog.Listed.Take(6).Select(t => t.ShortName))}]");
            Assert.DoesNotContain(dialog.Listed, t => t.Languages.Count > 0 && !t.Languages.Contains("C#"));
            Assert.Contains(dialog.Listed, t => t is { Own: not null, Name: "Class" });
            Assert.Equal("apicontroller", dialog.Chosen?.ShortName);
            DialogButtonsTests.Check(dialog);
            Assert.Equal("Shop.Api.Controllers", dialog.Namespace);
            dialog.ItemName = "OrdersController";
            Ui.Settle();
            Assert.Contains("--namespace Shop.Api.Controllers", dialog.Command, StringComparison.Ordinal);
            Created(window, dialog, "the API controller");

            string made = Path.Combine(controllers, "OrdersController.cs");
            string text = File.ReadAllText(made);
            Assert.True(text.Contains("namespace Shop.Api.Controllers", StringComparison.Ordinal) && text.Contains("[ApiController]", StringComparison.Ordinal)
                && text.Contains("class OrdersController", StringComparison.Ordinal), $"The controller made is not the folder's API controller:\n{text}");
            Assert.Equal(made, window.EditorArea.Active?.Path);
            Built(Path.Combine(api, "Shop.Api.csproj"));

            Undone(window, made);

            Ui.RightClick(Ui.Row(window.ExplorerView, Row(window, NodeKind.Folder, "Controllers")));
            ContextMenu menu = window.ExplorerView.OpenMenu ?? throw new Xunit.Sdk.XunitException("A right-click on Controllers opened no menu");
            MenuItem add = menu.Items.OfType<MenuItem>().Single(i => (string?)i.Header == "Add");
            string[] kinds = [.. add.Items.OfType<Control>().Select(i => i is MenuItem named ? (string)named.Header! : "—").Take(9)];
            menu.Close();
            Ui.Settle();
            Assert.True(kinds.SequenceEqual([.. MainWindow.TypeKinds.Select(k => WindowWords.KindInMenu(k).Shown), "—", "API Controller…", "MVC Controller…", "—"]),
                $"A web project's folder's Add begins [{string.Join(", ", kinds)}], not with the C# kinds, then its controllers");
            // Each kind's name may hold folders, made with it where they are not there and gone with it (#4058).
            foreach ((string kind, string typed) in new[] { ("API Controller…", "InvoicesController"), ("API Controller…", "Admin/UsersController"),
                ("MVC Controller…", "Admin/Pages/HomeController"), (WindowWords.KindInMenu(MainWindow.TypeKinds[0]).Shown, "Admin/Ledger") })
            {
                NamePopup popup = Add(kind, typed);
                Assert.True(popup.Problem is null, $"Add | {kind} refused {typed}: {popup.Problem}");
                string file = Path.Combine([controllers, .. typed.Split('/')]) + ".cs";
                Ui.WaitFor(() => window.EditorArea.Active?.Path == file, () => $"{typed} made and opened: {window.Status}");
                string space = string.Join('.', ["Shop.Api.Controllers", .. typed.Split('/')[..^1]]);
                string written = File.ReadAllText(file);
                Assert.True(written.Contains($"namespace {space}", StringComparison.Ordinal) && written.Contains($"class {Path.GetFileNameWithoutExtension(file)}", StringComparison.Ordinal),
                    $"Add | {kind} did not make {typed} in {space}:\n{written}");
                Undone(window, file);
                Assert.False(Directory.Exists(Path.Combine(controllers, "Admin")), $"One Undo took {typed} away and left the folder made for it");
            }

            // A folder that can't be made is said in the popup, and nothing there before is touched.
            string notes = TestFolders.Write(controllers, "Notes", "a file where the folder would be");
            NamePopup refused = Add("API Controller…", "Notes/UsersController");
            Assert.True(window.IsPopupOpen && refused.Problem is not null, $"A controller in a folder that can't be made closed its popup: {window.Status}");
            Assert.Empty(IdeErrors.Errors);
            Assert.True(File.Exists(notes) && File.Exists(Path.Combine(controllers, "PingController.cs")), "A controller that could not be made took files away that were there before");
            Ui.Press(window, "ESCAPE");

            NamePopup Add(string kind, string typed)
            {
                Ui.ChooseFromRowMenu(window, Row(window, NodeKind.Folder, "Controllers"), "Add", kind);
                NamePopup popup = Assert.IsType<NamePopup>(window.Popup);
                window.KeyTextInput(typed);
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => !window.IsPopupOpen || popup.Problem is not null, $"Add | {kind} to make {typed}", TimeSpan.FromMinutes(3));
                if (!window.IsPopupOpen && window.ItemAdded is { } adding)
                {
                    Assert.Null(Ui.Await(adding, $"{typed} to be added"));
                }
                return popup;
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A Razor Component added to a Blazor project's pages: Razor's templates lead its list, and the component is
    /// made and opened; one Undo takes it away.</summary>
    private void A_Razor_Component_goes_into_a_Blazor_projects_pages_Razor_templates_listed_first_and_one_Undo_takes_it_away()
    {
        string web = WebProject(controllers: false);
        string pages = PathNames.Canonical(Path.Combine(web, "Components", "Pages"));
        TestFolders.Write(pages, "Home.razor", "@page \"/\"\n\n<h1>Home</h1>\n");
        TestFolders.Write(web, "Program.cs", "WebApplicationBuilder builder = WebApplication.CreateBuilder(args);\nbuilder.Services.AddRazorComponents().AddInteractiveServerComponents();\nbuilder.Build().Run();\n");
        MainWindow window = Ui.OpenFolder(place, languageServer: false);
        try
        {
            window.ExplorerView.Reveal(Path.Combine(pages, "Home.razor"));
            Ui.Settle();
            Ui.ClickRow(window, Row(window, NodeKind.Folder, "Pages"));
            Ui.Run(window, AppActions.NewItem);
            NewItemDialog dialog = Opened(window);
            Assert.True(dialog.Listed.Take(2).Select(t => t.ShortName).SequenceEqual(["razorcomponent", "page"]),
                $"A Blazor project's New Item does not lead with Razor's templates: [{string.Join(", ", dialog.Listed.Take(6).Select(t => t.ShortName))}]");
            dialog.ItemName = "Counter";
            Ui.Settle();
            // The one mode its program registers, a route, and styles beside it.
            ComboBox modes = (ComboBox)dialog.Options.Editor("rendermode")!;
            Assert.Equal(2, modes.ItemCount);
            modes.SelectedIndex = 1;
            ((TextBox)dialog.Options.Editor("route")!).Text = "counter";
            ((CheckBox)dialog.Options.Editor("styles")!).IsChecked = true;
            Ui.Settle();
            Created(window, dialog, "the Razor component");

            string made = Path.Combine(pages, "Counter.razor");
            Assert.Equal("@page \"/counter\"\n@rendermode InteractiveServer\n\n<h3>Counter</h3>\n\n@code {\n\n}\n", File.ReadAllText(made).ReplaceLineEndings("\n"));
            Assert.True(File.Exists(made + ".css") && !File.Exists(made + ".cs"), "The files beside the component are not those asked for");
            Assert.Equal(made, window.EditorArea.Active?.Path);

            Undone(window, made);
            Assert.False(File.Exists(made + ".css"), "Undo left the component's styles behind");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>New Item on the solution lists the templates of no language (no controller, no class), and its .gitignore,
    /// which takes no name, goes into the solution's folder; one Undo takes it away.</summary>
    private void A_gitignore_goes_into_the_solutions_folder_from_its_New_Item_and_one_Undo_takes_it_away()
    {
        WebProject(controllers: true);
        MainWindow window = Ui.OpenFolder(place, languageServer: false);
        try
        {
            Ui.ChooseFromRowMenu(window, Row(window, NodeKind.Solution, "Shop"), "Add", "New Item…");
            NewItemDialog dialog = Opened(window);
            Assert.True(dialog.Listed.Count > 0 && dialog.Listed.All(t => t.Languages.Count == 0),
                $"The solution's New Item lists templates of a language: [{string.Join(", ", dialog.Listed.Where(t => t.Languages.Count > 0).Select(t => t.ShortName))}]");
            dialog.Query = "gitignore";
            Ui.Settle();
            Assert.Equal("gitignore", dialog.Chosen?.ShortName);
            Assert.False(dialog.AsksName, "New Item asks a name of the .gitignore template, which takes none");
            Created(window, dialog, "the .gitignore");

            string made = Path.Combine(PathNames.Canonical(place), ".gitignore");
            Assert.True(File.Exists(made), $"No .gitignore at the solution's folder: {window.Status}");
            Assert.Equal(made, window.EditorArea.Active?.Path);

            Undone(window, made);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The solution's Add menu makes its folder's .gitignore, dotnet new's with Passenger's section after, and its
    /// .gitattributes, each opened, one Undo taking the last away; the .editorconfig already there is opened as it is. A
    /// .gitattributes marks a driver nothing declares and an eol git does not take, and completes a diff driver, git's own
    /// and the repository's.</summary>
    private void The_Add_menu_makes_a_gitignore_and_a_gitattributes_in_the_folder_and_opens_the_editorconfig_already_there()
    {
        WebProject(controllers: true);
        const string Own = "root = true\n\n# The person's own.\n";
        TestFolders.Write(place, ".editorconfig", Own);
        TestFolders.Write(place, "Docs/.gitattributes", "*.md diff=mine\n*.txt diff=nosuch eol=cr\n");
        TestGit.Init(place);
        TestGit.Run(place, "config", "diff.mine.textconv", "cat");
        string folder = PathNames.Canonical(place);
        MainWindow window = Ui.OpenFolder(place, languageServer: false);
        try
        {
            string ignore = Path.Combine(folder, ".gitignore");
            Ui.ChooseFromRowMenu(window, Row(window, NodeKind.Solution, "Shop"), "Add", ".gitignore File");
            Ui.WaitFor(() => window.EditorArea.Active?.Path == ignore, () => $"the .gitignore made and opened: {window.Status}", TimeSpan.FromMinutes(3));
            string ignored = File.ReadAllText(ignore);
            Assert.True(ignored.Contains("dotnet new gitignore", StringComparison.Ordinal) && ignored.EndsWith(RepositoryFiles.PassengerIgnores, StringComparison.Ordinal),
                $"The .gitignore made is not dotnet new's with Passenger's section after:\n{ignored}");

            string attributes = Path.Combine(folder, ".gitattributes");
            Ui.ChooseFromRowMenu(window, Row(window, NodeKind.Solution, "Shop"), "Add", ".gitattributes File");
            Ui.WaitFor(() => window.EditorArea.Active?.Path == attributes, () => $"the .gitattributes made and opened: {window.Status}");
            Assert.Equal(RepositoryFiles.GitAttributes, File.ReadAllText(attributes));

            string config = Path.Combine(folder, ".editorconfig");
            Ui.ChooseFromRowMenu(window, Row(window, NodeKind.Solution, "Shop"), "Add", "Open .editorconfig");
            Ui.WaitFor(() => window.EditorArea.Active?.Path == config, () => $"the .editorconfig there opened: {window.Status}");
            Assert.Equal(Own, File.ReadAllText(config));

            Undone(window, attributes);

            window.OpenFile(Path.Combine(folder, "Docs", ".gitattributes"));
            OpenDocument docs = window.EditorArea.Active!;
            string[] marked = ["nosuch = No diff driver nosuch: git has none built in, and its configuration declares no [diff \"nosuch\"]", "cr = eol takes lf or crlf, not cr"];
            Ui.WaitFor(() => Marked().SequenceEqual(marked), () => $"The .gitattributes' marks are {string.Join("; ", Marked())}");
            CodeEditor editor = window.EditorArea.CodeEditor;
            editor.Focus();
            Ui.PlaceAfter(editor, "eol=cr");
            Ui.Press(window, "ENTER");
            window.KeyTextInput("*.cs diff=");
            Ui.Run(window, AppActions.Complete);
            Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("csharp") && window.Assist.CompletionLabels.Contains("mine"),
                () => $"diff= lists {string.Join(", ", window.Assist.CompletionLabels)}, not git's own drivers and the repository's");
            window.KeyTextInput("csh");
            Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "csharp", () => $"diff=csh lists {string.Join(", ", window.Assist.CompletionLabels)} first");
            Ui.Press(window, "ENTER");
            Assert.EndsWith("\n*.cs diff=csharp\n", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

            IEnumerable<string> Marked() => docs.Markers.Select(m => $"{docs.Text.Snapshot.GetText(m.Range.Start, m.Range.Length)} = {m.Message}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>New Item and Add lead a Windows Forms project's with its form and user control, a WPF project's with
    /// its window, page, user control and resource dictionary, each with none of the other's, a console app's and its
    /// Class/Interface (the C# types alone) with none. A form made by either writes its code and designer file in the folder's
    /// namespace, builds, and one Undo takes both away; a WPF window (braces asked, implicit usings and nullable off) is braced
    /// with its usings, and builds. The solution's Add ends greyed, saying a project's items come from its row.</summary>
    private void A_Windows_Forms_projects_form_and_a_WPF_projects_window_come_first_in_their_own_projects_alone_every_way_of_making_a_form_writes_its_designer_file_and_one_Undo_takes_each_away()
    {
        string root = PathNames.Canonical(place);
        string forms = Path.Combine(root, "Shop.Forms");
        string wpf = Path.Combine(root, "Shop.Wpf");
        TestFolders.Write(root, "Shop.Tool/Shop.Tool.csproj", TestProjects.Console());
        TestFolders.Write(root, "Shop.Tool/Program.cs", "System.Console.WriteLine();\n");
        Directory.CreateDirectory(forms);
        Directory.CreateDirectory(wpf);
        WpfApp.Project(forms, "Shop.Forms", forms: true, "<EnableWindowsTargeting>true</EnableWindowsTargeting>");
        WpfApp.Project(wpf, "Shop.Wpf", forms: false, "<EnableWindowsTargeting>true</EnableWindowsTargeting>", "<ImplicitUsings>disable</ImplicitUsings>", "<Nullable>disable</Nullable>");
        TestFolders.Write(forms, "Program.cs", "namespace Shop.Forms;\n\ninternal static class Program\n{\n    [STAThread]\n    private static void Main() => Application.Run(new Form());\n}\n");
        TestFolders.Write(wpf, "Program.cs", "using System;\n\nnamespace Shop.Wpf\n{\n    internal static class Program\n    {\n        [STAThread]\n        private static void Main()\n        {\n        }\n    }\n}\n");
        TestFolders.Write(wpf, ".editorconfig", "[*.cs]\ncsharp_style_namespace_declarations = block_scoped\n");
        TestFolders.Write(root, "Shop.slnx", "<Solution>\n  <Project Path=\"Shop.Forms/Shop.Forms.csproj\" />\n  <Project Path=\"Shop.Tool/Shop.Tool.csproj\" />\n  <Project Path=\"Shop.Wpf/Shop.Wpf.csproj\" />\n</Solution>\n");
        MainWindow window = Ui.OpenFolder(place, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Projects.Count == 3 && window.Projects.All(p => p.Evaluated is not null), "the three projects evaluated", TimeSpan.FromMinutes(3));
            string[] wpfItems = [.. OwnTemplates.WpfItems];
            string[] formsItems = [.. OwnTemplates.WindowsFormsItems];
            string[] desktop = [.. OwnTemplates.All.Where(t => t.Own!.OfKind).Select(t => t.Titled.Shown)];

            Ui.ClickRow(window, Row(window, NodeKind.Project, "Shop.Tool"));
            Assert.True(window.Perform(AppActions.NewType), $"Class/Interface did not run on the console app: {window.Status}");
            NamePopup types = Assert.IsType<NamePopup>(window.Popup);
            Assert.True(types.Kinds.SequenceEqual(MainWindow.TypeKinds), $"Class/Interface in a console app offers [{string.Join(", ", types.Kinds)}], not the C# types alone");
            Ui.Press(window, "ESCAPE");
            Ui.RightClick(Ui.Row(window.ExplorerView, Row(window, NodeKind.Project, "Shop.Tool")));
            string[] tools = [.. NewKinds(window)];
            Assert.True(!tools.Intersect(desktop).Any(), $"A console app's Add offers [{string.Join(", ", tools)}], a desktop project's items among them");

            Ui.ClickRow(window, Row(window, NodeKind.Project, "Shop.Forms"));
            Ui.Run(window, AppActions.NewItem);
            NewItemDialog dialog = Opened(window);
            Assert.True(dialog.Listed.Take(2).Select(t => t.ShortName).SequenceEqual(formsItems) && !dialog.Listed.Any(t => wpfItems.Contains(t.ShortName))
                && dialog.Listed[0].Titled.Shown == TemplateWords.DesktopItemName("Form").Shown,
                $"A Windows Forms project's New Item lists [{string.Join(", ", dialog.Listed.Take(6).Select(t => $"{t.ShortName} {t.Titled.Shown}"))}], not its form and user control first and no WPF item");
            dialog.ItemName = "OrderForm";
            Ui.Settle();
            Created(window, dialog, "the form");
            string code = Path.Combine(forms, "OrderForm.cs");
            string design = Path.Combine(forms, "OrderForm.Designer.cs");
            Assert.True(File.ReadAllText(code).Contains("namespace Shop.Forms;\n\npublic partial class OrderForm : Form", StringComparison.Ordinal)
                && File.ReadAllText(design).Contains("partial class OrderForm", StringComparison.Ordinal) && File.ReadAllText(design).Contains("Text = \"OrderForm\";", StringComparison.Ordinal),
                $"The form made is not the folder's form with its designer file:\n{File.ReadAllText(code)}\n{(File.Exists(design) ? File.ReadAllText(design) : "(no designer file)")}");
            Assert.Equal(code, window.EditorArea.Active?.Path);
            Built(Path.Combine(forms, "Shop.Forms.csproj"));
            Undone(window, code);
            Assert.False(File.Exists(design), "One Undo left the form's designer file behind");

            Ui.RightClick(Ui.Row(window.ExplorerView, Row(window, NodeKind.Project, "Shop.Forms")));
            string[] kinds = [.. NewKinds(window)];
            Assert.True(kinds.SequenceEqual([.. MainWindow.TypeKinds, TemplateWords.DesktopItemName("Form").Shown, TemplateWords.DesktopItemName("FormsUserControl").Shown]),
                $"A Windows Forms project's Add offers [{string.Join(", ", kinds)}], not the C# types, then its form and user control");
            // Named with the folder it goes in, as a class is.
            string invoice = Path.Combine(forms, "Sales", "InvoiceForm.cs");
            string invoiceDesign = Path.Combine(forms, "Sales", "InvoiceForm.Designer.cs");
            Ui.ChooseFromRowMenu(window, Row(window, NodeKind.Project, "Shop.Forms"), "Add", WindowWords.KindInMenu(TemplateWords.DesktopItemName("Form")).Shown);
            window.KeyTextInput("Sales/InvoiceForm");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => File.Exists(invoice) && window.ItemAdded is { IsCompleted: true }, () => $"Add's form to be added: {window.Status}");
            Assert.Null(Ui.Await(window.ItemAdded!, "Add's form to be added"));
            Assert.True(File.Exists(invoice) && File.Exists(invoiceDesign) && File.ReadAllText(invoiceDesign).Contains("partial class InvoiceForm", StringComparison.Ordinal),
                $"Add's form is not its code with its designer file: [{string.Join(", ", Directory.EnumerateFiles(forms, "Invoice*", SearchOption.AllDirectories).Select(Path.GetFileName))}]");
            Undone(window, invoice);
            Assert.False(File.Exists(invoiceDesign), "One Undo left Add's form's designer file behind");

            Ui.ClickRow(window, Row(window, NodeKind.Project, "Shop.Wpf"));
            Ui.Run(window, AppActions.NewItem);
            dialog = Opened(window);
            Assert.True(dialog.Listed.Take(4).Select(t => t.ShortName).SequenceEqual(wpfItems) && !dialog.Listed.Any(t => formsItems.Contains(t.ShortName)),
                $"A WPF project's New Item lists [{string.Join(", ", dialog.Listed.Take(6).Select(t => t.ShortName))}], not its window, page, user control and resource dictionary first and no form");
            dialog.ItemName = "OrderWindow";
            Ui.Settle();
            Created(window, dialog, "the window");
            string xaml = Path.Combine(wpf, "OrderWindow.xaml");
            string behind = Path.Combine(wpf, "OrderWindow.xaml.cs");
            Assert.True(File.ReadAllText(xaml).Contains("x:Class=\"Shop.Wpf.OrderWindow\"", StringComparison.Ordinal)
                && File.ReadAllText(behind).Contains("using System.Windows;\n\nnamespace Shop.Wpf\n{\n    public partial class OrderWindow : Window", StringComparison.Ordinal),
                $"The window made is not the folder's window with its code-behind in braces:\n{File.ReadAllText(xaml)}\n{(File.Exists(behind) ? File.ReadAllText(behind) : "(no code-behind)")}");
            Assert.Equal(xaml, window.EditorArea.Active?.Path);
            Built(Path.Combine(wpf, "Shop.Wpf.csproj"));

            Ui.RightClick(Ui.Row(window.ExplorerView, Row(window, NodeKind.Solution, "Shop")));
            MenuItem? last = NewKindItems(window).LastOrDefault();
            Assert.True(last is { IsEnabled: false } && (string?)last.Header == WindowWords.ProjectItemsInMenu.Shown && Ui.WordsOf(last, ToolTip.TipProperty) == WindowWords.ProjectItemsFromRow.Shown,
                $"The solution's Add ends with {last?.Header} ({(last?.IsEnabled == false ? "greyed" : "offered")}), not greyed Project Items saying a project's items come from its row");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The kinds of file Add begins with on the row whose menu is open, each without the "…" it ends in, its menu closed
    /// after.</summary>
    private static IEnumerable<string> NewKinds(MainWindow window) => NewKindItems(window).Select(i => ((string)i.Header!).TrimEnd('…'));

    /// <summary>The items of those kinds: what stands in Add before New Item, a solution's own aside.</summary>
    private static List<MenuItem> NewKindItems(MainWindow window)
    {
        ContextMenu menu = window.ExplorerView.OpenMenu ?? throw new Xunit.Sdk.XunitException("A right-click opened no menu");
        MenuItem add = menu.Items.OfType<MenuItem>().Single(i => (string?)i.Header == "Add");
        string[] others = [.. ((string[])[AppActions.NewProject, AppActions.AddAspireOrchestration, AppActions.NewSolutionFolder, AppActions.AddExistingProject, AppActions.AddDockerCompose]).Select(a => window.Actions[a]!.Title.Shown)];
        List<MenuItem> kinds = [.. add.Items.OfType<MenuItem>().TakeWhile(i => (string?)i.Header != window.Actions[AppActions.NewItem]!.Title.Shown).Where(i => !others.Contains((string?)i.Header))];
        menu.Close();
        Ui.Settle();
        return kinds;
    }

    /// <summary>A solution of one web project, Shop.Api, with a controller in Controllers or a Blazor page in Components;
    /// its folder.</summary>
    private string WebProject(bool controllers)
    {
        TestFolders.Write(place, "Shop.slnx", "<Solution>\n  <Project Path=\"Shop.Api/Shop.Api.csproj\" />\n</Solution>\n");
        TestFolders.Write(place, "Shop.Api/Shop.Api.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>", "<Nullable>enable</Nullable>"));
        TestFolders.Write(place, "Shop.Api/Program.cs",
            "WebApplicationBuilder builder = WebApplication.CreateBuilder(args);\nbuilder.Services.AddControllers();\nWebApplication app = builder.Build();\napp.MapControllers();\napp.Run();\n");
        if (controllers)
        {
            TestFolders.Write(place, "Shop.Api/Controllers/PingController.cs",
                "using Microsoft.AspNetCore.Mvc;\n\nnamespace Shop.Api.Controllers;\n\n[ApiController]\n[Route(\"ping\")]\npublic class PingController : ControllerBase\n{\n    [HttpGet]\n    public string Get() => \"pong\";\n}\n");
        }
        return Path.Combine(PathNames.Canonical(place), "Shop.Api");
    }

    /// <summary>The New Item dialog an action opened, once its templates are read.</summary>
    private static NewItemDialog Opened(MainWindow window)
    {
        Ui.WaitFor(() => window.OwnedWindows.OfType<NewItemDialog>().Any(d => d.IsVisible), "New Item to open");
        NewItemDialog dialog = window.OwnedWindows.OfType<NewItemDialog>().Single(d => d.IsVisible);
        Ui.WaitFor(() => dialog.TemplatesRead.IsCompleted, "dotnet new's templates to be read", TimeSpan.FromMinutes(3));
        Assert.True(dialog.Problem is null, $"The templates could not be read: {dialog.Problem}");
        return dialog;
    }

    /// <summary>Create, as its button does, then what it made added to the window, failing with why when it was not.</summary>
    private static void Created(MainWindow window, NewItemDialog dialog, string what)
    {
        Ui.Click(dialog.CreateButton);
        Ui.WaitFor(() => !dialog.IsVisible || dialog.Problem is not null, $"dotnet new to make {what}", TimeSpan.FromMinutes(3));
        Assert.True(dialog.Problem is null, $"{what} was not made: {dialog.Problem}");
        Ui.WaitFor(() => window.ItemAdded is { IsCompleted: true }, $"{what} to be added: {window.Status}");
        Assert.Null(Ui.Await(window.ItemAdded!, $"{what} to be added"));
    }

    /// <summary>One Undo in the Solution view takes the file made away, closing its tab.</summary>
    private static void Undone(MainWindow window, string made)
    {
        window.Confirm = (_, _, _) => Task.FromResult(true);
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Kind == NodeKind.Solution));
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => !File.Exists(made), $"Undo to take {Path.GetFileName(made)} away: {window.Status}");
        Assert.DoesNotContain(window.EditorArea.Documents, d => d.Path == made);
    }

    /// <summary>A project built with the .NET command line, as a person would check it.</summary>
    private static void Built(string project)
    {
        ChildResult built = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", project, "-nologo", "-v:q"]), limit: Restore.Limit.Scaled())),
            $"{Path.GetFileName(project)}'s build", Restore.Limit.Scaled() + TestFolders.Spare);
        Assert.True(built.Succeeded, $"{Path.GetFileName(project)} does not build with the controller made:\n{built.Output}{built.Error}");
    }

    private static ExplorerNode Row(MainWindow window, NodeKind kind, string name) =>
        window.ExplorerView.Tree.Rows.FirstOrDefault(r => r.Kind == kind && r.Name == name)
        ?? throw new InvalidOperationException($"The Explorer shows no {kind} {name}: [{string.Join(", ", window.ExplorerView.Tree.Rows.Select(r => r.Name))}]");
}
