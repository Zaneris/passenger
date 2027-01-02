using Passenger.Text;
using Passenger.Xaml;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Features;

namespace Passenger.UnitTests.Xaml;

/// <summary>Which new names an element's rename refuses: one another element of the file's name scope has, and, for an
/// element whose field the code-behind's class is given, the class's own name and what it declares; and which places a
/// rename changes.</summary>
public sealed class ElementNameTests
{
    private const string Window = """
        <Window xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Class="App.MainWindow">
            <StackPanel>
                <TextBlock Name="Title" />
                <Button Name="Go" Click="OnGo" />
                <ItemsControl>
                    <ItemsControl.ItemTemplate>
                        <DataTemplate>
                            <StackPanel>
                                <TextBlock x:Name="Row" />
                                <TextBlock x:Name="Cell" />
                            </StackPanel>
                        </DataTemplate>
                    </ItemsControl.ItemTemplate>
                </ItemsControl>
            </StackPanel>
        </Window>
        """;

    private const string CodeBehind = """
        namespace App;

        public partial class MainWindow
        {
            public MainWindow()
            {
            }

            public int Count { get; set; }

            private void OnGo(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
            {
            }
        }
        """;

    private static XamlFile File => XamlFiles.Read("MainWindow.axaml", Window, AvaloniaDialect.Instance, ("MainWindow.axaml.cs", CodeBehind));

    [Fact]
    public void An_elements_rename_refuses_a_name_its_scope_or_its_class_already_has() => Cases.All(
        ("a name another element of the files scope has is refused naming its line", A_name_another_element_of_the_files_scope_has_is_refused_naming_its_line),
        ("a name the code behinds class declares or is is refused naming what has it", A_name_the_code_behinds_class_declares_or_is_is_refused_naming_what_has_it),
        ("a binding written as an element names its element as one in braces does", A_binding_written_as_an_element_names_its_element_as_one_in_braces_does),
        ("a name nothing has or the elements own is not refused", A_name_nothing_has_or_the_elements_own_is_not_refused));

    private void A_name_another_element_of_the_files_scope_has_is_refused_naming_its_line()
    {
        Assert.Equal("'Title' names another element already, on line 3", XamlRefactorings.ElementNameProblem(File, "Go", "Title")?.English);
    }

    private void A_name_the_code_behinds_class_declares_or_is_is_refused_naming_what_has_it()
    {
        Assert.Equal("'OnGo' names a method of MainWindow already", XamlRefactorings.ElementNameProblem(File, "Go", "OnGo")?.English);
        Assert.Equal("'Count' names a property of MainWindow already", XamlRefactorings.ElementNameProblem(File, "Go", "Count")?.English);
        Assert.Equal("'MainWindow' names the code-behind's class itself", XamlRefactorings.ElementNameProblem(File, "Go", "MainWindow")?.English);
    }

    private void A_binding_written_as_an_element_names_its_element_as_one_in_braces_does()
    {
        const string Bound = """
            <Window xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                <StackPanel>
                    <Slider Name="Volume" />
                    <Slider Name="VolumeToo" Tag="{Binding ElementName=Volume}" />
                    <TextBlock>
                        <TextBlock.Text>
                            <MultiBinding StringFormat="{}{0}{1}">
                                <Binding ElementName="Volume" Path="Value" />
                                <Binding Path="#Volume.Value" />
                                <Binding ElementName="VolumeToo" Path="Volume" />
                            </MultiBinding>
                        </TextBlock.Text>
                    </TextBlock>
                </StackPanel>
            </Window>
            """;
        XamlFile file = XamlFiles.Read("Bound.axaml", Bound, AvaloniaDialect.Instance);
        int named = At("Name=\"Volume\"", 6);
        Assert.Equal([named, At("ElementName=Volume}", 12), At("ElementName=\"Volume\"", 13), At("#Volume", 1)], XamlNavigation.NameUses(file, "Volume").Select(u => u.Start));
        foreach (int at in (int[])[At("ElementName=\"Volume\"", 15), At("#Volume", 3)])
        {
            XamlTarget? declared = XamlNavigation.At(file, at)?.Targets.FirstOrDefault();
            Assert.True(declared is { Kind: XamlTargetKind.Element, Range: { } range } && range.Start == named, $"Go to Declaration at {at} leads to {declared?.Name ?? "nothing"}");
        }

        static int At(string text, int after) => Bound.IndexOf(text, StringComparison.Ordinal) + after;
    }

    private void A_name_nothing_has_or_the_elements_own_is_not_refused()
    {
        Assert.Null(XamlRefactorings.ElementNameProblem(File, "Go", "Start"));
        Assert.Null(XamlRefactorings.ElementNameProblem(File, "Go", "Go"));
    }
}
