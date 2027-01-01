using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.Mcp;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.App.Xaml;
using Passenger.Editor;
using Passenger.Text;
using static Passenger.Tests.XamlTests;

namespace Passenger.Tests;

/// <summary>A .NET MAUI page's preview beside its XAML, drawn by Passenger's MAUI previewer from the project's last build,
/// on the .NET 11 MAUI template's files (<see cref="MauiXamlTests.Gallery"/>, a plain net11.0 project that builds without
/// MAUI's workload): the page on a phone's screen with App.xaml's styles, the element at the caret outlined, a click on one
/// choosing its tag, a misspelt property said over the last frame, and OnPlatform and AppThemeBinding drawn as the platform
/// and theme chosen, which the window keeps for the next page. Steps of <see cref="MauiXamlTests"/>' flows, on its
/// app.</summary>
public sealed class MauiPreviewTests
{
    /// <summary>How long a previewer may take to start and draw its first frame.</summary>
    private static readonly TimeSpan FirstFrame = TimeSpan.FromSeconds(60);

    /// <summary>How long a frame may take once the previewer runs.</summary>
    private static readonly TimeSpan Drawing = TimeSpan.FromSeconds(30);

    private readonly MauiXamlTests.Gallery app;

    public MauiPreviewTests(MauiXamlTests.Gallery app)
    {
        this.app = app;
        app.Reset();
    }

    internal void An_agent_is_shown_a_page_by_its_file(MainWindow window)
    {
        Ui.Run(window, AppActions.Build);
        Ui.Settle();
        PassengerTools agent = new(window);
        string text = File.ReadAllText(app.PathOf("PeoplePage.xaml"));
        int LineOf(string code) => text[..text.IndexOf(code, StringComparison.Ordinal)].Count(c => c == '\n') + 1;
        string Shown(string file, string? size) => string.Concat(Ui.Await(agent.UiShow(file, size: size, picture: false), $"an agent's look at {file}", FirstFrame).Content
            .OfType<ModelContextProtocol.Protocol.TextContentBlock>().Select(block => block.Text));
        Assert.Matches(@"Button ""Click me"" [0-9.,]+ [0-9.x]+ :\d+", Shown("MainPage.xaml", null));
        string people = Shown("PeoplePage.xaml", "1024x600");
        Assert.True(people.Contains("1024x600", StringComparison.Ordinal) && people.Contains($"lines {LineOf("<Label")}, {LineOf("<CollectionView")}", StringComparison.Ordinal)
            && people.Contains(Passenger.MauiPreview.MauiPreviewDevices.Android, StringComparison.Ordinal), $"The people's page, its label and list bound, is shown an agent as: {people}");
        Assert.Empty(window.EditorArea.TabDocuments);
    }

