using Passenger.Text;
using Passenger.Xaml;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Features;
using Passenger.Xaml.Metadata;

namespace Passenger.UnitTests.Xaml;

/// <summary>What a view's XAML becomes as a C# symbol it uses is renamed: each use's name respelled where XAML resolves it
/// to the symbol (a binding's path, x:DataType, x:Static's type and member), the property and command the MVVM
/// Toolkit makes of a field and a method following theirs, and the rename refused where a use would name another member.</summary>
public sealed class CodeRenameTests
{
    private const string ViewModel = """
        namespace Shop;

        public partial class ShopViewModel
        {
            public string Greeting { get; set; } = "";

            public string Label { get; set; } = "";

            public static string Motto => "Tea";

            [ObservableProperty]
            private string _title = "";

            [ObservableProperty]
            private string _name = "";

            [RelayCommand]
            private Task BuyAsync() => Task.CompletedTask;

            [RelayCommand]
            private void SaveAsync()
            {
            }

            [RelayCommand]
            private System.Threading.Tasks.Task<int> Load() => Task.FromResult(1);

            [RelayCommand]
        
            [RelayCommand]
            private void OnRefresh()
            {
            }

            [RelayCommand]
        
            [RelayCommand]
            private void Online()
            {
            }
        }

        """;

    private const string CodeBehind = """
        namespace Shop;

        public partial class ShopView
        {
            private void OnBought(object? sender, System.EventArgs e)
            {
            }
        }

        """;

    private const string View = """
        <UserControl xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                     xmlns:vm="using:Shop" x:Class="Shop.ShopView" x:DataType="vm:ShopViewModel">
            <StackPanel>
                <TextBlock Text="{Binding Greeting}" />
                <TextBox Text="{Binding Path=Greeting, Mode=TwoWay}" />
                <TextBlock Text="{x:Static vm:ShopViewModel.Motto}" />
                <TextBlock Text="{Binding Title}" />
                <TextBlock Text="{Binding Name}" />
                <Button Command="{Binding BuyCommand}" Click="OnBought" />
                <Button Command="{Binding SaveAsyncCommand}" />
                <Button Command="{Binding LoadCommand}" />
                <Button Command="{Binding KeepCommand}" />
                <Button Command="{Binding RefreshCommand}" />
                <Button Command="{Binding SendCommand}" />
                <Button Command="{Binding OnlineCommand}" />
            </StackPanel>
        </UserControl>
        """;

    [Fact]
    public void A_rename_follows_the_names_the_toolkit_makes_of_a_field_a_method_and_its_commands() => Cases.All(
        ("a name typed for the toolkits property or command renames its field or method written as it is", A_name_typed_for_the_toolkits_property_or_command_renames_its_field_or_method_written_as_it_is),
        ("a bound property renamed respells each binding of it and nothing else", A_bound_property_renamed_respells_each_binding_of_it_and_nothing_else),
        ("a type renamed respells its x data type and its static members owner after their prefix", A_type_renamed_respells_its_x_data_type_and_its_static_members_owner_after_their_prefix),
        ("a static member renamed respells the x static that names it after its owner", A_static_member_renamed_respells_the_x_static_that_names_it_after_its_owner),
        ("an observable fields property and a relay methods command follow the names the toolkit makes of the new ones", An_observable_fields_property_and_a_relay_methods_command_follow_the_names_the_toolkit_makes_of_the_new_ones),
        ("a relay method renamed respells its command as the toolkit names it by what the method returns", () => Cases.Each<(string, string, string, string)>(
        [
            ("BuyAsync", "BuyCommand", "OrderAsync", "OrderCommand"),
            ("SaveAsync", "SaveAsyncCommand", "Store", "StoreCommand"),
            ("Load", "LoadCommand", "FetchAsync", "FetchCommand"),
            ("OnRefresh", "RefreshCommand", "OnReload", "ReloadCommand"),
        ], row => A_relay_method_renamed_respells_its_command_as_the_toolkit_names_it_by_what_the_method_returns(row.Item1, row.Item2, row.Item3, row.Item4))),
        ("a rename whose binding would name another member or none the toolkit makes is refused saying where", A_rename_whose_binding_would_name_another_member_or_none_the_toolkit_makes_is_refused_saying_where));

