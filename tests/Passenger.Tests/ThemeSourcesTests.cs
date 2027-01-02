using System.Text;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Settings;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Themes from sources, as a person meets them in Settings | Appearance: a folder and an address added and read
/// through their index, their themes listed by name and source, one chosen kept and drawn at once, taken anew only on
/// Refresh, and drawn again from its kept copy with the source gone; a source, a file it lists or a file added that cannot be read said why, changing nothing; and
/// a theme chosen in 0.3, when Passenger carried it, taken from Passenger's themes repository, said while it is fetched.</summary>
public sealed class ThemeSourcesTests : IDisposable
{
    private readonly string folder = TestFolders.Create("themes-folder-");
    private readonly string settings = TestFolders.Create("themes-settings-");
    private readonly string sources = TestFolders.Create("themes-sources-");

    public void Dispose()
    {
        TestFolders.Delete(folder);
        TestFolders.Delete(settings);
        TestFolders.Delete(sources);
    }

    /// <summary>A folder or an address added as a source lists its themes, one chosen is drawn before Apply and kept
    /// through a restart with the address gone, a source that cannot be read changes nothing, and a choice of 0.3 is
    /// the same from the themes' repository, never dropped, as one flow, each step the check one test made in an
    /// instance of its own.</summary>
    [AvaloniaFact]
    public void A_theme_source_lists_its_themes_and_one_chosen_is_kept_however_its_source_answers()
    {
        Flow.StepApart<ThemeSourcesTests>("a folder source added in Settings lists its themes by name and source and one chosen is kept drawn before Apply and taken anew only on Refresh", t => t.A_folder_source_added_in_Settings_lists_its_themes_by_name_and_source_and_one_chosen_is_kept_drawn_before_Apply_and_taken_anew_only_on_Refresh());
        Flow.StepApart<ThemeSourcesTests>("an address source is read through its index and a theme chosen from it draws at the next start with the address gone", t => t.An_address_source_is_read_through_its_index_and_a_theme_chosen_from_it_draws_at_the_next_start_with_the_address_gone());
        Flow.StepApart<ThemeSourcesTests>("a source or a file that cannot be read says why and changes nothing", t => t.A_source_or_a_file_that_cannot_be_read_says_why_and_changes_nothing());
        Flow.StepApart<ThemeSourcesTests>("a theme chosen in 0 3 is the same from the themes repository said while it is fetched and one out of reach is said never dropped", t => t.A_theme_chosen_in_0_3_is_the_same_from_the_themes_repository_said_while_it_is_fetched_and_one_out_of_reach_is_said_never_dropped());
        Flow.StepApart<ThemeSourcesTests>("a chosen theme whose kept file is in another encoding is said as the window opens", t => t.A_chosen_theme_whose_kept_file_is_in_another_encoding_is_said_as_the_window_opens());
        Flow.StepApart<ThemeSourcesTests>("the theme list costs what its rows cost however many themes are kept", t => t.The_theme_list_costs_what_its_rows_cost_however_many_themes_are_kept());
        Flow.StepApart<ThemeSourcesTests>("a file a source holds in a later format is taken from the newest copy its git history holds that this passenger reads",
            t => t.A_file_a_source_holds_in_a_later_format_is_taken_from_the_newest_copy_its_git_history_holds_that_this_passenger_reads());
    }

    /// <summary>The most a row of the theme list may cost as the list is made again: a theme read anew costs tens of KB.</summary>
    private const long RowBytes = 2_048;

