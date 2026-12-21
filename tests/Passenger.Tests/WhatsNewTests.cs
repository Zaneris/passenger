using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.Settings;
using Passenger.App.Updates;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>What's New: the release notes a version carries beside it, shown in the person's window the first time that
/// version starts after an update, once, in a tab of their own, rendered and read-only, in front of the folder it opens
/// (whose own tabs come back behind them); never for a fresh state; and again from Help whenever asked; a patch release's
/// with its minor version's earlier notes beneath; each version's in the language the person reads Passenger in where it
/// is carried in it, else in English. Each window keeps its state in the test's own folder, as the person's keeps theirs,
/// and is a version whose notes the build carries (docs/release-notes/0.3.0.md, 0.5.1.md in every language), so each
/// reads that real file, but where a test gives a folder of notes of its own.</summary>
[AboutMacOS]
public sealed class WhatsNewTests : IDisposable
{
    private const string Version = "0.3.0";

    private readonly string state = TestFolders.Create("whatsnew-state-");
    private readonly string folder = TestFolders.Create("whatsnew-folder-");
    private readonly string notes = TestFolders.Create("whatsnew-notes-");

    public WhatsNewTests() => File.WriteAllText(Path.Combine(folder, "Program.cs"), "Console.WriteLine(\"Hello\");\n");

    public void Dispose()
    {
        TestFolders.Delete(state);
        TestFolders.Delete(folder);
        TestFolders.Delete(notes);
    }

    /// <summary>What's New shows once after an update, an older state counting as one, never on a fresh state but
    /// whenever Help asks, a patch release's notes over its minor version's, as one flow, each step the check one test
    /// made in an instance of its own.</summary>
    [AvaloniaFact]
    public void Whats_New_shows_a_releases_notes_once_after_an_update_and_whenever_asked()
    {
        Flow.StepApart<WhatsNewTests>("after an update the notes show once in front of the folder the window opens and not on the next start", t => t.After_an_update_the_notes_show_once_in_front_of_the_folder_the_window_opens_and_not_on_the_next_start());
        Flow.StepApart<WhatsNewTests>("an older Passengers state that kept no record of the notes counts as an update", t => t.An_older_Passengers_state_that_kept_no_record_of_the_notes_counts_as_an_update());
        Flow.StepApart<WhatsNewTests>("a fresh state shows no notes and Help shows them whenever asked", t => t.A_fresh_state_shows_no_notes_and_Help_shows_them_whenever_asked());
        Flow.StepApart<WhatsNewTests>("a patch releases notes show its minor versions earlier notes beneath newest first and a minor releases its own alone", t => t.A_patch_releases_notes_show_its_minor_versions_earlier_notes_beneath_newest_first_and_a_minor_releases_its_own_alone());
        Flow.StepApart<WhatsNewTests>("after an update the notes and their minor versions earlier notes read in the language chosen", t => t.After_an_update_the_notes_and_their_minor_versions_earlier_notes_read_in_the_language_chosen());
        Flow.StepApart<WhatsNewTests>("from Help notes not carried in the language read in English and follow a language put in force", t => t.From_Help_notes_not_carried_in_the_language_read_in_English_and_follow_a_language_put_in_force());
        Flow.StepApart<WhatsNewTests>("the wheels zoom sizes the notes and a Markdown previews words alike and the next start keeps the size", t => t.The_wheels_zoom_sizes_the_notes_and_a_Markdown_previews_words_alike_and_the_next_start_keeps_the_size());
    }