    private void A_name_typed_for_the_toolkits_property_or_command_renames_its_field_or_method_written_as_it_is()
    {
        Assert.Equal("_heading", CodeSymbol.NameFor("_title", "Title", "Heading"));
        Assert.Equal("m_heading", CodeSymbol.NameFor("m_title", "Title", "Heading"));
        Assert.Equal("heading", CodeSymbol.NameFor("title", "Title", "Heading"));
        Assert.Equal("SellAsync", CodeSymbol.NameFor("BuyAsync", "BuyCommand", "SellCommand"));
        Assert.Equal("Sell", CodeSymbol.NameFor("Buy", "BuyCommand", "SellCommand"));
        Assert.Equal("Sell", CodeSymbol.NameFor("BuyAsync", "BuyAsyncCommand", "SellCommand"));
        Assert.Equal("SellAsync", CodeSymbol.NameFor("BuyAsync", "BuyAsyncCommand", "SellAsyncCommand"));
        Assert.Equal("OnSell", CodeSymbol.NameFor("OnBuy", "BuyCommand", "SellCommand"));
        Assert.Equal("OnSellAsync", CodeSymbol.NameFor("OnBuyAsync", "BuyCommand", "SellCommand"));
        Assert.Equal("Sell", CodeSymbol.NameFor("Online", "OnlineCommand", "SellCommand"));
        Assert.Equal("Salutation", CodeSymbol.NameFor("Greeting", "Greeting", "Salutation"));
        Assert.Equal("Large", CodeSymbol.NameFor("Big", "big", "Large"));
    }

    private void A_bound_property_renamed_respells_each_binding_of_it_and_nothing_else()
    {
        Assert.Equal(View.Replace("Binding Greeting", "Binding Salutation", StringComparison.Ordinal).Replace("Path=Greeting", "Path=Salutation", StringComparison.Ordinal),
            Renamed("P:Shop.ShopViewModel.Greeting", "Greeting", "Salutation"));
    }

    private void A_type_renamed_respells_its_x_data_type_and_its_static_members_owner_after_their_prefix()
    {
        Assert.Equal(View.Replace("vm:ShopViewModel", "vm:StoreViewModel", StringComparison.Ordinal), Renamed("T:Shop.ShopViewModel", "ShopViewModel", "StoreViewModel"));
    }

    private void A_static_member_renamed_respells_the_x_static_that_names_it_after_its_owner()
    {
        Assert.Equal(View.Replace("ShopViewModel.Motto", "ShopViewModel.Slogan", StringComparison.Ordinal), Renamed("P:Shop.ShopViewModel.Motto", "Motto", "Slogan"));
    }

    private void An_observable_fields_property_and_a_relay_methods_command_follow_the_names_the_toolkit_makes_of_the_new_ones()
    {
        Assert.Equal(View.Replace("Binding Title", "Binding Caption", StringComparison.Ordinal), Renamed("F:Shop.ShopViewModel._title", "_title", "_caption"));
        Assert.Equal(View.Replace("Binding Title", "Binding Heading", StringComparison.Ordinal), Renamed("F:Shop.ShopViewModel._title", "_title", "heading"));
        Assert.Equal(View.Replace("BuyCommand", "OrderCommand", StringComparison.Ordinal), Renamed("M:Shop.ShopViewModel.BuyAsync", "BuyAsync", "Order"));
        Assert.Equal(View, Renamed("M:Shop.ShopViewModel.BuyAsync", "BuyAsync", "Buy"));
    }

    private void A_relay_method_renamed_respells_its_command_as_the_toolkit_names_it_by_what_the_method_returns(string method, string command, string name, string respelled)
    {
        Assert.Equal(View.Replace(command, respelled, StringComparison.Ordinal), Renamed($"M:Shop.ShopViewModel.{method}", method, name));
    }

