using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Workspace;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>A rename started in XAML renames everywhere, and what the MVVM Toolkit makes of a field follows its rename, on an
/// app from Avalonia's template whose view model uses the toolkit (its package from the package cache, its generators
/// running in the language server): Rename on a binding renames the view model's property, its C# uses and every other
/// binding, one step of Undo taking it all back; Rename on an <c>[ObservableProperty]</c> field renames its property's C#
/// uses, its OnXChanged and the bindings to it, and Rename on such a binding renames the field so it makes the name typed;
/// Rename on a <c>[RelayCommand]</c> method renames its command's and cancel command's uses, and Rename on a binding to the
/// cancel command renames the method.</summary>
public sealed class XamlRenameTests : IClassFixture<XamlRenameTests.Shop>
{
    private const string ViewModel = """
        using CommunityToolkit.Mvvm.ComponentModel;

        namespace Shop.ViewModels;

        public partial class MainViewModel : ObservableObject
        {
            public string Greeting { get; set; } = "Hello";

            [ObservableProperty]
            private string _offer = "Tea";

            public int Changes { get; private set; }

            partial void OnOfferChanged(string value)
            {
                Changes++;
            }
        }

        """;

    private const string Reader = """
        namespace Shop.ViewModels;

        public static class Reader
        {
            public static string Read(MainViewModel model) => model.Greeting + " " + model.Offer;
        }

        """;

    private const string Window = """
        <Window xmlns="https://github.com/avaloniaui"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                xmlns:vm="using:Shop.ViewModels"
                xmlns:views="using:Shop.Views"
                x:Class="Shop.MainWindow"
                x:DataType="vm:MainViewModel">
            <StackPanel>
                <TextBlock Text="{Binding Greeting}" />
                <TextBlock Text="{Binding Offer}" />
                <views:Card />
            </StackPanel>
        </Window>

        """;

    private const string Card = """
        <UserControl xmlns="https://github.com/avaloniaui"
                     xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                     xmlns:vm="using:Shop.ViewModels"
                     x:Class="Shop.Views.Card"
                     x:DataType="vm:MainViewModel">
            <StackPanel>
                <TextBlock Text="{Binding Greeting}" />
                <TextBlock Text="{Binding Offer}" />
            </StackPanel>
        </UserControl>

        """;

    private const string CardCode = """
        using Avalonia.Controls;

        namespace Shop.Views;

        public partial class Card : UserControl
        {
            public Card()
            {
                InitializeComponent();
            }
        }

        """;

    private readonly Shop shop;

    public XamlRenameTests(Shop shop)
    {
        this.shop = shop;
        shop.Reset();
    }

    private string ViewModelPath => shop.PathOf("ViewModels/MainViewModel.cs");

    private string ReaderPath => shop.PathOf("ViewModels/Reader.cs");

    private string CardPath => shop.PathOf("Views/Card.axaml");

    /// <summary>A rename from a binding renames the view model's property, its C# uses and every other binding as one
    /// step of Undo, refused where a use stands past where a view was read; and the MVVM Toolkit's ObservableProperty
    /// field and RelayCommand method renamed with the names it makes of them.</summary>
    [AvaloniaFact]
    public void A_rename_from_a_binding_or_the_toolkits_names_reaches_the_csharp_and_every_binding_as_one_step_of_undo()
    {
        Flow.StepApart("Rename on a binding renames the view model's property, its C# uses and every other binding as one step of Undo", () => new XamlRenameTests(shop), t => t.Rename_on_a_binding_renames_the_view_models_property_its_csharp_uses_and_every_other_binding_as_one_step_of_undo());
        Flow.StepApart("a rename whose use stands past where a view was read is refused and renames nothing", () => new XamlRenameTests(shop), t => t.A_rename_whose_use_stands_past_where_a_view_was_read_is_refused_and_renames_nothing());
        Flow.StepApart("renaming an ObservableProperty field renames its property's uses and change method, and a binding to its property renames the field", () => new XamlRenameTests(shop), t => t.Renaming_an_ObservableProperty_field_renames_its_propertys_uses_and_change_method_and_a_binding_to_its_property_renames_the_field());
        Flow.StepApart("renaming a RelayCommand method renames its command's and cancel command's uses, and a binding to the cancel command renames the method", () => new XamlRenameTests(shop), t => t.Renaming_a_RelayCommand_method_renames_its_command_and_cancel_commands_uses_and_a_binding_to_the_cancel_command_renames_the_method());
        Flow.StepApart("a type renamed from its constructor, its finalizer, a place making one or its record's parameters renames the XAML naming it", () => new XamlRenameTests(shop), t => t.A_type_renamed_from_its_constructor_its_finalizer_a_place_making_one_or_its_records_parameters_renames_the_xaml_naming_it());
        Flow.StepApart("a file renamed in the Solution view with its type renames the XAML naming the type", () => new XamlRenameTests(shop), t => t.A_file_renamed_in_the_solution_view_with_its_type_renames_the_xaml_naming_the_type());
        Flow.StepApart("a code action renaming a type renames the XAML naming it", () => new XamlRenameTests(shop), t => t.A_code_action_renaming_a_type_renames_the_xaml_naming_it());
        Flow.StepApart("a code action renaming a property, a toolkit's field or a handler renames the XAML naming it, but not where an overload keeps the name", () => new XamlRenameTests(shop), t => t.A_code_action_renaming_a_member_renames_the_xaml_naming_it_but_not_where_an_overload_keeps_the_name());
        Flow.StepApart("an edit trading two types' names or two members' is no rename", () => new XamlRenameTests(shop), t => t.An_edit_trading_two_types_names_or_two_members_is_no_rename());
        Flow.StepApart("a copy's type renamed leaves the XAML naming the original's", () => new XamlRenameTests(shop), t => t.A_copys_type_renamed_leaves_the_xaml_naming_the_originals());
        Flow.StepApart("a view model and a view's class moved to another namespace take the XAML naming them along, and the project builds", () => new XamlRenameTests(shop), t => t.A_view_model_and_a_views_class_moved_to_another_namespace_take_the_xaml_naming_them_along_and_the_project_builds());
    }

