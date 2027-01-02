using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>The file a new solution opens on is the one a person starts from, whichever template made it: an app's page or
/// window, else its program, a library's class, a test project's test.</summary>
public sealed class FirstFilesTests
{
    [Theory]
    [InlineData("Program.cs", "Program.cs")]
    [InlineData("Class1.cs", "Class1.cs")]
    [InlineData("Library.fs", "Library.fs")]
    [InlineData("UnitTest1.cs", "UnitTest1.cs")]
    [InlineData("Test1.cs", "MSTestSettings.cs", "Test1.cs")]
    [InlineData("Component1.razor", "Component1.razor", "ExampleJsInterop.cs", "_Imports.razor")]
    [InlineData("Pages/Index.cshtml", "Pages/Error.cshtml", "Pages/Index.cshtml", "Pages/Index.cshtml.cs", "Pages/Shared/_Layout.cshtml", "Program.cs")]
    [InlineData("Views/Home/Index.cshtml", "Controllers/HomeController.cs", "Program.cs", "Views/Home/Index.cshtml", "Views/_ViewStart.cshtml")]
    [InlineData("Components/Pages/Home.razor", "Components/App.razor", "Components/Pages/Home.razor", "Components/_Imports.razor", "Program.cs")]
    [InlineData("Components/Pages/Home.razor", "App.xaml", "Components/Pages/Home.razor", "MainPage.xaml", "MauiProgram.cs")]
    [InlineData("MainPage.xaml", "App.xaml", "App.xaml.cs", "AppShell.xaml", "MainPage.xaml", "MainPage.xaml.cs", "MauiProgram.cs")]
    [InlineData("MainWindow.xaml", "App.xaml", "App.xaml.cs", "AssemblyInfo.cs", "MainWindow.xaml", "MainWindow.xaml.cs")]
    [InlineData("Views/MainWindow.axaml", "App.axaml", "Program.cs", "ViewLocator.cs", "Views/MainWindow.axaml")]
    [InlineData("Form1.cs", "Form1.Designer.cs", "Form1.cs", "Program.cs")]
    [InlineData("AppHost.cs", "AppHost.cs", "Components/Pages/Home.razor", "Extensions.cs", "Program.cs")]
    [InlineData("Main.cs", "Main.cs", "Shapes.csproj", "main.tscn", "project.godot")]
    [InlineData("main.gd", "main.gd", "main.tscn", "project.godot")]
    public void A_new_solution_opens_on_the_file_a_person_starts_from(string expected, params string[] files)
    {
        string[] made = [.. files, .. files.Contains(expected) ? (string[])[] : [expected], "obj.txt"];
        Assert.Equal(expected, FirstFiles.MainOf(made));
        Assert.Equal(expected, FirstFiles.MainOf(made.Reverse()));
    }

    [Fact]
    public void A_project_with_no_code_of_its_own_opens_on_none() => Assert.Null(FirstFiles.MainOf(["App.csproj", "Models/Order.cs", "GlobalUsings.cs"]));

    [Theory]
    [InlineData("README.md", true)]
    [InlineData("Readme.md", true)]
    [InlineData("README", true)]
    [InlineData("README.de.md", false)]
    [InlineData("readme.txt", false)]
    public void A_folders_README_is_known_by_its_name(string name, bool known) => Assert.Equal(known, FirstFiles.IsReadme(name));
}