    private void After_an_update_the_notes_show_once_in_front_of_the_folder_the_window_opens_and_not_on_the_next_start()
    {
        // The person used an older Passenger here: its folder's file open as they left it, and What's New's record older.
        MainWindow window = Started();
        window.OpenFolder(folder);
        Ui.Settle();
        window.OpenFile(Path.Combine(folder, "Program.cs"));
        Ui.Settle();
        window.Close();
        Ui.Settle();
        File.WriteAllText(Path.Combine(state, "updates.json"), """{ "version": 1, "notesShown": "0.1.0" }""");

        window = Started();
        window.ShowWhatsNewOnce();
        Ui.Settle();
        ShownNotes(window);
        window.OpenFolder(folder);
        Ui.Settle();
        OpenDocument notes = ShownNotes(window);
        Assert.True(window.EditorArea.Documents.Any(d => d.Name == "Program.cs"),
            $"The folder's own tab, Program.cs, did not come back beside the notes: [{Open(window)}]");
        ReleaseNotesView view = Rendered(window);
        string carried = Carried();
        Assert.False(carried.Contains("<!-- Stand-in", StringComparison.Ordinal), "The carried notes are still the stand-in, which a published release refuses");
        string[] missing = [.. Headings(carried).Where(heading => !view.Text.Contains(heading, StringComparison.Ordinal))];
        Assert.True(missing.Length == 0, $"The page does not say what the carried file does, missing its headings [{string.Join(", ", missing)}]; it says:\n{view.Text}");
        Assert.True(!view.Text.Contains("##", StringComparison.Ordinal) && !view.Text.Contains("**", StringComparison.Ordinal) && !view.Text.Contains("](", StringComparison.Ordinal),
            $"The page shows the Markdown's marks rather than drawing them:\n{view.Text}");
        Assert.Equal($"What's New in Passenger {Version}", view.Title);
        Assert.True(notes.IsReadOnly && !notes.HoldsText, "The notes' tab can be edited, or reads as text to edit, though it is the installed app's file");

        // A link opens in the browser wherever its block draws it: the first drawn below its block's first line.
        (MarkdownText linked, string words, Uri address) = view.Blocks
            .SelectMany(block => block.Links.Select(link => (Block: block, link.Words, link.Target)))
            .First(link => link.Block.PointOf(link.Target).Y > link.Block.TextLayout.TextLines[0].Height);
        Assert.True(carried.Contains($"[{words}]({address.OriginalString})", StringComparison.Ordinal),
            $"The page's link '{words}' to {address} is not one the carried file writes");
        Ui.Click(linked, linked.PointOf(address));
        Assert.True(window.Browsed.LastOrDefault() == address, $"A click on the notes' link opened [{string.Join(", ", window.Browsed)}], not {address}");

        Assert.True(window.EditorArea.CloseTab(window.EditorArea.Groups.First(g => g.Has(notes)), notes), "The notes' tab did not close");
        window.Close();
        Ui.Settle();
        Assert.True(Recorded() == Version, $"updates.json records '{Recorded()}' as the notes shown, not {Version}");

        window = Started();
        window.ShowWhatsNewOnce();
        window.OpenFolder(folder);
        Ui.Settle();
        Assert.True(!window.EditorArea.Documents.Any(d => d.IsReleaseNotes), $"The notes shown once showed again at the next start: [{Open(window)}]");
        Assert.True(window.EditorArea.Active?.Name == "Program.cs", $"The folder's tab did not come back as it was left: [{Open(window)}]");
        window.Close();
    }

    private void An_older_Passengers_state_that_kept_no_record_of_the_notes_counts_as_an_update()
    {
        // 0.1.0 kept no notes shown; what it did keep (the release it announced) says it ran here.
        File.WriteAllText(Path.Combine(state, "updates.json"), """{ "announced": "0.2.0" }""");
        MainWindow window = Started();
        window.ShowWhatsNewOnce();
        window.OpenFolder(folder);
        Ui.Settle();
        ShownNotes(window);
        window.Close();
        Ui.Settle();
        Assert.True(Recorded() == Version, $"updates.json records '{Recorded()}' as the notes shown, not {Version}");
    }

    private void A_fresh_state_shows_no_notes_and_Help_shows_them_whenever_asked()
    {
        MainWindow window = Started();
        window.ShowWhatsNewOnce();
        window.OpenFolder(folder);
        Ui.Settle();
        Assert.True(window.EditorArea.Documents.Count == 0, $"A first start showed notes of what changed, though nothing came before it here: [{Open(window)}]");

        NativeMenu help = Ui.Submenu(window.MenuBar, "Help");
        NativeMenuItem item = help.Items.OfType<NativeMenuItem>().FirstOrDefault(i => i.Header == "What's New")
            ?? throw new Xunit.Sdk.XunitException($"Help has no What's New: [{string.Join(", ", help.Items.OfType<NativeMenuItem>().Select(i => i.Header))}]");
        Assert.True(item.IsEnabled, "Help, What's New is greyed, though the build carries the notes");
        item.Command!.Execute(null);
        Ui.Settle();
        ShownNotes(window);
        Assert.Contains(Headings(Carried()).First(), Rendered(window).Text);
        window.Close();
        Ui.Settle();
        // The fresh state began on this version, so only a newer one's notes show by themselves.
        Assert.True(Recorded() == Version, $"updates.json records '{Recorded()}' for the fresh state, not the version it began on, {Version}");
    }

