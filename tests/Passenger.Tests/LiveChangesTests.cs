using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Passenger.App;
using Passenger.App.Containers;
using Passenger.App.Settings;
using Passenger.App.Tables;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>A window changed as it stands, to light as the system turns at sunset or to a theme or a language chosen in
/// Settings, draws what a window started in it draws, whatever it shows: each of a few windows is opened in a window
/// started so, and in one started in the dark, Passenger's theme and English that is changed with it open, and the two
/// pictures compared. A colour, a size or a word read once and kept, or drawn and not drawn again, differs.</summary>
public sealed class LiveChangesTests : IDisposable
{
    private readonly string folder = TestFolders.Create("live-changes-");
    private readonly string game = TestFolders.Create("live-changes-game-");
    private readonly string tools = TestFolders.Create("live-changes-tools-");
    private readonly string godot;

    public LiveChangesTests()
    {
        File.WriteAllText(Path.Combine(folder, "plan.md"), "# Plan\n\n## Two weeks\n\nWater the two benches, `slowly`.\n\n| Bench | Days |\n|---|---|\n| North | 2 |\n");
        File.WriteAllText(Path.Combine(folder, "Bench.cs"), "namespace Greenhouse;\n\n/// <summary>A bench.</summary>\npublic sealed class Bench\n{\n    public int Days { get; init; } = 2;\n\n    public bool Due(int since) => since >= Days;\n}\n");
        File.WriteAllText(Path.Combine(folder, "Greenhouse.csproj"), TestProjects.Console());
        File.WriteAllText(Path.Combine(folder, ".editorconfig"), "root = true\n\n[*.md]\nindent_style = space\n");
        godot = StandInGodot(Path.Combine(tools, "godot"));
        TestFolders.Write(game, "project.godot", "config_version=5\n\n[application]\n\nconfig/name=\"Spinner\"\n");
        TestFolders.Write(game, "spin.gd", "extends Node\n\nfunc _ready() -> void:\n\tpass\n");
        TestGit.Init(folder);
        // A moment told by its date, whenever the pictures are taken.
        TestGit.Run(folder, "commit", "-q", "--amend", "--no-edit", "--date", "2026-10-05T09:12:00+00:00");
    }

    public void Dispose()
    {
        TestFolders.Delete(folder);
        TestFolders.Delete(game);
        TestFolders.Delete(tools);
    }

    /// <summary>What a person changes a window to: each put in force and its place given back by the first.</summary>
    private static readonly (string What, Action Put)[] Changes =
    [
        ("dark, Passenger's theme and English", () => Wear(ThemeVariant.Dark, null, UiLanguage.English)),
        ("light", () => Wear(ThemeVariant.Light, null, UiLanguage.English)),
        ("Cubicle", () => Wear(ThemeVariant.Dark, "Cubicle", UiLanguage.English)),
        ("German", () => Wear(ThemeVariant.Dark, null, UiLanguage.Of("de", LanguageSetting.Carried)!)),
    ];

    private static void Wear(ThemeVariant variant, string? look, UiLanguage language)
    {
        Themes.UseVariant(Application.Current!, variant);
        Themes.Apply(Application.Current!, look is null ? null : SourcedTheme.BuiltIn(look), null);
        UiLanguage.Put(language);
    }