    private void A_rename_whose_binding_would_name_another_member_or_none_the_toolkit_makes_is_refused_saying_where()
    {
        Assert.Equal("'Label' names another property of ShopViewModel, which ShopView.axaml would then use on line 8", Refused("F:Shop.ShopViewModel._name", "_name", "_label"));
        Assert.Equal("the MVVM Toolkit would make no property of '_' for the Title ShopView.axaml uses on line 7", Refused("F:Shop.ShopViewModel._title", "_title", "_"));
    }

    /// <summary>A page's uses of Lamp, moved from Shop to Shop.Light: a prefix Lamp alone needs is declared for the new namespace, one others
    /// need is left and Lamp takes another, declared after it or there already, and what is no prefix's follows too (#4112).</summary>
    [Fact]
    public void A_type_moved_to_another_namespace_is_followed_by_the_xaml_that_names_it() => Cases.Each<(string Root, string Body, string RootAfter, string BodyAfter)>(
    [
        ("xmlns:s=\"using:Shop\" x:DataType=\"s:Lamp\"", "<s:Lamp></s:Lamp>", "xmlns:s=\"using:Shop.Light\" x:DataType=\"s:Lamp\"", "<s:Lamp></s:Lamp>"),
        ("xmlns:s=\"using:Shop\" x:DataType=\"s:Lamp\"", "<s:Shade />", "xmlns:s=\"using:Shop\" xmlns:light=\"using:Shop.Light\" x:DataType=\"light:Lamp\"", "<s:Shade />"),
        ("xmlns:s=\"using:Shop\" xmlns:l=\"using:Shop.Light\"", "<s:Lamp></s:Lamp>", "xmlns:s=\"using:Shop\" xmlns:l=\"using:Shop.Light\"", "<l:Lamp></l:Lamp>"),
        ("xmlns:s=\"clr-namespace:Shop;assembly=App\"", "<s:Lamp.Tag />", "xmlns:s=\"clr-namespace:Shop.Light;assembly=App\"", "<s:Lamp.Tag />"),
        ("xmlns:s=\"using:Shop\" x:Class=\"Shop.Lamp\"", "<s:Shade />", "xmlns:s=\"using:Shop\" x:Class=\"Shop.Light.Lamp\"", "<s:Shade />"),
        ("xmlns:s=\"using:Shop\"", "<Border Tag=\"{x:Static s:Lamp.Name}\" /><Style Selector=\"s|Lamp > s|Shade\" />", "xmlns:s=\"using:Shop\" xmlns:light=\"using:Shop.Light\"",
            "<Border Tag=\"{x:Static light:Lamp.Name}\" /><Style Selector=\"light|Lamp > s|Shade\" />"),
        ("xmlns:s=\"using:Shop\"", "<s:Lamps />", "xmlns:s=\"using:Shop\"", "<s:Lamps />"),
    ], row =>
    {
        static string Page(string root, string body) => $"<UserControl xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" {root}>{body}</UserControl>";
        XamlFile view = XamlFiles.Read("Page.axaml", Page(row.Root, row.Body), AvaloniaDialect.Instance,
            ("Lamp.cs", "namespace Shop;\npublic class Lamp { public static string Name => \"\"; public object Tag { get; set; } }\npublic class Shade { }\npublic class Lamps { }\n"));
        CodeSymbol symbol = Assert.IsType<CodeSymbol>(CodeSymbol.Of("T:Shop.Lamp", null));
        (IReadOnlyList<TextEdit> edits, IReadOnlyList<TextRange> left) = XamlTypeMoves.Followed(view, XamlNavigation.Uses(view, symbol.NamesIn(view.Types), symbol.Is), [],
            symbol.NamesIn(view.Types), "Shop", "Shop.Light", null);
        Assert.Empty(left);
        Assert.Equal(Page(row.RootAfter, row.BodyAfter), XamlFiles.Applied(view.Text, edits));
    });