    /// <summary>A view model moved to another namespace has every view that names it follow, one that names a type left behind too by a
    /// prefix of its own; a view's class moved takes its x:Class and the element made of it along; Undo takes a move back whole (#4112).</summary>
    private void A_view_model_and_a_views_class_moved_to_another_namespace_take_the_xaml_naming_them_along_and_the_project_builds()
    {
        const string Both = "xmlns:vm=\"using:Shop.ViewModels\"";
        string people = Card.Replace("Shop.Views.Card", "Shop.Views.PeopleCard", StringComparison.Ordinal)
            .Replace("<StackPanel>", "<StackPanel>\n        <TextBlock Text=\"{x:Static vm:Person.Title}\" />", StringComparison.Ordinal);
        shop.Write([("ViewModels/Person.cs", "namespace Shop.ViewModels;\n\npublic static class Person\n{\n    public static string Title => \"Person\";\n}\n"),
            ("Views/PeopleCard.axaml", people), ("Views/PeopleCard.axaml.cs", CardCode.Replace("Card", "PeopleCard", StringComparison.Ordinal))]);
        MainWindow window = shop.Open(ViewModelPath);
        RefactoringDialogsTests.Answer(window);

        XamlTests.MoveToNamespace(window, "class MainView", "Shop.Models");
        string Read(string file) => File.ReadAllText(shop.PathOf(file));
        Assert.Equal(Window.Replace(Both, "xmlns:vm=\"using:Shop.Models\"", StringComparison.Ordinal), Read("MainWindow.axaml"));
        Assert.Equal(Card.Replace(Both, "xmlns:vm=\"using:Shop.Models\"", StringComparison.Ordinal), File.ReadAllText(CardPath));
        string followed = people.Replace(Both, Both + "\n             xmlns:models=\"using:Shop.Models\"", StringComparison.Ordinal).Replace("vm:MainViewModel", "models:MainViewModel", StringComparison.Ordinal);
        Assert.Equal(followed, Read("Views/PeopleCard.axaml"));

        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllText(CardPath) == Card && Read("Views/PeopleCard.axaml") == people, () => $"Undo to put the views back: {window.Status}\n{File.ReadAllText(CardPath)}");
        XamlTests.MoveToNamespace(window, "class MainView", "Shop.Models");

