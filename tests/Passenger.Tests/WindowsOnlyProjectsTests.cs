using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Run;
using Passenger.App.Templates;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>A WPF app and Windows Forms apps in C# and Visual Basic as <c>dotnet new wpf</c> and <c>dotnet new
/// winforms</c> make them, in a solution never restored, opened off Windows: Passenger restores, evaluates and builds
/// them with EnableWindowsTargeting (the SDK's own way to build a Windows app elsewhere) without writing it into any of
/// their files, so their code has the language server's whole help and they load with no problems; the Solution view
/// marks the WPF app Windows only, its run configuration is listed greyed with why, and Run, Debug and Profile say it
/// needs Windows before anything is built, rather than fail as the program starts; the Windows Forms app's offer the package
/// it runs with here (#3536), and its form opens in its design. On
/// Windows they are apps like any other: no mark, nothing greyed.</summary>
public sealed class WindowsOnlyProjectsTests : IClassFixture<WindowsOnlyProjectsTests.Apps>
{
    private readonly Apps apps;

    public WindowsOnlyProjectsTests(Apps apps) => this.apps = apps;

    private static string Framework => AvaloniaApp.Metadata("TargetFramework") + "-windows";

    [AvaloniaFact]
    public void A_wpf_and_a_windows_forms_app_load_with_their_frameworks_code_help_and_build_and_their_files_stay_as_made()
    {
        MainWindow window = apps.Open();
        try
        {
            // Each probe is checked (its own warning) with no error for a type it uses once the server's restore is in.
            foreach ((string probe, string type, string warning) in new[]
            {
                ("Gallery/Probe.cs", "System.Windows.Controls.Button", "CS1030"), ("Forms/Probe.cs", "System.Windows.Forms.Button", "CS1030"),
                ("VbForms/Probe.vb", "System.Windows.Forms.Button", "BC42024"),
            })
            {
                window.OpenFile(apps.PathOf(probe));
                OpenDocument document = window.EditorArea.Active!;
                Until(() => Codes(window, document, warnings: true).SequenceEqual([warning]) && Codes(window, document, warnings: false) is [], TimeSpan.FromMinutes(4),
                    () => $"{probe}, which makes a {type}, has errors [{string.Join(", ", Codes(window, document, warnings: false))}] and warnings "
                        + $"[{string.Join(", ", Codes(window, document, warnings: true))}] rather than its own {warning} alone: its framework's reference assemblies never loaded");
            }
            Until(() => window.CSharpService!.ProjectProblems.Count == 0, TimeSpan.FromMinutes(2),
                () => $"The projects did not load without problems: {string.Join("; ", window.CSharpService!.ProjectProblems.Select(p => $"{p.Project}: {p.Message}"))}");

            window.Perform(AppActions.Build);
            Ui.WaitFor(() => !window.IsBuilding, "the build", TimeSpan.FromMinutes(4));
            string built = window.BottomPanel.Build.Document.Snapshot.ToString();
            Assert.True(window.Status?.StartsWith("Build succeeded", StringComparison.Ordinal) == true, $"The solution of a WPF and a Windows Forms app did not build ({window.Status}):\n{built}");
            Assert.True(File.Exists(apps.PathOf($"Gallery/bin/Debug/{Framework}/Gallery.dll")), $"Build made no Gallery.dll for {Framework}:\n{built}");
            Assert.True(File.Exists(apps.PathOf($"Forms/bin/Debug/{Framework}/Forms.dll")), $"Build made no Forms.dll for {Framework}:\n{built}");
            Assert.True(File.Exists(apps.PathOf($"VbForms/bin/Debug/{Framework}/VbForms.dll")), $"Build made no VbForms.dll for {Framework}:\n{built}");
            // The property is the build's own, as the SDK's error suggests: on its command line, and only where it is needed.
            Assert.True(built.Contains("-p:EnableWindowsTargeting=true", StringComparison.Ordinal) != OperatingSystem.IsWindows(),
                $"The build's command line {(OperatingSystem.IsWindows() ? "gives" : "lacks")} EnableWindowsTargeting:\n{built}");
            apps.AssertAsMade();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Off_windows_they_are_marked_windows_only_and_run_debug_and_profile_say_they_need_windows()
    {
        // As made, whichever test came first: the other builds them.
        if (Directory.Exists(apps.PathOf("Forms/bin")))
        {
            Directory.Delete(apps.PathOf("Forms/bin"), recursive: true);
        }
        MainWindow window = apps.Open();
        try
        {
            ExplorerTree tree = window.ExplorerView.Tree;
            Ui.WaitFor(() => tree.Rows.Count(r => r.Kind == NodeKind.Project && r.Detail?.English.EndsWith(Framework, StringComparison.Ordinal) == true) == 3,
                "the three projects evaluated in the Solution view");
            // Loaded first: a load that comes clean after one with a problem says so in the status bar, over a refusal.
            Ui.WaitFor(() => window.CSharpService is { IsReady: true, ProjectProblems.Count: 0 },
                () => $"the projects loaded without problems ({window.CSharpService?.State}: "
                    + $"{string.Join("; ", window.CSharpService?.ProjectProblems.Select(p => $"{p.Project}: {p.Message}") ?? [])})", TimeSpan.FromMinutes(3));
            ExplorerNode gallery = Assert.Single(tree.Rows, r => r.Kind == NodeKind.Project && r.Name == "Gallery");
            ExplorerNode forms = Assert.Single(tree.Rows, r => r.Kind == NodeKind.Project && r.Name == "Forms");
            Assert.Equal(["Forms", "Gallery", "VbForms"], window.Configurations.Select(c => c.Name));
            if (OperatingSystem.IsWindows())
            {
                Assert.Equal(Framework, gallery.Detail?.English);
                Assert.Null(gallery.Tip);
                Assert.True(window.Configurations.All(c => window.WhyNotHere(c) is null), "On Windows a WPF or Windows Forms app's configuration is greyed as though it could not run");
                Assert.Skip("On Windows these apps run, which would open their windows on the desktop: only that nothing is marked or greyed is checked");
            }
            Words wpf = Passenger.Workspace.ProjectWords.RunsOnlyOnWindows("wpf");
            Words windowsForms = Passenger.Workspace.ProjectWords.FormsLacksPackage(Passenger.Workspace.WinForms.FormsPackage.Id);
            Assert.Equal(ExplorerWords.WindowsOnly(Framework).English, gallery.Detail?.English);
            // Windows Forms runs here with a package, which a start offers: nothing says that it doesn't.
            Assert.Equal(Framework, forms.Detail?.English);
            Assert.StartsWith(ExplorerWords.WindowsOnlyTip(wpf, Words.Verbatim("Gallery")).English, gallery.Tip?.English, StringComparison.Ordinal);
            Assert.Null(forms.Tip);

            // The solution lists Gallery first, so it is chosen; the chooser lists them by name.
            string noGallery = LaunchWords.CannotRunHere("Gallery", wpf).English;
            string noForms = LaunchWords.CannotRunHere("Forms", windowsForms).English;
            Assert.Equal("Gallery", window.Configuration?.Name);
            Assert.Equal(noGallery, Ui.WordsOf(window.FindControl<Button>("RunConfigButton")!, ToolTip.TipProperty));
            Ui.Click(window.FindControl<Button>("RunConfigButton")!);
            ContextMenu chooser = Assert.IsType<ContextMenu>(window.OpenContextMenu);
            MenuItem[] items = [.. chooser.Items.OfType<MenuItem>()];
            Assert.Equal(noGallery, ToolTip.GetTip(items[1]) as string);
            static bool Greyed(MenuItem item) => item.Header is ShrinkingRow { Children: [TextBlock { Classes: var named }, ..] } && named.Contains(StyleClasses.Muted);
            Assert.True(Greyed(items[1]) && !Greyed(items[0]), "The WPF app's configuration is listed as one that can run, or the Windows Forms app's as one that can't");
            Ui.Click(items[0]);
            chooser.Close();
            Assert.Equal("Forms", window.Configuration?.Name);

            // Every start of it offers the package it runs with here, and starts and writes nothing where the person wants none.
            foreach (string action in (string[])[AppActions.RunProgram, AppActions.Debug, AppActions.Profile])
            {
                Assert.True(window.Actions.WhyNot(action, window.Actions.Context()) is null, $"{action} greys for a Windows Forms app, which its start can give what it lacks");
            }
            Assert.Null(window.OpenFile(apps.PathOf("Forms/Program.cs")));
            Ui.WaitFor(() => window.EditorArea.Active?.RunMarks is [_, ..], "the Windows Forms app's run icon beside its Main");
            Assert.True(window.EditorArea.Active!.RunMarks.All(m => !m.Refused), "The gutter's run icon of a Windows Forms app greys, where Run offers what it lacks");
            foreach ((string start, Func<Task<Words?>> begins) in new (string, Func<Task<Words?>>)[] { ("Run", () => window.RunAsync()), ("Debug", () => window.DebugAsync()), ("Profile", () => window.ProfileAsync()) })
            {
                Task<Words?> begun = begins();
                Ui.Press(Offered(begun, start), "ESCAPE");
                Assert.Equal(noForms, Ui.Await(begun, $"{start}'s refusal")?.English);
            }
            // The solution's other projects need more than this app's package, so the look at all of it is offered too, in the start's place.
            Task<Words?> looking = window.RunAsync();
            Ui.ClickButton(Offered(looking, "Run"), LaunchWords.LookAtSolutionAnswer.Shown);
            Assert.Equal(noForms, Ui.Await(looking, "Run giving way to the look")?.English);
            Ui.WaitFor(() => window.OwnedWindows.OfType<Passenger.App.Conversion.SolutionStepDialog>().Any(), "the look at the whole solution");
            Passenger.App.Conversion.SolutionStepDialog look = window.OwnedWindows.OfType<Passenger.App.Conversion.SolutionStepDialog>().Single();
            Ui.WaitFor(() => look.Plans.Count > 0, "what the look comes to", TimeSpan.FromMinutes(2));
            Assert.Contains(look.Plans, plan => plan.Name == "Forms" && plan.Writes.Count > 0);
            look.Close();

            ChoiceDialog Offered(Task<Words?> begun, string start)
            {
                Ui.WaitFor(() => window.OwnedWindows.OfType<ChoiceDialog>().Any() || begun.IsCompleted, $"{start} to offer the package");
                return DialogButtonsTests.Check(Assert.Single(window.OwnedWindows.OfType<ChoiceDialog>()));
            }
            apps.AssertAsMade();
            Assert.True(window.SelectConfiguration("Gallery"));
            Assert.Equal(noGallery, Ui.Await(window.RunAsync(), "Run's refusal")?.English);
            Assert.True(window.BottomPanel.Build.Document.Snapshot.Length == 0, "Run, Debug or Profile built an app that cannot run here before saying so");

            Assert.True(window.Perform(AppActions.EditConfigurations));
            RunConfigurationsDialog dialog = Assert.IsType<RunConfigurationsDialog>(window.RunConfigurationsDialog);
            Assert.EndsWith(LaunchWords.CannotRunHereSentence(wpf).English, dialog.Note, StringComparison.Ordinal);
            dialog.Close();
            Ui.Settle();

            // Its form opens in its design, drawn by Windows Forms itself, with nothing of its files written.
            window.OpenFile(apps.PathOf("Forms/Form1.cs"));
            Ui.WaitFor(() => window.EditorArea.ActiveGroup.Side is Passenger.App.WinForms.FormDesignPane { Design.Frame: not null } shown
                && shown.Design.Components.Any(c => c.Field.Length == 0), () => $"Form1's design to be drawn, not \"{(window.EditorArea.ActiveGroup.Side as Passenger.App.WinForms.FormDesignPane)?.Design.Status}\"");
            Passenger.App.WinForms.FormDesignPane design = (Passenger.App.WinForms.FormDesignPane)window.EditorArea.ActiveGroup.Side!;
            Assert.Equal(Passenger.App.Xaml.XamlWords.Live.English, design.Design.Status.English);
            // At the window's least width, on a screen of two pixels a point, the 800 px form scrolls in its design.
            window.SetRenderScaling(2);
            window.Width = MainWindow.SmallestWidth;
            Ui.Settle();
            Passenger.App.WinForms.ToolboxView toolbox = window.ToolboxWindow;
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Toolbox) && toolbox.WidthWanted > 0, "The Toolbox did not come beside the form's design, or wants no width of its own");
            Assert.True(toolbox.Bounds.Width >= toolbox.WidthWanted - 1,
                $"At the window's least width the Toolbox is {toolbox.Bounds.Width:0} px across where its names need {toolbox.WidthWanted:0}, as the design took its room");
            TextBlock[] names = [.. toolbox.GetVisualDescendants().OfType<TreeList>().Single().GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible)];
            Assert.True(names.Length > 4, $"The Toolbox shows {names.Length} rows at the window's least width");
            Assert.All(names, name => Assert.False(name.TextLayout.TextLines.Any(l => l.HasCollapsed), $"{name.Text} is cut short in the Toolbox at the window's least width"));
            // The Properties window, nothing chosen, keeps its title and every word of what it says whole.
            Control properties = window.PropertiesWindow;
            TextBlock[] said = [.. properties.GetVisualDescendants().OfType<WrappingWords>().Where(t => t.IsEffectivelyVisible)];
            TextBlock title = properties.GetVisualAncestors().Select(a => a.GetVisualDescendants().OfType<TextBlock>()
                .FirstOrDefault(t => t.Classes.Contains(StyleClasses.ToolTitle) && !properties.IsVisualAncestorOf(t))).First(t => t is not null)!;
            Assert.Equal("Properties", title.Text);
            Assert.True(said.Length > 0, "The Properties window says nothing with no component chosen");
            using (Avalonia.Media.TextFormatting.TextLayout word = new("component", new Avalonia.Media.Typeface(said[0].FontFamily, said[0].FontStyle, said[0].FontWeight), said[0].FontSize, null))
            {
                Assert.True(window.PropertiesWindow.WidthWanted >= word.Width, $"The Properties window wants {window.PropertiesWindow.WidthWanted:0.#} px, less than \"component\" of its words takes, {word.Width:0.#}");
            }
            Assert.All(said.Append(title), words => Assert.False(words.TextLayout.TextLines.Any(l => l.HasCollapsed),
                $"\"{words.Text}\" is cut short in the Properties window at the window's least width, {words.Bounds.Width:0.#} px of the {properties.Bounds.Width:0.#} its window stands"));
            ScrollViewer scrolled = design.GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.True(scrolled.Extent.Width > scrolled.Viewport.Width + 1,
                $"The 800 px form is not scrolled in a design {scrolled.Viewport.Width:0} px across: {scrolled.Extent.Width:0} px of it to scroll over");
            apps.AssertAsMade();

            // A form on the project's own base, holding its own control, says what is missing until its project is built.
            window.OpenFile(apps.PathOf("Forms/Priced.cs"));
            Ui.WaitFor(() => window.EditorArea.ActiveGroup.Side is Passenger.App.WinForms.FormDesignPane { Design.Frame: not null } shown && shown.Design.Components.Any(c => c.Field == "Tag1"),
                () => $"Priced's design to be drawn, not \"{(window.EditorArea.ActiveGroup.Side as Passenger.App.WinForms.FormDesignPane)?.Design.Status}\"");
            Passenger.App.WinForms.FormDesignPane priced = (Passenger.App.WinForms.FormDesignPane)window.EditorArea.ActiveGroup.Side!;
            Assert.Equal([DesignerSays.NotFoundUntilBuilt("PriceTag").English], priced.StoppedShown);
            Assert.Equal([DesignerSays.DrawnAsForm("BaseForm").English], priced.Design.Notes.Select(n => n.English));
            void Built()
            {
                window.Perform(AppActions.Build);
                Ui.WaitFor(() => !window.IsBuilding, "the build", TimeSpan.FromMinutes(4));
            }
            Built();
            Ui.WaitFor(() => priced.Design is { DrawnFrom: not null, Notes.Count: 0 } && !priced.StoppedShown.Any(),
                () => $"Priced to be drawn from its build, not \"{priced.Design.Status}\": {string.Join(" | ", priced.Design.Notes.Select(n => n.English).Concat(priced.StoppedShown))}", TimeSpan.FromMinutes(1));
            // The footer docked across the form keeps its button centred as the project's second anchor layout centres it.
            Assert.True(priced.Design.Components.Single(c => c.Field == "Centred").Laid is { X: 102, Y: 9 },
                $"The project's AnchorLayoutV2 is not followed: its centred button is laid at {priced.Design.Components.Single(c => c.Field == "Centred").Laid}, where the second layout puts it at 102,9 and the first at 103,9");
            Ui.WaitFor(() => window.ToolboxWindow.Rows.Any(r => r.Entry?.Name == "PriceTag" && r.Group == DesignerSays.AssemblyComponents("Forms").English),
                () => $"the Toolbox to offer the project's PriceTag, not {string.Join(", ", window.ToolboxWindow.Rows.Select(r => r.Entry?.Name ?? r.Group).TakeLast(6))}");
            DesignedBox tag = priced.Design.Components.Single(c => c.Field == "Tag1");
            Ui.Click(priced.Frame, new Avalonia.Point(tag.X + (tag.Width / 2), tag.Y + (tag.Height / 2)));
            Ui.WaitFor(() => window.FormProperties?.Rows.Any(r => r.Property is { Name: "Price", Text: "12.5", Category: "Pricing", Description: "What it costs" }) == true,
                () => $"Tag1's own Price to be listed as its code sets it, not {window.FormProperties?.Rows.FirstOrDefault(r => r.Property?.Name == "Price")?.Property}");
            // Added from the Toolbox, it is made as its base is, by its own name, and Undo takes it back.
            string designer = apps.PathOf("Forms/Priced.Designer.cs");
            string before = File.ReadAllText(designer);
            window.ToolboxWindow.Choose("PriceTag");
            Ui.Settle();
            Assert.True(ListKeys.Hold(window.ToolboxWindow.GetVisualDescendants().OfType<TreeList>().Single()), "The Toolbox's PriceTag row could not take the keys");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => File.ReadAllText(designer).Contains("priceTag1 = new PriceTag();", StringComparison.Ordinal), () => $"PriceTag to be written into Priced's code, where the status bar says {window.Status}");
            Assert.Contains("    private PriceTag priceTag1;\n", File.ReadAllText(designer).ReplaceLineEndings("\n"));
            priced.Focus();
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Ui.WaitFor(() => File.ReadAllText(designer) == before, () => $"Undo to take PriceTag back out of Priced's code, where the status bar says {window.Status}");
            // A property written into its chosen control's code is listed once the project is built again.
            Ui.Click(priced.Frame, new Avalonia.Point(tag.X + (tag.Width / 2), tag.Y + (tag.Height / 2)));
            Ui.WaitFor(() => priced.Chosen?.Field == "Tag1", () => $"Tag1 to be chosen again, not {priced.Chosen?.Field ?? "nothing"}");
            window.OpenFile(apps.PathOf("Forms/PriceTag.cs"));
            OpenDocument code = window.EditorArea.Active!;
            string typed = code.Text.Snapshot.ToString();
            Typing.Replace(window, "    public decimal Price { get; set; }\n", "    public decimal Price { get; set; }\n\n    [DefaultValue(0)]\n    public int Count { get; set; }\n");
            window.OpenFile(apps.PathOf("Forms/Priced.cs"));
            Built();
            Ui.WaitFor(() => window.FormProperties?.Rows.Any(r => r.Property is { Name: "Count", Text: "0" }) == true,
                () => $"Tag1's Count, built into PriceTag, to be listed, not [{string.Join(", ", window.FormProperties?.Rows.Select(r => r.Property?.Name).TakeLast(8) ?? [])}]");
            window.OpenFile(apps.PathOf("Forms/PriceTag.cs"));
            for (int undone = 0; undone < 20 && code.Text.Snapshot.ToString() != typed; undone++)
            {
                Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            }
            Assert.True(code.Text.Snapshot.ToString() == typed, $"Undo left PriceTag's code changed:\n{code.Text.Snapshot}");
            ScaledFormIsEditedInItsCodesUnits(window);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A form written at twice its font's scale is drawn at half its code's numbers, as its app shows it: a nudge and a
    /// resize on it change one number of its code, in the code's units, and a new font for the form writes it anew at that
    /// font's scale, which it is drawn at from then on with nothing scaled.</summary>
    private void ScaledFormIsEditedInItsCodesUnits(MainWindow window)
    {
        window.OpenFile(apps.PathOf("Forms/Scaled.cs"));
        Passenger.App.WinForms.FormDesignPane? Shown() => window.EditorArea.ActiveGroup.Side as Passenger.App.WinForms.FormDesignPane;
        DesignBounds? Laid(string field) => Shown()?.Design.Components.FirstOrDefault(c => c.Field == field)?.Laid;
        void Drawn(string field, DesignBounds at) => Ui.WaitFor(() => Laid(field) == at, () => $"{field} to be drawn at {at}, not {Laid(field)}, the design saying \"{Shown()?.Design.Status}\" and the window {window.Status}");
        Drawn("Accept", new DesignBounds(16, 8, 76, 24));
        Drawn("Side", new DesignBounds(300, 10, 90, 50));
        Passenger.App.WinForms.FormDesignPane pane = Shown()!;
        string designer = apps.PathOf("Forms/Scaled.Designer.cs");
        string written = File.ReadAllText(designer);
        DesignedBox accept = pane.Design.Components.Single(c => c.Field == "Accept");
        Ui.Click(pane.Frame, new Avalonia.Point(accept.X + (accept.Width / 2), accept.Y + (accept.Height / 2)));
        Ui.WaitFor(() => pane.Chosen?.Field == "Accept", () => $"Accept to be chosen, not {pane.Chosen?.Field ?? "nothing"}");
        window.ShowToolWindow(ToolWindowIds.Properties);
        Ui.WaitFor(() => window.FormProperties?.Rows.Any(r => r.Property is { Name: "Size", Text: "151, 47", Drawn: "76, 24" }) == true,
            () => $"Accept's Size to be listed as its code writes it, what it is drawn at beside it, not {window.FormProperties?.Rows.FirstOrDefault(r => r.Property?.Name == "Size")?.Property}");
        foreach ((string key, string was, string now, DesignBounds at) in new[]
        {
            ("RIGHT", "Accept.Location = new Point(33, 15);", "Accept.Location = new Point(34, 15);", new DesignBounds(17, 8, 76, 24)),
            ("shift DOWN", "Accept.Size = new Size(151, 47);", "Accept.Size = new Size(151, 50);", new DesignBounds(17, 8, 76, 25)),
        })
        {
            pane.Focus();
            Ui.Press(window, key);
            written = written.Replace(was, now, StringComparison.Ordinal);
            Ui.WaitFor(() => File.ReadAllText(designer) == written, () => $"{key} on the drawing to change \"{was}\" to \"{now}\" alone, where the code is:\n{File.ReadAllText(designer)}");
            Drawn("Accept", at);
        }
        // Typed as the code writes it: a part of it leaves the other as it was.
        Ui.WaitFor(() => window.FormProperties?.Rows.Any(r => r.Property is { Name: "Size", Text: "151, 50" }) == true, "Accept's resized Size to be listed");
        WinFormsDesignerTests.Type(window, window.FormProperties!, "Size", "160, 50");
        written = written.Replace("Accept.Size = new Size(151, 50);", "Accept.Size = new Size(160, 50);", StringComparison.Ordinal);
        Ui.WaitFor(() => File.ReadAllText(designer) == written, () => $"a Size typed to be written as typed, where the status bar says {window.Status} and the code is:\n{File.ReadAllText(designer)}");
        Drawn("Accept", new DesignBounds(17, 8, 80, 25));
        Ui.Click(pane.Frame, new Avalonia.Point(5, pane.Design.Components[0].Height - 5));
        Ui.WaitFor(() => pane.Chosen?.Field.Length == 0 && window.FormProperties?.Rows.Any(r => r.Name == "Font") == true, () => $"the form's Font to be listed, {pane.Chosen?.Field ?? "nothing"} chosen");
        WinFormsDesignerTests.Type(window, window.FormProperties!, "Font", "Segoe UI, 12pt");
        Ui.WaitFor(() => File.ReadAllText(designer).Contains("AutoScaleDimensions = new SizeF(9F, 21F);", StringComparison.Ordinal),
            () => $"the form's new font to write the scale it is written at now, where the status bar says {window.Status} and the code is:\n{File.ReadAllText(designer)}");
        Ui.WaitFor(() => Laid("Accept") is { } accepted && File.ReadAllText(designer) is var code && code.Contains($"Accept.Location = new Point({accepted.X}, {accepted.Y});", StringComparison.Ordinal)
                && code.Contains($"Accept.Size = new Size({accepted.Width}, {accepted.Height});", StringComparison.Ordinal),
            () => $"the form to be drawn as its code now writes it, scaled no more: Accept is drawn at {Laid("Accept")} where the code is:\n{File.ReadAllText(designer)}");
        // 34 and 160 across at 14 wide letters are 22 and 103 at 9, 15 and 50 down at 30 high lines 10 and 35 at 21.
        Drawn("Accept", new DesignBounds(22, 10, 103, 35));
    }