    /// <summary>A patch release's page lays its own notes, then its minor version's earlier ones, newest first, each under
    /// its own heading, as one page a screen reader reads whole; a minor release's lays its own alone. Neither takes another
    /// minor version's notes, nor a newer version's the folder carries.</summary>
    private void A_patch_releases_notes_show_its_minor_versions_earlier_notes_beneath_newest_first_and_a_minor_releases_its_own_alone()
    {
        Write("0.3.4", "Passenger 0.3.4 mends the older line.");
        Write("0.4.0", "Passenger 0.4.0 brings mobile apps.");
        Write("0.4.1", "Passenger 0.4.1 fixes what 0.4.0 left.");
        Write("0.4.2", "Passenger 0.4.2 is a later patch.");
        Write("0.5.0", "Passenger 0.5.0 is the next minor version.");

        MainWindow window = Started("0.4.1", notes);
        Assert.Null(window.ShowWhatsNew());
        Ui.Settle();
        Assert.Equal("What's New in 0.4.1", window.EditorArea.Active?.Title);
        ReleaseNotesView view = Rendered(window);
        Assert.Equal("What's New in Passenger 0.4.1", view.Title);
        Assert.True(view.Versions.SequenceEqual(["0.4.1", "0.4.0"]), $"0.4.1's page lays the notes of [{string.Join(", ", view.Versions)}], not 0.4.1's then 0.4.0's");
        string[] laid = [.. view.Blocks.Select(b => b.Shown)];
        int own = Array.IndexOf(laid, "Passenger 0.4.1 fixes what 0.4.0 left.");
        int heading = Array.IndexOf(laid, "What's New in Passenger 0.4.0");
        int earlier = Array.IndexOf(laid, "Passenger 0.4.0 brings mobile apps.");
        Assert.True(own >= 0 && own < heading && heading < earlier,
            $"0.4.1's notes are not above 0.4.0's heading and its notes beneath it, in that order; the page says:\n{view.Text}");
        Assert.True(laid.Count(b => b == "Fixed") == 2 && laid.Count(b => b == "Highlights") == 2,
            $"Each version's sections are not drawn under its own heading; the page says:\n{view.Text}");
        Assert.True(!view.Text.Contains("0.3.4", StringComparison.Ordinal) && !view.Text.Contains("0.4.2", StringComparison.Ordinal) && !view.Text.Contains("0.5.0", StringComparison.Ordinal),
            $"0.4.1's page shows notes of another minor version or a newer one; it says:\n{view.Text}");
        window.Close();
        Ui.Settle();

        window = Started("0.4.0", notes);
        Assert.Null(window.ShowWhatsNew());
        Ui.Settle();
        view = Rendered(window);
        Assert.Equal("What's New in Passenger 0.4.0", view.Title);
        Assert.True(view.Versions.SequenceEqual(["0.4.0"]), $"0.4.0's page lays the notes of [{string.Join(", ", view.Versions)}], not its own alone");
        Assert.True(view.Text.Contains("Passenger 0.4.0 brings mobile apps.", StringComparison.Ordinal) && !view.Text.Contains("What's New in", StringComparison.Ordinal)
            && !view.Text.Contains("0.4.1", StringComparison.Ordinal) && !view.Text.Contains("0.3.4", StringComparison.Ordinal),
            $"0.4.0's page does not show its own notes alone; it says:\n{view.Text}");
        window.Close();
    }