    internal void The_template_page_previews_from_its_build_outlines_the_carets_element_chooses_one_clicked_and_says_a_misspelt_property_over_its_frame(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        EditorGroup group = window.EditorArea.ActiveGroup;
        Assert.True(Ui.Layout(group, AppActions.EditorAndPreview).IsVisible && Ui.Layout(group, AppActions.EditorOnly).IsChecked == true,
            "The MAUI page's tab strip offers no layouts of its preview, or shows one before it is turned on");
        Ui.Run(window, AppActions.Build);
        Ui.Settle();
        Ui.PlaceAfter(editor, "<Butt");
        XamlPreview preview = Previewing(window, document);
        XamlPreviewPane pane = window.PreviewPaneOf(document)!;
        Assert.True(Near(preview, new Size(390, 844)),
            $"The page of a build for no platform is drawn {preview.FrameSize}, not on Android's phone of 390 × 844");
        Assert.True(pane.Screens.IsEffectivelyVisible && pane.Platforms.IsEffectivelyVisible && pane.ThemeChooser.IsEffectivelyVisible, "The MAUI page's preview offers no screens, platforms or themes");
        Assert.Equal("Phone (390 × 844)", Said(pane.Screens.SelectedItem));
        Assert.Equal("Android", Said(pane.Platforms.SelectedItem));
        Assert.False(pane.Sizes.IsVisible, "The MAUI page's preview offers an Avalonia window's sizes");

        PreviewElement Around(string text) => preview.ElementAround(editor.Document.Snapshot.ToString().IndexOf(text, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"The preview placed no element around {text} ({preview.Elements.Count} placed: {preview.Status})");
        Ui.WaitFor(() => preview.Elements.Count > 0 && pane.Outlined == Around("Text=\"Click me\"").Box,
            () => $"the button at the caret outlined once the preview placed its elements ({preview.Status}; {preview.Elements.Count} placed)", Drawing);
        Assert.True(Around("Text=\"Click me\"").Box is { Width: > 100, Height: > 20 }, $"The button was placed at {Around("Text=\"Click me\"").Box}");

        PreviewElement hello = Around("Text=\"Hello, World!\"");
        Point at = pane.Frame.TranslatePoint(hello.Box.Center, window) ?? throw new InvalidOperationException("The preview's frame is not on the window");
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Ui.Settle();
        Assert.Equal(new Selection(hello.Tag.End, hello.Tag.Start), editor.Selections.Primary with { PreferredX = double.NaN });
        Assert.StartsWith("<Label", editor.Document.Snapshot.ToString()[hello.Tag.Start..], StringComparison.Ordinal);
        Assert.Equal(hello.Box, pane.Outlined);

        Replace(editor, "Text=\"Click me\"", "Txt=\"Click me\"");
        Ui.WaitFor(() => preview.Error is not null, () => $"the previewer saying why the page did not load ({preview.Status})", Drawing);
        int line = editor.Document.Snapshot.GetLineFromOffset(editor.Document.Snapshot.ToString().IndexOf("Txt=", StringComparison.Ordinal)) + 1;
        Assert.Contains("Cannot assign property \"Txt\"", preview.Error?.English, StringComparison.Ordinal);
        Assert.Contains($"(line {line}, column ", preview.Error?.English, StringComparison.Ordinal);
        Ui.WaitFor(() => pane.ErrorShown is not null && preview.Frame is not null, "the error over the last frame, once the typing rested", Drawing);
        Replace(editor, "Txt=\"Click me\"", "Text=\"Click me\"");
        Ui.WaitFor(() => preview.Error is null && preview.Status.English == "Live", () => $"the error gone once the page loads again ({preview.Status} {preview.Error})", Drawing);
        Assert.True(window.Perform(AppActions.XamlPreview) && window.PreviewOf(document) is null, "XAML Preview stayed on");
    }

