using Passenger.Languages.CSharp;

namespace Passenger.UnitTests.Languages;

/// <summary>The WPF theme a class's code sets, read from its syntax: whose theme an assignment sets, to what, and whether after
/// the class's XAML was read.</summary>
public class ThemesSetTests
{
    private static ThemesSet? In(string members, bool ofApplication = true) =>
        ThemesSet.In([$"using System.Windows; namespace Shop; public partial class App : Application {{ {members} }} public class Other {{ void Set() {{ ThemeMode = ThemeMode.Dark; }} }}"], "App", ofApplication);

    [Fact]
    public void The_theme_a_classs_code_sets_is_read_with_when_it_is_set() => Cases.Each<(string Case, string Members, ThemesSet? Set)>(
        [
            ("no assignment of its own", "void Set(Window w) { w.ThemeMode = ThemeMode.Dark; var made = new Window { ThemeMode = ThemeMode.Dark }; }", null),
            ("one in what runs later", "protected override void OnStartup(StartupEventArgs e) { Current.ThemeMode = ThemeMode.Light; }", new ThemesSet("Light", true)),
            ("the application by its whole name, its constant too", "void Set() { ((App)System.Windows.Application.Current!).ThemeMode = System.Windows.ThemeMode.System; }", new ThemesSet("System", true)),
            ("before the XAML is read", "public App() { this.ThemeMode = ThemeMode.Dark; InitializeComponent(); }", new ThemesSet("Dark", false)),
            ("once the XAML is read", "public App() { InitializeComponent(); ThemeMode = ThemeMode.Dark; }", new ThemesSet("Dark", true)),
            ("in a handler the constructor adds", "public App() { Startup += (_, _) => ThemeMode = ThemeMode.Dark; }", new ThemesSet("Dark", true)),
            ("the same twice", "public App() { ThemeMode = ThemeMode.Dark; } void Set() { ThemeMode = ThemeMode.Dark; }", new ThemesSet("Dark", true)),
            ("two themes", "void Set() { ThemeMode = ThemeMode.Dark; } void Unset() { ThemeMode = ThemeMode.Light; }", new ThemesSet(null, true)),
            ("one the text doesn't tell", "void Set(bool dark) { ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light; }", new ThemesSet(null, true)),
        ],
        row => Assert.Equal(row.Set, In(row.Members)),
        row => row.Case);

    [Fact]
    public void A_windows_code_setting_the_applications_theme_sets_none_of_its_own() =>
        Assert.Null(In("void Set() { Application.Current.ThemeMode = ThemeMode.Dark; }", ofApplication: false));
}