    [Fact]
    public void A_use_in_xaml_is_found_and_respelled_as_the_new_name_spells_what_it_named() => Cases.All(
        ("a use is respelled as the new name spells what it named", () => Cases.Each<(string, string, string, string)>(
        [
            ("T:Shop.ShopExtension", "Shop", "Store", "Store"),
            ("P:Shop.Order.Total", "Total", "@class", "class"),
            ("F:Shop.Order.m_total", "Total", "m_sum", "Sum"),
        ], row => A_use_is_respelled_as_the_new_name_spells_what_it_named(row.Item1, row.Item2, row.Item3, row.Item4))),
        ("a xaml text may use a symbol it spells in any letter case and no other", () => Cases.Each<(string, string, bool)>(
        [
            ("F:Shop.Status.Ready", "<views:Card State=\"ready\" />", true),
            ("F:Shop.Status.Ready", "<views:Card State=\"Done\" />", false),
        ], row => A_xaml_text_may_use_a_symbol_it_spells_in_any_letter_case_and_no_other(row.Item1, row.Item2, row.Item3))),
        ("a member listed in a flags value is a use of it and a rename respells it alone", A_member_listed_in_a_flags_value_is_a_use_of_it_and_a_rename_respells_it_alone),
        ("an element or an extension making a type is a use of its constructor, and no other name of the type is", An_element_or_an_extension_making_a_type_is_a_use_of_its_constructor),
        ("a use that does not spell the symbols name is not respelled", A_use_that_does_not_spell_the_symbols_name_is_not_respelled));

    private void A_use_is_respelled_as_the_new_name_spells_what_it_named(string id, string written, string name, string expected)
    {
        CodeSymbol symbol = Assert.IsType<CodeSymbol>(CodeSymbol.Of(id, null));
        Assert.True(symbol.Respells(written, name, out string? renamed) && renamed == expected, $"{written} of {id} renamed to {name} was respelled {renamed ?? "as nothing"}");
    }

    private void A_xaml_text_may_use_a_symbol_it_spells_in_any_letter_case_and_no_other(string id, string text, bool expected)
    {
        Assert.Equal(expected, Assert.IsType<CodeSymbol>(CodeSymbol.Of(id, null)).MayBeIn(text));
    }

    private void A_member_listed_in_a_flags_value_is_a_use_of_it_and_a_rename_respells_it_alone()
    {
        const string Model = """
            namespace Shop;

            [System.Flags]
            public enum Kinds
            {
                Ready = 1,
                Done = 2,
            }

            public class Lamp
            {
                public Kinds State { get; set; }
            }

            """;
        const string Markup = """
            <UserControl xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                         xmlns:vm="using:Shop" x:Class="Shop.LampView">
                <vm:Lamp State="Done, ready" />
            </UserControl>
            """;
        XamlFile view = XamlFiles.Read("LampView.axaml", Markup, AvaloniaDialect.Instance, ("Lamp.cs", Model));
        CodeSymbol symbol = Assert.IsType<CodeSymbol>(CodeSymbol.Of("F:Shop.Kinds.Ready", null));
        IReadOnlyList<TextRange> uses = XamlNavigation.Uses(view, symbol.NamesIn(view.Types), symbol.Is);
        Assert.Equal("ready", Markup.Substring(Assert.Single(uses).Start, uses[0].Length));
        (IReadOnlyList<TextEdit> edits, Passenger.Core.Words? problem) = XamlRefactorings.CodeRename(view, symbol, uses, "Waiting");
        Assert.True(problem is null, $"Renaming Ready was refused: {problem?.English}");
        Assert.Equal(Markup.Replace("ready", "Waiting", StringComparison.Ordinal), XamlFiles.Applied(Markup, edits));
    }