    internal void OnPlatform_and_AppThemeBinding_draw_the_platform_and_theme_chosen_which_the_next_page_previews_with(MainWindow window)
    {
        window.OpenFile(app.PathOf("PeoplePage.xaml"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        XamlPreview preview = Previewing(window, document);
        XamlPreviewPane pane = window.PreviewPaneOf(document)!;
        Assert.True(pane.ThemeChooser.SelectedIndex == 0, "The page does not start in the app's own theme");

        // The grid's padding is OnPlatform's: 20 above its first row on iOS alone.
        double Top() => preview.ElementAround(editor.Document.Snapshot.ToString().IndexOf("{Binding Owner.Name}", StringComparison.Ordinal))?.Box.Y ?? double.NaN;
        Ui.WaitFor(() => Math.Abs(Top()) <= Pixel(preview), () => $"the owner's label at the top on Android, not at {Top()} ({preview.Status} {preview.Error})", Drawing);
        pane.Platforms.SelectedIndex = MauiLook.Platforms.Select(p => p.Shown).ToList().IndexOf("iOS");
        Ui.WaitFor(() => Math.Abs(Top() - 20) <= Pixel(preview), () => $"the owner's label under iOS's padding of 20, not at {Top()} ({preview.Status} {preview.Error})", Drawing);
        Assert.True(Near(preview, new Size(390, 844)), $"iOS's page is drawn {preview.FrameSize}, not on a phone of 390 × 844");

        // The page's background is AppThemeBinding's, white or #1f1f1f, shown above the grid's first row by iOS's padding.
        Color dark = Color.Parse("#1F1F1F");
        Color Ground(XamlPreviewPane shown, Point inFrame) =>
            Ui.Pixel(window, shown.Frame.TranslatePoint(inFrame, window) ?? throw new InvalidOperationException("The preview's frame is not on the window"));
        Point corner = new(preview.FrameSize.Width - 10, 10);
        foreach ((int theme, Color ground) in ((int, Color)[])[(0, Themes.SystemDark == true ? dark : Colors.White), (2, dark), (1, Colors.White), (2, dark)])
        {
            pane.ThemeChooser.SelectedIndex = theme;
            Ui.WaitFor(() => Ground(pane, corner) == ground, () => $"the page's background {ground} with the theme's choice {theme}, not {Ground(pane, corner)} ({preview.Status} {preview.Error})", Drawing);
        }

        // The window keeps the choices for the next page it previews.
        window.OpenFile(app.PathOf("MainPage.xaml"));
        Ui.Settle();
        OpenDocument main = window.EditorArea.Active!;
        XamlPreview next = window.PreviewOf(main) ?? throw new InvalidOperationException("The next page opened while previewing showed no preview");
        Ui.WaitFor(() => next.Frame is not null, () => $"the next page's first frame ({next.Status} {next.Error})", FirstFrame);
        XamlPreviewPane nextPane = window.PreviewPaneOf(main)!;
        Assert.Equal("iOS", Said(nextPane.Platforms.SelectedItem));
        Assert.Equal(2, nextPane.ThemeChooser.SelectedIndex);
        Point below = new(next.FrameSize.Width / 2, next.FrameSize.Height - 20);
        Ui.WaitFor(() => Ground(nextPane, below) == dark, () => $"the next page dark as chosen, not {Ground(nextPane, below)}", Drawing);
        Assert.Equal("Desktop (1280 × 800)", Said(nextPane.Screens.Items.Last()));
        nextPane.Screens.SelectedIndex = 2;
        Ui.WaitFor(() => Near(next, new Size(1280, 800)), () => $"the page on a desktop's screen, not {next.FrameSize} ({next.Status} {next.Error})", Drawing);
        Assert.True(window.Perform(AppActions.XamlPreview) && window.PreviewOf(main) is null, "XAML Preview stayed on");
    }

    /// <summary>In the XAML workspace a MAUI page opens beside its preview, and the Properties window shows what the caret's
    /// element sets itself, as its XAML says it.</summary>
    internal void In_the_xaml_workspace_a_maui_page_shows_what_the_carets_element_sets_itself_in_the_Properties_window(MainWindow window)
    {
        window.OpenFile(app.PathOf("MainPage.xaml"));
        Ui.Settle();
        OpenDocument document = window.EditorArea.Active!;
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "<Butt");
        window.ApplySettings(window.Settings with { XamlWorkspace = true });
        Ui.WaitFor(() => window.XamlValuesShown is { Shown.Element: "Button #CounterBtn" },
            () => $"the button's own values in the Properties window, where it shows {window.XamlValuesShown?.Shown.Element}");
        XamlValues values = window.XamlValuesShown!;
        Assert.Contains(("Text", "Click me", ""), values.Shown.Values.Select(v => (v.Property, v.Value, v.From.English)));
        Assert.Contains(values.Shown.Values, v => v.Property == "HorizontalOptions" && v.Value == "Fill");
        XamlPreview preview = window.PreviewOf(document)!;
        Ui.WaitFor(() => preview.Frame is not null, () => $"the page's frame beside it ({preview.Status} {preview.Error})", FirstFrame);
        // What its XAML doesn't set stands beside it as the page is drawn with it, and a value given is written into the page.
        window.ShowToolWindow(ToolWindowIds.Properties);
        XamlValue? Row(string property) => values.Rows.FirstOrDefault(r => r.Property == property);
        Ui.WaitFor(() => Row("IsEnabled") is { IsSet: false, Value: "True" }, () => $"the button's IsEnabled as its preview draws it, not \"{Row("IsEnabled")?.Value}\" ({preview.Status})", FirstFrame);
        Assert.True(Row("TextColor")?.Known?.IsColour, "A MAUI colour's row has no colour picker");
        string original = document.Text.Snapshot.ToString();
        values.List.List.SelectedItem = Row("Text");
        values.RowOf("Text");
        ListKeys.Hold(values.List.List);
        Ui.Press(window, "Enter");
        Ui.WaitFor(() => values.RowOf("Text")?.Box is { IsVisible: true, IsKeyboardFocusWithin: true }, () => $"the button's text to be typed over in its row, the Properties window shown {window.DockHost.IsShown(ToolWindowIds.Properties)} "
            + $"with {values.List.List.SelectedItem} chosen of {values.Shown.Element}, {values.List.List.Bounds.Size} large, the keys in {window.FocusManager?.GetFocusedElement()}");
        window.KeyTextInput("Press me");
        Ui.Press(window, "Enter");
        Ui.WaitFor(() => document.Text.Snapshot.ToString() == original.Replace("Text=\"Click me\"", "Text=\"Press me\"", StringComparison.Ordinal), () => $"the button's text alone changed in the page, which is now:\n{document.Text.Snapshot}");
        window.EditorArea.CodeEditor.Focus();
        Ui.Press(window, Ui.Command("Z"));
        Assert.Equal(original, document.Text.Snapshot.ToString());
        window.ApplySettings(window.Settings with { XamlWorkspace = false });
        Ui.Settle();
        if (window.PreviewOf(document) is not null)
        {
            Assert.True(window.Perform(AppActions.XamlPreview) && window.PreviewOf(document) is null, "XAML Preview stayed on");
        }
        window.DockHost.Close(ToolWindowIds.Properties);
        Ui.Settle();
    }

    /// <summary>A colour edited in Colors.xaml and not saved is drawn in the page that takes it through App.xaml's merged
    /// dictionaries, which the build's compiled dictionary would otherwise give the previewer as it was built.</summary>
    internal void An_open_dictionarys_unsaved_colour_is_drawn_in_the_page_that_takes_it_through_app_xaml(MainWindow window)
    {
        window.OpenFile(app.PathOf("MainPage.xaml"));
        Ui.Settle();
        OpenDocument page = window.EditorArea.Active!;
        string colours = app.PathOf("Resources/Styles/Colors.xaml");
        window.OpenFile(colours);
        Ui.Settle();
        Replace(window.EditorArea.CodeEditor, "<Color x:Key=\"Primary\">#512BD4</Color>", "<Color x:Key=\"Primary\">#E2A33F</Color>");
        window.OpenFile(app.PathOf("MainPage.xaml"));
        Ui.Settle();
        XamlPreview preview = Previewing(window, page);
        XamlPreviewPane pane = window.PreviewPaneOf(page)!;
        pane.Screens.SelectedIndex = 0;
        pane.Platforms.SelectedIndex = 0;
        pane.ThemeChooser.SelectedIndex = 0;
        Color orange = Color.Parse("#E2A33F");
        Color Button() => preview.ElementAround(page.Text.Snapshot.ToString().IndexOf("Text=\"Click me\"", StringComparison.Ordinal)) is { } button
            && pane.Frame.TranslatePoint(new Point(button.Box.X + 6, button.Box.Center.Y), window) is { } inside ? Ui.Pixel(window, inside) : default;
        Ui.WaitFor(() => Button() == orange, () => $"the button drawn in Colors.xaml's unsaved Primary, not {Button()} ({preview.Status} {preview.Error})", Drawing);
        Assert.DoesNotContain("#E2A33F", File.ReadAllText(colours), StringComparison.Ordinal);
        Assert.True(window.Perform(AppActions.XamlPreview) && window.PreviewOf(page) is null, "XAML Preview stayed on");
    }

    /// <summary>A TabbedPage and a Shell, whose tabs MAUI draws itself with no element of the text under them: a press on the second
    /// shows it and puts the caret on what it shows, the caret in the first's page shows that, and an edit keeps the tab (#3107).</summary>
    internal void A_tabbed_page_and_a_shell_show_the_tab_pressed_or_holding_the_caret(MainWindow window)
    {
        app.Write("Tabs.xaml.cs", ClassCode("Tabs", "TabbedPage"));
        app.Write("Bar.xaml.cs", ClassCode("Bar", "Shell"));
        const string First = "<Label Text=\"Ada Moss\"";
        const string Second = "<Label Text=\"Ben Ruiz\"";
        string tabs = app.Write("Tabs.xaml", $"<TabbedPage x:Class=\"MauiApp1.Tabs\">\n    <ContentPage Title=\"Today\">{First} /></ContentPage>\n    <ContentPage Title=\"Earlier\">{Second} /></ContentPage>\n</TabbedPage>\n");
        string bar = app.Write("Bar.xaml", $"<Shell x:Class=\"MauiApp1.Bar\">\n    <TabBar>\n        <ShellContent Title=\"Today\"><ContentPage>{First} /></ContentPage></ShellContent>\n"
            + $"        <ShellContent Title=\"Earlier\"><ContentPage>{Second} /></ContentPage></ShellContent>\n    </TabBar>\n</Shell>\n");
        window.OpenFile(tabs);
        Ui.Run(window, AppActions.Build);
        Ui.Settle();
        foreach ((string path, string pressed, bool below) in ((string, string, bool)[])[(tabs, "<ContentPage Title=\"Earlier\"", false), (bar, "<ShellContent Title=\"Earlier\"", true)])
        {
            window.OpenFile(path);
            Ui.Settle();
            OpenDocument page = window.EditorArea.Active!;
            CodeEditor editor = window.EditorArea.CodeEditor;
            XamlPreview preview = Previewing(window, page);
            XamlPreviewPane pane = window.PreviewPaneOf(page)!;
            string Text() => page.Text.Snapshot.ToString();
            bool Drawn(string tag) => preview.Elements.Any(e => e.Tag.Start == Text().IndexOf(tag, StringComparison.Ordinal));
            void Shows(string tag, string why) => Ui.WaitFor(() => Drawn(tag), () => $"{tag} of {Path.GetFileName(path)} drawn {why} ({preview.Status} {preview.Error})", FirstFrame);
            string written = Text();
            Shows(First, "as it opens");
            Assert.False(Drawn(Second), "The second tab's page is drawn as the first shows");

            Point second = pane.Frame.TranslatePoint(new Point(preview.FrameSize.Width * 0.75, below ? preview.FrameSize.Height - 20 : 20), window)!.Value;
            window.MouseDown(second, MouseButton.Left);
            window.MouseUp(second, MouseButton.Left);
            Shows(Second, "once its tab is pressed");
            Ui.WaitFor(() => editor.Selections.Primary.Caret == Text().IndexOf(pressed, StringComparison.Ordinal), () => $"the caret on {pressed}, not at {editor.CaretPosition}");
            Replace(editor, "Ben Ruiz", "Ben Ruiz, 18.50");
            Shows("<Label Text=\"Ben Ruiz, 18.50\"", "in its tab once edited");
            Ui.Run(window, EditorActions.Undo);
            Assert.Equal(written, Text());
            Ui.PlaceAfter(editor, "Text=\"Ada");
            Shows(First, "once the caret is in it");
            Assert.True(window.Perform(AppActions.XamlPreview) && window.PreviewOf(page) is null, "XAML Preview stayed on");
        }
    }

    /// <summary>A view of the project's own a page includes (a ContentView of another file), which MAUI's runtime loader
    /// makes from the last build's XAML, drawn in the page's preview as its editor holds it, unsaved, and drawn again as it
    /// is edited beside the page (#3395); the height the page sets on it stands over the one its own text sets, and another
    /// it includes, unedited, stays as built, the colour its constructor binds it to drawn.</summary>
    internal void A_view_the_page_includes_is_drawn_as_its_editor_holds_it_unsaved_as_it_is_edited_beside_the_page_and_an_unedited_one_as_built(MainWindow window)
    {
        app.Write("Badge.xaml", BadgeView);
        app.Write("Badge.xaml.cs", ClassCode("Badge", "ContentView"));
        app.Write("Swatch.xaml", SwatchView);
        app.Write("Swatch.xaml.cs", ClassCode("Swatch", "ContentView", "BindingContext = Microsoft.Maui.Graphics.Color.FromArgb(\"#1E8449\");"));
        string path = app.Write("BadgePage.xaml", BadgePage);
        app.Write("BadgePage.xaml.cs", ClassCode("BadgePage", "ContentPage"));
        window.OpenFile(path);
        Ui.Settle();
        OpenDocument page = window.EditorArea.Active!;
        Ui.Run(window, AppActions.Build);
        Ui.Settle();
        XamlPreview preview = Previewing(window, page);
        XamlPreviewPane pane = window.PreviewPaneOf(page)!;
        pane.Screens.SelectedIndex = 0;
        pane.Platforms.SelectedIndex = 0;
        pane.ThemeChooser.SelectedIndex = 0;
        PreviewElement? Badge() => preview.ElementAround(page.Text.Snapshot.ToString().IndexOf("<local:Badge", StringComparison.Ordinal) + 1);
        Color Drawn(string element) => preview.ElementAround(page.Text.Snapshot.ToString().IndexOf(element, StringComparison.Ordinal) + 1) is { } drawn
            && pane.Frame.TranslatePoint(drawn.Box.Center, window) is { } inside ? Ui.Pixel(window, inside) : default;
        Color built = Color.Parse("#C0392B");
        Color bound = Color.Parse("#1E8449");
        Ui.WaitFor(() => Drawn("<local:Badge") == built && Drawn("<local:Swatch") == bound,
            () => $"the badge and the swatch drawn as built, not {Drawn("<local:Badge")} and {Drawn("<local:Swatch")} ({preview.Status} {preview.Error})", Drawing);

        Assert.True(window.Perform(AppActions.SplitRight), "Split Right did not run");
        window.OpenFile(app.PathOf("Badge.xaml"));
        Ui.Settle();
        Replace(window.EditorArea.CodeEditor, "Color=\"#C0392B\"", "Color=\"#2E86C1\"");
        Color edited = Color.Parse("#2E86C1");
        Ui.WaitFor(() => Drawn("<local:Badge") == edited, () => $"the page beside drawing the badge in its unsaved colour, not {Drawn("<local:Badge")} ({preview.Status} {preview.Error})", Drawing);
        Assert.True(Drawn("<local:Swatch") == bound, $"The unedited swatch is drawn {Drawn("<local:Swatch")}, not as built in the colour its constructor binds it to");
        // Near the page's 48, far from the view's own 20 and from the 40 a BoxView takes where neither is set.
        Assert.True(Badge() is { Box.Height: > 44 and < 56 }, $"The badge is drawn {Badge()?.Box.Height} high, not at the 48 the page sets over the view's own 20");
        Assert.DoesNotContain("#2E86C1", File.ReadAllText(app.PathOf("Badge.xaml")), StringComparison.Ordinal);
    }

    /// <summary>A view of the gallery's own: a colour filling a height of its own, which the page that includes it sets over.</summary>
    private const string BadgeView = """
        <ContentView x:Class="MauiApp1.Badge"
                     HeightRequest="20">
            <BoxView Color="#C0392B" />
        </ContentView>

        """;

    /// <summary>A view of the gallery's own drawn in the colour its constructor binds it to.</summary>
    private const string SwatchView = """
        <ContentView x:Class="MauiApp1.Swatch"
                     HeightRequest="32">
            <BoxView Color="{Binding}" />
        </ContentView>

        """;

    /// <summary>A page that includes <see cref="BadgeView"/> under a label, setting its height, and <see cref="SwatchView"/>.</summary>
    private const string BadgePage = """
        <ContentPage xmlns:local="clr-namespace:MauiApp1"
                     x:Class="MauiApp1.BadgePage">
            <VerticalStackLayout Padding="20" Spacing="10">
                <Label Text="Above the badge" />
                <local:Badge HeightRequest="48" />
                <local:Swatch />
            </VerticalStackLayout>
        </ContentPage>

        """;

    /// <summary>The code-behind of a gallery class deriving from a MAUI type, its constructor running <paramref name="after"/>
    /// after InitializeComponent.</summary>
    private static string ClassCode(string name, string baseType, string? after = null) =>
        $"namespace MauiApp1;\n\npublic partial class {name} : {baseType}\n{{\n    public {name}()\n    {{\n        InitializeComponent();\n"
        + (after is null ? string.Empty : $"        {after}\n") + "    }\n}\n";

    /// <summary>A MAUI project of a platform alone, which this machine may lack the SDK to build for (Android's JDK), is built
    /// by Build for XAML Preview for no platform into a folder of Passenger's own, its own bin left as it was, and its page
    /// previews from that build. Skips, saying why, where the project does not restore from the package cache alone (no
    /// Android workload, or MAUI's packages for it never restored here: tests/MauiGraphs).</summary>
    internal void Build_for_xaml_preview_builds_a_maui_project_of_a_platform_alone_for_none_and_its_page_previews_from_that()
    {
        string folder = PathNames.Canonical(TestFolders.Create("maui-plain"));
        string version = AvaloniaApp.Metadata("MauiVersion");
        File.WriteAllText(Path.Combine(folder, "Phone.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFrameworks>net{Passenger.App.Mobile.MobilePlatforms.FirstOnCoreClr}.0-android</TargetFrameworks>
                <SupportedOSPlatformVersion>24</SupportedOSPlatformVersion>
                <OutputType>Library</OutputType>
                <RootNamespace>Phone</RootNamespace>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Microsoft.Maui.Controls" Version="{version}" />
              </ItemGroup>
            </Project>

            """);
        File.WriteAllText(Path.Combine(folder, "App.xaml"), "<Application x:Class=\"Phone.App\" />\n");
        File.WriteAllText(Path.Combine(folder, "App.xaml.cs"), "namespace Phone;\n\npublic partial class App : Application\n{\n    public App()\n    {\n        InitializeComponent();\n    }\n}\n");
        File.WriteAllText(Path.Combine(folder, "MainPage.xaml"), """
            <ContentPage x:Class="Phone.MainPage">
                <VerticalStackLayout Padding="30" Spacing="20">
                    <Label Text="Built for no platform" FontSize="24" />
                    <Button Text="Go" />
                </VerticalStackLayout>
            </ContentPage>

            """);
        File.WriteAllText(Path.Combine(folder, "MainPage.xaml.cs"), "namespace Phone;\n\npublic partial class MainPage : ContentPage\n{\n    public MainPage()\n    {\n        InitializeComponent();\n    }\n}\n");
        ChildResult restored = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["restore", "Phone.csproj"], folder), limit: Restoring)),
            "the Android project's restore", Restoring);
        if (!restored.Succeeded)
        {
            Assert.Skip("A MAUI project built for Android does not restore here from the package cache alone (its workload, and MAUI's packages for it "
                + $"restored by tests/MauiGraphs): {restored.Output.Split('\n').FirstOrDefault(l => l.Contains(": error ", StringComparison.Ordinal))?.Trim() ?? restored.FirstLine}");
        }
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile(Path.Combine(folder, "MainPage.xaml"));
        Ui.Settle();
        OpenDocument document = window.EditorArea.Active!;
        Assert.True(window.Perform(AppActions.XamlPreview), $"XAML Preview could not run: {window.Status}");
        Ui.Settle();
        XamlPreview preview = window.PreviewOf(document) ?? throw new InvalidOperationException("XAML Preview showed no preview beside the file");
        Ui.WaitFor(() => preview.WantsBuild, () => $"the preview asking for a build of the project that has none ({preview.Status})", FirstFrame);
        Assert.True(window.Perform(AppActions.BuildForPreview), $"Build for XAML Preview could not run: {window.Status}");
        Ui.WaitFor(() => preview.Frame is not null, () => $"the page drawn from the build for no platform ({preview.Status} {preview.Error}; the Build window: {window.BottomPanel.Build.Document.Snapshot})",
            Restoring);
        Assert.Null(preview.Error);
        Assert.False(Directory.Exists(Path.Combine(folder, "bin")), "Build for XAML Preview built into the project's own bin, which its own builds keep");
        Assert.Contains(preview.Elements, e => document.Text.Snapshot.ToString()[e.Tag.Start..].StartsWith("<Button", StringComparison.Ordinal));
        Assert.True(window.Perform(AppActions.XamlPreview) && window.PreviewOf(document) is null, "XAML Preview stayed on");
        window.Close();
    }

    /// <summary>A page whose control writes to the previewer's standard output as it is made, by each way there is
    /// (<see cref="LoudCode"/>): the previewer's answers go on unharmed, the page drawn, and what it wrote is in the
    /// previewer's log as the previewed code's.</summary>
    internal void A_page_whose_code_writes_to_the_previewers_standard_output_is_drawn_and_what_it_wrote_is_said_as_the_previewed_codes()
    {
        app.Write([("LoudLabel.cs", LoudLabel), ("LoudPage.xaml", LoudPage), ("LoudPage.xaml.cs", LoudPageCode)]);
        MainWindow window = app.Open(app.PathOf("LoudPage.xaml"), languageServer: false);
        OpenDocument document = window.EditorArea.Active!;
        Ui.Run(window, AppActions.Build);
        Ui.Settle();
        XamlPreview preview = Previewing(window, document);
        Assert.Contains(preview.Elements, e => document.Text.Snapshot.ToString()[e.Tag.Start..].StartsWith("<local:LoudLabel", StringComparison.Ordinal));
        string[] Kept() => [.. preview.PreviewerSaid];
        Ui.WaitFor(() => Kept().Any(l => l.StartsWith($"{PreviewWire.PreviewedCodeWrote}Loud wrote ", StringComparison.Ordinal)),
            () => $"the previewer's log to say what the page's code wrote as the previewed code's, where it kept [{string.Join(" | ", Kept())}]", Drawing);
        Assert.True(window.Perform(AppActions.XamlPreview) && window.PreviewOf(document) is null, "XAML Preview stayed on");
        window.Close();
    }

    /// <summary>A label that, as it is made, writes to the standard output by each way there is (<see cref="LoudCode"/>).</summary>
    private const string LoudLabel = LoudCode.Usings + """

        namespace MauiApp1;

        public class LoudLabel : Label
        {

        """ + LoudCode.Declared + """
            public LoudLabel()
            {
                Text = "Loud";

        """ + LoudCode.Writes + """
            }
        }

        """;

    private const string LoudPage = """
        <ContentPage x:Class="MauiApp1.LoudPage"
                     xmlns:local="clr-namespace:MauiApp1">
            <VerticalStackLayout Padding="30">
                <local:LoudLabel />
            </VerticalStackLayout>
        </ContentPage>

        """;

    private const string LoudPageCode = """
        namespace MauiApp1;

        public partial class LoudPage : ContentPage
        {
            public LoudPage()
            {
                InitializeComponent();
            }
        }

        """;

    /// <summary>How long a project's restore or its build for the preview may take.</summary>
    private static readonly TimeSpan Restoring = TimeSpan.FromMinutes(4);

    /// <summary>Whether a preview's frame is a screen of this size in its units: drawn smaller for the pane, it is whole
    /// pixels, so its size stands up to two of its pixels off.</summary>
    private static bool Near(XamlPreview preview, Size wanted) =>
        Math.Abs(preview.FrameSize.Width - wanted.Width) <= 2 * Pixel(preview) && Math.Abs(preview.FrameSize.Height - wanted.Height) <= 2 * Pixel(preview);

    /// <summary>A pixel of the preview's frame in its units, which the layout places what it draws on.</summary>
    private static double Pixel(XamlPreview preview) => preview.Frame is { } frame ? preview.FrameSize.Width / frame.PixelSize.Width : 1;

    /// <summary>A C# extension property the page sets, which MAUI's runtime loader sets none of, is set by the previewer
    /// through its class's setter on the element made at its place (#2941): the Label drawn as wide as its text until Wide
    /// is typed on it, then as wide as Wide asks.</summary>
    internal void A_csharp_extension_property_the_page_sets_is_drawn_set_by_the_previewer_through_its_class()
    {
        app.Rewrite("MainPage.xaml.cs", MauiXamlTests.Gallery.ExtendedPageCode);
        app.Rewrite("MainPage.xaml", MauiXamlTests.Gallery.TaggedPage);
        MainWindow window = app.Open(app.PathOf("MainPage.xaml"));
        try
        {
            DrawnWideOnceTyped(window, "Tag=\"greeting\"");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The open page built and previewed: the Label setting <paramref name="set"/> drawn as wide as its text until
    /// <c>Wide="300"</c>, an extension property setting its WidthRequest, is typed after it, then 300 wide.</summary>
    private static void DrawnWideOnceTyped(MainWindow window, string set)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        Ui.Run(window, AppActions.Build);
        Ui.Settle();
        XamlPreview preview = Previewing(window, document);
        PreviewElement? Setting() => preview.ElementAround(editor.Document.Snapshot.ToString().IndexOf(set, StringComparison.Ordinal));
        Ui.WaitFor(() => Setting() is not null, () => $"the Label setting {set} placed ({preview.Status} {preview.Error})", Drawing);
        double natural = Setting()!.Box.Width;
        Assert.True(Math.Abs(natural - 300) > 20, $"The Label is drawn {natural} wide as its text, too near the width the test asks for");
        Replace(editor, set, $"{set} Wide=\"300\"");
        Ui.WaitFor(() => Setting() is { Box.Width: > 295 and < 310 }, () => $"the Label drawn 300 wide, as its extension property asks ({Setting()?.Box}; {preview.Status} {preview.Error})", Drawing);
    }

    /// <summary>A C# extension property a source generator of a project the app references declares (<see
    /// cref="MauiXamlTests.TaggedApp"/>) is set by the previewer through its class in that project's assembly once the
    /// solution is built: the Label drawn as wide as its text until the generated Wide is typed on it, then as wide as it asks.</summary>
    internal void A_csharp_extension_property_a_referenced_projects_generator_declares_is_drawn_set_through_its_class()
    {
        (string folder, string page) = MauiXamlTests.TaggedApp("Click");
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.OpenFile(page);
            Ui.Settle();
            DrawnWideOnceTyped(window, "Badge=\"new\"");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>XAML Preview turned on beside a file, and its first frame waited for.</summary>
    private static XamlPreview Previewing(MainWindow window, OpenDocument document)
    {
        Assert.True(window.Perform(AppActions.XamlPreview), $"XAML Preview could not run: {window.Status}");
        Ui.Settle();
        XamlPreview preview = window.PreviewOf(document) ?? throw new InvalidOperationException("XAML Preview showed no preview beside the file");
        Ui.WaitFor(() => preview.Frame is not null, () => $"the previewer's first frame; the preview says: {preview.Status} {preview.Error}", FirstFrame);
        Assert.Null(preview.Error);
        Assert.Equal("Live", preview.Status.English);
        return preview;
    }

    /// <summary>A chooser's choice in English, as its words were given.</summary>
    private static string? Said(object? choice) => choice is Avalonia.Controls.ComboBoxItem item ? ShownWords.Of(item, Avalonia.Controls.ContentControl.ContentProperty)?.English : null;
}