    /// <summary>The codes of a document's errors, or its warnings, as the language server last said them.</summary>
    private static string[] Codes(MainWindow window, OpenDocument document, bool warnings) =>
        [.. (window.CSharpService?.For(document)?.Diagnostics ?? []).Where(d => d.Severity == (warnings ? Passenger.Lsp.DiagnosticSeverity.Warning : Passenger.Lsp.DiagnosticSeverity.Error)).Select(d => d.Code?.ToString() ?? string.Empty).Order(StringComparer.Ordinal)];

    /// <summary>Waits as <see cref="Ui.WaitFor"/> does, failing with what is so by then.</summary>
    private static void Until(Func<bool> condition, TimeSpan limit, Func<string> failure)
    {
        try
        {
            Ui.WaitFor(condition, "a condition", limit);
        }
        catch (TimeoutException)
        {
            Assert.Fail(failure());
        }
    }

    /// <summary>The two apps as dotnet new made them, in a solution, with the run's local feed and no restore: each with a
    /// probe that makes one of its framework's controls and says one #warning.</summary>
    public sealed class Apps : IAsyncLifetime
    {
        private readonly Dictionary<string, string> made = new(StringComparer.Ordinal);

        public Apps() => Folder = TestFolders.Create("windows-only-");

        public async ValueTask InitializeAsync()
        {
            await TestFolders.PrepareAsync(async () =>
            {
                await WpfApp.CreateAsync(PathOf("Gallery"), "Gallery", asMade: true);
                await WpfApp.CreateWindowsFormsAsync(PathOf("Forms"), "Forms");
                // The forms app turns on Windows Forms' second anchor layout, as its runtime configuration carries it.
                string forms = File.ReadAllText(PathOf("Forms/Forms.csproj"));
                File.WriteAllText(PathOf("Forms/Forms.csproj"), forms.Replace("</Project>", "  <ItemGroup>\n    <RuntimeHostConfigurationOption Include=\""
                    + WindowsFormsSwitches.AnchorLayoutV2 + "\" Value=\"true\" />\n  </ItemGroup>\n</Project>", StringComparison.Ordinal));
                await WpfApp.CreateWindowsFormsAsync(PathOf("VbForms"), "VbForms", "VB");
                AvaloniaApp.UseFeed(Folder);
                File.WriteAllText(PathOf("Desktop.slnx"),
                    "<Solution>\n  <Project Path=\"Gallery/Gallery.csproj\" />\n  <Project Path=\"Forms/Forms.csproj\" />\n  <Project Path=\"VbForms/VbForms.vbproj\" />\n</Solution>\n");
                foreach (string file in Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories))
                {
                    made[file] = File.ReadAllText(file);
                }
                File.WriteAllText(PathOf("Gallery/Probe.cs"), "namespace Gallery;\n\n#warning The probe was checked\npublic static class Probe\n{\n    public static System.Windows.Controls.Button Make() => new() { Content = \"Hi\" };\n}\n");
                File.WriteAllText(PathOf("Forms/Probe.cs"), "namespace Forms;\n\n#warning The probe was checked\npublic static class Probe\n{\n    public static System.Windows.Forms.Button Make() => new() { Text = \"Hi\" };\n}\n");
                // A form on a base of the project's own, holding a control of its own, which a design reads from their code.
                File.WriteAllText(PathOf("Forms/BaseForm.cs"), "namespace Forms;\n\npublic class BaseForm : Form\n{\n}\n");
                File.WriteAllText(PathOf("Forms/PriceTag.cs"), "using System.ComponentModel;\n\nnamespace Forms;\n\npublic class PriceTag : UserControl\n{\n"
                    + "    [Category(\"Pricing\"), Description(\"What it costs\"), DefaultValue(typeof(decimal), \"0\")]\n    public decimal Price { get; set; }\n}\n");
                File.WriteAllText(PathOf("Forms/Priced.cs"), "namespace Forms;\n\npublic partial class Priced : BaseForm\n{\n    public Priced()\n    {\n        InitializeComponent();\n    }\n}\n");
                File.WriteAllText(PathOf("Forms/Priced.Designer.cs"), "namespace Forms;\n\npartial class Priced\n{\n    private void InitializeComponent()\n    {\n        Tag1 = new PriceTag();\n"
                    + "        Footer = new Panel();\n        Centred = new Button();\n        Footer.SuspendLayout();\n"
                    + "        SuspendLayout();\n        Tag1.Location = new Point(12, 12);\n        Tag1.Name = \"Tag1\";\n        Tag1.Price = 12.5m;\n        Tag1.Size = new Size(150, 60);\n"
                    + "        Tag1.TabIndex = 0;\n        Footer.Controls.Add(Centred);\n        Footer.Dock = DockStyle.Bottom;\n        Footer.Location = new Point(0, 119);\n"
                    + "        Footer.Name = \"Footer\";\n        Footer.Size = new Size(101, 41);\n        Footer.TabIndex = 1;\n        Centred.Anchor = AnchorStyles.None;\n"
                    + "        Centred.Location = new Point(13, 9);\n        Centred.Name = \"Centred\";\n        Centred.Size = new Size(75, 23);\n        Centred.TabIndex = 0;\n"
                    + "        ClientSize = new Size(280, 160);\n        Controls.Add(Tag1);\n        Controls.Add(Footer);\n        Name = \"Priced\";\n        Text = \"Priced\";\n"
                    + "        Footer.ResumeLayout(false);\n        ResumeLayout(false);\n    }\n\n    private PriceTag Tag1;\n    private Panel Footer;\n    private Button Centred;\n}\n");
                // A form written where its font was twice as large, which its app and its design scale by half.
                File.WriteAllText(PathOf("Forms/Scaled.cs"), "namespace Forms;\n\npublic partial class Scaled : Form\n{\n    public Scaled()\n    {\n        InitializeComponent();\n    }\n}\n");
                File.WriteAllText(PathOf("Forms/Scaled.Designer.cs"), "namespace Forms;\n\npartial class Scaled\n{\n    private void InitializeComponent()\n    {\n        Accept = new Button();\n"
                    + "        Side = new Panel();\n        SuspendLayout();\n        Accept.Location = new Point(33, 15);\n        Accept.Name = \"Accept\";\n        Accept.Size = new Size(151, 47);\n"
                    + "        Accept.TabIndex = 0;\n        Side.Anchor = AnchorStyles.Top | AnchorStyles.Right;\n        Side.Location = new Point(601, 21);\n        Side.Name = \"Side\";\n"
                    + "        Side.Size = new Size(181, 101);\n        Side.TabIndex = 1;\n        AutoScaleDimensions = new SizeF(14F, 30F);\n        AutoScaleMode = AutoScaleMode.Font;\n"
                    + "        ClientSize = new Size(800, 401);\n        Controls.Add(Accept);\n        Controls.Add(Side);\n        Name = \"Scaled\";\n        Text = \"Scaled\";\n"
                    + "        ResumeLayout(false);\n    }\n\n    private Button Accept;\n    private Panel Side;\n}\n");
                File.WriteAllText(PathOf("VbForms/Probe.vb"), "Public Module Probe\n    Public Function Make() As System.Windows.Forms.Button\n        Dim unused As Integer\n"
                    + "        Return New System.Windows.Forms.Button() With {.Text = \"Hi\"}\n    End Function\nEnd Module\n");
                // New Item's form and user control in Visual Basic, compiled with the rest.
                foreach ((ProjectTemplate item, string name) in OwnTemplates.BasicForms.Zip(["Orders", "2 dials"]))
                {
                    foreach ((string path, string text) in item.Own!.Files(PathOf("VbForms"), name, new OwnStyle("VbForms", true, true)))
                    {
                        File.WriteAllText(path, text);
                    }
                }
            }, Folder);
        }

        public string Folder { get; }

        public string PathOf(string relative) => Path.Combine(Folder, relative);

        /// <summary>A window on the solution, the folder's state its own.</summary>
        public MainWindow Open()
        {
            MainWindow window = Ui.OpenFolder(PathOf("Desktop.slnx"), width: 1400, height: 880);
            return window;
        }

        /// <summary>Fails naming a file Passenger wrote EnableWindowsTargeting into, or one it added beside the projects'.</summary>
        public void AssertAsMade()
        {
            foreach ((string file, string text) in made)
            {
                Assert.True(File.ReadAllText(file) == text, $"{Path.GetRelativePath(Folder, file)} changed from what dotnet new made:\n{File.ReadAllText(file)}");
            }
            string[] props = [.. Directory.EnumerateFiles(Folder, "Directory.Build.*", SearchOption.AllDirectories)];
            Assert.True(props.Length == 0, $"Passenger wrote {string.Join(", ", props)} into the solution");
        }

        public ValueTask DisposeAsync()
        {
            TestFolders.Delete(Folder);
            return ValueTask.CompletedTask;
        }
    }
}
