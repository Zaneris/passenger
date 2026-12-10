using Passenger.Xaml;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Features;

namespace Passenger.UnitTests.Xaml;

/// <summary>A MAUI file's XAML as its previewer is sent it: MAUI's implicit namespaces written at the end of a root's
/// start tag that declares no default namespace, every line where it was, an open merged dictionary written in, its C#
/// extension properties left out for the previewer to set; a file the loader must refuse sent as it is.</summary>
public sealed class MauiPreviewTextTests
{
    private const string Global = "http://schemas.microsoft.com/dotnet/maui/global";
    private const string X = "http://schemas.microsoft.com/winfx/2009/xaml";
    private const string Design = "http://schemas.microsoft.com/dotnet/2021/maui/design";

    [Fact]
    public void The_previewer_is_sent_a_roots_implicit_namespaces_and_open_merged_dictionaries_written_in() => Cases.All(
        ("a root that declares no namespace takes mauis implicit ones at its start tags end", A_root_that_declares_no_namespace_takes_mauis_implicit_ones_at_its_start_tags_end),
        ("an open merged dictionary is written inline with its own namespaces and one not open or of another assembly is left", An_open_merged_dictionary_is_written_inline_with_its_own_namespaces_and_one_not_open_or_of_another_assembly_is_left),
        ("a root that declares its default namespace or a file the loader must refuse is sent as it is", A_root_that_declares_its_default_namespace_or_a_file_the_loader_must_refuse_is_sent_as_it_is),
        ("a csharp extension property is left out where it stands for the previewer to set with its value as written", A_csharp_extension_property_is_left_out_where_it_stands_for_the_previewer_to_set_with_its_value_as_written));

    private void A_root_that_declares_no_namespace_takes_mauis_implicit_ones_at_its_start_tags_end()
    {
        const string Page = "<ContentPage x:Class=\"App.MainPage\"\n             Title=\"Main\">\n    <Label d:Text=\"Hi\" />\n</ContentPage>\n";
        string declared = MauiPreviewText.Declared(Page);
        Assert.Equal(Page.Replace("Title=\"Main\">", $"Title=\"Main\" xmlns=\"{Global}\" xmlns:x=\"{X}\" xmlns:d=\"{Design}\">", StringComparison.Ordinal), declared);
        Assert.Equal(Page.Split('\n').Length, declared.Split('\n').Length);
        Assert.Equal(Page.IndexOf("Title", StringComparison.Ordinal), declared.IndexOf("Title", StringComparison.Ordinal));
    }

    private void An_open_merged_dictionary_is_written_inline_with_its_own_namespaces_and_one_not_open_or_of_another_assembly_is_left()
    {
        const string App = """
            <Application x:Class="App.App">
                <Application.Resources>
                    <ResourceDictionary>
                        <ResourceDictionary.MergedDictionaries>
                            <ResourceDictionary Source="Resources/Styles/Colors.xaml" />
                            <ResourceDictionary Source="Resources/Styles/Styles.xaml" />
                            <ResourceDictionary Source="Themes/Dark.xaml;assembly=Other" />
                        </ResourceDictionary.MergedDictionaries>
                    </ResourceDictionary>
                </Application.Resources>
            </Application>
            """;
        const string Colors = "<?xml version=\"1.0\" ?>\n<ResourceDictionary xmlns:local=\"clr-namespace:App\" x:Class=\"App.Colors\">\n    <Color x:Key=\"Primary\">#E2A33F</Color>\n</ResourceDictionary>\n";
        List<string> asked = [];
        string written = MauiPreviewText.WithOpenDictionaries(App, source =>
        {
            asked.Add(source);
            return source == "Resources/Styles/Colors.xaml" ? Colors : null;
        });
        Assert.Equal(["Resources/Styles/Colors.xaml", "Resources/Styles/Styles.xaml"], asked);
        Assert.Equal(App.Replace("<ResourceDictionary Source=\"Resources/Styles/Colors.xaml\" />",
            "<ResourceDictionary xmlns:local=\"clr-namespace:App\">\n    <Color x:Key=\"Primary\">#E2A33F</Color>\n</ResourceDictionary>", StringComparison.Ordinal), written);
    }

    private void A_csharp_extension_property_is_left_out_where_it_stands_for_the_previewer_to_set_with_its_value_as_written()
    {
        const string Page = """
            <ContentPage x:Class="App.MainPage" xmlns:local="clr-namespace:App.Extensions">
                <Label Text="Hi" Tag="a"
                       Shown="b" local:LabelExtensions.Tag="c">
                    <local:LabelExtensions.Tag>
                        d
                    </local:LabelExtensions.Tag>
                </Label>
            </ContentPage>
            """;
        XamlFile file = XamlFiles.Read("MainPage.xaml", Page, MauiDialect.Instance, ("Extended.cs", MauiXamlTests.Extended));
        string element = Page[Page.IndexOf("<local:", StringComparison.Ordinal)..(Page.IndexOf("</local:", StringComparison.Ordinal) + "</local:LabelExtensions.Tag>".Length)];
        string expected = Page.Replace("Tag=\"a\"", "       ", StringComparison.Ordinal).Replace("local:LabelExtensions.Tag=\"c\"", new string(' ', 29), StringComparison.Ordinal)
            .Replace(element, string.Concat(element.Select(c => c is '\n' ? c : ' ')), StringComparison.Ordinal);
        // A get-only one is no extension property MAUI sets: the loader is left to refuse it as the build does.
        Assert.Equal(expected, MauiPreviewText.WithoutExtensionProperties(file));
        // Each on the Label, a property element's too, with its value as written for the previewer to set.
        Assert.Equal(["Label Tag a", "Label Tag c", "Label Tag d"], MauiPreviewText.ExtensionsSet(file).Select(s => $"{s.Element.Name} {s.Property.Name} {s.Value}"));
        Assert.Equal(Page, MauiPreviewText.WithoutExtensionProperties(XamlFiles.Read("MainPage.xaml", Page, WpfDialect.Instance, ("Extended.cs", MauiXamlTests.Extended))));
    }

    private void A_root_that_declares_its_default_namespace_or_a_file_the_loader_must_refuse_is_sent_as_it_is()
    {
        const string Declared = "<ContentPage xmlns=\"http://schemas.microsoft.com/dotnet/2021/maui\" x:Class=\"App.MainPage\" />";
        Assert.Same(Declared, MauiPreviewText.Declared(Declared));
        Assert.Equal("<ContentPage Title=\"x\"", MauiPreviewText.Declared("<ContentPage Title=\"x\""));
        Assert.Equal("", MauiPreviewText.Declared(""));
    }
}
