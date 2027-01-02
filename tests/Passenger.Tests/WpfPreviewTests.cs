using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.LiveTree;
using Passenger.App.Workspace;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Inspector;
using Passenger.Text;
using static Passenger.Tests.XamlTests;

namespace Passenger.Tests;

/// <summary>WPF's previewer through the window, on Windows: <see cref="WpfXamlTests"/>' <c>dotnet new wpf</c> app (App.xaml's
/// merged brushes and heading style, a <c>d:DataContext</c> view model, a button template drawing its background) built and
/// previewed: the window with App.xaml's resources, in its app's theme or the one chosen, an edit followed, broken XAML's error with its line over the last frame,
/// a user control at its design size with its design-time data and inside a window, one naming a referenced library's XML
/// namespace, an element chosen by a click or the caret, content finding the window or page it is drawn in, the project's
/// code in design mode; elsewhere they skip.</summary>
public sealed class WpfPreviewTests : IClassFixture<WpfPreviewTests.Gallery>
{
    private const string OnlyOnWindows = "WPF draws only on Windows, so its previewer runs only there";

    private static readonly Color Accent = Color.Parse("#3574F0");

    private readonly Gallery app;

    public WpfPreviewTests(Gallery app)
    {
        this.app = app;
        if (OperatingSystem.IsWindows())
        {
            app.Reset();
        }
    }

    /// <summary>WPF's preview: a window with App.xaml's resources following an edit and saying why broken XAML did not
    /// load, at its line; a user control at its design size with its design-time data context, and one naming a referenced
    /// library's XML namespace; the caret outlining its
    /// element and a click selecting its start tag; a window's controls in design mode, the app's run showing them
    /// running; and a control writing to the previewer's standard output drawn all the same. On Windows only.</summary>
    [AvaloniaFact]
    public void A_wpf_preview_draws_a_window_or_user_control_as_the_app_does_follows_edits_and_the_caret()
    {
        Flow.StepApart("a window previews with App.xaml's resources, follows an edit, and shows why broken XAML did not load, with its line", () => new WpfPreviewTests(app), t => t.A_window_previews_with_app_xamls_resources_follows_an_edit_and_shows_why_broken_xaml_did_not_load_with_its_line());
        Flow.StepApart("a user control previews at its design size with its design-time data context", () => new WpfPreviewTests(app), t => t.A_user_control_previews_at_its_design_size_with_its_design_time_data_context());
        Flow.StepApart("a user control naming a referenced librarys XML namespace previews what the library declares", () => new WpfPreviewTests(app), t => t.A_user_control_naming_a_referenced_librarys_xml_namespace_previews_what_the_library_declares());
        Flow.StepApart("the caret outlines its element from the first frame, and clicking an element in the preview selects its start tag", () => new WpfPreviewTests(app), t => t.The_caret_outlines_its_element_from_the_first_frame_and_clicking_an_element_in_the_preview_selects_its_start_tag());
        Flow.StepApart("a window previews its controls in design mode, its chrome kept, and the app's run shows them running", () => new WpfPreviewTests(app), t => t.A_window_previews_its_controls_in_design_mode_its_window_chrome_kept_and_the_app_run_shows_them_running());
        Flow.StepApart("a preview shows the tab pressed or holding the caret, and keeps it as the page is edited", () => new WpfPreviewTests(app), t => t.A_preview_shows_the_tab_pressed_or_holding_the_caret_and_keeps_it_as_the_page_is_edited());
        Flow.StepApart("a page is drawn in the ThemeMode its app or window asks for, light or dark as chosen, and in one look where neither asks", () => new WpfPreviewTests(app), t => t.A_page_is_drawn_in_the_theme_mode_its_app_or_window_asks_for_light_or_dark_as_chosen_and_in_one_look_where_neither_asks());
        Flow.StepApart("a page is drawn in the ThemeMode its app's or its window's code sets, none of it run", () => new WpfPreviewTests(app), t => t.A_page_is_drawn_in_the_theme_mode_its_apps_or_its_windows_code_sets_none_of_it_run());
        Flow.StepApart("a control writing to the previewer's standard output is drawn and what it wrote is said as the previewed code's", () => new WpfPreviewTests(app), t => t.A_control_writing_to_the_previewers_standard_output_is_drawn_and_what_it_wrote_is_said_as_the_previewed_codes());
    }

    /// <summary>A program on .NET Framework, its project of the format from before the SDK and its process 32-bit, and a library of
    /// views, their own previewer drawing each: the program's page with App.xaml's resources and a library's control, which
    /// takes its colour from the app's configuration as a 32-bit process alone; an edit followed, XAML that doesn't load said
    /// at its line, an element's properties told; and the library's view, of no configuration, with its design-time data.</summary>
    [AvaloniaFact]
    public void A_page_on_net_framework_is_drawn_as_its_app_has_it()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        string folder = OnNetFramework();
        MainWindow window = Ui.OpenFolder(folder, 1400, 900, languageServer: false);
        try
        {
            Flow.Step("a page of an older project is drawn in a 32-bit process with the app's resources and configuration, and follows edits", () =>
            {
                Assert.Null(window.OpenFile(Path.Combine(folder, "Desk", "Main.xaml")));
                CodeEditor editor = window.EditorArea.CodeEditor;
                XamlPreview preview = Previewed(window, window.EditorArea.Active!);
                Assert.Null(preview.Error);
                Assert.Equal(Colors.SeaGreen, At(preview, editor, "<lib:Badge"));
                Ui.WaitFor(() => preview.PreviewerSaid.Any(l => l == $"{PreviewWire.PreviewedCodeWrote}Badge's code ran"),
                    () => $"the previewer's log to say what the control wrote, where it kept [{string.Join(" | ", preview.PreviewerSaid)}]", TimeSpan.FromSeconds(30));
                Assert.Equal(Accent, At(preview, editor, "<Border Background=\"{StaticResource"));
                Ui.PlaceAfter(editor, "<lib:Badge");
                window.ShowToolWindow(ToolWindowIds.Properties);
                Ui.Settle();
                Told(window, "MinHeight", "40", given: true);
                window.DockHost.Close(ToolWindowIds.Properties);
                Replace(editor, "Height=\"30\"", "Height=\"50\"");
                Ui.WaitFor(() => ElementOf(preview, editor, "<Border Background=\"{StaticResource").Box.Height == 50, () => $"the preview to follow the edit ({preview.Status})", TimeSpan.FromSeconds(30));
                Replace(editor, "<lib:Badge", "<lib:Bagde");
                Ui.WaitFor(() => preview.Error?.English.Contains("Bagde", StringComparison.Ordinal) == true, () => $"why the page doesn't load, not {preview.Error}", TimeSpan.FromSeconds(30));
                Assert.Contains("(line 5, column ", preview.Error!.English, StringComparison.Ordinal);
                Replace(editor, "<lib:Bagde", "<lib:Badge");
                Ui.WaitFor(() => preview.Error is null, "the page to load again", TimeSpan.FromSeconds(30));
                Ui.Run(window, AppActions.SaveAll);
            });
            Flow.Step("a library's view is drawn with its design-time data", () =>
            {
                Assert.Null(window.OpenFile(Path.Combine(folder, "Lib", "Card.xaml")));
                CodeEditor editor = window.EditorArea.CodeEditor;
                OpenDocument document = window.EditorArea.Active!;
                Ui.WaitFor(() => window.PreviewOf(document) is { } shown && (shown.Frame is not null || shown.Error is not null),
                    () => $"the view beside its XAML, as the page before it was ({window.PreviewOf(document)?.Status})", TimeSpan.FromSeconds(90));
                XamlPreview preview = window.PreviewOf(document)!;
                Assert.Null(preview.Error);
                Assert.Equal(new Size(200, 100), preview.FrameSize);
                Assert.True(ElementOf(preview, editor, "<TextBlock").Box.Width > 10, "The view's design-time data is not shown");
            });
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }

        Color At(XamlPreview preview, CodeEditor editor, string tag) =>
            Ui.Pixel(window, window.PreviewPaneOf(window.EditorArea.Active!)!.Frame.TranslatePoint(ElementOf(preview, editor, tag).Box.Center, window)!.Value);
    }

    /// <summary>Desk, a WPF program for x86 whose project is of the format from before the SDK, and Lib, a library of views of
    /// the SDK's format, both on .NET Framework 4.8.</summary>
    private static string OnNetFramework()
    {
        string folder = PathNames.Canonical(TestFolders.Create("wpfpreview48-"));
        TestFolders.Write(folder, "Lib/Lib.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net48</TargetFramework>
                <UseWPF>true</UseWPF>
              </PropertyGroup>
              <ItemGroup>
                <Reference Include="System.Configuration" />
              </ItemGroup>
            </Project>

            """);
        TestFolders.Write(folder, "Lib/Badge.cs", """
            using System;
            using System.Configuration;
            using System.Windows.Controls;
            using System.Windows.Markup;
            using System.Windows.Media;

            [assembly: XmlnsDefinition("http://example.com/lib", "Lib")]

            namespace Lib
            {
                public class Badge : Border
                {
                    public Badge()
                    {
                        MinHeight = 40;
                        Console.WriteLine("Badge's code ran");
                        string ground = ConfigurationManager.AppSettings["Ground"];
                        Background = IntPtr.Size == 4 && ground != null ? (Brush)new BrushConverter().ConvertFromString(ground) : Brushes.Red;
                    }
                }

                public class Order
                {
                    public string Customer { get { return "Ada"; } }
                }

                public partial class Card : UserControl
                {
                    public Card()
                    {
                        InitializeComponent();
                    }
                }
            }

            """);
        TestFolders.Write(folder, "Lib/Card.xaml", """
            <UserControl x:Class="Lib.Card" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                         xmlns:d="http://schemas.microsoft.com/expression/blend/2008" xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" mc:Ignorable="d"
                         xmlns:local="clr-namespace:Lib" d:DesignWidth="200" d:DesignHeight="100" d:DataContext="{d:DesignInstance local:Order, IsDesignTimeCreatable=True}">
                <TextBlock Text="{Binding Customer}" HorizontalAlignment="Left" />
            </UserControl>

            """);
        TestFolders.Write(folder, "Desk/Desk.csproj", """
            <?xml version="1.0" encoding="utf-8"?>
            <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
              <Import Project="$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props" Condition="Exists('$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props')" />
              <PropertyGroup>
                <Configuration Condition=" '$(Configuration)' == '' ">Debug</Configuration>
                <Platform Condition=" '$(Platform)' == '' ">AnyCPU</Platform>
                <ProjectGuid>{0E7A1D55-1111-4222-8333-444455556699}</ProjectGuid>
                <OutputType>WinExe</OutputType>
                <RootNamespace>Desk</RootNamespace>
                <AssemblyName>Desk</AssemblyName>
                <TargetFrameworkVersion>v4.8</TargetFrameworkVersion>
                <ProjectTypeGuids>{60dc8134-eba5-43b8-bcc9-bb4bc16c2548};{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}</ProjectTypeGuids>
                <PlatformTarget>x86</PlatformTarget>
                <OutputPath>bin\Debug\</OutputPath>
                <DebugType>full</DebugType>
              </PropertyGroup>
              <ItemGroup>
                <Reference Include="System" />
                <Reference Include="System.Xaml" />
                <Reference Include="WindowsBase" />
                <Reference Include="PresentationCore" />
                <Reference Include="PresentationFramework" />
              </ItemGroup>
              <ItemGroup>
                <ApplicationDefinition Include="App.xaml" />
                <Page Include="Main.xaml" />
                <Compile Include="Main.xaml.cs" />
                <None Include="App.config" />
                <ProjectReference Include="..\Lib\Lib.csproj" />
              </ItemGroup>
              <Import Project="$(MSBuildToolsPath)\Microsoft.CSharp.targets" />
            </Project>

            """);
        TestFolders.Write(folder, "Desk/App.config", "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<configuration>\n  <appSettings>\n    <add key=\"Ground\" value=\"SeaGreen\" />\n  </appSettings>\n</configuration>\n");
        TestFolders.Write(folder, "Desk/App.xaml", """
            <Application x:Class="Desk.App" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" StartupUri="Main.xaml">
                <Application.Resources>
                    <SolidColorBrush x:Key="Accent" Color="#3574F0" />
                </Application.Resources>
            </Application>

            """);
        TestFolders.Write(folder, "Desk/Main.xaml", """
            <Window x:Class="Desk.Main" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                    xmlns:lib="http://example.com/lib" Title="Desk" Width="320" Height="240">
                <StackPanel>
                    <Border Background="{StaticResource Accent}" Height="30" />
                    <lib:Badge />
                </StackPanel>
            </Window>

            """);
        TestFolders.Write(folder, "Desk/Main.xaml.cs", """
            namespace Desk
            {
                public partial class Main : System.Windows.Window
                {
                    public Main()
                    {
                        InitializeComponent();
                    }
                }
            }

            """);
        return folder;
    }

    private void A_window_previews_with_app_xamls_resources_follows_an_edit_and_shows_why_broken_xaml_did_not_load_with_its_line()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        MainWindow window = app.Open(app.PathOf("MainWindow.xaml"));
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        XamlPreview preview = Previewed(window, document);
        Assert.Null(preview.Error);
        Assert.Equal("Live", preview.Status.English);
        XamlPreviewPane pane = window.PreviewPaneOf(document)!;
        Greyed(pane, XamlWords.ThemeUnasked);
        Color At(Point point) => Ui.Pixel(window, pane.Frame.TranslatePoint(point, window) ?? throw new InvalidOperationException("The preview's frame is not on the window"));

        PreviewElement button = ElementOf(preview, editor, "<Button x:Name=\"Go\"");
        Assert.True(button.Box.Width > 100, $"The button is drawn {button.Box.Width} wide, not across the window");
        Assert.Equal(Accent, At(new Point(button.Box.X + 24, button.Box.Center.Y)));

        // The button's own values are edited in the Properties window as an Avalonia element's are, those its XAML doesn't set at what it is drawn with.
        string written = document.Text.Snapshot.ToString();
        Ui.PlaceAfter(editor, "<Button x:Name=\"Go\"");
        window.ShowToolWindow(ToolWindowIds.Properties);
        // Shown, it takes the keys into its filter once it is laid out.
        Ui.Settle();
        Ui.WaitFor(() => window.XamlValuesShown?.Rows.Any(r => r is { Property: "MinWidth", IsSet: false }) == true, () => $"the button's properties in the Properties window, not {window.XamlValuesShown?.Shown.Element}'s");
        Passenger.App.Xaml.XamlValues values = window.XamlValuesShown!;
        Assert.DoesNotContain(values.Rows, r => r.Property.EndsWith(".FlowDirection", StringComparison.Ordinal));
        Told(window, "MinWidth", "0", given: false);
        Told(window, "HorizontalAlignment", "Stretch", given: false);
        Told(window, "Foreground", "#FF000000", given: true);
        Assert.True(Offered<ComboBox>(values, "HorizontalAlignment")?.SelectedItem as string == "Stretch", "HorizontalAlignment offers no list at the value drawn");
        Assert.True(Offered<Button>(values, "Foreground") is not null, "Foreground offers no picker at the colour drawn");
        Assert.DoesNotContain(values.GetVisualDescendants().OfType<WrappingWords>(), w => w.IsEffectivelyVisible && w.Text == XamlWords.FromElsewhere.Shown);
        values.List.List.SelectedItem = values.Rows.First(r => r.Property == "MinWidth");
        values.RowOf("MinWidth");
        ListKeys.Hold(values.List.List);
        Ui.Press(window, "Enter");
        Ui.WaitFor(() => values.RowOf("MinWidth")?.Box is { IsVisible: true, IsKeyboardFocusWithin: true }, () => $"MinWidth to be typed in its row, the keys in {window.FocusManager?.GetFocusedElement()} of {(window.FocusManager?.GetFocusedElement() as Control)?.DataContext}");
        window.KeyTextInput("60");
        Ui.Press(window, "Enter");
        Ui.WaitFor(() => document.Text.Snapshot.ToString().Contains(" MinWidth=\"60\"", StringComparison.Ordinal), () => $"MinWidth in the page, which is now:\n{document.Text.Snapshot}");
        editor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Assert.Equal(written, document.Text.Snapshot.ToString());
        window.DockHost.Close(ToolWindowIds.Properties);
        Ui.Settle();

        // Below the panel's children, where its own background shows once the edit gives it one.
        PreviewElement panel = ElementOf(preview, editor, "<StackPanel Margin=\"12\"");
        Point below = new(panel.Box.Center.X, panel.Box.Bottom - 20);
        Color orange = Color.Parse("#E2A33F");
        Assert.NotEqual(orange, At(below));
        Ui.PlaceAfter(editor, "<StackPanel");
        window.KeyTextInput(" Background=\"#E2A33F\"");
        Ui.WaitFor(() => At(below) == orange, "the preview drawing the panel's new background once typing paused", TimeSpan.FromSeconds(30));

        // App.xaml held by another program as the edit is drawn costs that picture alone: the next edit draws again (#4136).
        using (new FileStream(app.PathOf("App.xaml"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Replace(editor, "#E2A33F", "#3FA3E2");
            Ui.Settle();
            Assert.Equal(orange, At(below));
        }
        Replace(editor, "#3FA3E2", "#A33FE2");
        Ui.WaitFor(() => At(below) == Color.Parse("#A33FE2"), "the preview drawing the next edit once App.xaml can be read again", TimeSpan.FromSeconds(30));

        // XAML that does not load: the previewer's XML reader ends a line at the lone '\r' the editor reads inside its line.
        Replace(editor, "Title=\"Gallery\" Height", "Title=\"Gallery\"\r Height");
        Replace(editor, "</StackPanel>", "</StackPane>");
        int line = editor.Document.Snapshot.GetLineFromOffset(editor.Document.Snapshot.ToString().IndexOf("</StackPane>", StringComparison.Ordinal)) + 1;
        Ui.WaitFor(() => preview.Error is not null, "the previewer saying why the XAML did not load", TimeSpan.FromSeconds(30));
        Assert.Contains($"(line {line}, column ", preview.Error?.English, StringComparison.Ordinal);
        Assert.Contains("StackPane", preview.Error?.English, StringComparison.Ordinal);
        Ui.WaitFor(() => pane.ErrorShown is not null, "the error over the last frame, once the typing rested", TimeSpan.FromSeconds(30));
        Assert.NotNull(preview.Frame);
        Replace(editor, "</StackPane>", "</StackPanel>");
        Ui.WaitFor(() => preview.Error is null && pane.ErrorShown is null, "the error gone once the XAML loads again", TimeSpan.FromSeconds(30));
        window.Close();
    }

    /// <summary>Its root tag holds a lone '\r', which the previewer's XML reader counts as a line's end and the editor does
    /// not, so the places its boxes come with run a line ahead of the editor's below it: each still lands on its element.</summary>
    private void A_user_control_previews_at_its_design_size_with_its_design_time_data_context()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        string card = app.Write("Card.xaml", Card.Replace("d:DesignWidth=\"320\" d:DesignHeight", "d:DesignWidth=\"320\"\r d:DesignHeight", StringComparison.Ordinal));
        MainWindow window = app.Open(card);
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        XamlPreview preview = Previewed(window, document);
        Assert.Null(preview.Error);
        Assert.Equal(new Size(320, 120), preview.FrameSize);
        Assert.Equal(new PixelSize(320, 120), preview.Frame!.PixelSize);
        XamlPreviewPane pane = window.PreviewPaneOf(document)!;
        Assert.Equal(Accent, Ui.Pixel(window, pane.Frame.TranslatePoint(new Point(310, 110), window)!.Value));

        PreviewElement greeting = ElementOf(preview, editor, "<TextBlock Text=\"{Binding Greeting}\"");
        PreviewElement owner = ElementOf(preview, editor, "<TextBlock Text=\"{Binding Owner.Name}\"");
        Assert.True(greeting.Box.Width > 10, $"The greeting is drawn {greeting.Box.Width} wide: the view model's \"Hello\" is not shown");
        Assert.True(owner.Box.Width > 10, $"The owner's name is drawn {owner.Box.Width} wide: the view model's \"Ada\" is not shown");

        // What the greeting's XAML doesn't set shows as it is drawn, and the view model it has only by design time as its type.
        Ui.PlaceAfter(editor, "<TextBlock Text=\"{Binding Greeting}\"");
        window.ShowToolWindow(ToolWindowIds.Properties);
        Ui.Settle();
        Told(window, "TextWrapping", "NoWrap", given: true);
        Told(window, "DataContext", "MainViewModel", given: true);
        window.DockHost.Close(ToolWindowIds.Properties);
        Ui.Settle();

        Replace(editor, "IsDesignTimeCreatable=True", "IsDesignTimeCreatable=False");
        Ui.WaitFor(() => preview.Elements.Any(e => TagOf(editor, e).Contains("{Binding Greeting}", StringComparison.Ordinal) && e.Box.Width == 0),
            "the greeting drawn empty from the stand-in", TimeSpan.FromSeconds(30));
        Assert.Null(preview.Error);
        window.Close();
    }

    /// <summary>A user control naming a library the project references by its XML namespace (an XmlnsDefinition's URI, as
    /// Microsoft.Xaml.Behaviors' <c>i:</c> is) previews its control and attached property, where the previewer, loading
    /// the project's own assembly alone, said the namespace's members were unknown (#2273).</summary>
    private void A_user_control_naming_a_referenced_librarys_xml_namespace_previews_what_the_library_declares()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        string gallery = File.ReadAllText(app.PathOf("Gallery.csproj"));
        string framework = System.Text.RegularExpressions.Regex.Match(gallery, "<TargetFramework>([^<]+)</TargetFramework>").Groups[1].Value;
        string badges = TestFolders.Create("badges-");
        File.WriteAllText(Path.Combine(badges, "Badges.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{framework}</TargetFramework>
                <UseWPF>true</UseWPF>
              </PropertyGroup>
            </Project>

            """);
        File.WriteAllText(Path.Combine(badges, "Badge.cs"), Badges);
        app.Write("Gallery.csproj", gallery.Replace("</Project>", $"""
              <ItemGroup>
                <ProjectReference Include="{Path.Combine(badges, "Badges.csproj")}" />
              </ItemGroup>
            </Project>
            """, StringComparison.Ordinal));
        MainWindow window = app.Open(app.Write("Ribbons.xaml", Ribbons));
        CodeEditor editor = window.EditorArea.CodeEditor;
        XamlPreview preview = Previewed(window, window.EditorArea.Active!);
        Assert.True(preview.Error is null, $"The user control naming the library's XML namespace did not preview: {preview.Error}");
        PreviewElement ribbon = ElementOf(preview, editor, "<b:Ribbon");
        Assert.True(ribbon.Box.Width > 100 && ribbon.Box.Height > 10, $"The library's ribbon is drawn {ribbon.Box.Width} by {ribbon.Box.Height}, not across the control");
        window.Close();
    }

    /// <summary>A library's control and attached property under an XML namespace of its own.</summary>
    private const string Badges = """
        using System.Windows;
        using System.Windows.Controls;
        using System.Windows.Markup;

        [assembly: XmlnsDefinition("https://passenger.example/badges", "Badges")]

        namespace Badges;

        public class Ribbon : Border
        {
        }

        public static class Badge
        {
            public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached("Text", typeof(string), typeof(Badge));

            public static string GetText(DependencyObject element) => (string)element.GetValue(TextProperty);

            public static void SetText(DependencyObject element, string value) => element.SetValue(TextProperty, value);
        }

        """;

    /// <summary>A user control drawing the library's ribbon by its XML namespace, with its attached property set.</summary>
    private const string Ribbons = """
        <UserControl x:Class="Gallery.Ribbons"
                     xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                     xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                     xmlns:d="http://schemas.microsoft.com/expression/blend/2008"
                     xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"
                     xmlns:b="https://passenger.example/badges"
                     mc:Ignorable="d"
                     d:DesignWidth="320" d:DesignHeight="120">
            <StackPanel>
                <b:Ribbon b:Badge.Text="New" Height="40" Background="#E2A33F" />
            </StackPanel>
        </UserControl>

        """;

    private void The_caret_outlines_its_element_from_the_first_frame_and_clicking_an_element_in_the_preview_selects_its_start_tag()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        MainWindow window = app.Open(app.PathOf("MainWindow.xaml"));
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        Ui.PlaceAfter(editor, "<Button x:Name=\"G");
        XamlPreview preview = Previewed(window, document);
        XamlPreviewPane pane = window.PreviewPaneOf(document)!;
        Point OnWindow(Point inFrame) => pane.Frame.TranslatePoint(inFrame, window) ?? throw new InvalidOperationException("The preview's frame is not on the window");

        // The caret was in the button's tag before the frame came, so the first frame outlines it.
        PreviewElement button = ElementOf(preview, editor, "<Button x:Name=\"Go\"");
        Assert.Equal(button.Box, pane.Outlined);
        OutlineAround(window, pane, button);
        Point beside = OnWindow(new Point(button.Box.X - (XamlPreviewPane.OutlineWidth / 2), button.Box.Center.Y));
        Color outlined = Ui.Pixel(window, beside);

        PreviewElement heading = ElementOf(preview, editor, "<TextBlock Style=\"{StaticResource Heading}\"");
        Point at = OnWindow(new Point(heading.Box.X + 24, heading.Box.Center.Y));
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Ui.Settle();
        string text = editor.Document.Snapshot.ToString();
        int start = text.IndexOf("<TextBlock Style=\"{StaticResource Heading}\"", StringComparison.Ordinal);
        int end = text.IndexOf("/>", start, StringComparison.Ordinal) + 2;
        Assert.Equal(new Selection(end, start), editor.Selections.Primary with { PreferredX = double.NaN });
        Assert.Equal(heading.Box, pane.Outlined);
        OutlineAround(window, pane, heading);
        Assert.NotEqual(outlined, Ui.Pixel(window, beside));

        Ui.PlaceAfter(editor, "<ListBox ItemsSource");
        Ui.Settle();
        PreviewElement list = ElementOf(preview, editor, "<ListBox ItemsSource");
        Assert.Equal(list.Box, pane.Outlined);
        OutlineAround(window, pane, list);
        Ui.PlaceAfter(editor, "<Window.Resources>");
        Ui.Settle();
        Assert.Equal(ElementOf(preview, editor, "<Window x:Class").Box, pane.Outlined);
        window.Close();
    }

    /// <summary>The preview runs the project's code in design mode, so a control that asks as it is made shows what it shows
    /// at design time; the app run is not in design mode, and the same control shows it is running. The window's
    /// WindowChrome, which WPF leaves to a designer in design mode, still makes the whole window its content's, as the app
    /// draws it, with no title bar drawn above.</summary>
    private void A_window_previews_its_controls_in_design_mode_its_window_chrome_kept_and_the_app_run_shows_them_running()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        app.Write("ModeSign.xaml", ModeSign);
        app.Write("ModeSign.xaml.cs", ModeSignCodeBehind);
        app.Write("MainWindow.xaml.cs", ModesCodeBehind);
        string modes = app.Write("MainWindow.xaml", Modes);
        MainWindow window = app.Open(modes);
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        XamlPreview preview = Previewed(window, document);
        Assert.Null(preview.Error);
        XamlPreviewPane pane = window.PreviewPaneOf(document)!;

        Assert.True(Math.Abs(preview.FrameSize.Width - 400) <= 1 && Math.Abs(preview.FrameSize.Height - 300) <= 1,
            $"The window with a WindowChrome is drawn {preview.FrameSize}, not 400 × 300: its chrome was left out and the system's frame drawn");

        // DesignerProperties.GetIsInDesignMode(this) in its constructor: drawn as wide as "design" written out, not "running".
        PreviewElement sign = ElementOf(preview, editor, "<local:ModeSign");
        PreviewElement written = ElementOf(preview, editor, "<TextBlock Text=\"design\"");
        Assert.True(written.Box.Width > 10, $"The word \"design\" written out is drawn {written.Box.Width} wide");
        Assert.True(Math.Abs(sign.Box.Width - written.Box.Width) < 0.5,
            $"The control that says whether it is in design mode is drawn {sign.Box.Width} wide, the word \"design\" {written.Box.Width}: the preview ran it out of design mode");
        // LicenseManager.UsageMode, in its colour.
        Color licence = Ui.Pixel(window, pane.Frame.TranslatePoint(new Point(sign.Box.X + 3, sign.Box.Bottom - 3), window)!.Value);
        Assert.True(licence == Found, licence == Missing
            ? "LicenseManager.UsageMode said Runtime to the control previewed, not Designtime"
            : $"The control that says LicenseManager's usage mode is drawn {licence}, neither the colour of design time nor of run time");

        Ui.Launched(window, window.RunAsync(), "the app to build and start", TimeSpan.FromMinutes(4));
        Ui.WaitFor(() => window.Session.RunApp is { State: LiveAppState.Connected }, $"the app's inspector to say hello ({window.Status})", TimeSpan.FromMinutes(2));
        Assert.Equal("running", TextOf(window.Session.RunApp!, "Said"));
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Runner.IsRunning, "the app to stop");
        window.Close();
    }

    /// <summary>A user control of tabs, an expander and more tabs (<see cref="PreviewPartsFlow"/>).</summary>
    private void A_preview_shows_the_tab_pressed_or_holding_the_caret_and_keeps_it_as_the_page_is_edited()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        string page = app.Write("Parts.xaml", "<UserControl xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" Width=\"360\">\n"
            + PreviewPartsFlow.Content("{Binding SelectedIndex, ElementName=Kept, Mode=TwoWay}", "{Binding Text, ElementName=Letters}") + "\n</UserControl>\n");
        MainWindow window = app.Open(page);
        OpenDocument document = window.EditorArea.Active!;
        XamlPreview preview = Previewed(window, document);
        Assert.Null(preview.Error);
        PreviewPartsFlow.Check(window, document, preview, window.PreviewPaneOf(document)!, window.EditorArea.CodeEditor);
        window.Close();
    }

    /// <summary>An app whose App.xaml asks for dark (#3761): its page is drawn so at first, then light or dark as chosen, the values
    /// beside it those of the theme drawn; a window's own theme wins, as in the app; and with none asked for the page keeps its
    /// one look, the chooser greyed saying why.</summary>
    private void A_page_is_drawn_in_the_theme_mode_its_app_or_window_asks_for_light_or_dark_as_chosen_and_in_one_look_where_neither_asks()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        string plain = File.ReadAllText(app.PathOf("App.xaml"));
        string Asking(string mode) => plain.Replace("<Application ", $"<Application ThemeMode=\"{mode}\" ", StringComparison.Ordinal);
        app.Write("App.xaml", Asking("Dark"));
        app.Write("MainWindow.xaml.cs", ModesCodeBehind);
        string control = app.Write("Plain.xaml", Plain);
        MainWindow window = app.Open(app.Write("MainWindow.xaml", Themed));
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        Ui.PlaceAfter(editor, "<TextBlock");
        XamlPreview preview = Previewed(window, document);
        Assert.Null(preview.Error);
        XamlPreviewPane pane = window.PreviewPaneOf(document)!;
        void Drawn(XamlPreview shown, XamlPreviewPane on, bool dark, string why) => DrawnIn(window, shown, on, dark, why);
        Drawn(preview, pane, dark: true, "as its app asks for");
        Assert.True(pane.ThemeChooser is { IsVisible: true, IsEnabled: true, SelectedIndex: 0 }, "The preview of an app that asks for a theme offers none, or doesn't start in the app's own");
        window.ShowToolWindow(ToolWindowIds.Properties);
        Ui.Settle();
        Told(window, "Foreground", "#FFFFFFFF", given: true);
        foreach ((int chosen, bool dark, string words) in ((int, bool, string)[])[(1, false, "#E4000000"), (2, true, "#FFFFFFFF"), (1, false, "#E4000000")])
        {
            pane.ThemeChooser.SelectedIndex = chosen;
            Drawn(preview, pane, dark, "as chosen");
            Told(window, "Foreground", words, given: true);
        }
        window.DockHost.Close(ToolWindowIds.Properties);
        Ui.Settle();

        // The window's own holds over the choice, as over its app's.
        const string Own = " ThemeMode=\"Dark\"";
        Replace(editor, " Title=\"Themed\"", Own + " Title=\"Themed\"");
        Drawn(preview, pane, dark: true, "as the window itself asks for");
        Greyed(pane, XamlWords.ThemeOfPage);
        Replace(editor, Own, "");
        Drawn(preview, pane, dark: false, "as chosen again, the window asking for none");
        Assert.True(pane.ThemeChooser is { IsEnabled: true, SelectedIndex: 1 }, "The choice was lost while the window asked for a theme itself");

        // A control has no window of its own: it is drawn on the theme's ground, in the theme chosen last.
        window.OpenFile(control);
        Ui.Settle();
        OpenDocument beside = window.EditorArea.Active!;
        if (window.PreviewOf(beside) is null)
        {
            Assert.True(window.Perform(AppActions.XamlPreview), $"XAML Preview could not run: {window.Status}");
        }
        XamlPreview other = window.PreviewOf(beside)!;
        Ui.WaitFor(() => other.Frame is not null, () => $"the control's first frame ({other.Status} {other.Error})", TimeSpan.FromSeconds(90));
        XamlPreviewPane otherPane = window.PreviewPaneOf(beside)!;
        Assert.Equal(1, otherPane.ThemeChooser.SelectedIndex);
        Drawn(other, otherPane, dark: false, "as chosen for the page before");
        otherPane.ThemeChooser.SelectedIndex = 0;
        Drawn(other, otherPane, dark: true, "as its app asks for");

        // The system's, for an app that asks for that; then an app that asks for none.
        CodeEditor over = window.EditorArea.CodeEditor;
        File.WriteAllText(app.PathOf("App.xaml"), Asking("System"));
        Replace(over, "Text=\"A control\"", "Text=\"A control.\"");
        Drawn(other, otherPane, dark: Themes.SystemDark == true, "as the system is");
        File.WriteAllText(app.PathOf("App.xaml"), plain);
        otherPane.ThemeChooser.SelectedIndex = 2;
        Replace(over, "Text=\"A control.\"", "Text=\"A control\"");
        Ui.WaitFor(() => !otherPane.ThemeChooser.IsEnabled, () => $"the chooser greyed for an app that asks for no theme ({other.Status})", TimeSpan.FromMinutes(1));
        Greyed(otherPane, XamlWords.ThemeUnasked);
        Drawn(other, otherPane, dark: false, "in its one look, whatever was chosen");
        window.Close();
    }

    /// <summary>What an app's code and its window's say of the theme beside their XAML (#3761), read at each drawing: what is set
    /// once the XAML was read wins over it, what the constructor set before doesn't, and one that may be several is the app's to
    /// choose, in the system's theme at first.</summary>
    private void A_page_is_drawn_in_the_theme_mode_its_apps_or_its_windows_code_sets_none_of_it_run()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        string plain = File.ReadAllText(app.PathOf("App.xaml"));
        app.Write("App.xaml.cs", AppCode("protected override void OnStartup(StartupEventArgs e) => Current.ThemeMode = ThemeMode.Dark;"));
        app.Write("MainWindow.xaml.cs", ModesCodeBehind);
        MainWindow window = app.Open(app.Write("MainWindow.xaml", Themed));
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        XamlPreview preview = Previewed(window, document);
        Assert.Null(preview.Error);
        XamlPreviewPane pane = window.PreviewPaneOf(document)!;
        string said = "Orders";
        void Again(string file, string text)
        {
            File.WriteAllText(app.PathOf(file), text);
            Replace(editor, $"Text=\"{said}\"", $"Text=\"{said}.\"");
            said += ".";
        }
        void Offered(bool dark, string why)
        {
            DrawnIn(window, preview, pane, dark, why);
            Ui.WaitFor(() => pane.ThemeChooser is { IsVisible: true, IsEnabled: true }, () => $"the theme to choose, {why} ({ToolButtons.WhyGreyed(pane.ThemeChooser)?.English})");
        }
        Offered(dark: true, "as the app's code sets it");

        Again("App.xaml", plain.Replace("<Application ", "<Application ThemeMode=\"Light\" ", StringComparison.Ordinal));
        Offered(dark: true, "as the app's code sets it once App.xaml was read");
        Again("App.xaml.cs", AppCode("public App() => ThemeMode = ThemeMode.Dark;"));
        Offered(dark: false, "as App.xaml asks for after its constructor");

        File.WriteAllText(app.PathOf("App.xaml"), plain);
        Again("App.xaml.cs", AppCode("public static void Choose(bool dark) => Current.ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;"));
        Offered(dark: Themes.SystemDark == true, "as the system is, for an app whose code may set either");
        pane.ThemeChooser.SelectedIndex = 2;
        Offered(dark: true, "as chosen");
        pane.ThemeChooser.SelectedIndex = 1;
        Offered(dark: false, "as chosen");

        Again("MainWindow.xaml.cs", ModesCodeBehind.Replace("InitializeComponent();", "InitializeComponent();\n        ThemeMode = ThemeMode.Dark;", StringComparison.Ordinal));
        DrawnIn(window, preview, pane, dark: true, "as the window's code sets it, over the one chosen");
        Greyed(pane, XamlWords.ThemeOfPage);
        window.Close();
    }

    /// <summary>App.xaml.cs with a member of its own.</summary>
    private static string AppCode(string member) => $$"""
        #pragma warning disable WPF0001
        using System.Windows;

        namespace Gallery;

        public partial class App : Application
        {
            {{member}}
        }

        """;

    private static void DrawnIn(MainWindow window, XamlPreview shown, XamlPreviewPane on, bool dark, string why)
    {
        bool Ground(Func<Rect, Point> at) => on.Frame.TranslatePoint(at(new Rect(shown.FrameSize)), window) is { } inside && Ui.Pixel(window, inside).G < 100 == dark;
        Ui.WaitFor(() => shown.Error is null && Ground(frame => new Point(frame.Center.X, frame.Bottom - 12)) && Ground(frame => new Point(frame.Center.X, 6)),
            () => $"the page {(dark ? "dark" : "light")}, its title bar too, {why} ({shown.Status} {shown.Error})", TimeSpan.FromMinutes(1));
    }

    private static void Greyed(XamlPreviewPane pane, Words why)
    {
        Assert.True(pane.ThemeChooser is { IsVisible: true, IsEnabled: false, SelectedIndex: 0 }, "The theme can still be chosen where it changes nothing");
        Assert.Equal(why.English, ToolButtons.WhyGreyed(pane.ThemeChooser)?.English);
    }

    /// <summary>A window with room below its words, where its ground shows.</summary>
    private const string Themed = """
        <Window x:Class="Gallery.MainWindow"
                xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                Title="Themed" Height="300" Width="400">
            <StackPanel Margin="12">
                <TextBlock Text="Orders" />
                <Button Content="Save" Margin="0,8" />
                <CheckBox Content="Paid" />
            </StackPanel>
        </Window>

        """;

    /// <summary>A user control of the page's kind, with nothing of its own behind its words.</summary>
    private const string Plain = """
        <UserControl xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Width="300" Height="160">
            <TextBlock Text="A control" HorizontalAlignment="Left" VerticalAlignment="Center" />
        </UserControl>

        """;

    /// <summary>A user control whose control writes to the previewer's standard output as it is made, by each way there is
    /// (<see cref="LoudCode"/>): the previewer's answers go on unharmed, the control drawn, and what it wrote is in the
    /// previewer's log as the previewed code's.</summary>
    private void A_control_writing_to_the_previewers_standard_output_is_drawn_and_what_it_wrote_is_said_as_the_previewed_codes()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        app.Write("Loud.cs", Loud);
        app.Write("Keeper.cs", Keeper);
        app.Write("Shout.xaml.cs", ShoutCodeBehind);
        string shout = app.Write("Shout.xaml", Shout);
        MainWindow window = app.Open(shout);
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        XamlPreview preview = Previewed(window, document);
        Assert.Null(preview.Error);
        Assert.True(ElementOf(preview, editor, "<local:Loud").Box.Width > 10, "The control that wrote to the standard output is not drawn");
        string[] Kept() => [.. preview.PreviewerSaid];
        Ui.WaitFor(() => Kept().Any(l => l.StartsWith($"{PreviewWire.PreviewedCodeWrote}Loud wrote ", StringComparison.Ordinal)),
            () => $"the previewer's log to say what the control wrote as the previewed code's, where it kept [{string.Join(" | ", Kept())}]", TimeSpan.FromSeconds(30));

        // Its properties told with none of the app's code run for them: neither the property's getter nor its value's own words.
        Ui.PlaceAfter(editor, "<local:Keeper");
        window.ShowToolWindow(ToolWindowIds.Properties);
        Ui.Settle();
        Told(window, "Kept", "Keepsake", given: false);
        Told(window, "MinWidth", "0", given: false);
        Assert.DoesNotContain(Kept(), l => l.Contains(KeeperRan, StringComparison.Ordinal));
        window.Close();
    }

    /// <summary>A text block that, as it is made, writes to the standard output by each way there is (<see cref="LoudCode"/>).</summary>
    private const string Loud = LoudCode.Usings + """
        using System.Windows.Controls;

        namespace Gallery;

        public class Loud : TextBlock
        {

        """ + LoudCode.Declared + """
            public Loud()
            {
                Text = "Loud";

        """ + LoudCode.Writes + """
            }
        }

        """;

    private const string KeeperRan = "Keeper's code ran";

    /// <summary>An element whose property's getter, and whose value's own words, say on the console that they ran.</summary>
    private const string Keeper = $$"""
        using System;
        using System.Windows;

        namespace Gallery;

        public class Keepsake
        {
            public override string ToString()
            {
                Console.WriteLine("{{KeeperRan}}");
                return "Words";
            }
        }

        public class Keeper : FrameworkElement
        {
            public static readonly DependencyProperty KeptProperty = DependencyProperty.Register(nameof(Kept), typeof(Keepsake), typeof(Keeper), new PropertyMetadata(new Keepsake()));

            public Keepsake Kept
            {
                get
                {
                    Console.WriteLine("{{KeeperRan}}");
                    return (Keepsake)GetValue(KeptProperty);
                }
                set => SetValue(KeptProperty, value);
            }
        }

        """;

    private const string Shout = """
        <UserControl x:Class="Gallery.Shout"
                     xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                     xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                     xmlns:local="clr-namespace:Gallery">
            <StackPanel Margin="12">
                <local:Loud />
                <local:Keeper Height="4" />
            </StackPanel>
        </UserControl>

        """;

    private const string ShoutCodeBehind = """
        using System.Windows.Controls;

        namespace Gallery;

        public partial class Shout : UserControl
        {
            public Shout()
            {
                InitializeComponent();
            }
        }

        """;

    /// <summary>What an element of the running app's, by its name, shows as text, once its window has it.</summary>
    private static string TextOf(LiveApp running, string name)
    {
        string? shown = null;
        Task<AppTree>? asked = null;
        Ui.WaitFor(() =>
        {
            if (asked is { IsCompleted: true } answered)
            {
                shown = answered.IsCompletedSuccessfully ? Named(answered.Result.Roots, name)?.Text : null;
                asked = null;
            }
            if (shown is null)
            {
                asked ??= running.AgentTreeAsync([]);
            }
            return shown is not null;
        }, $"the running app's window to show its {name}", TimeSpan.FromMinutes(1));
        return shown!;
    }

    private static Element? Named(IEnumerable<Element> elements, string name) =>
        elements.Select(e => e.Name == name ? e : Named(e.Children, name)).FirstOrDefault(e => e is not null);

    /// <summary>The outline is drawn on the window just around an element's box.</summary>
    private static void OutlineAround(MainWindow window, XamlPreviewPane pane, PreviewElement element)
    {
        Assert.True(pane.Outline.IsVisible, "The outline is not shown");
        Point drawn = pane.Outline.TranslatePoint(default, window)!.Value;
        Point expected = pane.Frame.TranslatePoint(element.Box.TopLeft - new Vector(XamlPreviewPane.OutlineWidth, XamlPreviewPane.OutlineWidth), window)!.Value;
        Assert.True(Math.Abs(drawn.X - expected.X) < 1 && Math.Abs(drawn.Y - expected.Y) < 1, $"The outline is drawn at {drawn}, around the element at {expected}");
    }

    /// <summary>The project built, XAML Preview turned on through Find Action, and its first frame drawn.</summary>
    private static XamlPreview Previewed(MainWindow window, OpenDocument document)
    {
        Ui.Run(window, AppActions.Build);
        Ui.Settle();
        Ui.Run(window, AppActions.FindAction);
        Passenger.App.Navigation.ActionPopup popup = Assert.IsType<Passenger.App.Navigation.ActionPopup>(window.Popup);
        popup.Query = "xaml preview";
        Ui.Settle();
        Assert.Equal(AppActions.XamlPreview, popup.Rows[0].Id);
        Ui.Press(window, "ENTER");
        Ui.Settle();
        XamlPreview preview = window.PreviewOf(document) ?? throw new InvalidOperationException("XAML Preview showed no preview beside the file");
        Ui.WaitFor(() => preview.Frame is not null || preview.Error is not null, $"the previewer's first frame (it says: {preview.Status})", TimeSpan.FromSeconds(90));
        Ui.Settle();
        Assert.True(preview.Frame is not null, $"The previewer drew nothing: {preview.Error}");
        return preview;
    }

    /// <summary>The Properties window shows a property the caret's element doesn't set at the value the preview draws it with, and
    /// where that comes from only where something <paramref name="given"/> it: a style, a theme, inheritance.</summary>
    private static void Told(MainWindow window, string property, string value, bool given)
    {
        XamlValue? Row() => window.XamlValuesShown?.Rows.FirstOrDefault(r => r.Property == property);
        Ui.WaitFor(() => Row()?.Value == value, () => $"{property} of {window.XamlValuesShown?.Shown.Element} at {value}, not \"{Row()?.Value}\" ({window.PreviewOf(window.EditorArea.Active!)?.Status})", TimeSpan.FromSeconds(30));
        Assert.True(Row() is { IsSet: false } row && row.From.IsEmpty != given, $"{property} says it comes from \"{Row()?.From.English}\"");
    }

    /// <summary>The editor of a kind a property's row offers in its value's place; null for none.</summary>
    private static T? Offered<T>(Passenger.App.Xaml.XamlValues values, string property) where T : Control =>
        values.RowOf(property)?.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.IsVisible && c.Parent is PropertyRow);

    /// <summary>The drawn element whose start tag begins with a stretch of the file.</summary>
    private static PreviewElement ElementOf(XamlPreview preview, CodeEditor editor, string tag)
    {
        int at = editor.Document.Snapshot.ToString().IndexOf(tag, StringComparison.Ordinal);
        Assert.True(at >= 0, $"'{tag}' is not in the file");
        return preview.Elements.FirstOrDefault(e => e.Tag.Start == at)
            ?? throw new InvalidOperationException($"The preview drew no element for {tag}; it drew: {string.Join(", ", preview.Elements.Select(e => TagOf(editor, e)))}");
    }

    private static string TagOf(CodeEditor editor, PreviewElement element)
    {
        string text = editor.Document.Snapshot.ToString();
        return element.Tag.End <= text.Length ? text[element.Tag.Start..element.Tag.End] : string.Empty;
    }

    /// <summary>A card of the view model's: its design size and a creatable design-time instance, App.xaml's brush behind.</summary>
    private const string Card = """
        <UserControl x:Class="Gallery.Card"
                     xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                     xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                     xmlns:d="http://schemas.microsoft.com/expression/blend/2008"
                     xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"
                     xmlns:vm="clr-namespace:Gallery.ViewModels"
                     mc:Ignorable="d"
                     d:DesignWidth="320" d:DesignHeight="120"
                     d:DataContext="{d:DesignInstance vm:MainViewModel, IsDesignTimeCreatable=True}">
            <Border Background="{StaticResource Accent}" Padding="8">
                <StackPanel>
                    <TextBlock Text="{Binding Greeting}" HorizontalAlignment="Left" Foreground="White" />
                    <TextBlock Text="{Binding Owner.Name}" HorizontalAlignment="Left" Foreground="White" />
                </StackPanel>
            </Border>
        </UserControl>

        """;

    /// <summary>A user control with its code-behind, whose constructor loads its XAML.</summary>
    private const string Tile = """
        <UserControl x:Class="Gallery.Tile"
                     xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                     xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
            <Border Background="#FFF4E0" Padding="10">
                <TextBlock Text="A tile, its own XAML" />
            </Border>
        </UserControl>

        """;

    private const string TileCodeBehind = """
        using System.Windows.Controls;

        namespace Gallery;

        public partial class Tile : UserControl
        {
            public Tile()
            {
                InitializeComponent();
            }
        }

        """;

    /// <summary>A user control with no code-behind: MarkupCompile's class, with no constructor to load its XAML.</summary>
    private const string Badge = """
        <UserControl x:Class="Gallery.Badge"
                     xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                     xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
            <Border Background="#E2A33F" Height="20" />
        </UserControl>

        """;

    /// <summary>A window using both.</summary>
    private const string Tiles = """
        <Window x:Class="Gallery.Tiles"
                xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                xmlns:local="clr-namespace:Gallery"
                Title="Tiles" Height="300" Width="400">
            <StackPanel Margin="12">
                <local:Tile />
                <local:Badge Margin="0,8" />
            </StackPanel>
        </Window>

        """;

    /// <summary>The title of the window and the page that find themselves.</summary>
    private const string FinderTitle = "Found by its content";

    private static readonly Color Found = Color.Parse("#2E8B57");

    private static readonly Color Missing = Color.Parse("#B22222");

    /// <summary>A user control that asks for its window as it loads, and says whether it found one in its colour.</summary>
    private const string WindowFinder = """
        <UserControl x:Class="Gallery.WindowFinder"
                     xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                     xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
            <Border x:Name="Answer" Background="#B22222" Height="30" Padding="8,0">
                <TextBlock x:Name="Said" Text="No window" VerticalAlignment="Center" Foreground="White" />
            </Border>
        </UserControl>

        """;

    private const string WindowFinderCodeBehind = """
        using System.Windows;
        using System.Windows.Controls;
        using System.Windows.Media;

        namespace Gallery;

        public partial class WindowFinder : UserControl
        {
            public WindowFinder()
            {
                InitializeComponent();
                Loaded += (_, _) =>
                {
                    if (Window.GetWindow(this) is { } window)
                    {
                        Answer.Background = new SolidColorBrush(Color.FromRgb(0x2E, 0x8B, 0x57));
                        Said.Text = "Its window: " + window.Title;
                    }
                };
            }
        }

        """;

    /// <summary>A window whose content binds its title and asks for it.</summary>
    private const string Titled = $$$"""
        <Window x:Class="Gallery.Titled"
                xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                xmlns:local="clr-namespace:Gallery"
                Title="{{{FinderTitle}}}" Height="300" Width="400">
            <StackPanel Margin="12">
                <TextBlock Text="{Binding Title, RelativeSource={RelativeSource AncestorType=Window}}" HorizontalAlignment="Left" />
                <TextBlock Text="{{{FinderTitle}}}" HorizontalAlignment="Left" />
                <local:WindowFinder Margin="0,8" />
            </StackPanel>
        </Window>

        """;

    /// <summary>A page whose content binds its title and asks for its window.</summary>
    private const string Paged = $$$"""
        <Page x:Class="Gallery.Paged"
              xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
              xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
              xmlns:local="clr-namespace:Gallery"
              Title="{{{FinderTitle}}}" Height="200" Width="360">
            <StackPanel Margin="12">
                <TextBlock Text="{Binding Title, RelativeSource={RelativeSource AncestorType=Page}}" HorizontalAlignment="Left" />
                <TextBlock Text="{{{FinderTitle}}}" HorizontalAlignment="Left" />
                <local:WindowFinder Margin="0,8" />
            </StackPanel>
        </Page>

        """;

    /// <summary>A user control that says, as it is made, whether it is in design mode (its words) and whether
    /// LicenseManager says design time (its colour: <see cref="Found"/> for design time, <see cref="Missing"/> for run
    /// time).</summary>
    private const string ModeSign = """
        <UserControl x:Class="Gallery.ModeSign"
                     xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                     xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
            <Border x:Name="Licence" Background="#B22222" Padding="0,0,0,6">
                <TextBlock x:Name="Said" Foreground="White" />
            </Border>
        </UserControl>

        """;

    private const string ModeSignCodeBehind = """
        using System.ComponentModel;
        using System.Windows.Controls;
        using System.Windows.Media;

        namespace Gallery;

        public partial class ModeSign : UserControl
        {
            public ModeSign()
            {
                InitializeComponent();
                Said.Text = DesignerProperties.GetIsInDesignMode(this) ? "design" : "running";
                if (LicenseManager.UsageMode == LicenseUsageMode.Designtime)
                {
                    Licence.Background = new SolidColorBrush(Color.FromRgb(0x2E, 0x8B, 0x57));
                }
            }
        }

        """;

    /// <summary>The app's main window in place of the gallery's: its own chrome, the control, and the word it says
    /// previewed.</summary>
    private const string Modes = """
        <Window x:Class="Gallery.MainWindow"
                xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                xmlns:local="clr-namespace:Gallery"
                Title="Modes" Height="300" Width="400">
            <WindowChrome.WindowChrome>
                <WindowChrome CaptionHeight="0" GlassFrameThickness="0" ResizeBorderThickness="0" />
            </WindowChrome.WindowChrome>
            <StackPanel Margin="12">
                <local:ModeSign HorizontalAlignment="Left" />
                <TextBlock Text="design" HorizontalAlignment="Left" />
            </StackPanel>
        </Window>

        """;

    private const string ModesCodeBehind = """
        using System.Windows;

        namespace Gallery;

        public partial class MainWindow : Window
        {
            public MainWindow()
            {
                InitializeComponent();
            }
        }

        """;

    /// <summary><see cref="WpfXamlTests.Gallery"/>'s app, made and restored only where it is previewed.</summary>
    public sealed class Gallery : SharedProject
    {
        public Gallery()
            : base("wpfpreview-")
        {
        }

        /// <summary>WPF's gallery, made and restored on Windows alone, where its previewer runs.</summary>
        public override async ValueTask InitializeAsync()
        {
            if (!OperatingSystem.IsWindows())
            {
                return;
            }
            await TestFolders.PrepareAsync(() => WpfXamlTests.Gallery.MakeAsync(Folder), Folder);
            await PrepareAsync();
        }
    }
}