    /// <summary>A person who chose German in Settings updates to 0.5.1: its notes show in German, 0.5.0's beneath them in
    /// German too, as the build carries both versions' notes in every language Passenger carries.</summary>
    private void After_an_update_the_notes_and_their_minor_versions_earlier_notes_read_in_the_language_chosen()
    {
        const string patch = "0.5.1", minor = "0.5.0";
        string[] lacking = [.. LanguageSetting.Carried.SelectMany(c => ((string[])[patch, minor]).Select(v => $"{c.Name}/{v}.md"))
            .Where(file => !File.Exists(Path.Combine(ReleaseNotes.CarriedFolder, file)))];
        Assert.True(lacking.Length == 0, $"The build carries no [{string.Join(", ", lacking)}] beside it, so What's New reads English in a window in that language");
        File.WriteAllText(Path.Combine(state, "settings.json"), """{ "version": 1, "displayLanguage": "de" }""");
        File.WriteAllText(Path.Combine(state, "updates.json"), $$"""{ "version": 1, "notesShown": "{{minor}}" }""");
        try
        {
            MainWindow window = Started(patch);
            Assert.True(UiLanguage.InForce.Reached?.Name == "de", $"The settings chose German, but {UiLanguage.InForce.Tag} is in force");
            window.ShowWhatsNewOnce();
            window.OpenFolder(folder);
            Ui.Settle();
            ShownNotes(window, patch);
            ReleaseNotesView view = Rendered(window);
            Assert.True(view.Versions.SequenceEqual([patch, minor]), $"0.5.1's page lays the notes of [{string.Join(", ", view.Versions)}], not 0.5.1's then 0.5.0's");
            foreach (string version in (string[])[patch, minor])
            {
                string german = Carried(version, "de");
                string[] missing = [.. Headings(german).Where(heading => !view.Text.Contains(heading, StringComparison.Ordinal))];
                Assert.True(missing.Length == 0 && view.Text.Contains(Lead(german), StringComparison.Ordinal) && !view.Text.Contains(Lead(Carried(version)), StringComparison.Ordinal),
                    $"A German window's What's New does not read {version}'s German notes (its lead and headings [{string.Join(", ", missing)}]), or reads its English; it says:\n{view.Text}");
            }
            Assert.True(view.Title == ReleaseNotes.HeadingOf(patch).Shown && view.Title != $"What's New in Passenger {patch}", $"The German page's heading reads \"{view.Title}\"");
            window.Close();
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
        }
    }

    /// <summary>A person reading Passenger in French, whose notes of 0.4.1 the folder carries in German alone, opens What's New
    /// from Help: the English shows, the notes first, with nothing said of their language. Put German in force, the page
    /// reads 0.4.1's in German, 0.4.0's beneath still in English, carried in no German.</summary>
    private void From_Help_notes_not_carried_in_the_language_read_in_English_and_follow_a_language_put_in_force()
    {
        Write("0.4.0", "Passenger 0.4.0 brings mobile apps.");
        Write("0.4.1", "Passenger 0.4.1 fixes what 0.4.0 left.");
        Write("0.4.1", "Passenger 0.4.1 behebt, was 0.4.0 offen ließ.", "de");
        File.WriteAllText(Path.Combine(state, "settings.json"), """{ "version": 1, "displayLanguage": "fr" }""");
        try
        {
            MainWindow window = Started("0.4.1", notes);
            Assert.True(UiLanguage.InForce.Reached?.Name == "fr", $"The settings chose French, but {UiLanguage.InForce.Tag} is in force");
            NativeMenu help = Ui.Submenu(window.MenuBar, MenuTitles.Help.Shown);
            NativeMenuItem item = help.Items.OfType<NativeMenuItem>().FirstOrDefault(i => i.Header == ActionTitles.WhatsNew.Shown)
                ?? throw new Xunit.Sdk.XunitException($"Help has no {ActionTitles.WhatsNew.Shown}: [{string.Join(", ", help.Items.OfType<NativeMenuItem>().Select(i => i.Header))}]");
            item.Command!.Execute(null);
            Ui.Settle();
            ReleaseNotesView view = Rendered(window);
            Assert.True(view.Blocks.First().Shown == "Passenger 0.4.1 fixes what 0.4.0 left." && view.Text.Contains("Passenger 0.4.0 brings mobile apps.", StringComparison.Ordinal)
                && !view.Text.Contains("behebt", StringComparison.Ordinal),
                $"A French window's What's New does not begin with 0.4.1's English notes, carried in no French, nor read 0.4.0's English beneath; it says:\n{view.Text}");
            Assert.True(view.Title == ReleaseNotes.HeadingOf("0.4.1").Shown && view.Title != "What's New in Passenger 0.4.1", $"The French page's heading reads \"{view.Title}\"");

            window.ApplySettings(window.Settings with { DisplayLanguage = "de" });
            Ui.Settle();
            view = Rendered(window);
            Assert.True(view.Blocks.First().Shown == "Passenger 0.4.1 behebt, was 0.4.0 offen ließ." && view.Text.Contains("Passenger 0.4.0 brings mobile apps.", StringComparison.Ordinal)
                && view.Text.Contains(ReleaseNotes.HeadingOf("0.4.0").Shown, StringComparison.Ordinal),
                $"Once German was put in force What's New does not read 0.4.1's German notes over 0.4.0's English, under its German heading; it says:\n{view.Text}");
            window.Close();
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
        }
    }

