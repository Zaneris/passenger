using Passenger.Core;
using Passenger.Xaml;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Features;
using Passenger.Xaml.Projects;

namespace Passenger.UnitTests.Xaml;

/// <summary>The URI a project's build names one of its XAML files by, which Hot Reload and the previewers give the
/// file's text to resolve its relative URIs against: escaped, so a folder named C# is no fragment; a file linked in
/// from outside the project's folder named as its build names it, in the project's own assembly; a MAUI file
/// none. A URI read back to a library's file names it in the project the library was built from, for its Source Link; one
/// reaching a share's, a device's or an automounted path names no file.</summary>
public class XamlUrisTests
{
    [Fact]
    public void A_xaml_files_uri_is_the_one_its_build_names_it_by_escaped_and_read_back_to_the_file() => Cases.All(
        ("a wpf page in a folder named c sharp is named by a pack uri whose folder is no fragment", A_wpf_page_in_a_folder_named_c_sharp_is_named_by_a_pack_uri_whose_folder_is_no_fragment),
        ("a file linked in from outside the project keeps the projects assembly in its uri", A_file_linked_in_from_outside_the_project_keeps_the_projects_assembly_in_its_uri),
        ("a maui file has no uri its build names it by", A_maui_file_has_no_uri_its_build_names_it_by),
        ("an include in a library's XAML names the file in the project its library was built from, however written", An_include_in_a_librarys_xaml_names_the_file_in_the_project_its_library_was_built_from_however_written),
        ("an include of an assembly the project references names that library's file, and one of its own or a referenced project's none", An_include_of_an_assembly_the_project_references_names_that_librarys_file_and_one_of_its_own_or_a_referenced_projects_none),
        ("an include reaching a share's, a device's or an automounted path names no file, however it is written", An_include_reaching_a_shares_a_devices_or_an_automounted_path_names_no_file_however_it_is_written),
        ("a path names its file where that moved, written as it was, and one to another project is told", A_path_names_its_file_where_that_moved_written_as_it_was_and_one_to_another_project_is_told));

    private void A_wpf_page_in_a_folder_named_c_sharp_is_named_by_a_pack_uri_whose_folder_is_no_fragment()
    {
        XamlProject project = XamlFiles.Project(WpfDialect.Instance);
        string page = XamlFiles.PathOf(Path.Combine("Views", "C#", "Page.xaml"));

        string? uri = project.UriOf(page);

        Assert.Equal("pack://application:,,,/App;component/Views/C%23/Page.xaml", uri);
        Assert.True(project.ResolveSource(uri!, page) == page, $"{uri} reads back as {project.ResolveSource(uri!, page)}, where the page is {page}");
    }

    private void A_file_linked_in_from_outside_the_project_keeps_the_projects_assembly_in_its_uri()
    {
        XamlProject project = XamlFiles.Project(WpfDialect.Instance);
        string linked = Path.GetFullPath(Path.Combine(XamlFiles.Folder, "..", "Shared", "Theme.xaml"));

        Assert.Equal("pack://application:,,,/App;component/Theme.xaml", project.UriOf(linked));
    }

    private void A_maui_file_has_no_uri_its_build_names_it_by()
    {
        Assert.Null(XamlFiles.Project(MauiDialect.Instance).UriOf(XamlFiles.PathOf("MainPage.xaml")));
    }

