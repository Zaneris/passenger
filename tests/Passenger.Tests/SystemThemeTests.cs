using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Passenger.App;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>A window set to follow the system is dark or light as the system is, as it opens and as the system turns while
/// it stands, the system stood in for inside this process (<see cref="SystemTheme.StandIn"/>), so nothing of it is
/// changed. That a window turned draws all it shows as one opened so is <see cref="LiveChangesTests"/>'.</summary>
public sealed class SystemThemeTests : IDisposable
{
    private readonly string state = TestFolders.Create("system-theme-state-");
    private readonly string folder = TestFolders.Create("system-theme-");

    public void Dispose()
    {
        TestFolders.Delete(state);
        TestFolders.Delete(folder);
    }

    [AvaloniaFact]
    public void A_window_that_follows_the_system_is_dark_or_light_as_it_is_and_turns_with_it()
    {
        File.WriteAllText(Path.Combine(folder, "One.cs"), "public class One { }\n");
        Look dark = default;
        Look light = default;
        Flow.Step("a theme chosen by name stays whatever the system turns to", () =>
        {
            MainWindow window = Opened();
            try
            {
                dark = Chosen(window, ThemeChoice.Dark);
                light = Chosen(window, ThemeChoice.Light);
                Assert.True(dark.TitleBar != light.TitleBar && dark.Editor != light.Editor && dark.Keyword != light.Keyword,
                    $"Dark ({dark}) and light ({light}) share a colour this test tells them apart by");
            }
            finally
            {
                Closed(window);
            }
        });
        Flow.Step("a window opens in the system's dark or light and turns with it", () =>
        {
            foreach (bool isDark in (bool[])[true, false])
            {
                using IDisposable system = SystemTheme.StandIn(isDark);
                MainWindow window = Opened();
                try
                {
                    Assert.Equal(ThemeChoice.System, window.Settings.Theme);
                    Follows(window, isDark, "opened");
                    using (SystemTheme.StandIn(!isDark))
                    {
                        Follows(window, !isDark, "turned while it stood");
                    }
                    Follows(window, isDark, "turned back");
                }
                finally
                {
                    Closed(window);
                }
            }
        });
        Flow.Step("the variable that stands in for the system is dark or light and nothing else", () =>
        {
            Assert.True(SystemTheme.ParseDark("dark") && !SystemTheme.ParseDark(" light "), "The variable's own words are read as others");
            Assert.All(["", "Dark", "system", "1"], word => Assert.Throws<FormatException>(() => SystemTheme.ParseDark(word)));
        });

        void Follows(MainWindow window, bool isDark, string when)
        {
            Look drawn = Drawn(window);
            string system = isDark ? "dark" : "light";
            Assert.True(window.ActualThemeVariant == (isDark ? ThemeVariant.Dark : ThemeVariant.Light) && Themes.SystemDark == isDark,
                $"The system is {system}, {when}, and the window {window.ActualThemeVariant}, the system read as dark: {Themes.SystemDark}");
            Assert.True(drawn == (isDark ? dark : light), $"The system is {system}, {when}, and the window draws {drawn}, not {(isDark ? dark : light)} as with that theme chosen by name");
        }
    }

    /// <summary>What a window draws with a theme chosen by name, the same whichever the system is.</summary>
    private static Look Chosen(MainWindow window, ThemeChoice theme)
    {
        window.ApplySettings(window.Settings with { Theme = theme });
        Look drawn = Drawn(window);
        foreach (bool isDark in (bool[])[true, false])
        {
            using IDisposable system = SystemTheme.StandIn(isDark);
            Look turned = Drawn(window);
            Assert.True(turned == drawn, $"{theme} was chosen, and the window draws {turned}, not {drawn}, once the system turned {(isDark ? "dark" : "light")}");
        }
        return drawn;
    }

    /// <summary>The window's own title bar and the code's ground as last drawn, and its keywords' colour.</summary>
    private static Look Drawn(MainWindow window)
    {
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Control bar = window.FindControl<Border>("Toolbar")!;
        Color[] drawn = Ui.Pixels(window,
        [
            bar.TranslatePoint(new Point(bar.Bounds.Width / 2, 3), window)!.Value,
            editor.TranslatePoint(new Point(editor.Bounds.Width / 2, editor.Bounds.Height * 3 / 4), window)!.Value,
        ]);
        Color keyword = editor.TryFindResource(TokenKeys.Syntax_Keyword, editor.ActualThemeVariant, out object? found) && found is ISolidColorBrush brush ? brush.Color : default;
        return new Look(drawn[0], drawn[1], keyword);
    }

    private readonly record struct Look(Color TitleBar, Color Editor, Color Keyword);

    /// <summary>The person's window on its settings as they are at first, a C# file open in it.</summary>
    private MainWindow Opened()
    {
        MainWindow window = new() { Width = 1100, Height = 700, StateFolder = state, StartsLanguageServer = false };
        window.Show();
        window.KeepSettings();
        window.OpenFolder(folder);
        Ui.Settle();
        window.OpenFile(Path.Combine(folder, "One.cs"));
        Ui.Settle();
        return window;
    }

    private static void Closed(MainWindow window)
    {
        window.ApplySettings(new AppSettings());
        window.Close();
        Ui.Settle();
    }
}