    /// <summary>Settings' theme list made again with forty themes kept costs about what it costs with two, their rows apart:
    /// what is kept is read off the window's thread as Settings opens, and again only where a file's stamp moved, so making
    /// the list again reads no kept theme, where each time it read and parsed every one.</summary>
    private void The_theme_list_costs_what_its_rows_cost_however_many_themes_are_kept()
    {
        MainWindow window = Open();
        List<string> made = [];
        try
        {
            long few = Filled(window, made, 2);
            long many = Filled(window, made, 40);
            Assert.True(many - few < 38 * RowBytes, $"The theme list made again with 40 themes kept allocated {many:N0} bytes on the window's thread, against "
                + $"{few:N0} with 2: more than {RowBytes:N0} bytes for each of the 38 more rows, so it reads kept themes again each time it is made");
        }
        finally
        {
            foreach (string name in made)
            {
                Directory.Delete(Path.GetDirectoryName(KeptThemes.PathOf(ThemeSource.Added, false, name))!, recursive: true);
            }
            window.Close();
        }

        // Themes kept as added from a file until there are count of them, Settings opened on them, and the least its theme list
        // made again allocated on the window's thread of three times.
        static long Filled(MainWindow window, List<string> made, int count)
        {
            byte[] moss = File.ReadAllBytes(Path.Combine(CarriedThemes.Folder, "Moss.json"));
            while (made.Count < count)
            {
                string name = $"Kept {made.Count:00} {Guid.NewGuid():N}";
                JsonObject theme = (JsonObject)JsonNode.Parse(moss)!;
                theme["name"] = name;
                Assert.Null(KeptThemes.Keep(ThemeSource.Added, false, name, System.Text.Encoding.UTF8.GetBytes(theme.ToJsonString())));
                made.Add(name);
            }
            SettingsDialog dialog = window.ShowSettings();
            Ui.Settle();
            ThemePicker picker = dialog.ThemePicker;
            Assert.True(made.All(name => picker.Listed.Contains($"{name} ({ThemeSource.Added.Shown})")),
                $"Settings lists not every theme kept as added once it read them: it lists {string.Join(", ", picker.Listed)}");
            long least = long.MaxValue;
            for (int i = 0; i < 3; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                picker.Refill();
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
                Ui.Settle();
            }
            dialog.Close();
            Ui.Settle();
            return least;
        }
    }

