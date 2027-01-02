using Avalonia;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>A shared view from Avalonia's cross-platform template (<c>dotnet new avalonia.xplat</c>) previews in its
/// desktop head even when the library emits a runtime configuration and the head turns off what one published with AOT
/// does. Build for XAML Preview builds the head and the
/// view renders at its design size and at a phone's size. A step of <see cref="XamlTests"/>' preview flow.</summary>
internal static class XamlLibraryPreviewTests
{
    public static void A_shared_librarys_view_previews_in_the_desktop_head_that_runs_it()
    {
        string folder = PathNames.Canonical(TestFolders.Create("avalonia-xplat-preview"));
        Ui.AwaitPumped(Waiting.Apart(() => AvaloniaApp.CreateCrossPlatformAsync(folder, "XApp")), "dotnet new avalonia.xplat", TimeSpan.FromMinutes(6));
        // The device and browser heads need workloads a test machine may lack; the desktop head and the library are the template's own.
        foreach (string head in (string[])["XApp.Android", "XApp.iOS", "XApp.Browser"])
        {
            Directory.Delete(Path.Combine(folder, head), recursive: true);
        }
        File.WriteAllText(Path.Combine(folder, "XApp.slnx"), "<Solution>\n  <Project Path=\"XApp.Desktop/XApp.Desktop.csproj\" />\n  <Project Path=\"XApp/XApp.csproj\" />\n</Solution>\n");
        // What PublishAot turns off in a Debug build of .NET 10's SDK, set by itself: the AOT compiler's packages are in no feed of the tests'.
        string desktop = Path.Combine(folder, "XApp.Desktop", "XApp.Desktop.csproj");
        string project = File.ReadAllText(desktop);
        File.WriteAllText(desktop, project.Insert(project.IndexOf("</PropertyGroup>", StringComparison.Ordinal),
            "  <DynamicCodeSupport>false</DynamicCodeSupport>\n    <StartupHookSupport>false</StartupHookSupport>\n"
            + "    <EnableHotReloadInRuntimeConfigDevFile>false</EnableHotReloadInRuntimeConfigDevFile>\n  "));
        string library = Path.Combine(folder, "XApp", "XApp.csproj");
        // An app that asks for dark itself, whatever the system's: what its preview starts in.
        string application = Path.Combine(folder, "XApp", "App.axaml");
        File.WriteAllText(application, File.ReadAllText(application).Replace("RequestedThemeVariant=\"Default\"", "RequestedThemeVariant=\"Dark\"", StringComparison.Ordinal));
        Assert.Contains("RequestedThemeVariant=\"Dark\"", File.ReadAllText(application), StringComparison.Ordinal);
        TimeSpan buildLimit = TimeSpan.FromMinutes(2);
        ChildResult built = Ui.AwaitPumped(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(
            ["build", library, "-p:GenerateRuntimeConfigurationFiles=true"], folder), limit: buildLimit.Scaled())), "the shared library's build", buildLimit + TestFolders.Spare);
        Assert.True(built.Succeeded, built.Output + built.Error);
        Assert.True(File.Exists(Path.Combine(folder, "XApp", "bin", "Debug", TestProjects.Framework, "XApp.runtimeconfig.json")));
        MainWindow window = Ui.OpenFolder(folder, width: 1400, height: 900, languageServer: false);
        try
        {
            string view = Path.Combine(folder, "XApp", "Views", "MainView.axaml");
            window.OpenFile(view);
            Ui.Settle();
            OpenDocument document = window.EditorArea.Active!;
            Assert.True(window.Perform(AppActions.XamlPreview), $"XAML Preview could not run: {window.Status}");
            Ui.Settle();
            Passenger.App.Xaml.XamlPreview preview = window.PreviewOf(document) ?? throw new InvalidOperationException("XAML Preview showed no preview beside the file");
            Ui.WaitFor(() => preview.WantsBuild || preview.Status.English.StartsWith("The previewer ended", StringComparison.Ordinal),
                () => $"the preview to ask for a build; it says {preview.Status}", TimeSpan.FromMinutes(2));
            Assert.StartsWith("Build XApp.Desktop, which runs XApp, to preview its XAML", preview.Status.English, StringComparison.Ordinal);

            Assert.True(window.Perform(AppActions.BuildForPreview), $"Build for XAML Preview could not run: {window.Status}");
            Ui.WaitFor(() => XamlTests.DrawnAt(preview, new Size(800, 450)), () => $"the view drawn at its design size in the desktop head's build; it is {preview.FrameSize}, "
                + $"{preview.Frame?.PixelSize} pixels: {preview.Status} {preview.Error}", TimeSpan.FromMinutes(4));
            Assert.Null(preview.Error);
            RuntimeConfig head = RuntimeConfig.Read(Path.Combine(folder, "XApp.Desktop", "bin", "Debug", TestProjects.Framework, "XApp.Desktop.dll"))!;
            Assert.True(head.Switch(RuntimeSwitches.DynamicCode) == false && head.Switch(RuntimeSwitches.StartupHooks) == false,
                "The desktop head's build turns nothing off, so this says nothing of the preview of an app published with AOT");
            // Passenger's inspector places them, which goes into the previewer as a startup hook.
            Ui.WaitFor(() => preview.Elements.Any(e => e.Box.Width > 0), () => $"the view's elements placed on its frame; there are {preview.Elements.Count}", TimeSpan.FromMinutes(1));

            Passenger.App.Xaml.XamlPreviewPane pane = window.PreviewPaneOf(document)!;
            foreach ((int theme, bool dark) in ((int, bool)[])[(0, true), (1, false), (0, true)])
            {
                pane.ThemeChooser.SelectedIndex = theme;
                Ui.WaitFor(() => Ui.Pixel(window, pane.Frame.TranslatePoint(new Point(10, 10), window)!.Value).R < 100 == dark,
                    () => $"the view {(dark ? "dark" : "light")} with the theme's choice {theme} in an app that asks for dark ({preview.Status})", TimeSpan.FromMinutes(1));
            }
            Assert.True(pane.Sizes.IsVisible, "A shared view's preview offers no phone or tablet size");
            pane.Sizes.SelectedIndex = 1;
            Ui.WaitFor(() => XamlTests.DrawnAt(preview, new Size(412, 915)) && preview.Error is null, () => $"the view drawn at a phone's size; it is {preview.FrameSize}, "
                + $"{preview.Frame?.PixelSize} pixels: {preview.Status} {preview.Error}", TimeSpan.FromMinutes(1));
            pane.Sizes.SelectedIndex = 0;
            The_frame_of_a_view_sized_to_its_content_grows_with_the_part_shown(window, document, preview);
            Assert.True(window.Perform(AppActions.XamlPreview) && window.PreviewOf(document) is null, "XAML Preview stayed on");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A view whose design gives no height, given an expander: once the caret in it opens it, the frame holds all of it
    /// (#3107). The view's text is put back.</summary>
    private static void The_frame_of_a_view_sized_to_its_content_grows_with_the_part_shown(MainWindow window, OpenDocument document, Passenger.App.Xaml.XamlPreview preview)
    {
        const string Height = "d:DesignHeight=\"450\"";
        CodeEditor editor = window.EditorArea.CodeEditor;
        string original = document.Text.Snapshot.ToString();
        int height = original.IndexOf(Height, StringComparison.Ordinal);
        Assert.True(height >= 0, $"The template's view has no {Height}");
        int from = original.IndexOf('>') + 1;
        int to = original.LastIndexOf("</", StringComparison.Ordinal);
        editor.ApplyEdits([new TextEdit(height, Height.Length, ""), new TextEdit(from, to - from, "<Expander Header=\"More\"><Border Height=\"200\" /></Expander>")]);
        Ui.WaitFor(() => preview.Error is null && preview.FrameSize.Height is > 0 and < 200, () => $"the view as high as its closed expander; it is {preview.FrameSize}: {preview.Status} {preview.Error}", TimeSpan.FromMinutes(1));
        Ui.PlaceAfter(editor, "<Border Hei");
        Ui.WaitFor(() => preview.FrameSize.Height > 200, () => $"the frame grown with the expander opened by the caret in it; it is {preview.FrameSize}: {preview.Status} {preview.Error}", TimeSpan.FromMinutes(1));
        Ui.Run(window, EditorActions.Undo);
        Assert.Equal(original, document.Text.Snapshot.ToString());
    }
}
