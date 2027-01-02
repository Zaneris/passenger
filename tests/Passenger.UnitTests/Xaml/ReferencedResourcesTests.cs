using Microsoft.CodeAnalysis.CSharp;
using Passenger.Core;
using Passenger.Xaml;
using Passenger.Xaml.Features;
using Passenger.Xaml.Projects;
using Passenger.Xaml.Syntax;

namespace Passenger.UnitTests.Xaml;

/// <summary>The resources an app's page finds in a dictionary of a project it references (#3767), and in those that one
/// merges in turn: by a relative path, a path from its project's folder and an avares:// one, and inside a theme's variant.</summary>
public sealed class ReferencedResourcesTests : IDisposable
{
    private const string Namespaces = "xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";

    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    public void Dispose() => Directory.Delete(root, recursive: true);

    private string Write(string path, string text)
    {
        string file = Path.Combine([root, .. path.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        return file;
    }

    private static string Dictionary(string inner) => $"<ResourceDictionary {Namespaces}>{inner}</ResourceDictionary>";

    private static string Brush(string key) => $"<SolidColorBrush x:Key=\"{key}\" Color=\"#112233\" />";

    /// <summary>The app's page as its project stands, and the keys it is told no resource has.</summary>
    private static string[] Missing(XamlProject project, string page)
    {
        XamlFile file = new(page, XmlTree.Parse(File.ReadAllText(page)), project);
        return [.. XamlDiagnostics.Of(file).Where(d => d.Severity == XamlSeverity.Error).Select(d => file.Text[d.Range.Start..d.Range.End])];
    }

    [Fact]
    public void A_page_finds_the_resources_its_app_merges_from_a_referenced_project_and_those_that_dictionary_merges()
    {
        string library = Write("Look/Look.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><AssemblyName>Shop.UI</AssemblyName></PropertyGroup>"
            + "<ItemGroup><PackageReference Include=\"Avalonia\" Version=\"12.2.2\" /></ItemGroup></Project>");
        string app = Write("App/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><PackageReference Include=\"Avalonia\" Version=\"12.2.2\" />"
            + "<ProjectReference Include=\"../Look/Look.csproj\" /></ItemGroup></Project>");
        Write("App/Framework.cs", """
            [assembly: Avalonia.Metadata.XmlnsDefinition("https://github.com/avaloniaui", "Avalonia.Controls")]
            namespace Avalonia.Controls;

            public class Page { public object Tag { get; set; } public object Content { get; set; } }

            public class Block { public object Tag { get; set; } }

            public class StaticResourceExtension { public StaticResourceExtension(object key) { } public object ProvideValue(System.IServiceProvider services) => this; }
            """);
        Write("App/App.axaml", $"<Application {Namespaces}><Application.Resources><ResourceDictionary><ResourceDictionary.MergedDictionaries>"
            + "<ResourceInclude Source=\"avares://Shop.UI/Themes/Default/Theme.axaml\" />"
            + "</ResourceDictionary.MergedDictionaries></ResourceDictionary></Application.Resources></Application>");
        string theme = Write("Look/Themes/Default/Theme.axaml", Dictionary("<ResourceDictionary.MergedDictionaries><ResourceInclude Source=\"Fonts.axaml\" />"
            + "<ResourceInclude Source=\"/Themes/Buttons.axaml\" /><ResourceInclude Source=\"avares://Shop.UI/Themes/Icons.axaml\" /></ResourceDictionary.MergedDictionaries>"
            + "<ResourceDictionary.ThemeDictionaries>"
            + "<ResourceDictionary x:Key=\"Light\"><ResourceDictionary.MergedDictionaries><ResourceInclude Source=\"Light.axaml\" /></ResourceDictionary.MergedDictionaries></ResourceDictionary>"
            + "<ResourceInclude x:Key=\"Dark\" Source=\"Dark.axaml\" /></ResourceDictionary.ThemeDictionaries>" + Brush("OwnBrush")));
        Write("Look/Themes/Default/Fonts.axaml", Dictionary(Brush("DefaultFont")));
        Write("Look/Themes/Buttons.axaml", Dictionary(Brush("BrandButtonTheme")));
        Write("Look/Themes/Icons.axaml", Dictionary(Brush("Icon")));
        Write("Look/Themes/Default/Light.axaml", Dictionary(Brush("BackgroundBrush")));
        Write("Look/Themes/Default/Dark.axaml", Dictionary(Brush("BackgroundBrush")));
        Write("Look/Themes/Unmerged.axaml", Dictionary(Brush("Unmerged")));
        string page = Write("App/Page.axaml", $"<Page {Namespaces}>" + string.Concat(((string[])["OwnBrush", "DefaultFont", "BrandButtonTheme", "Icon", "BackgroundBrush", "Unmerged", "Nowhere"])
            .Select(key => $"<Block Tag=\"{{StaticResource {key}}}\" />")) + "</Page>");

        XamlProjectBuilder builder = XamlProjectBuilder.For(app, null, CSharpParseOptions.Default)!;
        Assert.Equal(["Unmerged", "Nowhere"], Missing(builder.Load(), page));

        // The library's dictionary written again is read again, with what it merges from now.
        File.WriteAllText(theme, Dictionary("<ResourceDictionary.MergedDictionaries><ResourceInclude Source=\"../Unmerged.axaml\" /></ResourceDictionary.MergedDictionaries>" + Brush("Nowhere")));
        Assert.True(builder.Merges(theme), "The app isn't told of a change in the dictionary it merges from the library");
        Assert.Equal(["OwnBrush", "DefaultFont", "BrandButtonTheme", "Icon", "BackgroundBrush"], Missing(builder.XamlChanged(theme, null), page));
        Assert.False(builder.Merges(library));
    }
}