    private void An_include_in_a_librarys_xaml_names_the_file_in_the_project_its_library_was_built_from_however_written()
    {
        // Fluent's XAML kept where its Source Link's files are, read as the app references Fluent.
        string sources = Path.Combine(XamlFiles.Folder, "..", "SourceLink", "Avalonia.Themes.Fluent", "0123456789abcdef");
        XamlProject fluent = XamlFiles.Project(AvaloniaDialect.Instance, App.Library("Avalonia.Themes.Fluent", sources)!);
        string controls = Path.GetFullPath(Path.Combine(sources, "Controls", "FluentControls.xaml"));

        Assert.Equal(new LibraryFile("Avalonia.Themes.Fluent", Fluent, "/Controls/Button.xaml"), fluent.LibraryFileOf("avares://Avalonia.Themes.Fluent/Controls/Button.xaml", controls));
        Assert.Equal(new LibraryFile("Avalonia.Themes.Fluent", Fluent, "/Accents/BaseResources.xaml"), fluent.LibraryFileOf("/Accents/BaseResources.xaml", controls));
        Assert.Equal(new LibraryFile("Avalonia.Themes.Fluent", Fluent, "/Controls/CheckBox.xaml"), fluent.LibraryFileOf("CheckBox.xaml", controls));
        // Left as written, for the fetch to refuse what climbs out of the library's folder.
        Assert.Equal(new LibraryFile("Avalonia.Themes.Fluent", Fluent, "/Controls/../../escaped.xaml"), fluent.LibraryFileOf("../../escaped.xaml", controls));
        Assert.Equal(new LibraryFile("Avalonia.Controls.DataGrid", DataGrid, "/Themes/Fluent.xaml"), fluent.LibraryFileOf("avares://Avalonia.Controls.DataGrid/Themes/Fluent.xaml", controls));
    }

    private void An_include_of_an_assembly_the_project_references_names_that_librarys_file_and_one_of_its_own_or_a_referenced_projects_none()
    {
        XamlProject app = XamlFiles.Project(AvaloniaDialect.Instance, App, ("Shared", Path.Combine(XamlFiles.Folder, "..", "Shared")));
        string page = XamlFiles.PathOf("MainWindow.axaml");

        Assert.Equal(new LibraryFile("Avalonia.Controls.DataGrid", DataGrid, "/Themes/Fluent.xaml"), app.LibraryFileOf("avares://Avalonia.Controls.DataGrid/Themes/Fluent.xaml", page));
        Assert.Equal(new LibraryFile("MahApps.Metro", MahApps, "/Styles/Controls.xaml"), app.LibraryFileOf("pack://application:,,,/mahapps.metro;component/Styles/Controls.xaml", page));
        Assert.Null(app.LibraryFileOf("avares://App/Styles/Palette.axaml", page));
        Assert.Null(app.LibraryFileOf("/Styles/Palette.axaml", page));
        Assert.Null(app.LibraryFileOf("avares://Shared/Styles/Palette.axaml", page));
        Assert.Null(app.LibraryFileOf("avares://Nowhere/Styles/Palette.axaml", page));
    }

    /// <summary>An include's Source is the folder's own text, so a path it reaches that the disk is never asked of is no file
    /// of the project's, whether written whole, escaped in a URI or climbing to it from the file's folder.</summary>
    private void An_include_reaching_a_shares_a_devices_or_an_automounted_path_names_no_file_however_it_is_written()
    {
        XamlProject project = XamlFiles.Project(AvaloniaDialect.Instance);
        string page = XamlFiles.PathOf("MainWindow.axaml");
        string climbing = string.Concat(Enumerable.Repeat("../", XamlFiles.Folder.Split('/', StringSplitOptions.RemoveEmptyEntries).Length));
        string[] refused = OperatingSystem.IsWindows()
            ? [@"\\host\share\Theme.axaml", @"\\.\C:\Theme.axaml", "avares://App/" + Uri.EscapeDataString(@"\\host\share\Theme.axaml"), @"/App;component/\\host\share\Theme.axaml"]
            : [climbing + "net/host/Theme.axaml", "avares://App/" + Uri.EscapeDataString("/net/host/Theme.axaml"), "/App;component//net/host/Theme.axaml"];

        foreach (string source in refused)
        {
            Assert.True(project.ResolveSource(source, page) is null,
                $"The include {source} names {project.ResolveSource(source, page)}, which reading the XAML would ask the disk of, reaching the share's host or the device");
        }
        Assert.Equal(XamlFiles.PathOf(Path.Combine("Styles", "Theme.axaml")), project.ResolveSource("/Styles/Theme.axaml", page));
    }