    private void An_element_or_an_extension_making_a_type_is_a_use_of_its_constructor()
    {
        const string Model = "namespace Shop;\n\npublic class Lamp : Avalonia.Controls.UserControl\n{\n    public Lamp() { }\n    public Lamp(int watts) { }\n}\n\n"
            + "public class GlowExtension\n{\n    public GlowExtension() { }\n    public GlowExtension(int watts) { }\n    public object ProvideValue() => this;\n}\n";
        const string Markup = """
            <vm:Lamp xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                     xmlns:vm="using:Shop" x:Class="Shop.LampView" x:DataType="vm:Lamp" Tag="{vm:Glow}">
                <StackPanel>
                    <vm:Lamp Name="one"></vm:Lamp>
                    <vm:Lamp Name="two" />
                    <vm:Lamp Name="three"><x:Arguments><x:Int32>40</x:Int32></x:Arguments></vm:Lamp>
                    <Border Tag="{vm:Glow 40}" />
                </StackPanel>
            </vm:Lamp>
            """;
        XamlFile view = XamlFiles.Read("LampView.axaml", Markup, AvaloniaDialect.Instance, ("Lamp.cs", Model));
        Cases.Each<(string Id, string[] After)>(
        [
            ("M:Shop.Lamp.#ctor", [" Name=\"one\"", " Name=\"two\""]),
            ("M:Shop.GlowExtension.#ctor", ["}\">"]),
        ], row =>
        {
            CodeSymbol symbol = Assert.IsType<CodeSymbol>(CodeSymbol.Of(row.Id, null));
            Assert.True(symbol.IsConstructor);
            IReadOnlyList<TextRange> uses = XamlNavigation.Creations(view, XamlNavigation.Uses(view, symbol.NamesIn(view.Types), symbol.Is));
            Assert.Equal(row.After, uses.Select((use, i) => Markup.Substring(use.End, row.After[Math.Min(i, row.After.Length - 1)].Length)));
        });
        Assert.Null(CodeSymbol.Of("M:Shop.Lamp.#ctor(System.Int32)", null));
    }

    private void A_use_that_does_not_spell_the_symbols_name_is_not_respelled()
    {
        CodeSymbol symbol = Assert.IsType<CodeSymbol>(CodeSymbol.Of("F:Shop.Order.TotalProperty", null));
        Assert.False(symbol.Respells("Total", "SumProperty", out _), "An attached property's registered name, which its field does not spell, was respelled with the field");
    }

    /// <summary>The view with the edits its uses of a symbol take as it is renamed, the symbol declared in the view model at
    /// its name's first declaration there.</summary>
    private static string Renamed(string id, string declared, string name)
    {
        (XamlFile view, CodeSymbol symbol) = Read(id, declared);
        (IReadOnlyList<TextEdit> edits, Passenger.Core.Words? problem) = XamlRefactorings.CodeRename(view, symbol, XamlNavigation.Uses(view, symbol.NamesIn(view.Types), symbol.Is), name);
        Assert.True(problem is null, $"Renaming {declared} to {name} was refused: {problem?.English}");
        return XamlFiles.Applied(View, edits);
    }

    private static string? Refused(string id, string declared, string name)
    {
        (XamlFile view, CodeSymbol symbol) = Read(id, declared);
        (IReadOnlyList<TextEdit> edits, Passenger.Core.Words? problem) = XamlRefactorings.CodeRename(view, symbol, XamlNavigation.Uses(view, symbol.NamesIn(view.Types), symbol.Is), name);
        Assert.True(edits.Count == 0, $"A refused rename of {declared} gave edits: {string.Join(", ", edits)}");
        return problem?.English;
    }

    private static (XamlFile View, CodeSymbol Symbol) Read(string id, string declared)
    {
        XamlFile view = XamlFiles.Read("ShopView.axaml", View, AvaloniaDialect.Instance, ("ShopViewModel.cs", ViewModel), ("ShopView.axaml.cs", CodeBehind));
        int at = ViewModel.IndexOf($" {declared}", StringComparison.Ordinal) + 1;
        Assert.True(at > 0, $"The view model declares no {declared}");
        int line = ViewModel.AsSpan(0, at).Count('\n');
        SourcePlace place = new(XamlFiles.PathOf("ShopViewModel.cs"), line, at - (ViewModel.LastIndexOf('\n', at - 1) + 1));
        return (view, Assert.IsType<CodeSymbol>(CodeSymbol.Of(id, place)));
    }
}