    private void A_folder_source_added_in_Settings_lists_its_themes_by_name_and_source_and_one_chosen_is_kept_drawn_before_Apply_and_taken_anew_only_on_Refresh()
    {
        string source = Path.Combine(sources, "mine");
        CarriedThemes.CopyTo(source, "Moss", "Phosphor");
        MainWindow window = Open();
        try
        {
            SettingsDialog dialog = window.ShowSettings();
            Ui.Settle();
            dialog.ThemeSourceBox.Text = source;
            Ui.Click(dialog.AddThemeSourceButton);
            Ui.Settle();
            string added = PathNames.Canonical(source);
            Assert.True(dialog.Working.ThemeSources.SequenceEqual([added]), $"The folder is not the source added: {dialog.ThemeSourceWords.Text}");
            Assert.Equal([ThemeSource.RepositoryName, added], dialog.ThemeSources.Rows.Select(r => r.Name));

            ThemePicker picker = dialog.ThemePicker;
            picker.Box.IsDropDownOpen = true;
            Ui.WaitFor(() => picker.Listed.Contains($"Phosphor ({Named(added)})"), () => $"the folder's themes listed by name and source, where it lists {string.Join(", ", picker.Listed)}");
            Assert.Contains($"Moss ({Named(added)})", picker.Listed);
            picker.Box.IsDropDownOpen = false;
            picker.Choose("Phosphor", Named(added));
            Ui.Settle();
            Assert.Equal(Frame("Phosphor", window.ActualThemeVariant), Drawn(window));
            Assert.True(KeptThemes.Holds(new ThemeSource(ThemeSourceKind.Folder, added), false, "Phosphor"), "Phosphor chosen from the folder is not kept");
            dialog.Apply();
            Assert.Equal(new SourcedTheme(added, "Phosphor"), window.Settings.Look);
            dialog.Close();

            // A newer file in the source is taken only when Refresh asks for it.
            string file = Path.Combine(source, "Phosphor.json");
            JsonObject changed = (JsonObject)JsonNode.Parse(File.ReadAllText(file))!;
            changed["dark"]!["Frame"] = "#102030";
            changed["light"]!["Frame"] = "#D0E0F0";
            File.WriteAllText(file, changed.ToJsonString());
            Color newer = window.ActualThemeVariant == ThemeVariant.Dark ? Color.Parse("#102030") : Color.Parse("#D0E0F0");
            dialog = window.ShowSettings();
            Ui.Settle();
            dialog.ThemePicker.Box.IsDropDownOpen = true;
            Ui.Settle();
            dialog.ThemePicker.Box.IsDropDownOpen = false;
            Assert.Equal(Frame("Phosphor", window.ActualThemeVariant), Drawn(window));
            Ui.Click(dialog.RefreshThemesButton);
            Ui.WaitFor(() => dialog.ThemeSourceWords.Text == "1 kept theme taken anew from its source", () => $"Refresh to take the newer Phosphor, where it says {dialog.ThemeSourceWords.Text}");
            Assert.Equal(newer, Drawn(window));

            // A source's × takes it off the table as every Settings list is edited, Passenger's own kept, its × greyed.
            Ui.Click(dialog.ThemeSources.Of(added)!.Remove!);
            Assert.True(dialog.Working.ThemeSources.Count == 0 && dialog.ThemeSources.Rows is [{ Kept: true, Remove.IsEnabled: false } repository] && repository.Name == ThemeSource.RepositoryName,
                $"The source's × left {string.Join(", ", dialog.Working.ThemeSources)} kept and the table listing {string.Join(", ", dialog.ThemeSources.Rows.Select(r => r.Name))}");
            dialog.Close();

            // Its source gone, the theme draws from the copy kept.
            TestFolders.Delete(source);
            Themes.Reload();
            Ui.Settle();
            Assert.Equal(newer, Drawn(window));
            Assert.Null(Themes.Said);
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    private void An_address_source_is_read_through_its_index_and_a_theme_chosen_from_it_draws_at_the_next_start_with_the_address_gone()
    {
        string served = Path.Combine(sources, "served");
        CarriedThemes.CopyTo(served, "Sorbet");
        List<string> asked = [];
        StandInHttp? web = new(exchange =>
        {
            lock (asked)
            {
                asked.Add(exchange.Path);
            }
            string file = Path.Combine(served, exchange.Path.Replace("/themes/", string.Empty, StringComparison.Ordinal));
            return exchange.Path.StartsWith("/themes/", StringComparison.Ordinal) && File.Exists(file)
                ? exchange.ReplyAsync(200, file.EndsWith(".webp", StringComparison.Ordinal) ? "image/webp" : "application/json", File.ReadAllBytes(file))
                : exchange.ReplyAsync(404, "text/plain", "none");
        });
        string address = $"{web.Root}/themes/";
        MainWindow window = Open();
        try
        {
            window.KeepSettings();
            SettingsDialog dialog = window.ShowSettings();
            Ui.Settle();
            dialog.ThemeSourceBox.Text = $"{address}passenger-themes.json";
            Ui.Click(dialog.AddThemeSourceButton);
            Ui.Settle();
            Assert.True(dialog.Working.ThemeSources.SequenceEqual([address]), $"The address is not the source added: {dialog.ThemeSourceWords.Text}");
            Assert.Equal(["/themes/passenger-themes.json", "/themes/Sorbet.json"], Asked());
            ThemePicker picker = dialog.ThemePicker;
            Ui.WaitFor(() => picker.Listed.Contains($"Sorbet ({address})"), () => $"the address's theme listed by name and source, where it lists {string.Join(", ", picker.Listed)}");
            picker.Choose("Sorbet", address);
            Ui.Settle();
            dialog.Ok();
            Ui.Settle();
            Assert.Equal(new SourcedTheme(address, "Sorbet"), window.Settings.Look);
            Assert.Equal(Frame("Sorbet", window.ActualThemeVariant), Drawn(window));
            // Its picture is fetched with it, to be kept beside it.
            Assert.Equal(["/themes/passenger-themes.json", "/themes/Sorbet.json", "/themes/pictures/sorbet.webp"], Asked());
            window.Close();
            web.Dispose();
            web = null;

            // The next start draws it from the copy kept, asking no source: the address answers no one now.
            Themes.Apply(Application.Current!, null, null);
            Themes.Reload();
            window = Open();
            window.KeepSettings();
            Ui.Settle();
            Assert.Equal(new SourcedTheme(address, "Sorbet"), window.Settings.Look);
            Assert.Equal(Frame("Sorbet", window.ActualThemeVariant), Drawn(window));
            Assert.Null(Themes.Said);
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
            web?.Dispose();
        }

        string[] Asked()
        {
            lock (asked)
            {
                return [.. asked];
            }
        }
    }

    private void A_source_or_a_file_that_cannot_be_read_says_why_and_changes_nothing()
    {
        string later = Path.Combine(sources, "later");
        Directory.CreateDirectory(later);
        File.WriteAllText(Path.Combine(later, ThemeFiles.IndexFile), """{"format": 2, "themes": []}""");
        string mixed = Path.Combine(sources, "mixed");
        CarriedThemes.CopyTo(mixed, "Ledger");
        File.WriteAllText(Path.Combine(mixed, "Broken.json"), """{"format": 1, "name": "Broken", "dark": {"Frame": "teal"}}""");
        File.WriteAllText(Path.Combine(mixed, "Huge.json"), $$"""{"format": 1, "name": "Huge", "description": "{{new string('x', 1_300_000)}}"}""");
        File.WriteAllText(Path.Combine(mixed, ThemeFiles.IndexFile), """{"format": 1, "themes": ["Ledger.json", "Broken.json", "Huge.json"]}""");
        using StandInHttp web = new(exchange => exchange.Path switch
        {
            "/themes/passenger-themes.json" => exchange.ReplyAsync(200, "application/json", """{"format": 1, "themes": ["Huge.json"]}"""),
            "/themes/Huge.json" => exchange.ReplyAsync(200, "application/json", File.ReadAllBytes(Path.Combine(mixed, "Huge.json"))),
            _ => exchange.ReplyAsync(404, "text/plain", "none"),
        });
        string notJson = Path.Combine(folder, "Not a theme.json");
        File.WriteAllText(notJson, "frame: teal\n");
        string mine = Path.Combine(folder, "Mine.json");
        File.WriteAllText(mine, """{"format": 1, "name": "Mine of the test", "tokens": {"ControlRadius": 2}, "dark": {"Frame": "#203040"}, "light": {"Frame": "#E0E8F0"}, "fram": 1}""");
        MainWindow window = Open();
        try
        {
            SettingsDialog dialog = window.ShowSettings();
            Ui.Settle();
            dialog.ThemeSourceBox.Text = later;
            Ui.Click(dialog.AddThemeSourceButton);
            Ui.Settle();
            Assert.Empty(dialog.Working.ThemeSources);
            Assert.True(dialog.ThemeSourceWords.Text?.Contains("is format 2, which this Passenger does not read", StringComparison.Ordinal) == true,
                $"A source whose index is a later format is refused without saying so: {dialog.ThemeSourceWords.Text}");
            dialog.ThemeSourceBox.Text = "not a source";
            Ui.Click(dialog.AddThemeSourceButton);
            Assert.Empty(dialog.Working.ThemeSources);
            Assert.Contains("no full path to a folder, no GitHub repository (owner/name) and no https address", dialog.ThemeSourceWords.Text, StringComparison.Ordinal);

            // An index that reads is added; a file it lists that does not is said, and only the others listed.
            dialog.ThemeSourceBox.Text = mixed;
            Ui.Click(dialog.AddThemeSourceButton);
            Ui.Settle();
            string added = PathNames.Canonical(mixed);
            Assert.Equal([added], dialog.Working.ThemeSources);
            ThemePicker picker = dialog.ThemePicker;
            Ui.WaitFor(() => picker.Listed.Contains($"Ledger ({Named(added)})"), () => $"the source's readable theme listed, where it lists {string.Join(", ", picker.Listed)}");
            Assert.DoesNotContain(picker.Listed, l => l.StartsWith("Broken", StringComparison.Ordinal));
            Assert.True(picker.Problems?.Contains("Frame in dark as \"teal\", where it takes a color", StringComparison.Ordinal) == true,
                $"The file the source lists that does not read is not said: {picker.Problems}");
            Assert.True(picker.Problems?.Contains($"{Path.Combine(added, "Huge.json")} is 1.2 MB, more than the 1 MB it may hold", StringComparison.Ordinal) == true,
                $"The file the source lists past the most a theme file holds is not said in the sizes the IDE says: {picker.Problems}");

            // A file an address lists past the most is said so too, before it is read.
            string address = $"{web.Root}/themes/";
            dialog.ThemeSourceBox.Text = address;
            Ui.Click(dialog.AddThemeSourceButton);
            Ui.Settle();
            picker.Box.IsDropDownOpen = true;
            Ui.WaitFor(() => picker.Problems?.Contains($"{address}'s Huge.json", StringComparison.Ordinal) == true, () => $"the address's file past the most said, where it says {picker.Problems}");
            picker.Box.IsDropDownOpen = false;
            Assert.True(picker.Problems?.Contains($"{address}'s Huge.json is 1.2 MB, more than the 1 MB Passenger reads", StringComparison.Ordinal) == true,
                $"The address's file past the most a theme file holds is not said in the sizes the IDE says: {picker.Problems}");

            SourcedTheme? before = dialog.Working.Look;
            Words? why = Ui.Await(picker.AddFileAsync(notJson), "a file that is no JSON added");
            Assert.True(why?.English.Contains("is not JSON as format 1 reads it", StringComparison.Ordinal) == true, $"A file that is no JSON is not refused for it: {why?.English}");
            Assert.StartsWith(why!.Shown, picker.Problems, StringComparison.Ordinal);
            Assert.Equal(before, dialog.Working.Look);
            string latin = Path.Combine(folder, "Latin.json");
            File.WriteAllBytes(latin, Encoding.Latin1.GetBytes("{\"format\": 1, \"name\": \"M\u00FCrbe\"}"));
            why = Ui.Await(picker.AddFileAsync(latin), "a theme in another encoding added");
            Assert.EndsWith(Utf8Json.NotUtf8.English, why?.English, StringComparison.Ordinal);
            Assert.StartsWith(why!.Shown, picker.Problems, StringComparison.Ordinal);
            Assert.Equal(before, dialog.Working.Look);

            Assert.Null(Ui.Await(picker.AddFileAsync(mine), "a theme file added"));
            Assert.Equal(new SourcedTheme(ThemeSource.Added.Name, "Mine of the test"), dialog.Working.Look);
            Assert.Contains($"Mine of the test ({ThemeSource.Added.Shown})", picker.Listed);
            Assert.True(picker.Problems?.Contains("fram is no member of a theme this Passenger knows", StringComparison.Ordinal) == true, $"A member the file gives that no theme has is not named: {picker.Problems}");
            Ui.Settle();
            Assert.Equal(window.ActualThemeVariant == ThemeVariant.Dark ? Color.Parse("#203040") : Color.Parse("#E0E8F0"), Drawn(window));
            dialog.Close();
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    private void A_theme_chosen_in_0_3_is_the_same_from_the_themes_repository_said_while_it_is_fetched_and_one_out_of_reach_is_said_never_dropped()
    {
        foreach ((bool code, string name) in ((bool, string)[])[(false, "Orbit"), (true, ThemeSource.FormerScheme)])
        {
            TestFolders.Delete(Path.GetDirectoryName(KeptThemes.PathOf(ThemeSource.Repository, code, name))!);
        }
        // A start with neither kept, holding nothing this process read of them before.
        Themes.Apply(Application.Current!, null, null);
        Themes.Reload();
        File.WriteAllText(Path.Combine(settings, StateStore.SettingsFile), """{ "version": 3, "look": "Orbit", "colourScheme": "Rider", "editorFontSize": 14 }""");
        MainWindow window = Open();
        try
        {
            window.KeepSettings();
            Assert.Equal(SourcedTheme.Repository("Orbit"), window.Settings.Look);
            Assert.Equal(SourcedTheme.Repository(ThemeSource.FormerScheme), window.Settings.ColourScheme);
            Assert.Equal(14, window.Settings.EditorFontSize);
            string fetching = $"Orbit is being fetched from {ThemeSource.RepositoryName}";
            Assert.True(Themes.Said?.English.StartsWith(fetching, StringComparison.Ordinal) == true, $"The window does not say Orbit is fetched as it comes from its new home: {Themes.Said?.English}");
            Assert.StartsWith(fetching, window.Status);
            Ui.Settle();
            Assert.Equal(Frame("Orbit", window.ActualThemeVariant), Drawn(window));
            Assert.Null(Themes.Said);
            Assert.True(KeptThemes.Holds(ThemeSource.Repository, false, "Orbit") && KeptThemes.Holds(ThemeSource.Repository, true, ThemeSource.FormerScheme),
                "Orbit and the code colour scheme fetched are not kept, so the next start would fetch them again");
            window.Close();

            // A theme whose source answers no one is said, the settings keeping it for when it can be had.
            File.WriteAllText(Path.Combine(settings, StateStore.SettingsFile), """{ "version": 4, "look": { "source": "http://127.0.0.1:9/gone/", "name": "Gone" } }""");
            window = Open();
            window.KeepSettings();
            Ui.Settle();
            Assert.Equal(new SourcedTheme("http://127.0.0.1:9/gone/", "Gone"), window.Settings.Look);
            Assert.True(Themes.SaidProblem && Themes.Said?.English.StartsWith("Gone could not be fetched from http://127.0.0.1:9/gone/", StringComparison.Ordinal) == true,
                $"A theme out of reach is not said as one: {Themes.Said?.English}");
            Assert.StartsWith("Gone could not be fetched", window.Status);
            Assert.Equal(Token(TokenKeys.Frame, window), Drawn(window));
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    /// <summary>A start with a theme chosen whose kept file some editor saved in Latin-1 (#4326) opens in Passenger's own theme and
    /// says why, the choice kept.</summary>
    private void A_chosen_theme_whose_kept_file_is_in_another_encoding_is_said_as_the_window_opens()
    {
        const string Name = "M\u00FCrbe";
        string kept = KeptThemes.PathOf(ThemeSource.Added, false, Name);
        Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
        File.WriteAllBytes(kept, Encoding.Latin1.GetBytes($$"""{"format": 1, "name": "{{Name}}", "dark": {"Frame": "#203040"}, "light": {"Frame": "#E0E8F0"} }"""));
        Themes.Apply(Application.Current!, null, null);
        Themes.Reload();
        MainWindow window = Open();
        try
        {
            SourcedTheme chosen = new(ThemeSource.Added.Name, Name);
            window.ApplySettings(new AppSettings { Look = chosen });
            Ui.Settle();
            Assert.Equal(chosen, window.Settings.Look);
            Assert.True(Themes.SaidProblem && Themes.Said?.English.Contains(Utf8Json.NotUtf8.English, StringComparison.Ordinal) == true, $"Why the theme isn't drawn is not said: {Themes.Said?.English}");
            Assert.Equal(Token(TokenKeys.Frame, window), Drawn(window));
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
            Directory.Delete(Path.GetDirectoryName(kept)!, recursive: true);
        }
    }

    /// <summary>A file of a source's main branch this Passenger refuses (a later format) is taken from the newest copy its git
    /// history holds that it reads, said under the list once chosen and drawn: through the repository's stand-ins, its files
    /// over an address and its history fetched as a blobless clone, holding none of a file it never read; and through a
    /// folder in a checkout, its own history. A theme no copy of reads is said so, a history git cannot read once for all its
    /// files, and no hook, fsmonitor or filter of the repository runs (#3091).</summary>
    private void A_file_a_source_holds_in_a_later_format_is_taken_from_the_newest_copy_its_git_history_holds_that_this_passenger_reads()
    {
        string history = Path.Combine(sources, "history");
        string ran = Path.Combine(sources, "ran.txt");
        Directory.CreateDirectory(history);
        string Bygone(int format, string dark, string light) =>
            $$$"""{"format": {{{format}}}, "name": "Bygone", "dark": {"Frame": "{{{dark}}}"}, "light": {"Frame": "{{{light}}}"}}""";
        File.WriteAllText(Path.Combine(history, ThemeFiles.IndexFile), """{"format": 1, "themes": ["Bygone.json", "Never.json"]}""");
        File.WriteAllText(Path.Combine(history, "Bygone.json"), Bygone(1, "#112233", "#D1D2D3"));
        File.WriteAllText(Path.Combine(history, "Large.bin"), new string('x', 200_000));
        TestGit.Init(history);
        File.WriteAllText(Path.Combine(history, ThemeFiles.IndexFile), """{"format": 2, "themes": ["Bygone.json", "Never.json"]}""");
        File.WriteAllText(Path.Combine(history, "Bygone.json"), Bygone(2, "#445566", "#C4C5C6"));
        File.WriteAllText(Path.Combine(history, "Never.json"), """{"format": 2, "name": "Never"}""");
        TestGit.Run(history, "add", "-A");
        TestGit.Run(history, "commit", "-q", "-m", "Format 2");
        string head = TestGit.Run(history, "rev-parse", "HEAD").Trim();
        string large = TestGit.Run(history, "rev-parse", "HEAD:Large.bin").Trim();
        // What the repository would run, each writing to the record: none may.
        string program = Path.Combine(sources, "runs.sh");
        File.WriteAllText(program, $"#!/bin/sh\n{TestFolders.RecordsSh(ran.Replace('\\', '/'))}\n");
        string hooks = Path.Combine(history, ".git", "hooks");
        foreach (string hook in new[] { "reference-transaction", "post-checkout", "post-index-change" })
        {
            File.Copy(program, Path.Combine(hooks, hook), overwrite: true);
        }
        foreach (string script in Directory.EnumerateFiles(hooks).Append(program))
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }
        string runs = program.Replace('\\', '/');
        TestGit.Run(history, "config", Passenger.Vcs.GitConfigKeys.CoreFsmonitor, runs);
        TestGit.Run(history, "config", "filter.mark.smudge", runs);
        TestGit.Run(history, "config", "filter.mark.clean", runs);
        TestGit.Run(history, "config", "uploadpack.allowFilter", "true");
        TestGit.Run(history, "config", "uploadpack.allowAnySHA1InWant", "true");
        File.WriteAllText(Path.Combine(history, ".gitattributes"), "*.json filter=mark\n");
        using StandInHttp web = new(exchange =>
        {
            string file = Path.Combine(history, exchange.Path.Replace("/themes/", string.Empty, StringComparison.Ordinal));
            return exchange.Path.StartsWith("/themes/", StringComparison.Ordinal) && File.Exists(file)
                ? exchange.ReplyAsync(200, "application/json", File.ReadAllBytes(file))
                : exchange.ReplyAsync(404, "text/plain", "none");
        });
        string? place = Environment.GetEnvironmentVariable(ThemeSource.Variable);
        string kept = Path.GetDirectoryName(KeptThemes.PathOf(ThemeSource.Repository, false, "Bygone"))!;
        Environment.SetEnvironmentVariable(ThemeSource.Variable, $"{web.Root}/themes/");
        Environment.SetEnvironmentVariable(ThemeSource.HistoryVariable, history);
        MainWindow window = Open();
        try
        {
            // Read again through the stand-ins, where an earlier step read it from the tests' copy.
            Ui.Await(ThemeListing.ReadAsync(ThemeSource.Repository), "the themes repository read through its stand-ins");
            SettingsDialog dialog = window.ShowSettings();
            Ui.Settle();
            ThemePicker picker = dialog.ThemePicker;
            picker.Box.IsDropDownOpen = true;
            string repository = $"Bygone ({ThemeSource.RepositoryName})";
            Ui.WaitFor(() => picker.Listed.Contains(repository), () => $"Bygone listed from the repository's history, where it lists {string.Join(", ", picker.Listed)} and says {picker.Problems}");
            picker.Box.IsDropDownOpen = false;
            Assert.True(picker.Problems?.Contains($"{ThemeSource.RepositoryName}'s Never.json is format 2, which this Passenger does not read: it reads format 1, and no earlier copy of it in its source's history is one this Passenger reads", StringComparison.Ordinal) == true,
                $"A theme no copy of which reads is not said so: {picker.Problems}");
            Assert.Null(picker.Older);
            picker.Choose("Bygone", ThemeSource.RepositoryName);
            Ui.Settle();
            Assert.Equal(window.ActualThemeVariant == ThemeVariant.Dark ? Color.Parse("#112233") : Color.Parse("#D1D2D3"), Drawn(window));
            Assert.True(picker.Older?.StartsWith("Bygone's newest copy needs a newer Passenger, so its copy of ", StringComparison.Ordinal) == true,
                $"The theme taken from its history is not said to be an earlier copy: {picker.Older}");
            // The words under the picker leave its label level with the drop-down's line.
            OptionRow row = picker.GetVisualAncestors().OfType<OptionRow>().First();
            double label = row.Label.TranslatePoint(new Point(0, row.Label.Padding.Top + (row.Label.TextLayout.TextLines[0].Height / 2)), row)!.Value.Y;
            double field = picker.Box.TranslatePoint(new Point(0, picker.Box.Bounds.Height / 2), row)!.Value.Y;
            Assert.True(row.IsStacked || Math.Abs(label - field) < 1, $"The Theme label's first line stands at {label:0.#}, off the drop-down's {field:0.#}, as the note under the drop-down moved it");
            string clone = Assert.Single(Directory.GetDirectories(StateStore.Cache("theme-history", ThemeSource.Repository.KeptFolder)));
            Assert.Contains(head, TestGit.Run(clone, "for-each-ref", "--format=%(objectname)", "refs/passenger/walked/"), StringComparison.Ordinal);
            Assert.True(TestGit.Run(clone, "rev-list", "--objects", "--missing=print", "--all").Contains($"?{large}", StringComparison.Ordinal),
                "The history's clone fetched a file no theme read, where it holds commits and trees and only the copies read");

            // A history git cannot read is said once for the files it holds earlier copies of, in one line, the index's alike.
            string gone = Path.Combine(sources, "gone");
            Environment.SetEnvironmentVariable(ThemeSource.HistoryVariable, gone);
            string index = File.ReadAllText(Path.Combine(history, ThemeFiles.IndexFile));
            foreach ((string listed, string said) in ((string, string)[])[(index.Replace("\"format\": 2", "\"format\": 1", StringComparison.Ordinal),
                    $"2 files in {ThemeSource.RepositoryName} need a newer Passenger, and its history could not be read for earlier copies ("),
                (index, $"{ThemeSource.RepositoryName} could not be read: its index needs a newer Passenger, and its history could not be read for an earlier copy (")])
            {
                File.WriteAllText(Path.Combine(history, ThemeFiles.IndexFile), listed);
                Ui.Await(ThemeListing.ReadAsync(ThemeSource.Repository), "the themes repository read with no history in reach");
                Ui.Settle();
                Assert.True(picker.Problems?.Split('\n') is [{ } only] && only.StartsWith(said, StringComparison.Ordinal) && only.EndsWith(')') && only.Length > said.Length + 1,
                    $"A history git cannot read is said as '{picker.Problems}', where one line says '{said}' and git's own words");
            }
            dialog.Close();

            // A folder in a checkout reads its own history.
            Environment.SetEnvironmentVariable(ThemeSource.Variable, place);
            Environment.SetEnvironmentVariable(ThemeSource.HistoryVariable, null);
            dialog = window.ShowSettings();
            Ui.Settle();
            dialog.ThemeSourceBox.Text = history;
            Ui.Click(dialog.AddThemeSourceButton);
            Ui.Settle();
            string added = PathNames.Canonical(history);
            Assert.True(dialog.Working.ThemeSources.SequenceEqual([added]), $"The checkout, its index an earlier copy, is not the source added: {dialog.ThemeSourceWords.Text}");
            picker = dialog.ThemePicker;
            picker.Box.IsDropDownOpen = true;
            Ui.WaitFor(() => picker.Listed.Contains($"Bygone ({Named(added)})"), () => $"Bygone listed from the checkout's history, where it lists {string.Join(", ", picker.Listed)} and says {picker.Problems}");
            picker.Box.IsDropDownOpen = false;
            Assert.False(File.Exists(ran), $"The repository ran a hook, its fsmonitor or a filter: {(File.Exists(ran) ? File.ReadAllText(ran) : string.Empty)}");
            dialog.Close();
        }
        finally
        {
            Environment.SetEnvironmentVariable(ThemeSource.Variable, place);
            Environment.SetEnvironmentVariable(ThemeSource.HistoryVariable, null);
            window.ApplySettings(new AppSettings());
            window.Close();
            // The repository as every other test reads it, and no copy of this one's kept.
            Ui.Await(ThemeListing.ReadAsync(ThemeSource.Repository), "the themes repository read again");
            TestFolders.Delete(kept);
        }
    }

    private MainWindow Open()
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings };
        window.Show();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }

    /// <summary>A folder source as the picker names it.</summary>
    private static string Named(string folder) => new ThemeSource(ThemeSourceKind.Folder, folder).Shown.Shown;

    /// <summary>The frame's colour a theme of the repository's copy gives in a variant.</summary>
    private static Color Frame(string theme, ThemeVariant variant)
    {
        ThemeFile file = CarriedThemes.Theme(theme)!;
        TokenValue value = (variant == ThemeVariant.Dark ? file.Dark : file.Light).TryGetValue("Frame", out TokenValue? own) ? own : file.Both["Frame"];
        return Color.FromUInt32(((ColourValue)value).Argb);
    }

    /// <summary>The frame's colour as the window has it now.</summary>
    private static Color Drawn(MainWindow window) =>
        window.TryFindResource(TokenKeys.Frame, window.ActualThemeVariant, out object? found) && found is ISolidColorBrush brush ? brush.Color : default;

    /// <summary>Passenger's own frame colour in the window's variant, read from Tokens.axaml under every theme.</summary>
    private static Color Token(string key, MainWindow window)
    {
        Avalonia.Controls.ResourceDictionary tokens = (Avalonia.Controls.ResourceDictionary)Avalonia.Markup.Xaml.AvaloniaXamlLoader.Load(new Uri("avares://Passenger/Theme/Tokens.axaml"));
        ((Avalonia.Controls.ResourceDictionary)tokens.ThemeDictionaries[window.ActualThemeVariant]).TryGetValue(key, out object? value);
        return ((ISolidColorBrush)value!).Color;
    }
}
