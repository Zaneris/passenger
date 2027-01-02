using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Packages;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Packages;

namespace Passenger.Tests;

/// <summary>The NuGet window takes its feeds from the folder's nuget.config: a folder of packages and a private v3 feed on
/// a loopback port that asks for the credentials the file gives. Sources lists them, adds a feed leaving the rest of the
/// file as it was, and disables one, which leaves the chooser and search; the chooser searches All Feeds or one; an
/// install restores with the credentials, which nothing logs. The run's NuGet home stands in for the person's, so their
/// nuget.config is never read or written.</summary>
public sealed class PackageSourcesTests : NuGetFeedsFolder
{
    /// <summary>The folder's feeds are listed, searched one or all, disabled and enabled, and a new one written into
    /// its nuget.config; a feed added to a nuget.config open in a tab outside the folder shows there; a feed's search
    /// on another host that asks for credentials is refused and never sent them; installing from the private feed
    /// restores with its credentials, which nothing logs; a test's folder takes no feed of the person's; and deleting a feed
    /// says first which package patterns lose it and which another feed takes, Undo bringing the file back.</summary>
    [AvaloniaFact]
    public void A_folders_feeds_are_listed_and_edited_and_their_credentials_go_only_to_their_own_host_and_nowhere_in_a_log()
    {
        Flow.StepApart<PackageSourcesTests>("the folder's feeds are listed searched one or all disabled and enabled and a new one written into its NuGet config", t =>
        {
            t.The_folders_feeds_are_listed_searched_one_or_all_disabled_and_enabled_and_a_new_one_written_into_its_nuget_config();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<PackageSourcesTests>("a feed added to a NuGet config open in a tab outside the folder shows there", t =>
        {
            t.A_feed_added_to_a_nuget_config_open_in_a_tab_outside_the_folder_shows_there();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<PackageSourcesTests>("a feed's search on another host that asks for credentials is refused and never sent the feed's credentials", t =>
        {
            t.A_feeds_search_on_another_host_that_asks_for_credentials_is_refused_and_never_sent_the_feeds_credentials();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<PackageSourcesTests>("a package's icon is asked only of a feed that listed it, a private feed's with its credentials, a folder feed's read from its package", t =>
        {
            t.A_packages_icon_is_asked_only_of_a_feed_that_listed_it_a_private_feeds_with_its_credentials_a_folder_feeds_read_from_its_package();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<PackageSourcesTests>("installing from the private feed restores with its credentials which nothing logs", t =>
        {
            t.Installing_from_the_private_feed_restores_with_its_credentials_which_nothing_logs();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetIsolationTests>("the NuGet window on a test's folder finds no feed, audit source or mapping in effect but the run's clearing file above it", t =>
        {
            t.The_nuget_window_on_a_test_folder_finds_no_feed_audit_source_or_mapping_in_effect_but_the_runs_clearing_file_above_it();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<PackageSourcesTests>("a feed only the folder names is asked once the folder is trusted, the person's own before", t =>
        {
            t.A_feed_only_the_folder_names_is_asked_once_the_folder_is_trusted_and_the_persons_own_before();
            OpenWindows.CloseAll();
        });
        Flow.Step("deleting a feed says first which patterns lose it and which another feed takes, and Undo brings the file back", () =>
        {
            Deleting_a_feed_removes_its_mapping_and_undo_restores_the_config();
            OpenWindows.CloseAll();
        });
    }

    /// <summary>Deleting a feed says first which package patterns it leaves with no feed and which another feed takes, the
    /// feed's mapping goes with it, and Undo brings the file back.</summary>
    private static void Deleting_a_feed_removes_its_mapping_and_undo_restores_the_config()
    {
        string folder = TestFolders.Create("source-removal-");
        string config = Path.Combine(folder, "nuget.config");
        string inherited = """
            <configuration>
            <packageSources><clear /><add key="private" value="../fictional-feed" /></packageSources>
            <packageSourceMapping>
              <packageSource key="private"><package pattern="Passenger.Shared.*" /></packageSource>
            </packageSourceMapping>
            </configuration>
            """;
        File.WriteAllText(config, inherited);
        string child = Directory.CreateDirectory(Path.Combine(folder, "child")).FullName;
        string childConfig = Path.Combine(child, "nuget.config");
        const string original = """
            <configuration>
              <packageSources><add key="local" value="../feed" /></packageSources>
              <packageSourceMapping>
                <packageSource key="LOCAL">
                  <package pattern="Passenger.Sample" />
                  <package pattern="Passenger.Shared.Example" />
                  <package pattern="Passenger.Tools" />
                  <package pattern="Passenger.Data.*" />
                  <package pattern="Passenger.Shared.Other" />
                  <package pattern="Passenger.Web" />
                </packageSource>
              </packageSourceMapping>
            </configuration>
            """;
        File.WriteAllText(childConfig, original);
        MainWindow window = Ui.OpenFolder(child, languageServer: false);
        window.Perform(AppActions.ShowNuGet);
        NuGetView nuget = window.NuGet;
        ToggleButton tab = ((Passenger.App.ToolWindows.ToolTabs.Strip<string>)nuget.Tabs)["Sources"];
        Ui.Click(tab, settle: false);
        Ui.Landed(() => nuget.ShowsSources && nuget.Sources.Files.Count > 0, "the Sources tab");

        ConfirmDialog confirm = DialogButtonsTests.Check(AskToDelete());
        // Each a row, its label's words before its patterns': past three, the first two and how many more.
        Words?[] said = [.. Descendants<TextBlock>(confirm).Select(text => ShownWords.Of(text, TextBlock.TextProperty))];
        (Words Label, Words Patterns)[] rows =
        [
            (ToolWindowWords.PackagesWithNoFeed, WindowWords.TwoAndMore("Passenger.Sample", "Passenger.Tools", 2)),
            (ToolWindowWords.PackagesNowFrom(Plural.Listed(Words.Names(["private"]))), Plural.Listed(Words.Names(["Passenger.Shared.Example", "Passenger.Shared.Other"]))),
        ];
        Assert.True(said.Any(words => words == ToolWindowWords.DeleteFeedQuestion("local"))
            && rows.All(row => Array.IndexOf(said, row.Label) is >= 0 and var at && at + 1 < said.Length && said[at + 1] == row.Patterns),
            $"Deleting the feed did not say first which patterns lose it and which the inherited feed takes ({string.Join("; ", rows.Select(row => $"{row.Label.English}: {row.Patterns.English}"))}):\n"
            + string.Join("\n", said.Select(words => words?.English)));
        Assert.Equal(original, File.ReadAllText(childConfig));
        Ui.ClickButton(confirm, SharedWords.Cancel.Shown);
        Assert.Equal(original, File.ReadAllText(childConfig));
        Assert.Null(window.EditorArea.Commands.ToUndo(null));

        confirm = AskToDelete();
        Ui.ClickButton(confirm, ToolWindowWords.DeleteFeed.Shown);
        Ui.Landed(() => window.EditorArea.Commands.ToUndo(null)?.Name == ToolWindowWords.DeleteFeed, "the config change in Undo");
        Assert.DoesNotContain("packageSourceMapping", File.ReadAllText(childConfig), StringComparison.Ordinal);
        Assert.Equal(inherited, File.ReadAllText(config));

        MigrationsTests.UndoFromExplorer(window, childConfig);
        Ui.Landed(() => File.ReadAllText(childConfig) == original, "the original config restored by Undo");
        window.Close();
        TestFolders.Delete(folder);

        ConfirmDialog AskToDelete()
        {
            Button delete = nuget.Sources.GetVisualDescendants().OfType<Grid>().Single(g => g.Tag as string == "local").Children.OfType<Button>()
                .Single(button => Equals(ToolTip.GetTip(button), ToolWindowWords.DeleteFeed.Shown));
            Ui.Click(delete, settle: false);
            Ui.Landed(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(), "the delete feed question");
            return Assert.Single(window.OwnedWindows.OfType<ConfirmDialog>());
        }
    }

    /// <summary>The Sources tab and the chooser list the folder's two feeds; a search of one feed finds only its packages and
    /// All Feeds both feeds'; a feed disabled leaves search until enabled again, the file holding the private feed's password
    /// left as private as NuGet leaves it; and a feed added is written into the folder's nuget.config, the rest of the file
    /// kept, Local History keeping the file as it was before. One window, the feed added last, since nothing answers at its address.</summary>
    private void The_folders_feeds_are_listed_searched_one_or_all_disabled_and_enabled_and_a_new_one_written_into_its_nuget_config()
    {
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;
        Assert.True(nuget.FeedChoices.SequenceEqual([FeedSet.All, "local", "private"]),
            $"The chooser beside the search offers [{string.Join(", ", nuget.FeedChoices)}], not All Feeds and the folder's two feeds");

        ShowSources(nuget);
        ConfigFile solution = nuget.Sources.Files[0];
        Assert.True(Core.PathNames.Same(solution.Path, Core.PathNames.Canonical(config)) && solution.Place == ConfigPlace.Solution,
            $"The Sources tab's first file is {solution.Path} ({solution.Place}), not the folder's own nuget.config");
        Assert.True(nuget.Sources.Chosen == solution, $"The Sources tab shows the feeds of {nuget.Sources.Chosen?.Path}, not the folder's own file");
        Assert.True(FeedRows(nuget).SequenceEqual(["local", "private"]), $"The folder's file shows the feeds [{string.Join(", ", FeedRows(nuget))}]");
        Assert.True(Toggle(nuget, "local").IsChecked == true && Toggle(nuget, "private").IsChecked == true, "A feed the file enables is shown disabled");
        Assert.True(Locks(nuget, "private") == 1 && Locks(nuget, "local") == 0, "Only the private feed holds credentials in the file, but its row does not say so");
        Assert.True(FeedRow(nuget, "local").GetVisualAncestors().OfType<FeedsTable>().Any(), "The file's feeds stand in no table under their columns' titles");
        Assert.Equal(2, nuget.Sources.GetVisualDescendants().OfType<ColumnTitles>().Count());
        Assert.True(Math.Abs(FeedRow(nuget, "local").Bounds.Height - ListRow.Height) < 0.5,
            $"A feed's row is {FeedRow(nuget, "local").Bounds.Height:0.#} px tall, where every row a person checks is {ListRow.Height}");

        // The person's own nuget.config is never one of a test's: the run's NuGet home stands in for theirs.
        if (!OperatingSystem.IsWindows())
        {
            ConfigFile user = Assert.Single(nuget.Sources.Files, f => f.Place == ConfigPlace.User);
            Assert.True(Core.PathNames.IsUnder(user.Path, Core.PathNames.Canonical(TestRun.Root)),
                $"The NuGet window read the user's nuget.config at {user.Path}, which is the person's own, not the test run's");
        }

        nuget.ChosenFeed = "private";
        Search(nuget, "passenger");
        Assert.True(Ids(nuget).SequenceEqual(["Passenger.Private"]), $"Searching the private feed found [{string.Join(", ", Ids(nuget))}]");
        Assert.True(nuget.Versions.SequenceEqual(["3.1.0", "3.0.0"]), $"The private package's versions are [{string.Join(", ", nuget.Versions)}]");
        Assert.True(feed.Requests.Any(r => r.Path.StartsWith("/query?", StringComparison.Ordinal) && r.Authorized),
            "The private feed was never searched with the credentials its nuget.config gives");

        nuget.ChosenFeed = "local";
        Search(nuget, "passenger");
        Assert.True(Ids(nuget).Order().SequenceEqual(["Passenger.Other", "Passenger.Sample"]), $"Searching the folder feed found [{string.Join(", ", Ids(nuget))}]");

        nuget.ChosenFeed = FeedSet.All;
        Search(nuget, "passenger");
        Assert.True(Ids(nuget).Order().SequenceEqual(["Passenger.Other", "Passenger.Private", "Passenger.Sample"]), $"All Feeds found [{string.Join(", ", Ids(nuget))}]");
        Assert.True(nuget.Rows.Single(r => r.Id == "Passenger.Private").Feeds.SequenceEqual(["private"]), "The private package is not said to come from the private feed");

        ShowSources(nuget);
        UnixFileMode? nugets = null;
        if (!OperatingSystem.IsWindows())
        {
            nugets = ModeNuGetLeaves("local");
        }
        Toggle(nuget, "local").IsChecked = false;
        Ui.Landed(() => !nuget.FeedChoices.Contains("local"), "the folder feed gone from the chooser");
        Assert.Contains("<add key=\"local\" value=\"true\" />", File.ReadAllText(config), StringComparison.Ordinal);
        if (!OperatingSystem.IsWindows())
        {
            Assert.True(File.GetUnixFileMode(config) == nugets,
                $"Passenger's write left the nuget.config holding the private feed's password {File.GetUnixFileMode(config)}, where NuGet leaves it {nugets} as it writes it: another user of the machine may read the password");
        }
        Assert.True(Toggle(nuget, "local").IsChecked == false, "The disabled feed is shown enabled");

        nuget.ShowPackages();
        nuget.ChosenFeed = FeedSet.All;
        Search(nuget, "passenger");
        Assert.True(Ids(nuget).SequenceEqual(["Passenger.Private"]), $"With the folder feed disabled, All Feeds found [{string.Join(", ", Ids(nuget))}]");

        ShowSources(nuget);
        Toggle(nuget, "local").IsChecked = true;
        Ui.Landed(() => nuget.FeedChoices.Contains("local"), "the folder feed back in the chooser");
        Assert.DoesNotContain("<add key=\"local\" value=\"true\" />", File.ReadAllText(config), StringComparison.Ordinal);
        nuget.ShowPackages();
        Search(nuget, "passenger");
        Assert.True(Ids(nuget).Order().SequenceEqual(["Passenger.Other", "Passenger.Private", "Passenger.Sample"]), $"With the folder feed enabled again, All Feeds found [{string.Join(", ", Ids(nuget))}]");

        byte[] bytes = File.ReadAllBytes(config);
        string before = File.ReadAllText(config);
        ShowSources(nuget);
        Button add = Descendants<Button>(nuget.Sources).Single(b => b.Name == "AddFeed");
        Ui.Click(add);
        FeedDialog dialog = DialogButtonsTests.Check(Assert.Single(window.OwnedWindows.OfType<FeedDialog>()));
        Assert.Equal("New feed", dialog.Title);
        dialog.FeedName = "team";
        dialog.Url = "https://nuget.example.com/v3/index.json";
        Ui.ClickButton(dialog, "OK");
        Ui.Landed(() => nuget.FeedChoices.Contains("team"), "the new feed in the chooser");

        string line = $"    <add key=\"private\" value=\"{feed.Index}\" protocolVersion=\"3\" allowInsecureConnections=\"true\" />";
        string expected = before.Replace(line + "\n", line + "\n    <add key=\"team\" value=\"https://nuget.example.com/v3/index.json\" />\n", StringComparison.Ordinal);
        Assert.True(File.ReadAllText(config) == expected, $"Adding the feed made the file:\n{File.ReadAllText(config)}\nnot:\n{expected}");
        Assert.True(FeedRows(nuget).SequenceEqual(["local", "private", "team"]), $"The Sources tab shows [{string.Join(", ", FeedRows(nuget))}] after the add");
        string path = Passenger.Core.PathNames.Canonical(config);
        Ui.WaitFor(() => window.LocalHistory!.Snapshot().Events.Any(e => e.Path == path && e.Before is { } hash && window.LocalHistory.Content(hash) is { } kept && kept.AsSpan().SequenceEqual(bytes)),
            "Local History to keep the nuget.config as it was before the feed went in");
        window.Close();
    }

    /// <summary>The mode NuGet itself leaves the folder's nuget.config in as it disables a feed there: the file made any user's
    /// to read first, as a repository's is checked out, then a copy of it in a folder of its own changed by
    /// <c>dotnet nuget disable source</c>.</summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private UnixFileMode ModeNuGetLeaves(string name)
    {
        File.SetUnixFileMode(config, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        string apart = TestFolders.Create("nuget-mode-");
        try
        {
            string copy = Path.Combine(apart, "nuget.config");
            File.Copy(config, copy);
            File.SetUnixFileMode(copy, File.GetUnixFileMode(config));
            System.Diagnostics.ProcessStartInfo start = Core.ChildProcesses.DotnetCommand(["nuget", "disable", "source", name, "--configfile", copy], apart);
            Core.ChildResult disabled = Ui.Await(Waiting.Apart(() => Core.ChildProcesses.RunAsync(start, limit: TimeSpan.FromMinutes(1).Scaled())), $"dotnet nuget to disable {name}");
            Assert.True(disabled.Succeeded && File.ReadAllText(copy).Contains($"<add key=\"{name}\" value=\"true\" />", StringComparison.Ordinal),
                $"dotnet nuget disable source {name} did not write the copy of the nuget.config:\n{disabled.Output}{disabled.Error}");
            return File.GetUnixFileMode(copy);
        }
        finally
        {
            TestFolders.Delete(apart);
        }
    }

    /// <summary>In a folder not trusted a search asks the feeds whose address the person's own nuget.config names, and says of each
    /// other, a folder of packages too, that it waits; the trust has them asked, and once it is taken back they are not. On Windows,
    /// where the person's file is never a test's to write, all of them wait.</summary>
    private void A_feed_only_the_folder_names_is_asked_once_the_folder_is_trusted_and_the_persons_own_before()
    {
        using StandInFeed own = new();
        own.Add("Passenger.Own", "1.0.0");
        string named = $"<add key=\"mine\" value=\"{own.Index}\" protocolVersion=\"3\" allowInsecureConnections=\"true\" />";
        string With(string text) => text.Insert(text.IndexOf("<clear />", StringComparison.Ordinal) + "<clear />".Length, named);
        File.WriteAllText(config, With(File.ReadAllText(config)));
        string? personal = OperatingSystem.IsWindows() ? null : Path.Combine(Environment.GetEnvironmentVariable("DOTNET_CLI_HOME")!, ".nuget", "NuGet", "NuGet.Config");
        string? was = personal is null ? null : File.ReadAllText(personal);
        if (personal is not null)
        {
            File.WriteAllText(personal, With(was!));
        }
        string root = Core.PathNames.Canonical(folder);
        using IDisposable asked = WorkspaceTrust.Ask(root);
        try
        {
            MainWindow window = Ui.OpenFolder(root, languageServer: false);
            Ui.WaitFor(() => window.AskingTrust is { IsVisible: true }, "the trust question");
            Ui.ClickButton(window.AskingTrust!, WindowWords.OpenWithoutTrusting.English);
            window.Perform(AppActions.ShowNuGet);
            NuGetView nuget = window.NuGet;
            Ui.Landed(() => nuget.PackageSources.Feeds.Count == 3, "the folder's package sources read");
            string[] waiting = personal is null ? ["mine", "local", "private"] : ["local", "private"];
            Found(personal is null ? [] : ["Passenger.Own"]);
            FeedSearch said = Ui.Await(((FeedSet)window.Session.Packages.Chosen(FeedSet.All)).SearchEachAsync("passenger", false, CancellationToken.None), "what each feed says of a search");
            Assert.Equal(waiting.Select(name => (name, NuGetWords.WaitsForTrust)), said.Failed);
            Assert.True(feed.Requests.Count == 0 && (personal is not null || own.Requests.Count == 0), "A feed only the folder names was asked before the folder was trusted");

            Ui.ClickButton(window, window.Actions[AppActions.TrustFolder]!.Title.English);
            Ui.Landed(() => nuget.Rows.Count == 4, () => $"the search made again once the folder is trusted: {string.Join(", ", Ids(nuget))}");
            Assert.True(feed.Requests.Count > 0, "The trust had the folder's feed asked nothing");

            WorkspaceTrust.TakeBack(root);
            Ui.WaitFor(() => !window.Session.Trusted, "the folder's trust taken back");
            Ui.Settle();
            int before = feed.Requests.Count;
            Found(personal is null ? [] : ["Passenger.Own"]);
            Assert.Equal(before, feed.Requests.Count);
            window.Close();

            void Found(string[] ids)
            {
                nuget.Query = "passenger";
                Task searched = nuget.RefreshAsync();
                Ui.Landed(() => searched.IsCompleted, "the search");
                Assert.Equal(ids, Ids(nuget));
            }
        }
        finally
        {
            if (personal is not null)
            {
                File.WriteAllText(personal, was);
            }
        }
    }

    /// <summary>A window on the project's folder, its nuget.config the one above it, where the folder's watcher does not reach,
    /// as it never reaches the person's own NuGet.Config: open in a tab, the file shows a feed the Sources tab adds there as
    /// the add ends, so what is typed and saved in that tab keeps the feed.</summary>
    private void A_feed_added_to_a_nuget_config_open_in_a_tab_outside_the_folder_shows_there()
    {
        MainWindow window = Ui.OpenFolder(Path.Combine(folder, "Lib"), languageServer: false);
        window.Perform(AppActions.ShowNuGet);
        NuGetView nuget = window.NuGet;
        Ui.Landed(() => nuget.PackageSources.Feeds.Count > 0, "the package sources read from the nuget.config above the folder");
        string path = Core.PathNames.Canonical(config);
        window.OpenFile(path);
        ShowSources(nuget);
        nuget.Sources.Choose(path);
        Ui.Settle();

        Ui.Click(Descendants<Button>(nuget.Sources).Single(b => b.Name == "AddFeed"));
        FeedDialog dialog = Assert.Single(window.OwnedWindows.OfType<FeedDialog>());
        dialog.FeedName = "team";
        dialog.Url = "https://nuget.example.com/v3/index.json";
        Ui.ClickButton(dialog, "OK");
        Ui.Landed(() => nuget.FeedChoices.Contains("team"), "the new feed in the chooser");
        Assert.Contains("<add key=\"team\"", File.ReadAllText(config), StringComparison.Ordinal);
        string shown = window.EditorArea.Find(path)?.Text.Snapshot.ToString() ?? "(no editor)";
        Assert.True(shown.Contains("<add key=\"team\"", StringComparison.Ordinal),
            $"The nuget.config open in a tab still shows the text from before the feed was added, which its next save would write over the feed:\n{shown}");
        window.Close();
    }

    /// <summary>A feed's answers can send Passenger to any host: a search there that asks for credentials is refused, and
    /// the feed's own credentials never go to it.</summary>
    private void A_feeds_search_on_another_host_that_asks_for_credentials_is_refused_and_never_sent_the_feeds_credentials()
    {
        using StandInFeed elsewhere = new("someone", "else");
        feed.SearchAt = new Uri($"{elsewhere.Root}/query");
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;
        nuget.ChosenFeed = "private";
        nuget.Query = "private";
        Task searched = nuget.RefreshAsync();
        Ui.Landed(() => searched.IsCompleted, "the private feed's search");
        Assert.True(nuget.Status.Contains("asks for credentials (401 Unauthorized)", StringComparison.Ordinal) && nuget.Rows.Count == 0,
            $"The private feed's search on another host that asks for credentials found [{string.Join(", ", Ids(nuget))}] and said \"{nuget.Status}\"");
        Assert.True(nuget.Status.StartsWith("private did not answer: ", StringComparison.Ordinal) && nuget.ListSays == "No feed answered the search",
            $"A search no feed answered said \"{nuget.Status}\" over a list saying \"{nuget.ListSays}\", as if the feed were invalid or had no such package");
        Assert.True(feed.Requests.Any(r => r.Path == "/v3/index.json" && r.Authorized), "The private feed's own service index was not read with its credentials");
        Assert.True(elsewhere.Requests.Count > 0 && elsewhere.Requests.All(r => r.Authorization is null),
            $"The other host was sent [{string.Join(", ", elsewhere.Requests.Select(r => r.Authorization ?? "nothing"))}] for the private feed's search");
        window.Close();
    }

    /// <summary>A package icon from its feeds. A v3 feed is asked at the version's <c>icon</c> path in its flat container, with
    /// the feed's credentials. A folder feed returns the file the package manifest names. Only a feed that listed the package
    /// is asked. A file past the icon size limit is not an icon.</summary>
    private void A_packages_icon_is_asked_only_of_a_feed_that_listed_it_a_private_feeds_with_its_credentials_a_folder_feeds_read_from_its_package()
    {
        byte[] ofPrivate = TestPictures.Png(32, 32, 200, 30, 120);
        byte[] ofSample = TestPictures.Png(32, 32, 20, 140, 220);
        feed.Add("Passenger.Private", "3.1.0", ofPrivate);
        feed.Add("Passenger.Private", "3.0.0", new byte[PackageIconFiles.Most + 1]);
        File.WriteAllBytes(Path.Combine(folder, "feed", "Passenger.Sample.1.1.0.nupkg"), StandInFeed.Package("Passenger.Sample", "1.1.0", icon: ofSample));
        MainWindow window = Open();
        FeedSet feeds = window.NuGet.Feed as FeedSet ?? throw new Xunit.Sdk.XunitException($"The NuGet window searches {window.NuGet.Feed.Name}, not the folder's feeds together");
        byte[]? Icon(string id, string version, string listedBy) =>
            Ui.Await(feeds.IconAsync(id, version, [listedBy], CancellationToken.None), $"the icon of {id} {version} from {listedBy}");
        (string Path, bool Authorized)[] Asked() => [.. feed.Requests.Where(r => r.Path.EndsWith("/icon", StringComparison.Ordinal)).Select(r => (r.Path, r.Authorized))];

        Assert.Equal(ofPrivate, Icon("Passenger.Private", "3.1.0", "private"));
        Assert.Equal([("/flat/passenger.private/3.1.0/icon", true)], Asked());

        // The folder packages are read locally. The private feed receives no request.
        int requests = feed.Requests.Count;
        Assert.Equal(ofSample, Icon("Passenger.Sample", "1.1.0", "local"));
        Assert.Null(Icon("Passenger.Sample", "1.0.0", "local"));
        Assert.Null(Icon("Passenger.Private", "3.1.0", "local"));
        Assert.Equal(requests, feed.Requests.Count);

        Assert.Null(Icon("Passenger.Private", "3.0.0", "private"));
        Assert.Null(Icon("Passenger.Private", "9.9.9", "private"));
        Assert.Equal(3, Asked().Length);
        window.Close();
    }

    private void Installing_from_the_private_feed_restores_with_its_credentials_which_nothing_logs()
    {
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;
        nuget.ChosenFeed = "private";
        Search(nuget, "private");
        Assert.True(nuget.Selected?.Id == "Passenger.Private", $"The search chose {nuget.Selected?.Id}, not the private package");

        Button install = NuGetTests.Action(nuget, "Lib", "Install") ?? throw new Xunit.Sdk.XunitException("The NuGet window offers no Install on Lib's line");
        Ui.Click(install, settle: false);
        Ui.WaitFor(() => !nuget.IsBusy && Version(window) is not null, "the private package installed in Lib", TimeSpan.FromMinutes(3));
        Assert.True(Version(window) == "3.1.0", $"Lib has Passenger.Private {Version(window)}, not 3.1.0:\n{nuget.Log}");
        Assert.True(File.Exists(Path.Combine(folder, "packages", "passenger.private", "3.1.0", "passenger.private.3.1.0.nupkg")),
            $"The restore put no Passenger.Private 3.1.0 in the folder's packages:\n{nuget.Log}");
        Assert.True(feed.Requests.Any(r => r.Path == "/flat/passenger.private/3.1.0/passenger.private.3.1.0.nupkg" && r.Authorized),
            "The restore never downloaded the package with the private feed's credentials");

        Assert.DoesNotContain(feed.Password!, nuget.Log, StringComparison.Ordinal);
        Assert.DoesNotContain(feed.Password!, Ui.IdeLog(), StringComparison.Ordinal);
        window.Close();
    }
}

/// <summary>A credential provider gives the NuGet window and restore what the folder's nuget.config does not. Alone: NuGet
/// and the IDE find a credential provider on this process's own PATH, which its test changes while it runs, so nothing may
/// run beside it and inherit that PATH.</summary>
[Collection(ProcessAlone.Name)]
public sealed class CredentialProviderTests : NuGetFeedsFolder
{
    /// <summary>A feed without credentials in its nuget.config gets them from a credential provider, and a provider
    /// writing what is no message fails what is asked after it, saying so.</summary>
    [AvaloniaFact]
    public void A_credential_provider_gives_a_feed_its_credentials_and_one_that_writes_no_message_fails_saying_so()
    {
        Flow.StepApart<CredentialProviderTests>("a feed without credentials in its NuGet config gets them from a credential provider", t =>
        {
            t.A_feed_without_credentials_in_its_nuget_config_gets_them_from_a_credential_provider();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<CredentialProviderTests>("a token that ran out has its credential provider asked anew once and again on Refresh", t =>
        {
            t.A_token_that_ran_out_has_its_credential_provider_asked_anew_once_and_again_on_refresh();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<CredentialProviderTests>("a credential provider writing what is no message fails what is asked after it saying so", t =>
        {
            t.A_credential_provider_writing_what_is_no_message_fails_what_is_asked_after_it_saying_so();
            OpenWindows.CloseAll();
        });
    }

    private void A_feed_without_credentials_in_its_nuget_config_gets_them_from_a_credential_provider()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("The stand-in credential provider is a shell script, and Windows runs no shell script as a program");
            return;
        }
        File.WriteAllText(config, Config(withCredentials: false));
        feed.Accept("provided", "from-provider");
        string? was = OnPath(Provider("provided", "from-provider"));
        try
        {
            MainWindow window = Open();
            NuGetView nuget = window.NuGet;
            nuget.ChosenFeed = "private";
            Search(nuget, "passenger");
            Assert.True(Ids(nuget).SequenceEqual(["Passenger.Private"]), $"The private feed, its credentials from the provider, found [{string.Join(", ", Ids(nuget))}]; {nuget.Status}");
            Assert.True(feed.Requests.Any(r => r.Path.StartsWith("/query?", StringComparison.Ordinal) && r.Authorized),
                "The private feed was never searched with the credentials the provider gave");
            Assert.DoesNotContain("from-provider", Ui.IdeLog(), StringComparison.Ordinal);
            window.Close();
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", was);
        }
    }

    /// <summary>A window opened once the token the provider gave has run out has the provider asked for another, past what it gave,
    /// and finds the feed's packages; where that one is refused too the provider is asked no more until the person's Refresh,
    /// which asks it as at first.</summary>
    private void A_token_that_ran_out_has_its_credential_provider_asked_anew_once_and_again_on_refresh()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("The stand-in credential provider is a shell script, and Windows runs no shell script as a program");
            return;
        }
        File.WriteAllText(config, Config(withCredentials: false));
        feed.Accept("provided", "token-one");
        string? was = OnPath(Provider("provided", "token-one", anew: "token-two"));
        try
        {
            Finds("with the first token");
            feed.Accept("provided", "token-two");
            Finds("once the first token had run out");

            feed.Accept("provided", "token-three");
            MainWindow window = Open();
            NuGetView nuget = window.NuGet;
            nuget.ChosenFeed = "private";
            nuget.Query = "passenger";
            Ui.Await(nuget.RefreshAsync(), "the private feed searched with both tokens run out");
            Assert.True(nuget.Rows.Count == 0, $"With both tokens run out the private feed found [{string.Join(", ", Ids(nuget))}]");
            File.Delete(Path.Combine(folder, "plugins", "nuget-plugin-passenger-tests"));
            OnPath(Provider("provided", "token-three"));
            Ui.Await(nuget.RefreshAsync(), "the private feed searched again");
            Assert.True(nuget.Rows.Count == 0, "A feed that refused the token given anew had its provider asked a third time, which may cost the person their account");
            Ui.Await(nuget.RefreshAskedAsync(), "Refresh");
            Ui.WaitFor(() => Ids(nuget).SequenceEqual(["Passenger.Private"]), () => $"Refresh to have the provider asked as at first: [{string.Join(", ", Ids(nuget))}]; {nuget.Status}");
            window.Close();
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", was);
        }

        void Finds(string when)
        {
            MainWindow window = Open();
            window.NuGet.ChosenFeed = "private";
            Search(window.NuGet, "passenger");
            Assert.True(Ids(window.NuGet).SequenceEqual(["Passenger.Private"]), $"The private feed {when} found [{string.Join(", ", Ids(window.NuGet))}]; {window.NuGet.Status}");
            window.Close();
        }
    }

    /// <summary>A provider that writes a line of its own among its messages (a runtime's warning) has ended its side of the
    /// conversation: what is asked of it after that fails at once, and the log says what it wrote, not that it was slow.</summary>
    private void A_credential_provider_writing_what_is_no_message_fails_what_is_asked_after_it_saying_so()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("The stand-in credential provider is a shell script, and Windows runs no shell script as a program");
            return;
        }
        File.WriteAllText(config, Config(withCredentials: false));
        feed.Accept("provided", "from-provider");
        string? was = OnPath(Provider("provided", "from-provider", afterHandshake: "Warning: the runtime rolled forward"));
        try
        {
            MainWindow window = Open();
            NuGetView nuget = window.NuGet;
            nuget.ChosenFeed = "private";
            nuget.Query = "passenger";
            Task searched = nuget.RefreshAsync();
            Ui.Landed(() => searched.IsCompleted, $"the private feed searched: {nuget.Status}");
            Assert.True(nuget.Rows.Count == 0 && nuget.Status.Contains("needs credentials", StringComparison.Ordinal),
                $"With its provider giving nothing, the private feed's search said '{nuget.Status}', not that it needs credentials");
            string[] said = [.. Ui.IdeLog().Split('\n').Where(l => l.Contains("nuget-plugin-passenger-tests", StringComparison.Ordinal))];
            Assert.True(said.Any(l => l.Contains("wrote what is no message", StringComparison.Ordinal)) && !said.Any(l => l.Contains("did not answer", StringComparison.Ordinal)),
                $"The log says of the provider [{string.Join(" | ", said)}], where it should say the provider wrote what is no message, the cause, not that it was slow to answer");
            Assert.DoesNotContain("from-provider", Ui.IdeLog(), StringComparison.Ordinal);
            window.Close();
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", was);
        }
    }

    /// <summary>The provider put on PATH, where restore finds a provider that is a program of its own, so the restore gets
    /// the credentials too; PATH as it was, to put back.</summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private string? OnPath(string provider)
    {
        string plugins = Directory.CreateDirectory(Path.Combine(folder, "plugins")).FullName;
        string plugin = Path.Combine(plugins, "nuget-plugin-passenger-tests");
        File.WriteAllText(plugin, provider);
        File.SetUnixFileMode(plugin, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        string? was = Environment.GetEnvironmentVariable("PATH");
        Environment.SetEnvironmentVariable("PATH", plugins + Path.PathSeparator + was);
        return was;
    }

    /// <summary>A credential provider as NuGet's plugin protocol has one, its own handshake included: a JSON message a line
    /// on its input, each request answered by its id; it says it authenticates and gives the feed's user and
    /// password, or <paramref name="anew"/> where it is asked past what it gave. A line <paramref name="afterHandshake"/> gives is
    /// written after its handshake's answer.</summary>
    private static string Provider(string user, string password, string? afterHandshake = null, string? anew = null) => $$$"""
        #!/bin/sh
        while IFS= read -r line; do
          id=$(printf '%s' "$line" | sed -n 's/.*"RequestId":"\([^"]*\)".*/\1/p')
          type=$(printf '%s' "$line" | sed -n 's/.*"Type":"\([^"]*\)".*/\1/p')
          method=$(printf '%s' "$line" | sed -n 's/.*"Method":"\([^"]*\)".*/\1/p')
          [ "$type" = "Request" ] || continue
          case "$method" in
            Handshake) payload='{"ResponseCode":"Success","ProtocolVersion":"2.0.0"}' ;;
            GetOperationClaims) payload='{"Claims":["Authentication"]}' ;;
            GetAuthenticationCredentials)
              case "$line" in *'"IsRetry":true'*) password='{{{anew ?? password}}}' ;; *) password='{{{password}}}' ;; esac
              payload='{"ResponseCode":"Success","Username":"{{{user}}}","Password":"'"$password"'","AuthenticationTypes":["Basic"]}' ;;
            Close) exit 0 ;;
            *) payload='{"ResponseCode":"Success"}' ;;
          esac
          printf '{"RequestId":"%s","Type":"Response","Method":"%s","Payload":%s}\n' "$id" "$method" "$payload"
          if [ "$method" = "Handshake" ] && [ -n '{{{afterHandshake}}}' ]; then
            printf '%s\n' '{{{afterHandshake}}}'
          fi
          # The handshake goes both ways: restore waits for the provider's own, which Passenger answers as NuGet does.
          if [ "$method" = "Handshake" ]; then
            printf '{"RequestId":"handshake","Type":"Request","Method":"Handshake","Payload":{"ProtocolVersion":"2.0.0","MinimumProtocolVersion":"1.0.0"}}\n'
          fi
        done

        """;
}

/// <summary>A folder holding a project, a folder of packages and the nuget.config that names it and a private v3 feed on a
/// loopback port, which asks for the credentials the file gives; and a window's NuGet window on it.</summary>
public abstract class NuGetFeedsFolder : IDisposable
{
    protected const string User = "tester";

    protected readonly string folder = TestFolders.Create("sources-");
    protected readonly string config;
    protected readonly string project;
    protected readonly StandInFeed feed = new(User, "secret-" + Guid.NewGuid().ToString("N")[..8]);

    protected NuGetFeedsFolder()
    {
        string local = Path.Combine(folder, "feed");
        Directory.CreateDirectory(local);
        File.WriteAllBytes(Path.Combine(local, "Passenger.Sample.1.0.0.nupkg"), StandInFeed.Package("Passenger.Sample", "1.0.0"));
        File.WriteAllBytes(Path.Combine(local, "Passenger.Sample.1.1.0.nupkg"), StandInFeed.Package("Passenger.Sample", "1.1.0"));
        File.WriteAllBytes(Path.Combine(local, "Passenger.Other.2.0.0.nupkg"), StandInFeed.Package("Passenger.Other", "2.0.0"));
        feed.Add("Passenger.Private", "3.0.0");
        feed.Add("Passenger.Private", "3.1.0");
        config = Path.Combine(folder, "nuget.config");
        File.WriteAllText(config, Config(withCredentials: true));
        Directory.CreateDirectory(Path.Combine(folder, "Lib"));
        project = Path.Combine(folder, "Lib", "Lib.csproj");
        File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
    }

    public void Dispose()
    {
        feed.Dispose();
        TestFolders.Delete(folder);
    }

    /// <summary>The folder's nuget.config: only its own feeds, the private one over HTTP as NuGet allows it with
    /// allowInsecureConnections, and restores kept out of the person's package cache.</summary>
    protected string Config(bool withCredentials)
    {
        string credentials = withCredentials ? $"""
              <packageSourceCredentials>
                <private>
                  <add key="Username" value="{User}" />
                  <add key="ClearTextPassword" value="{feed.Password}" />
                </private>
              </packageSourceCredentials>

            """ : string.Empty;
        return $"""
            <?xml version="1.0" encoding="utf-8"?>
            <!-- The tests' feeds: a folder of packages and a private feed that asks who is there. -->
            <configuration>
              <packageSources>
                <clear />
                <add key="local" value="feed" />
                <add key="private" value="{feed.Index}" protocolVersion="3" allowInsecureConnections="true" />
              </packageSources>
            {credentials}  <config>
                <add key="globalPackagesFolder" value="packages" />
              </config>
            </configuration>

            """.ReplaceLineEndings("\n");
    }

    /// <summary>A window on the folder with the NuGet window open, its sources read from the folder's nuget.config; without
    /// the C# language server, which nothing here asks of, so none starts and restores the project from the feeds.</summary>
    protected MainWindow Open()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.Perform(AppActions.ShowNuGet);
        Ui.Landed(() => window.NuGet.PackageSources.Feeds.Count > 0, "the folder's package sources read");
        return window;
    }

    protected static void ShowSources(NuGetView nuget)
    {
        // By its key, wherever the header lays the strip's tabs.
        ToggleButton tab = ((Passenger.App.ToolWindows.ToolTabs.Strip<string>)nuget.Tabs)["Sources"];
        Ui.Click(tab, settle: false);
        Ui.Landed(() => nuget.ShowsSources && nuget.Sources.Files.Count > 0, "the Sources tab with the folder's nuget.config files");
    }

    protected static void Search(NuGetView nuget, string query)
    {
        nuget.Query = query;
        Task searched = nuget.RefreshAsync();
        Ui.Landed(() => searched.IsCompleted && nuget.Selected is not null && nuget.Versions.Count > 0, $"what '{query}' finds on {nuget.ChosenFeed}, its first package's versions: {nuget.Status}");
    }

    protected static List<string> Ids(NuGetView nuget) => [.. nuget.Rows.Select(r => r.Id)];

    protected static IEnumerable<T> Descendants<T>(Visual parent) => parent.GetVisualDescendants().OfType<T>();

    /// <summary>The feeds the Sources tab shows for the file chosen, in order.</summary>
    protected static List<string> FeedRows(NuGetView nuget) => [.. Descendants<Grid>(nuget.Sources).Select(g => g.Tag).OfType<string>()];

    protected static Grid FeedRow(NuGetView nuget, string name) =>
        Descendants<Grid>(nuget.Sources).SingleOrDefault(g => g.Tag as string == name) ?? throw new Xunit.Sdk.XunitException($"The Sources tab shows no feed {name}");

    protected static CheckBox Toggle(NuGetView nuget, string name) => FeedRow(nuget, name).Children.OfType<CheckBox>().Single();

    protected static int Locks(NuGetView nuget, string name) =>
        FeedRow(nuget, name).Children.OfType<PathIcon>().Count(i => ToolTip.GetTip(i) is string tip && tip.StartsWith("Credentials", StringComparison.Ordinal));

    protected static string? Version(MainWindow window) =>
        window.Projects.SelectMany(p => p.Packages).Where(p => p.Name == "Passenger.Private").Select(p => p.Version).FirstOrDefault();
}