    /// <summary>A turn of the wheel with Ctrl (Cmd on macOS) over the notes scrolls them while Settings' wheel zoom is off;
    /// on, it sizes their words, their headings in proportion, and nothing else of the window, a Markdown file's preview
    /// drawing its words at that size too, which the next start keeps (#3379).</summary>
    private void The_wheels_zoom_sizes_the_notes_and_a_Markdown_previews_words_alike_and_the_next_start_keeps_the_size()
    {
        File.WriteAllText(Path.Combine(folder, "Read.md"), "# Read\n\nWords to read.\n\n## Part\n\nMore words.\n");
        MainWindow window = Started();
        window.OpenFolder(folder);
        Ui.Settle();
        Assert.Null(window.ShowWhatsNew());
        Ui.Settle();
        ReleaseNotesView view = Rendered(window);
        MarkdownText words = view.Blocks.First(b => b.Classes.Contains(StyleClasses.MdText));
        MarkdownText heading = view.Blocks.First(b => b.Classes.Contains(StyleClasses.MdHeading2));
        TextBlock title = view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Classes.Contains(StyleClasses.NotesTitle));
        (double Words, double Heading, double Title, double Code) before = (words.FontSize, heading.FontSize, title.FontSize, window.Settings.CodeSize());
        Assert.True(before.Words == AppSettings.OwnMarkdownSize, $"The notes' words are drawn at {before.Words} pt, where no size was set, not at {AppSettings.OwnMarkdownSize}");
        Point over = view.TranslatePoint(new Point(view.Bounds.Width / 2, view.Bounds.Height / 2), window)!.Value;
        RawInputModifiers zoom = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

        window.MouseWheel(over, new Vector(0, -1), zoom);
        Ui.Settle();
        Assert.True(view.Offset.Y > 0 && words.FontSize == before.Words,
            $"A zooming turn of the wheel down over the notes with wheel zoom off left them scrolled {view.Offset.Y} px at {words.FontSize} pt, where it scrolls them");

        window.ApplySettings(window.Settings with { WheelZoom = true });
        Ui.Settle();
        for (int notch = 0; notch < 3; notch++)
        {
            window.MouseWheel(over, new Vector(0, 1), zoom);
        }
        window.MouseWheel(over, new Vector(0, -1), zoom);
        Ui.Settle();
        double size = before.Words + 2;
        string Drawn() => $"words {words.FontSize} pt, a heading {heading.FontSize} pt, the title {title.FontSize} pt, the code's size {window.Settings.CodeSize()} pt, "
            + $"Markdown's kept as {window.Settings.MarkdownFontSize}";
        Assert.True(window.Settings.MarkdownFontSize == size && words.FontSize == size
            && Math.Abs((heading.FontSize / words.FontSize) - (before.Heading / before.Words)) < 1e-9 && title.FontSize == before.Title && window.Settings.CodeSize() == before.Code,
            $"Three zooming turns up and one down over the notes drew {Drawn()}, where the words grow to {size} pt, the heading in proportion, and nothing else");

        window.OpenFile(Path.Combine(folder, "Read.md"));
        Ui.Settle();
        MarkdownPreview? preview = window.EditorArea.ActiveGroup.Markdown;
        Assert.True(preview is { IsEffectivelyVisible: true }, "Read.md shows no preview beside its editor");
        double previewed = preview!.GetLogicalDescendants().OfType<MarkdownText>().First(t => t.Classes.Contains(StyleClasses.MdText)).FontSize;
        Assert.True(previewed == size, $"Read.md's preview draws its words at {previewed} pt, not the notes' {size}");
        window.Close();
        Ui.Settle();