    [AvaloniaFact]
    public void A_window_changed_to_a_theme_or_a_language_draws_what_one_started_in_it_draws()
    {
        string pictures = TestFolders.Create("live-changes-pictures-");
        List<string> differing = [];
        // A caret between blinks would be a difference.
        using IDisposable steady = SystemMotion.StandIn(new MotionAsked(false, CaretBlink.Steady));
        // The menus in the window on every system, where Cubicle has the toolbar in a row of its own that moves what is under it.
        bool systemMenus = MainWindow.SystemMenuBar;
        MainWindow.SystemMenuBar = false;
        try
        {
            for (int at = 1; at < Changes.Length; at++)
            {
                int to = at;
                Changes[to].Put();
                Walk((name, shown, _) => Take(shown, Started(name, to)));
            }
            Changes[0].Put();
            Walk((name, shown, apart) =>
            {
                for (int to = 1; to < Changes.Length; to++)
                {
                    Changes[to].Put();
                    Ui.Settle();
                    Compare(name, shown, to, "as it showed");
                    Changes[0].Put();
                    Ui.Settle();
                    if (apart is not { } thing)
                    {
                        continue;
                    }
                    // Out of the window as the change comes, then shown again.
                    thing.Hide();
                    Ui.Settle();
                    Changes[to].Put();
                    Ui.Settle();
                    thing.Show();
                    Ui.Settle();
                    Compare(name, shown, to, "while it was hidden");
                    Changes[0].Put();
                    Ui.Settle();
                }
            });
        }
        finally
        {
            Themes.Apply(Application.Current!, null, null);
            MainWindow.SystemMenuBar = systemMenus;
        }
        Assert.True(differing.Count == 0, "A window changed as it stands draws otherwise than one started so, so a person whose theme or language changes sees "
            + $"colours, places or words of the one before (a token through Tokens.Follow or its resource, words through ShownWords; pictures in {pictures}):\n{string.Join("\n", differing)}");
        TestFolders.Delete(pictures);

        string Started(string name, int to) => Path.Combine(pictures, $"{name} started in {Changes[to].What}.png");

        void Compare(string name, Window shown, int to, string how)
        {
            string changed = Path.Combine(pictures, $"{name} changed to {Changes[to].What} {how}.png");
            Take(shown, changed);
            if (Differing(changed, Started(name, to)) is { Count: > EdgePixels } apart)
            {
                differing.Add($"{name}, changed to {Changes[to].What} {how}: {apart.Count} pixels in {apart.Within}");
            }
        }
    }

    /// <summary>An open completion list stands at its line however the editor moves in the window: as a bar over it goes, found
    /// to have nothing to show once the file is read, or here as its tabs come to stand at its side; with room for it in the
    /// editor, and in one a tool window leaves so low that it stands over that window too.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_open_completion_list_stays_at_its_line_as_the_editor_moves(bool low)
    {
        // So wide that the list has its room right of its line wherever the editor stands, never moved in from the window's edge.
        MainWindow window = Ui.OpenFolder(folder, width: 1700, height: low ? MainWindow.SmallestHeight : 720, languageServer: false, autosaves: false);
        try
        {
            window.ApplySettings(window.Settings with { EditorTabs = EditorTabsPlace.Top });
            if (low)
            {
                window.DockHost.Show(ToolWindowIds.Run);
                Ui.Settle();
            }
            OpenList(window);
            CodeEditor editor = window.EditorArea.CodeEditor;
            Point stood = Corner();
            Assert.True(window.Assist.CompletionPlace is { } opened && opened.Bottom > stood.Y + editor.Bounds.Height == low,
                $"The list opened at {window.Assist.CompletionPlace} over an editor at {stood}, {editor.Bounds.Height:0.#} high: {(low ? "it had room there" : "it had none")}, so what was to be checked was not");
            (double X, double Y) apart = FromLine();
            Assert.True(apart.Y is >= 0 and < 10, $"The list opened {apart.Y:0.#} from its line");
            Moved("The editor moved", () => window.ApplySettings(window.Settings with { EditorTabs = EditorTabsPlace.Left }));
            // Both at once, so the list is placed for the look before the window is laid out with the editor elsewhere.
            Moved("The editor moved as the look changed", () =>
            {
                window.ApplySettings(window.Settings with { EditorTabs = EditorTabsPlace.Top });
                Changes[1].Put();
            });

            void Moved(string how, Action change)
            {
                stood = Corner();
                change();
                Ui.Settle();
                Assert.True(Corner() != stood, $"{how}, yet it stood where it had, so nothing was checked");
                (double X, double Y) now = FromLine();
                Assert.True(Math.Abs(now.X - apart.X) < 1 && now.Y is >= 0 and < 10, $"{how}, and its open list stands {now} from its line, where it stood {apart}");
            }

            Point Corner() => editor.TranslatePoint(default, window)!.Value;

            // How far right of the caret the list starts, and how far under the caret's line, or over it, it stands.
            (double X, double Y) FromLine()
            {
                Rect list = window.Assist.CompletionPlace ?? throw new InvalidOperationException("No list is open.");
                Point line = editor.TranslatePoint(editor.PointOf(editor.Selections.Primary.Caret), window)!.Value;
                return (list.X - line.X, Math.Max(list.Top - line.Y - editor.LineHeight, line.Y - list.Bottom));
            }
        }
        finally
        {
            Changes[0].Put();
            window.Close();
            Ui.Settle();
        }
    }