    /// <summary>Each path as it is written, and as it is once Styles was renamed Look, Main.xaml moved into Views, C#.xaml to a name with
    /// a hash of its own, and Gone.xaml to the library's folder (#4288).</summary>
    private void A_path_names_its_file_where_that_moved_written_as_it_was_and_one_to_another_project_is_told()
    {
        string lib = Path.GetFullPath(Path.Combine(XamlFiles.Folder, "..", "Shared"));
        string At(string path) => XamlFiles.PathOf(path.Replace('/', Path.DirectorySeparatorChar));
        (string, string)[] moves = [(At("Styles"), At("Look")), (At("Main.xaml"), At("Views/Main.xaml")), (At("A&B.xaml"), At("Look/F#.xaml")), (At("Gone.xaml"), Path.Combine(lib, "Gone.xaml"))];
        SourceProject[] projects = [new(XamlFiles.Folder, XamlFiles.Folder, "App"), new(lib, lib, "Shared")];
        HashSet<string> there = new(PathNames.Comparer) { At("Look/Colors.xaml"), At("Views/Main.xaml"), At("Look/F#.xaml"), At("Kept.xaml"), Path.Combine(lib, "Gone.xaml"), Path.Combine(lib, "Base.xaml") };

        foreach ((string file, string attribute, string written, string? now) in ((string, string, string, string?)[])[
            ("App.xaml", "Source", "Styles/Colors.xaml", "Look/Colors.xaml"), ("App.xaml", "Source", "/Styles/Colors.xaml", "/Look/Colors.xaml"),
            ("App.xaml", "Source", "avares://App/Styles/Colors.xaml", "avares://App/Look/Colors.xaml"), ("App.xaml", "Source", "ms-appx:///Styles/Colors.xaml", "ms-appx:///Look/Colors.xaml"),
            ("App.xaml", "Source", "pack://application:,,,/App;component/Styles/Colors.xaml", "pack://application:,,,/App;component/Look/Colors.xaml"),
            ("App.xaml", "Source", "pack://application:,,,/Styles/Colors.xaml", "pack://application:,,,/Look/Colors.xaml"), ("App.xaml", "StartupUri", "Main.xaml", "Views/Main.xaml"),
            ("App.xaml", "Source", "/App;component/A&amp;B.xaml", "/App;component/Look/F%23.xaml"), ("Views/Main.xaml", "Source", "Styles/Colors.xaml", "../Look/Colors.xaml"),
            ("Views/Main.xaml", "Source", "Kept.xaml", "../Kept.xaml"), ("Views/Main.xaml", "Source", "/Kept.xaml", null), ("App.xaml", "Text", "Main.xaml", null), ("App.xaml", "Source", "Styles/None.xaml", null),
            ("App.xaml", "Source", "/Shared;component/Base.xaml", null), ("App.xaml", "Source", "{StaticResource Styles/Colors.xaml}", null)])
        {
            string text = $"<Page {attribute}=\"{written}\" />";
            (IReadOnlyList<Passenger.Text.TextEdit> edits, IReadOnlyList<string> left) = XamlSources.Followed(text, At(file), moves, projects, there.Contains);
            string followed = edits.Aggregate(text, (at, edit) => at.Remove(edit.Start, edit.Length).Insert(edit.Start, edit.Text));
            Assert.True(followed == $"<Page {attribute}=\"{now ?? written}\" />" && left.Count == 0, $"{file}'s {attribute} {written} became {followed}, left [{string.Join(", ", left)}]");
        }
        (IReadOnlyList<Passenger.Text.TextEdit> none, IReadOnlyList<string> told) = XamlSources.Followed("<Page Source=\"/Gone.xaml\" />", At("App.xaml"), moves, projects, there.Contains);
        Assert.Empty(none);
        Assert.Equal(["/Gone.xaml"], told);
    }

    private static readonly string Fluent = Path.Combine(XamlFiles.Folder, "..", "packages", "Avalonia.Themes.Fluent.dll");

    private static readonly string DataGrid = Path.Combine(XamlFiles.Folder, "..", "packages", "Avalonia.Controls.DataGrid.dll");

    private static readonly string MahApps = Path.Combine(XamlFiles.Folder, "..", "packages", "MahApps.Metro.dll");

    /// <summary>An app referencing Fluent, the DataGrid and MahApps' assemblies, none of them read.</summary>
    private static readonly ProjectInputs App = new(XamlFiles.PathOf("App.csproj"), "App", "net10.0", [Fluent, DataGrid, MahApps], [], [], [], null, []);
}