        window = Started();
        Assert.Null(window.ShowWhatsNew());
        Ui.Settle();
        double kept = Rendered(window).Blocks.First(b => b.Classes.Contains(StyleClasses.MdText)).FontSize;
        Assert.True(kept == size, $"The next start drew the notes' words at {kept} pt, not the {size} the wheel left them at");
        window.Close();
    }

    /// <summary>A version's notes in the test's folder of notes (a language's beside them, by its tag), with the two sections
    /// each version's have.</summary>
    private void Write(string version, string lead, string? language = null) =>
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(language is null ? notes : Path.Combine(notes, language)).FullName, version + ".md"),
            $"{lead}\n\n## Highlights\n\n- **{version}'s highlight**, said.\n\n## Fixed\n\n- {version}'s fix.\n");

    /// <summary>A person's window over the test's state, keeping its layout and settings there, the version whose notes the
    /// build carries (or another's it carries, or the given folder holds); no C# server, since nothing here asks one.</summary>
    private MainWindow Started(string version = Version, string? from = null)
    {
        MainWindow window = new()
        {
            Width = 1200, Height = 800, StateFolder = state, StartsLanguageServer = false,
            Notes = new ReleaseNotes(from ?? ReleaseNotes.CarriedFolder, version),
        };
        window.Show();
        window.KeepLayout();
        window.KeepSettings();
        Ui.Settle();
        return window;
    }

    /// <summary>The notes' tab, which must be the one shown, titled as the notes of the version in the language in force.</summary>
    private static OpenDocument ShownNotes(MainWindow window, string version = Version)
    {
        OpenDocument? shown = window.EditorArea.Active;
        Assert.True(shown is { IsReleaseNotes: true }, $"The notes are not the tab shown, which is {shown?.Path ?? "none"}: [{Open(window)}]");
        Assert.True(PathNames.Same(shown!.Path, PathNames.Canonical(new ReleaseNotes(ReleaseNotes.CarriedFolder, version).File)),
            $"The tab shown is {shown.Path}, not the notes the app carries beside it");
        Assert.Equal(UiLanguage.InForce.IsEnglish ? $"What's New in {version}" : ReleaseNotes.TitleOf(version).Shown, shown.Title);
        return shown;
    }

    /// <summary>The notes drawn in the editor's place, in place of their Markdown's text.</summary>
    private static ReleaseNotesView Rendered(MainWindow window)
    {
        ReleaseNotesView? view = window.GetVisualDescendants().OfType<ReleaseNotesView>().SingleOrDefault(v => v.IsEffectivelyVisible);
        Assert.True(view is not null, "The notes' tab shows no rendered page");
        Assert.False(window.EditorArea.CodeEditor.IsEffectivelyVisible, "The editor shows the notes' Markdown beside their rendered page");
        return view!;
    }

    private static string Open(MainWindow window) => string.Join(", ", window.EditorArea.Documents.Select(d => d.Name));

    /// <summary>The notes the build carries beside it of a version, in English or a language by its tag, as written.</summary>
    private static string Carried(string version = Version, string? language = null) =>
        File.ReadAllText(Path.Combine(ReleaseNotes.CarriedFolder, language ?? string.Empty, version + ".md"));

    /// <summary>The notes' first words as a person reads them drawn: their first line up to its first mark of Markdown.</summary>
    private static string Lead(string notes)
    {
        string first = notes.ReplaceLineEndings("\n").Split('\n').First(line => line.Length > 0 && !line.StartsWith("<!--", StringComparison.Ordinal));
        return (first.IndexOfAny(['[', '*', '`', '_']) is var mark and >= 0 ? first[..mark] : first).TrimEnd();
    }

    /// <summary>The words of the notes' section headings, as a person reads them once drawn.</summary>
    private static IEnumerable<string> Headings(string notes) =>
        notes.ReplaceLineEndings("\n").Split('\n').Where(line => line.StartsWith("## ", StringComparison.Ordinal)).Select(line => line[3..].Trim());

    /// <summary>The version updates.json records as the notes shown, once the windows over the state have closed.</summary>
    private string? Recorded() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(state, "updates.json")))?["notesShown"]?.GetValue<string>();
}