    /// <summary>Opens the .editorconfig's list of keys, items of Passenger's own.</summary>
    private void OpenList(MainWindow window)
    {
        window.OpenFile(Path.Combine(folder, ".editorconfig"));
        window.EditorArea.CodeEditor.GoTo(new Passenger.Text.TextPosition(3, 0));
        window.Perform(AppActions.Complete);
        Ui.Landed(() => window.Assist.CompletionDetails.Any(row => row.Detail.Length > 0), "the .editorconfig's keys");
    }

    /// <summary>Opens a window as the process stands and shows each thing in it in turn, handing each its name, the
    /// window it is pictured in and, for a tool window, how it is hidden and shown again.</summary>
    private void Walk(Action<string, Window, (Action Hide, Action Show)?> at)
    {
        MainWindow window = Ui.OpenFolder(folder, width: 1100, height: 720, languageServer: false, autosaves: false,
            engine: new Passenger.App.Containers.ContainerEngine(cli: Path.Combine(folder, "no-docker")));
        try
        {
            window.OpenFile(Path.Combine(folder, "Bench.cs"));
            window.EditorArea.CodeEditor.GoTo(new Passenger.Text.TextPosition(7, 20));
            Ui.Settle();
            at("a C# file", window, null);
            OpenDocument annotated = window.EditorArea.Active!;
            Task annotating = window.ToggleAnnotationsAsync(annotated);
            Ui.Landed(() => annotating.IsCompleted && annotated.GutterAnnotations.Count > 0, "the file's annotations");
            at("a file's annotations", window, null);
            Task closing = window.ToggleAnnotationsAsync(annotated);
            Ui.Landed(() => closing.IsCompleted, "the annotations closed");
            foreach (string id in (string[])[ToolWindowIds.Structure, ToolWindowIds.Tests, ToolWindowIds.Commit, ToolWindowIds.Git])
            {
                window.DockHost.Show(id);
                Ui.Settle();
                if (id == ToolWindowIds.Git)
                {
                    // Its commit chosen, whose details say its date.
                    Ui.Landed(() => window.GitLog.Rows.Count > 0, "the log");
                    Task choosing = window.GitLog.SelectHashAsync(window.GitLog.Rows[0].Commit.Hash);
                    Ui.Landed(() => choosing.IsCompleted && window.GitLog.Details.Length > 0, "the commit's details");
                }
                at(id, window, (() => window.DockHost.Hide(id), () => window.DockHost.Show(id)));
                window.DockHost.Hide(id);
                Ui.Settle();
            }
            // A list of Passenger's own items, each with its words, and the card beside it.
            OpenList(window);
            at("a completion list", window, null);
            Ui.Press(window, "ESCAPE");
            foreach (string popup in (string[])[AppActions.FindInFiles, AppActions.GoToFile])
            {
                Ui.Press(window, Ui.Shortcut(popup));
                window.KeyTextInput("be");
                Ui.Settle();
                Assert.True(window.Popups.Open is not null, $"{popup} opened no popup");
                at(popup, window, null);
                Ui.Press(window, "ESCAPE");
            }
            SettingsDialog settings = window.ShowSettings();
            Ui.Settle();
            foreach (string page in (string[])[SettingsDialog.LayoutPage, SettingsDialog.EditorPage, SettingsDialog.KeymapPage, SettingsDialog.LiveTemplatesPage])
            {
                settings.Page = page;
                Ui.Settle();
                at($"Settings' {page.Replace('/', ' ')}", settings, (() => settings.Page = SettingsDialog.Appearance, () => settings.Page = page));
            }
            settings.Close();
            Ui.Settle();
            ShowTable(at);
            ShowScript(at);
        }
        finally
        {
            window.Close();
            Ui.Settle();
        }
    }