        window.OpenFile(shop.PathOf("Views/Card.axaml.cs"));
        Ui.Settle();
        XamlTests.MoveToNamespace(window, "class Car", "Shop.Controls");
        Assert.Contains("x:Class=\"Shop.Controls.Card\"", File.ReadAllText(CardPath), StringComparison.Ordinal);
        Assert.Contains("xmlns:views=\"using:Shop.Controls\"", Read("MainWindow.axaml"), StringComparison.Ordinal);
        CodeBehindRenameTests.Builds(window, shop.Folder, "its view model and a view moved to other namespaces");
        window.Close();
    }

    /// <summary>Rename on a binding's property in a view hands over to C#'s: the view model's property, its use in another C#
    /// file and the other view's binding follow, the view model's file never opened in a tab, and one Undo takes it all back.</summary>
    private void Rename_on_a_binding_renames_the_view_models_property_its_csharp_uses_and_every_other_binding_as_one_step_of_undo()
    {
        MainWindow window = shop.Open(shop.PathOf("MainWindow.axaml"));
        OpenDocument view = window.EditorArea.Active!;

        XamlTests.RenameInCode(window, "{Binding Greet", "Salutation");

        Ui.WaitFor(() => File.ReadAllText(ViewModelPath).Contains("public string Salutation { get; set; }", StringComparison.Ordinal),
            () => $"the view model's property renamed from its binding: {window.Status}\n{File.ReadAllText(ViewModelPath)}");
        Assert.Contains("{Binding Salutation}", view.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal(Reader.Replace("model.Greeting", "model.Salutation", StringComparison.Ordinal), File.ReadAllText(ReaderPath));
        Assert.Equal(Card.Replace("{Binding Greeting}", "{Binding Salutation}", StringComparison.Ordinal), File.ReadAllText(CardPath));
        Assert.DoesNotContain(window.EditorArea.Documents, d => d.Name == "MainViewModel.cs");
        Assert.Equal("Renamed in 4 files", window.Status);

        List<string> asked = [];
        window.Confirm = (_, text, _) =>
        {
            asked.Add(text);
            return Task.FromResult(true);
        };
        Ui.Run(window, EditorActions.Undo);
        Ui.Settle();
        Assert.True(asked.Count == 1 && asked[0].StartsWith("Undo Rename Greeting to Salutation? It changes ", StringComparison.Ordinal), $"Undo asked {string.Join(" | ", asked)}");
        Ui.WaitFor(() => File.ReadAllText(ViewModelPath) == ViewModel, () => $"Undo to put the view model back: {window.Status}\n{File.ReadAllText(ViewModelPath)}");
        Assert.Equal(Reader, File.ReadAllText(ReaderPath));
        Assert.Equal(Card, File.ReadAllText(CardPath));
        Assert.Equal(Window, view.Text.Snapshot.ToString());
        window.Close();
    }

    /// <summary>A view nested past what Passenger reads, its one binding to the property past where reading stopped: renaming
    /// the property is refused saying so, as that use would go unseen, and nothing is renamed.</summary>
    private void A_rename_whose_use_stands_past_where_a_view_was_read_is_refused_and_renames_nothing()
    {
        string deep = "<UserControl xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" "
            + "xmlns:vm=\"using:Shop.ViewModels\" x:Class=\"Shop.Views.Deep\" x:DataType=\"vm:MainViewModel\">\n"
            + string.Concat(Enumerable.Repeat("<Border>", 300)) + "<TextBlock Text=\"{Binding Greeting}\" />" + string.Concat(Enumerable.Repeat("</Border>", 300))
            + "\n</UserControl>\n";
        shop.Write([("Views/Deep.axaml", deep)]);
        MainWindow window = shop.Open(ViewModelPath);
        OpenDocument model = window.EditorArea.Active!;

        XamlTests.RenameInCode(window, "public string Greet", "Salutation");

        Ui.WaitFor(() => window.Status?.Contains("Deep.axaml is nested too deeply for Passenger to read whole", StringComparison.Ordinal) == true,
            () => $"the rename refused for the view read in part: {window.Status}");
        Assert.Equal(ViewModel, model.Text.Snapshot.ToString());
        Assert.Equal((Reader, Card, deep), (File.ReadAllText(ReaderPath), File.ReadAllText(CardPath), File.ReadAllText(shop.PathOf("Views/Deep.axaml"))));
        window.Close();
    }

    /// <summary>Rename on an <c>[ObservableProperty]</c> field renames what the toolkit makes of it, which Roslyn's rename of the
    /// field alone leaves: its property's use in another C# file, the code's own OnXChanged, and both views' bindings; then
    /// Rename on such a binding renames the field, keeping its underscore, so its property is the name typed.</summary>
    private void Renaming_an_ObservableProperty_field_renames_its_propertys_uses_and_change_method_and_a_binding_to_its_property_renames_the_field()
    {
        MainWindow window = shop.Open(ViewModelPath);
        OpenDocument model = window.EditorArea.Active!;

        XamlTests.RenameInCode(window, "private string _off", "_deal");

        Ui.WaitFor(() => File.ReadAllText(ReaderPath).Contains("model.Deal", StringComparison.Ordinal),
            () => $"the field's property's C# use renamed with it: {window.Status}\n{File.ReadAllText(ReaderPath)}");
        string renamed = model.Text.Snapshot.ToString();
        Assert.Contains("private string _deal = \"Tea\";", renamed, StringComparison.Ordinal);
        Assert.Contains("partial void OnDealChanged(string value)", renamed, StringComparison.Ordinal);
        Assert.Contains("{Binding Deal}", File.ReadAllText(CardPath), StringComparison.Ordinal);
        Assert.Contains("{Binding Deal}", File.ReadAllText(shop.PathOf("MainWindow.axaml")), StringComparison.Ordinal);

        window.OpenFile(CardPath);
        Ui.Settle();
        XamlTests.RenameInCode(window, "{Binding De", "Bargain");

        Ui.WaitFor(() => model.Text.Snapshot.ToString().Contains("private string _bargain = \"Tea\";", StringComparison.Ordinal),
            () => $"the field renamed from a binding to its property: {window.Status}\n{model.Text.Snapshot}");
        Assert.Contains("partial void OnBargainChanged(string value)", model.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Contains("model.Bargain", File.ReadAllText(ReaderPath), StringComparison.Ordinal);
        Assert.Contains("{Binding Bargain}", window.EditorArea.Active!.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Contains("{Binding Bargain}", File.ReadAllText(shop.PathOf("MainWindow.axaml")), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>Rename on a <c>[RelayCommand(IncludeCancelCommand = true)]</c> method renames what the toolkit makes of it, which
    /// Roslyn's rename of the method alone leaves: the C# uses and bindings of both its commands, so the code goes on
    /// compiling; then Rename on a binding to the cancel command renames the method, keeping its Async.</summary>
    private void Renaming_a_RelayCommand_method_renames_its_command_and_cancel_commands_uses_and_a_binding_to_the_cancel_command_renames_the_method()
    {
        shop.Write([("ViewModels/Loader.cs", Loader), ("ViewModels/Starter.cs", Starter), ("Views/LoadCard.axaml", LoadCard), ("Views/LoadCard.axaml.cs", LoadCardCode)]);
        string starter = shop.PathOf("ViewModels/Starter.cs");
        string view = shop.PathOf("Views/LoadCard.axaml");
        MainWindow window = shop.Open(shop.PathOf("ViewModels/Loader.cs"));
        OpenDocument model = window.EditorArea.Active!;

        XamlTests.RenameInCode(window, "async Task Loa", "RefreshAsync");

        Ui.WaitFor(() => File.ReadAllText(starter).Contains("loader.RefreshCancelCommand", StringComparison.Ordinal),
            () => $"the cancel command's C# use renamed with the method: {window.Status}\n{File.ReadAllText(starter)}");
        Assert.Contains("private async Task RefreshAsync(", model.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Contains("loader.RefreshCommand", File.ReadAllText(starter), StringComparison.Ordinal);
        Assert.Contains("{Binding RefreshCommand}", File.ReadAllText(view), StringComparison.Ordinal);
        Assert.Contains("{Binding RefreshCancelCommand}", File.ReadAllText(view), StringComparison.Ordinal);

        window.OpenFile(view);
        Ui.Settle();
        XamlTests.RenameInCode(window, "{Binding RefreshCan", "ReloadCancelCommand");

        Ui.WaitFor(() => model.Text.Snapshot.ToString().Contains("private async Task ReloadAsync(", StringComparison.Ordinal),
            () => $"the method renamed from a binding to its cancel command: {window.Status}\n{model.Text.Snapshot}");
        Assert.Contains("loader.ReloadCommand", File.ReadAllText(starter), StringComparison.Ordinal);
        Assert.Contains("loader.ReloadCancelCommand", File.ReadAllText(starter), StringComparison.Ordinal);
        Assert.Contains("{Binding ReloadCancelCommand}", window.EditorArea.Active!.Text.Snapshot.ToString(), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>Rename at a constructor's name, a finalizer's or a type's where one is made renames the type (#3750), as at
    /// its declaration, one with no constructor written or a record's own among them: the view making and naming it
    /// follows, one Undo putting both back.</summary>
    private void A_type_renamed_from_its_constructor_its_finalizer_a_place_making_one_or_its_records_parameters_renames_the_xaml_naming_it()
    {
        shop.Write([("ViewModels/People.cs", People), ("Views/PeopleCard.axaml", PeopleCard), ("Views/PeopleCard.axaml.cs", PeopleCardCode)]);
        string view = shop.PathOf("Views/PeopleCard.axaml");
        MainWindow window = shop.Open(shop.PathOf("ViewModels/People.cs"));
        OpenDocument code = window.EditorArea.Active!;
        window.Confirm = (_, _, _) => Task.FromResult(true);

        XamlTests.RenameInCode(window, "public Per", "Human");
        Assert.True(File.ReadAllText(view) == PeopleCard.Replace("vm:Person", "vm:Human", StringComparison.Ordinal),
            $"the view making a Person kept its old name once renamed from its constructor ({window.Status}):\n{File.ReadAllText(view)}");
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllText(view) == PeopleCard && code.Text.Snapshot.ToString() == People,
            () => $"one Undo to put the constructor's rename back in both files ({window.Status}):\n{File.ReadAllText(view)}\n{code.Text.Snapshot}");

        (string At, string Old, string Name)[] renames =
        [
            ("static Per", "Person", "Being"), ("~Bei", "Being", "Folk"), ("=> new Fol", "Folk", "Soul"), ("=> new Pe", "Pet", "Animal"), ("=> new Bad", "Badge", "Label"),
        ];
        string written = PeopleCard;
        foreach ((string at, string old, string name) in renames)
        {
            XamlTests.RenameInCode(window, at, name);
            written = written.Replace($"vm:{old}", $"vm:{name}", StringComparison.Ordinal);
            Assert.True(File.ReadAllText(view) == written, $"the view naming {old} did not follow its rename to {name} begun at \"{at}\" ({window.Status}):\n{File.ReadAllText(view)}");
        }
        window.Close();
    }

    /// <summary>A C# file renamed in the Solution view, the type it is named after with it, renames the view's elements,
    /// x:DataType and x:Type naming the type, as Rename at the type does, all one step of Undo there (#3750).</summary>
    private void A_file_renamed_in_the_solution_view_with_its_type_renames_the_xaml_naming_the_type()
    {
        shop.Write([("ViewModels/Person.cs", Person), ("Views/PeopleCard.axaml", PersonCard), ("Views/PeopleCard.axaml.cs", PeopleCardCode)]);
        string view = shop.PathOf("Views/PeopleCard.axaml");
        MainWindow window = shop.Open(ReaderPath);
        window.Confirm = (_, _, _) => Task.FromResult(true);

        CodeBehindRenameTests.RenameInSolutionView(window, shop.PathOf("ViewModels/Person.cs"), "Human", "Person");
        Assert.Equal(Person.Replace("Person", "Human", StringComparison.Ordinal), File.ReadAllText(shop.PathOf("ViewModels/Human.cs")));
        Assert.True(File.ReadAllText(view) == PersonCard.Replace("vm:Person", "vm:Human", StringComparison.Ordinal),
            $"the view naming Person kept its old name once Person.cs was renamed with it ({window.Status}):\n{File.ReadAllText(view)}");

        CodeBehindRenameTests.UndoInSolutionView(window, shop.PathOf("ViewModels/Human.cs"));
        Assert.True(File.ReadAllText(view) == PersonCard && File.ReadAllText(shop.PathOf("ViewModels/Person.cs")) == Person,
            $"one Undo did not put the file, its type and the view back ({window.Status}):\n{File.ReadAllText(view)}");
        window.Close();
    }

    /// <summary>Show Fixes' Fix name violation at a type's name, and the server's Rename type to match its file, rename the
    /// view's uses of the type with it, in a view open or not, in one step of Undo (#3750).</summary>
    private void A_code_action_renaming_a_type_renames_the_xaml_naming_it()
    {
        string lower = Person.Replace("Person", "person", StringComparison.Ordinal);
        string card = PersonCard.Replace("vm:Person", "vm:person", StringComparison.Ordinal);
        shop.Write([("ViewModels/Human.cs", lower), ("Views/PeopleCard.axaml", card), ("Views/PeopleCard.axaml.cs", PeopleCardCode)]);
        string view = shop.PathOf("Views/PeopleCard.axaml");
        MainWindow window = shop.Open(shop.PathOf("ViewModels/Human.cs"));
        OpenDocument code = window.EditorArea.Active!;
        window.Confirm = (_, _, _) => Task.FromResult(true);

        TypeRenameTests.ContextAction(window, "class per", "Fix name violation: Person");
        Ui.WaitFor(() => code.Text.Snapshot.ToString() == Person, () => $"the fix to rename the type: {window.Status}\n{code.Text.Snapshot}");
        Ui.Settle();
        Assert.True(File.ReadAllText(view) == PersonCard, $"the view naming person kept its old name once a fix renamed it Person ({window.Status}):\n{File.ReadAllText(view)}");
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllText(view) == card && code.Text.Snapshot.ToString() == lower,
            () => $"one Undo to put the fix's rename back in both files ({window.Status}):\n{File.ReadAllText(view)}\n{code.Text.Snapshot}");

        window.OpenFile(view);
        OpenDocument shown = window.EditorArea.Active!;
        window.OpenFile(code.Path);
        Ui.Settle();
        TypeRenameTests.ContextAction(window, "class per", "Rename type to Human");
        Ui.WaitFor(() => code.Text.Snapshot.ToString().Contains("class Human", StringComparison.Ordinal), () => $"the action to rename the type as its file: {window.Status}\n{code.Text.Snapshot}");
        Ui.Settle();
        Assert.True(shown.Text.Snapshot.ToString() == PersonCard.Replace("vm:Person", "vm:Human", StringComparison.Ordinal),
            $"the open view naming person kept its old name once an action renamed it Human ({window.Status}):\n{shown.Text.Snapshot}");
        window.Close();
    }

    /// <summary>Fix name violation at a property renames a view's binding and compiled binding to it, in one step of Undo with
    /// the C#; at a field the MVVM Toolkit makes a property of, that property's bindings and C# uses; and at a code-behind's
    /// handler the event naming it, but not where an overload goes on having the name (#3750).</summary>
    private void A_code_action_renaming_a_member_renames_the_xaml_naming_it_but_not_where_an_overload_keeps_the_name()
    {
        shop.Write([(".editorconfig", TextFields), ("ViewModels/Owner.cs", Owner), ("Views/OwnerCard.axaml", OwnerCard), ("Views/OwnerCard.axaml.cs", OwnerCardCode),
            ("Till.cs", Till)]);
        string view = shop.PathOf("Views/OwnerCard.axaml");
        MainWindow window = shop.Open(shop.PathOf("ViewModels/Owner.cs"));
        OpenDocument model = window.EditorArea.Active!;
        window.Confirm = (_, _, _) => Task.FromResult(true);

        Fix(null, "string gree", "greeting", "Greeting");
        string bound = OwnerCard.Replace("Binding greeting}", "Binding Greeting}", StringComparison.Ordinal);
        Assert.True(File.ReadAllText(view) == bound, $"the bindings to greeting kept its old name once a fix renamed it Greeting ({window.Status}):\n{File.ReadAllText(view)}");
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllText(view) == OwnerCard && model.Text.Snapshot.ToString() == Owner,
            () => $"one Undo to put the property and its bindings back ({window.Status}):\n{File.ReadAllText(view)}\n{model.Text.Snapshot}");

        Fix(ViewModelPath, "string _off", "_offer", "_offerText");
        Assert.Contains("OnOfferTextChanged(", window.EditorArea.Active!.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal((Reader.Replace("model.Offer", "model.OfferText", StringComparison.Ordinal), Card.Replace("{Binding Offer}", "{Binding OfferText}", StringComparison.Ordinal)),
            (File.ReadAllText(ReaderPath), File.ReadAllText(CardPath)));

        Fix(shop.PathOf("Views/OwnerCard.axaml.cs"), "void onG", "onGo", "OnGo");
        Assert.True(File.ReadAllText(view) == OwnerCard.Replace("\"onGo\"", "\"OnGo\"", StringComparison.Ordinal),
            $"the event naming onGo kept its old name once a fix renamed it OnGo ({window.Status}):\n{File.ReadAllText(view)}");
        Fix(null, "void onE", "onEnd", "OnEnd");
        Assert.Contains("void onEnd(object? sender", window.EditorArea.Active!.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.True(File.ReadAllText(view).Contains("Click=\"onEnd\"", StringComparison.Ordinal),
            $"the event took the new name of an overload that isn't its handler, which kept its own ({window.Status}):\n{File.ReadAllText(view)}");

        Fix(shop.PathOf("Till.cs"), "private Button ok", "okay", "_okayText");
        Assert.True(window.EditorArea.Active!.Text.Snapshot.ToString() == Till.Replace("okay", "_okayText", StringComparison.Ordinal),
            $"the form's designer code names its button otherwise than its field ({window.Status}):\n{window.EditorArea.Active!.Text.Snapshot}");
        window.Close();

        void Fix(string? file, string at, string old, string name)
        {
            if (file is not null)
            {
                window.OpenFile(file);
                Ui.Settle();
            }
            TypeRenameTests.ContextAction(window, at, $"Fix name violation: {name}");
            Ui.WaitFor(() => window.EditorArea.Active!.Text.Snapshot.ToString().Contains($" {name}", StringComparison.Ordinal),
                () => $"the fix to rename {old} to {name}: {window.Status}\n{window.EditorArea.Active!.Text.Snapshot}");
            Ui.Settle();
        }
    }

    /// <summary>An edit after which two types of a file, or two members of a type, have each other's names renames neither, as
    /// one that moves them past each other reads the same; one giving each a name of its own renames both.</summary>
    private void An_edit_trading_two_types_names_or_two_members_is_no_rename()
    {
        shop.Write([("ViewModels/Owner.cs", Owner + "public class Guest;\n")]);
        string path = shop.PathOf("ViewModels/Owner.cs");
        MainWindow window = shop.Open(ReaderPath, languageServer: false);

        Assert.Equal(("Owner Host, Guest Visitor", "greeting hello, farewell bye"), Renamed(("class Owner", "class Host"), ("class Guest", "class Visitor"), ("string greeting", "string hello"), ("string farewell", "string bye")));
        Assert.Equal((string.Empty, string.Empty), Renamed(("class Owner", "class Guest"), ("class Guest", "class Owner")));
        Assert.Equal((string.Empty, string.Empty), Renamed(("string greeting", "string farewell"), ("string farewell", "string greeting")));
        window.Close();

        (string Types, string Members) Renamed(params (string Old, string New)[] changes)
        {
            Passenger.Text.TextSnapshot text = Passenger.Text.TextSnapshot.From(File.ReadAllText(path));
            Passenger.Lsp.ServerLines lines = Passenger.Lsp.ServerLines.Of(text);
            var edits = changes.Select(c => new
            {
                range = lines.RangeOf(new Passenger.Text.TextRange(text.ToString().IndexOf(c.Old, StringComparison.Ordinal), c.Old.Length)), newText = c.New,
            });
            System.Text.Json.JsonElement edit = System.Text.Json.JsonSerializer.SerializeToElement(new { documentChanges = new[] { new { textDocument = new { uri = Passenger.Lsp.DocumentUris.FromPath(path) }, edits } } }, Passenger.Lsp.Json.Options);
            Passenger.App.CSharp.TypeRename.Renames renames = Ui.Await(Passenger.App.CSharp.TypeRename.RenamedByAsync(window.EditorArea, edit, null), "what the edit renames");
            return (string.Join(", ", renames.Types.Select(t => $"{t.Type.Type} {t.Name}")), string.Join(", ", renames.Members.Select(m => $"{m.Old} {m.Name}")));
        }
    }

    /// <summary>A form declared in one file, its designer's code beside its field, over the little of Windows Forms it names.</summary>
    private const string Till = """
        namespace Shop;

        public class Button
        {
            public string Name { get; set; } = "";
        }

        public class Till
        {
            private Button okay;
            private Button other;

            public Till() => InitializeComponent();

            private void InitializeComponent()
            {
                this.okay = new Button();
                this.other = new Button();
                //
                // okay
                //
                this.okay.Name = "okay";
            }
        }

        """;

    /// <summary>A naming rule by which a private field's name ends in Text.</summary>
    private const string TextFields = """
        root = true

        [*.cs]
        dotnet_naming_symbols.fields.applicable_kinds = field
        dotnet_naming_symbols.fields.applicable_accessibilities = private
        dotnet_naming_style.text.required_prefix = _
        dotnet_naming_style.text.required_suffix = Text
        dotnet_naming_style.text.capitalization = camel_case
        dotnet_naming_symbols.others.applicable_kinds = property, method
        dotnet_naming_style.pascal.capitalization = pascal_case
        dotnet_naming_rule.fields_end_in_text.symbols = fields
        dotnet_naming_rule.fields_end_in_text.style = text
        dotnet_naming_rule.fields_end_in_text.severity = suggestion
        dotnet_naming_rule.others_are_pascal.symbols = others
        dotnet_naming_rule.others_are_pascal.style = pascal
        dotnet_naming_rule.others_are_pascal.severity = suggestion

        """;

    private const string Owner = """
        namespace Shop.ViewModels;

        public class Owner
        {
            public string greeting { get; set; } = "Hello";

            public string farewell { get; set; } = "Bye";
        }

        """;

    private const string OwnerCard = """
        <UserControl xmlns="https://github.com/avaloniaui"
                     xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                     xmlns:vm="using:Shop.ViewModels"
                     x:Class="Shop.Views.OwnerCard"
                     x:DataType="vm:Owner">
            <StackPanel>
                <TextBlock Text="{Binding greeting}" />
                <TextBlock Text="{CompiledBinding greeting}" />
                <Button Content="Go" Click="onGo" />
                <Button Content="End" Click="onEnd" />
            </StackPanel>
        </UserControl>

        """;

    private const string OwnerCardCode = """
        using Avalonia.Controls;
        using Avalonia.Interactivity;

        namespace Shop.Views;

        public partial class OwnerCard : UserControl
        {
            public OwnerCard()
            {
                InitializeComponent();
            }

            private void onGo(object? sender, RoutedEventArgs e)
            {
            }

            private void onEnd()
            {
            }

            private void onEnd(object? sender, RoutedEventArgs e)
            {
            }
        }

        """;

    /// <summary>A type a copied file declares again, renamed in the copy, is the copy's alone, so the view goes on naming the
    /// original's, which keeps its name.</summary>
    private void A_copys_type_renamed_leaves_the_xaml_naming_the_originals()
    {
        shop.Write([("ViewModels/Person.cs", Person), ("ViewModels/PersonCopy.cs", Person), ("Views/PeopleCard.axaml", PersonCard), ("Views/PeopleCard.axaml.cs", PeopleCardCode)]);
        MainWindow window = shop.Open(shop.PathOf("ViewModels/PersonCopy.cs"));

        XamlTests.RenameInCode(window, "class Per", "Human");
        Assert.Contains("class Human", window.EditorArea.Active!.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal(Person, File.ReadAllText(shop.PathOf("ViewModels/Person.cs")));
        Assert.True(File.ReadAllText(shop.PathOf("Views/PeopleCard.axaml")) == PersonCard,
            $"the view naming the original's Person took the copy's new name ({window.Status}):\n{File.ReadAllText(shop.PathOf("Views/PeopleCard.axaml"))}");
        window.Close();
    }

    private const string Person = """
        namespace Shop.ViewModels;

        public class Person
        {
            public int Age { get; set; }

            public static object Made() => new Person();
        }

        """;

    /// <summary><see cref="PeopleCard"/> naming one type alone: in an element, its x:DataType and an x:Type.</summary>
    private static readonly string PersonCard = PeopleCard.Replace("vm:Badge", "vm:Person", StringComparison.Ordinal).Replace("vm:Pet", "vm:Person", StringComparison.Ordinal);

    private const string People = """
        namespace Shop.ViewModels;

        public class Person
        {
            static Person()
            {
            }

            public Person()
            {
            }

            ~Person()
            {
            }

            public int Age { get; set; }

            public static object Made() => new Person();
        }

        public class Pet
        {
            public static object Made() => new Pet();
        }

        public record Badge(string Text)
        {
            public static object Made() => new Badge("one");
        }

        """;

    private const string PeopleCard = """
        <UserControl xmlns="https://github.com/avaloniaui"
                     xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                     xmlns:vm="using:Shop.ViewModels"
                     x:Class="Shop.Views.PeopleCard"
                     x:DataType="vm:Badge">
            <StackPanel>
                <ContentControl Tag="{x:Type vm:Person}">
                    <vm:Person Age="1" />
                </ContentControl>
                <ContentControl>
                    <vm:Pet />
                </ContentControl>
            </StackPanel>
        </UserControl>

        """;

    private const string PeopleCardCode = """
        using Avalonia.Controls;

        namespace Shop.Views;

        public partial class PeopleCard : UserControl
        {
            public PeopleCard()
            {
                InitializeComponent();
            }
        }

        """;

    private const string Loader = """
        using System.Threading;
        using System.Threading.Tasks;
        using CommunityToolkit.Mvvm.ComponentModel;
        using CommunityToolkit.Mvvm.Input;

        namespace Shop.ViewModels;

        public partial class Loader : ObservableObject
        {
            [RelayCommand(IncludeCancelCommand = true)]
            private async Task LoadAsync(CancellationToken token)
            {
                await Task.Delay(1, token);
            }
        }

        """;

    private const string Starter = """
        namespace Shop.ViewModels;

        public static class Starter
        {
            public static void Start(Loader loader)
            {
                loader.LoadCommand.Execute(null);
                loader.LoadCancelCommand.Execute(null);
            }
        }

        """;

    private const string LoadCard = """
        <UserControl xmlns="https://github.com/avaloniaui"
                     xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                     xmlns:vm="using:Shop.ViewModels"
                     x:Class="Shop.Views.LoadCard"
                     x:DataType="vm:Loader">
            <StackPanel>
                <Button Command="{Binding LoadCommand}" />
                <Button Command="{Binding LoadCancelCommand}" />
            </StackPanel>
        </UserControl>

        """;

    private const string LoadCardCode = """
        using Avalonia.Controls;

        namespace Shop.Views;

        public partial class LoadCard : UserControl
        {
            public LoadCard()
            {
                InitializeComponent();
            }
        }

        """;

    /// <summary>The app from Avalonia's template with the MVVM Toolkit referenced, a view model of a plain property and an
    /// <c>[ObservableProperty]</c> field, a C# file reading both, and two views binding both.</summary>
    public sealed class Shop : SharedProject
    {
        public Shop()
            : base("xaml-rename-")
        {
        }

        public override async ValueTask InitializeAsync()
        {
            await TestFolders.PrepareAsync(() => MakeAsync(Folder), Folder);
            await PrepareAsync();
        }

        private static async Task MakeAsync(string folder)
        {
            await AvaloniaApp.CreateAsync(folder, "Shop");
            string project = Path.Combine(folder, "Shop.csproj");
            File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>",
                $"  <ItemGroup>\n    <PackageReference Include=\"CommunityToolkit.Mvvm\" Version=\"{AvaloniaApp.Metadata("CommunityToolkitMvvmVersion")}\" />\n  </ItemGroup>\n</Project>",
                StringComparison.Ordinal));
            Directory.CreateDirectory(Path.Combine(folder, "ViewModels"));
            Directory.CreateDirectory(Path.Combine(folder, "Views"));
            File.WriteAllText(Path.Combine(folder, "ViewModels/MainViewModel.cs"), ViewModel);
            File.WriteAllText(Path.Combine(folder, "ViewModels/Reader.cs"), Reader);
            File.WriteAllText(Path.Combine(folder, "MainWindow.axaml"), Window);
            File.WriteAllText(Path.Combine(folder, "Views/Card.axaml"), Card);
            File.WriteAllText(Path.Combine(folder, "Views/Card.axaml.cs"), CardCode);
            // The first build makes bin, which a reset would take for a file the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(Path.Combine(folder, "bin"));
        }
    }
}