    /// <summary>A tool window's table of dates, whose words the grid lays out and draws itself.</summary>
    private static void ShowTable(Action<string, Window, (Action Hide, Action Show)?> at)
    {
        TableColumn<DateTimeOffset>[] columns = [new(ContainerWords.StatsContainer, day => Moments.Words(day, MomentParts.Long).Shown)];
        ColumnTitles titles = ColumnTitles.Of("*", [columns[0].Title]);
        CellGrid grid = CellGrid.Under(titles);
        grid.Table = new ListedTable<DateTimeOffset>(columns, [.. Enumerable.Range(5, 4).Select(day => new DateTimeOffset(2026, 10, day, 9, 12, 0, TimeSpan.Zero))]);
        DockPanel table = new() { Children = { titles, grid } };
        Window window = new() { Width = 500, Height = 200, Content = table };
        window.Show();
        Ui.Settle();
        at("a table", window, (() => window.Content = null, () => window.Content = table));
        window.Close();
        Ui.Settle();
    }

    /// <summary>A Godot that says its version and that its API holds nothing, whatever else it is asked.</summary>
    private static string StandInGodot(string path)
    {
        const string Version = "4.90.0.stable.mono.official.standin";
        const string Api = """{ "header": { "version_major": 4, "version_minor": 90 }, "classes": [] }""";
        return OperatingSystem.IsWindows()
            ? StandInProgram.Write(path + ".cmd", $"@echo off\r\nif \"%~2\"==\"--version\" (\r\n  echo {Version}\r\n  exit /b 0\r\n)\r\necho {Api}>extension_api.json\r\n")
            : StandInProgram.Write(path, $"#!/bin/sh\ncase \" $* \" in *\" --version \"*) echo {Version}; exit 0;; esac\nprintf '%s' '{Api}' > extension_api.json\n");
    }

    /// <summary>A script no Godot serves, whose language the status bar says with what reads it beside it.</summary>
    private void ShowScript(Action<string, Window, (Action Hide, Action Show)?> at)
    {
        MainWindow window = Ui.OpenFolder(game, width: 1100, height: 720, languageServer: false, autosaves: false);
        try
        {
            window.ApplySettings(window.Settings with { GodotExecutable = godot });
            window.OpenFile(Path.Combine(game, "spin.gd"));
            Ui.WaitFor(() => window.LanguageShown?.Contains(Passenger.App.Web.WebWords.OwnReading.Shown, StringComparison.Ordinal) == true,
                () => $"the status bar to say what reads the script, where it says {window.LanguageShown}");
            at("a script with the status bar's words of its server", window, null);
        }
        finally
        {
            window.Close();
            Ui.Settle();
        }
    }

    /// <summary>The most pixels a picture differs in from another of the same window, a few of an edge drawn again.</summary>
    private const int EdgePixels = 8;

    /// <summary>Pictures a window as it is drawn, whole, so what stands in it otherwise differs however little of it changed.</summary>
    private static void Take(Window shown, string path)
    {
        using Avalonia.Media.Imaging.WriteableBitmap frame = shown.CaptureRenderedFrame() ?? throw new InvalidOperationException("The window has drawn no frame.");
        frame.Save(path, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }

    /// <summary>How many pixels two pictures plainly differ in, and the least box they lie in: every one where their sizes differ.</summary>
    private static (int Count, SKRectI Within) Differing(string one, string other)
    {
        using SKBitmap first = SKBitmap.Decode(one);
        using SKBitmap second = SKBitmap.Decode(other);
        if (first.Width != second.Width || first.Height != second.Height)
        {
            return (first.Width * first.Height, new SKRectI(0, 0, first.Width, first.Height));
        }
        SKColor[] a = first.Pixels;
        SKColor[] b = second.Pixels;
        int count = 0;
        SKRectI within = SKRectI.Empty;
        for (int i = 0; i < a.Length; i++)
        {
            if (Math.Max(Math.Abs(a[i].Red - b[i].Red), Math.Max(Math.Abs(a[i].Green - b[i].Green), Math.Abs(a[i].Blue - b[i].Blue))) >= 24)
            {
                SKRectI pixel = SKRectI.Create(i % first.Width, i / first.Width, 1, 1);
                within = count++ == 0 ? pixel : SKRectI.Union(within, pixel);
            }
        }
        return (count, within);
    }
}
