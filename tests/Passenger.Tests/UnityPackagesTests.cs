using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Packages;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>A Unity 7 project's packages in the Unity Packages window, a registry its manifest names stood in for here (no
/// network, no Unity): each package listed with its version and where it comes from, those only others bring in tagged;
/// the Updates tab offering the newest version the project's editor takes; Update All, a search's Add and a Remove each a
/// change of the manifest's lines alone, one command of Undo, which the Unity editor linked to the window is asked to
/// resolve; and nothing read or changed while the folder is not trusted.</summary>
public sealed class UnityPackagesTests
{
    private const string Kit = "com.example.kit";
    private const string Extra = "com.example.extra";

    [AvaloniaFact]
    public void A_Unity_projects_packages_are_listed_updated_added_and_removed_through_its_manifest_one_command_of_Undo_each()
    {
        using StandInRegistry registry = new();
        string project = PathNames.Canonical(TestFolders.Create("unity-packages-"));
        Directory.CreateDirectory(Path.Combine(project, UnityProject.Assets));
        TestFolders.Write(project, UnityProject.VersionFile, $"m_EditorVersion: {SupportedVersions.Unity.Tested}\n");
        string manifest = Path.Combine(project, "Packages", UnityManifest.File);
        TestFolders.Write(project, "Packages/manifest.json", $$"""
            {
              "dependencies": {
                "{{Kit}}": "1.0.0",
                "com.example.net": "{{registry.Root}}/net.git#v2.0.0",
                "com.unity.modules.ui": "1.0.0"
              },
              "scopedRegistries": [
                { "name": "Example", "url": "{{registry.Root}}", "scopes": [ "com.example" ] }
              ]
            }
            """);
        TestFolders.Write(project, "Packages/packages-lock.json", $$"""
            {
              "dependencies": {
                "{{Kit}}": { "version": "1.0.0", "depth": 0, "source": "registry", "dependencies": { "com.example.core": "1.0.0" }, "url": "{{registry.Root}}" },
                "com.example.core": { "version": "1.0.0", "depth": 1, "source": "registry", "dependencies": {}, "url": "{{registry.Root}}" },
                "com.example.net": { "version": "{{registry.Root}}/net.git#v2.0.0", "depth": 0, "source": "git", "dependencies": {} },
                "com.unity.modules.ui": { "version": "1.0.0", "depth": 0, "source": "builtin", "dependencies": {} }
              }
            }
            """);
        string written = File.ReadAllText(manifest);
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = TestFolders.Create("unity-packages-state-"), Autosaves = false, StartsLanguageServer = false };
        window.Show();
        window.Confirm = (_, _, _) => Task.FromResult(true);
        window.KeepLayout();
        window.OpenFolder(project);
        Ui.Settle();
        try
        {
            Ui.WaitFor(() => window.Session.Workspace?.Unity is not null, () => $"the folder to be read as a Unity project: {Ui.Said(window)}");
            Assert.Null(window.Actions.WhyNot(AppActions.ShowUnityPackages, window.Actions.Context()));
            Assert.True(window.Perform(AppActions.ShowUnityPackages));
            UnityPackagesView view = window.UnityPackages;
            Ui.WaitFor(() => view.Rows.Count == 4, () => $"the project's four packages to be listed: {Listed(view)}; {view.ListSays}; {view.Status}");
            Assert.Equal(["com.example.core 1.0.0 Registry brought", "com.example.kit 1.0.0 Registry", $"com.example.net {registry.Root}/net.git#v2.0.0 Git",
                "com.unity.modules.ui 1.0.0 Builtin"], Listed(view));
            Assert.Equal(ToolWindowWords.InstalledCount(4).Shown + ", " + ToolWindowWords.TransitiveCount(1).Shown, view.Status);
            // A Git repository's address is no version: its row keeps the package's name and says where it comes from by its tag.
            Assert.True(view.Rows.Single(r => r.Name == "com.example.net").VersionShown is null, "A Git package's row shows its address in the version's place");
            Assert.Equal(["", registry.Root, UnityManifest.UnityRegistry], view.RegistryChoices.Order(StringComparer.Ordinal));
            // The registries' names follow the language in force, Unity's own among them.
            try
            {
                UiLanguage.Put(UiLanguage.Of("de", LanguageSetting.Carried)!);
                Ui.Settle();
                Assert.Contains(App.Packages.UnityPackagesWords.UnityRegistry.Shown, view.RegistryNames);
                Assert.DoesNotContain("Unity Registry", view.RegistryNames);
            }
            finally
            {
                UiLanguage.Put(UiLanguage.English);
                Ui.Settle();
            }

            // The chosen package's versions are its registry's, the one chosen first the newest its editor takes, as Updates offers.
            Choose(view, Kit);
            Ui.WaitFor(() => view.Versions.Count == 3, () => $"{Kit}'s versions from its registry: [{string.Join(", ", view.Versions)}]; {view.Status}");
            Assert.Equal(["7001.0.0", "2.0.0", "1.0.0"], view.Versions);
            Assert.Equal("2.0.0", view.ChosenVersion);
            Assert.True(Button(view, "Set") is { IsEnabled: true, Content: string update } && update == ToolWindowWords.UpdatePackage.Shown, "Update to 2.0.0 is not offered");
            Assert.True(Button(view, "Remove")?.IsEnabled, "Remove is not offered for a package the manifest names");

            // The Updates tab moves it to the newest its editor takes, never the one needing Unity 7001; Update All is one change.
            view.ShowTab(updates: true);
            Ui.WaitFor(() => view.Rows.Count == 1 && view.Rows[0].MovesTo is not null, () => $"the Updates tab to list {Kit}: {Listed(view)}; {view.ListSays}; {view.Status}");
            Assert.True(view.Rows[0] is { MovesTo: "2.0.0", HeldBack: not null }, $"{Kit} is not moved to 2.0.0 with 7001.0.0 held back for its editor: {view.Rows[0]}");
            Assert.Equal(ToolWindowWords.UpdatesFound(1).Shown + ", " + App.Packages.UnityPackagesWords.HeldBackCount(1).Shown, view.Status);
            // The list read again as a read lands keeps the chosen package's details, its version choice open under the person's hand.
            Choose(view, Kit);
            Ui.WaitFor(() => Picker(view) is not null, () => $"{Kit}'s version choice in the Updates tab: {view.Status}");
            ComboBox open = Picker(view)!;
            open.IsDropDownOpen = true;
            Ui.Settle();
            Ui.Await(view.FilesChangedAsync(), "the list read again");
            Ui.Settle();
            Assert.True(Picker(view) == open && open.IsDropDownOpen, "The version choice open under the person's hand closed as the list was read again");
            open.IsDropDownOpen = false;
            Ui.Settle();
            Assert.Null(view.UpdateAllWhyNot);
            using (UnityEditorStandIn editor = Linked(window, project))
            {
                Assert.True(window.Perform(AppActions.UnityPackagesUpdateAll));
                Ui.WaitFor(() => File.ReadAllText(manifest).Contains($"\"{Kit}\": \"2.0.0\"", StringComparison.Ordinal) && view.Status == App.Packages.UnityPackagesWords.Resolved.Shown,
                    () => $"Update All to write {Kit} 2.0.0 and the linked editor to resolve it: {view.Status}; asked {string.Join(", ", editor.Asked)}\n{File.ReadAllText(manifest)}");
                Assert.Contains("resolve", editor.Asked);
            }
            Ui.WaitFor(() => window.UnityEditorsLinked == 0, () => $"the Unity Editor's link to end: {Ui.Said(window)}");
            Assert.Equal(written.Replace($"\"{Kit}\": \"1.0.0\"", $"\"{Kit}\": \"2.0.0\"", StringComparison.Ordinal), File.ReadAllText(manifest));
            // What the manifest now asks for is listed, unresolved until Unity's lock file holds it, and offered as an update no more.
            Ui.WaitFor(() => view.Rows is [{ MovesTo: null, HeldBack: not null, Version: "2.0.0", Installed.Unresolved: true }],
                () => $"the Updates tab to offer {Kit} nothing more than what the manifest asks: {Listed(view)}; {view.ListSays}");
            Assert.Equal("Update 1 Unity package", window.EditorArea.Commands.ToUndo(null)?.Name.English);
            MigrationsTests.UndoFromExplorer(window, manifest);
            Ui.WaitFor(() => File.ReadAllText(manifest) == written, () => $"Undo to put the manifest back:\n{File.ReadAllText(manifest)}");

            // A search of the registry finds a package the project lacks; Add writes its line after the last, Remove takes it out.
            view.ShowTab(updates: false);
            view.Query = "extra";
            Ui.WaitFor(() => view.Rows.Any(r => r.Name == Extra), () => $"the registry's search to find {Extra}: {Listed(view)}; {view.ListSays}; {view.Status}");
            Assert.Contains("/-/v1/search?text=extra&size=50", registry.Asked);
            Choose(view, Extra);
            Ui.WaitFor(() => view.ChosenVersion == "0.3.0" && Button(view, "Set") is { IsEnabled: true }, () => $"Add to be offered for {Extra} 0.3.0: {view.ChosenVersion}; {view.Status}");
            Assert.Equal(App.Packages.UnityPackagesWords.AddPackage.Shown, Button(view, "Set")!.Content as string);
            Ui.Click(Button(view, "Set")!);
            Ui.WaitFor(() => File.ReadAllText(manifest).Contains($"\"{Extra}\": \"0.3.0\"", StringComparison.Ordinal) && view.Status == App.Packages.UnityPackagesWords.TakenAtRefresh.Shown,
                () => $"Add to write {Extra}'s line, with no editor linked left to its next refresh: {view.Status}\n{File.ReadAllText(manifest)}");
            Assert.Equal($"Add Unity package {Extra} 0.3.0", window.EditorArea.Commands.ToUndo(null)?.Name.English);
            view.Query = string.Empty;
            Ui.WaitFor(() => view.Rows.Any(r => r.Name == Extra && r.Installed?.Direct == true), () => $"{Extra} to be listed as the manifest names it: {Listed(view)}");
            Choose(view, Extra);
            Ui.WaitFor(() => Button(view, "Remove") is { IsEnabled: true }, () => $"Remove to be offered for {Extra}: {view.Status}");
            Ui.Click(Button(view, "Remove")!);
            Ui.WaitFor(() => File.ReadAllText(manifest) == written, () => $"Remove to take {Extra}'s line out, leaving the manifest as written:\n{File.ReadAllText(manifest)}");
            Assert.Equal($"Remove Unity package {Extra}", window.EditorArea.Commands.ToUndo(null)?.Name.English);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A registry that wants a login, added in the Registries tab, its scope with a wildcard refused first: its packages
    /// are read with the login Unity keeps for it, which no other registry nor the server it redirects to is given and the
    /// tab never shows; the registry chosen scopes the Updates tab, where a Git package moves to its repository's newer tag;
    /// a package is pinned and unpinned with its removal; the registry is taken out once agreed, each one command of Undo;
    /// and a login refused is said so.</summary>
    [AvaloniaFact]
    public void A_registry_that_wants_a_login_is_added_and_read_with_Unitys_own_and_a_Git_package_moves_to_its_newer_tag()
    {
        const string Token = "s3cr3t-registry-token";
        const string Net = "com.example.net";
        ConcurrentQueue<(string Path, string? Login)> elsewhere = new();
        using StandInHttp open = new(exchange =>
        {
            elsewhere.Enqueue((exchange.Path, LoginOf(exchange)));
            return exchange.Path.StartsWith("/net.git/info/refs", StringComparison.Ordinal)
                ? exchange.ReplyAsync(200, "text/plain", string.Concat(((string[])["v2.0.0", "v2.1.0", "v3.0.0-beta.1"]).Select(tag => $"{new string('1', 40)}\trefs/tags/{tag}\n")))
                : exchange.ReplyAsync(404, "text/plain", "not found");
        });
        string wanted = Token;
        ConcurrentQueue<string> asked = new();
        using StandInHttp locked = new(exchange =>
        {
            asked.Enqueue(exchange.Path);
            return LoginOf(exchange) != $"Bearer {Volatile.Read(ref wanted)}" ? exchange.ReplyAsync(401, "text/plain", "login")
                : exchange.Path == "/company/com.private.moved" ? exchange.ReplyAsync(302, null, string.Empty, $"Location: {open.Root}/moved\r\n")
                : exchange.Path == "/company/com.private.kit" ? exchange.ReplyAsync(200, "application/json", StandInRegistry.Document("com.private.kit", "Kit", ("1.0.0", "2022.3"), ("1.1.0", "7000.0")).ToJsonString())
                : exchange.ReplyAsync(404, "text/plain", "not found");
        });
        string project = PathNames.Canonical(TestFolders.Create("unity-registries-"));
        Directory.CreateDirectory(Path.Combine(project, UnityProject.Assets));
        TestFolders.Write(project, UnityProject.VersionFile, $"m_EditorVersion: {SupportedVersions.Unity.Tested}\n");
        string manifest = Path.Combine(project, "Packages", UnityManifest.File);
        TestFolders.Write(project, "Packages/manifest.json", $$"""
            {
              "dependencies": {
                "com.private.kit": "1.0.0",
                "com.private.moved": "1.0.0",
                "{{Net}}": "{{open.Root}}/net.git?path=/Package#v2.0.0"
              },
              "scopedRegistries": [
                { "name": "Open", "url": "{{open.Root}}", "scopes": [ "com.open" ] }
              ]
            }
            """);
        string logins = UnityUserFolders.PackageManagerSettings;
        Directory.CreateDirectory(Path.GetDirectoryName(logins)!);
        File.WriteAllText(logins, $"[npmAuth.\"{locked.Root}/company\"]\ntoken = \"{Token}\"\nalwaysAuth = true\n");
        MainWindow window = Ui.OpenFolder(project, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Session.Workspace?.Unity is not null, () => $"the folder to be read as a Unity project: {Ui.Said(window)}");
            Assert.True(window.Perform(AppActions.ShowUnityPackages));
            UnityPackagesView view = window.UnityPackages;
            Ui.WaitFor(() => view.Rows.Count == 3, () => $"the project's packages to be listed: {Listed(view)}; {view.ListSays}");
            view.ShowRegistries();
            Ui.WaitFor(() => view.RegistriesView.Registries.Count == 1 && Shown(view, "AddRegistry") is { IsEffectivelyEnabled: true }, "the Registries tab to list the manifest's registry");

            // Added: a scope Unity takes none of refused, then the registry written after the last.
            Ui.Click(Shown(view, "AddRegistry")!);
            Ui.WaitFor(() => window.OwnedWindows.OfType<UnityRegistryDialog>().Any(d => d.IsVisible), "the registry's dialog");
            UnityRegistryDialog dialog = DialogButtonsTests.Check(Assert.Single(window.OwnedWindows.OfType<UnityRegistryDialog>()));
            Fill(dialog, "RegistryName", "Company");
            Fill(dialog, "RegistryAddress", $"{locked.Root}/company");
            Fill(dialog, "RegistryScopes", "com.private*");
            Ui.Press(dialog, "ENTER");
            Assert.Equal(UnityPackagesWords.NoScope(Words.Verbatim("com.private*")).Shown, dialog.Problem);
            Fill(dialog, "RegistryScopes", "com.private");
            Ui.Press(dialog, "ENTER");
            Ui.WaitFor(() => view.RegistriesView.Registries.Count == 2, () => $"the registry to be written: {view.RegistriesView.Problem}\n{File.ReadAllText(manifest)}");
            Assert.Equal($"{locked.Root}/company", UnityManifest.Read(File.ReadAllText(manifest)).Manifest.RegistryOf("com.private.kit"));
            Assert.Equal(UnityPackagesWords.AddRegistryNamed(Words.Verbatim("Company")).English, window.EditorArea.Commands.ToUndo(null)?.Name.English);
            string added = File.ReadAllText(manifest);
            // One lock, on the registry Unity keeps a login for, whose value nothing of the window shows.
            Assert.Single(view.GetVisualDescendants().OfType<Control>(), c => c.Name == "Held" && c.IsEffectivelyVisible);
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<Control>(), c => $"{(c as TextBlock)?.Text} {ToolTip.GetTip(c)}".Contains(Token, StringComparison.Ordinal));

            // Its packages read with the login, which the server it redirects to is not given.
            view.ShowTab(updates: false);
            Choose(view, "com.private.kit");
            Ui.WaitFor(() => view.Versions.SequenceEqual(["1.1.0", "1.0.0"]), () => $"the private registry's versions: [{string.Join(", ", view.Versions)}]; {view.Status}");
            Choose(view, "com.private.moved");
            Ui.WaitFor(() => elsewhere.Any(e => e.Path == "/moved"), () => $"the redirect to be followed: {string.Join(", ", elsewhere)}");

            // The Updates tab: the Git package at its newer tag beside the registry's, the registry chosen leaving its own alone.
            view.ShowTab(updates: true);
            Ui.WaitFor(() => view.Rows.Count(r => r.MovesTo is not null) == 2, () => $"both packages' updates: {Listed(view)}; {view.ListSays}; {view.Status}");
            Assert.True(view.Rows.Single(r => r.Name == Net) is { MovesTo: "v2.1.0", VersionShown: "v2.0.0" }, $"The Git package is not moved from v2.0.0 to v2.1.0: {view.Rows.Single(r => r.Name == Net)}");
            view.ChosenRegistry = $"{locked.Root}/company";
            Ui.WaitFor(() => view.Rows is [{ Name: "com.private.kit" }], () => $"the registry chosen to scope the updates: {Listed(view)}");
            view.ChosenRegistry = string.Empty;
            Ui.WaitFor(() => view.UpdateAllWhyNot is null && view.Rows.Count == 2, () => $"both updates again: {Listed(view)}");
            Assert.True(window.Perform(AppActions.UnityPackagesUpdateAll));
            Ui.WaitFor(() => File.ReadAllText(manifest) == added.Replace("#v2.0.0", "#v2.1.0", StringComparison.Ordinal).Replace("\"com.private.kit\": \"1.0.0\"", "\"com.private.kit\": \"1.1.0\"", StringComparison.Ordinal),
                () => $"Update All to move the two lines, the Git one's folder kept:\n{File.ReadAllText(manifest)}");

            // Pinned, then taken out: its pin goes with it, which Unity would refuse the manifest for.
            view.ShowTab(updates: false);
            Ui.WaitFor(() => view.Rows.Count == 3 && view.Rows.Any(r => r.Name == "com.private.kit" && r.Version == "1.1.0"), () => $"the packages listed again: {Listed(view)}");
            Choose(view, "com.private.kit");
            Ui.WaitFor(() => Shown(view, "Pin") is { IsEffectivelyEnabled: true }, () => $"the pin to be offered: {view.Status}");
            Ui.Click(Shown(view, "Pin")!);
            Ui.WaitFor(() => UnityManifest.Read(File.ReadAllText(manifest)).Manifest.Pinned.SequenceEqual(["com.private.kit"]) && view.Rows.Any(r => r.Pinned),
                () => $"the package to be pinned: {view.Status}\n{File.ReadAllText(manifest)}");
            Ui.WaitFor(() => Button(view, "Remove") is { IsEnabled: true }, "Remove to be offered");
            Ui.Click(Button(view, "Remove")!);
            Ui.WaitFor(() => UnityManifest.Read(File.ReadAllText(manifest)).Manifest is { Pinned.Count: 0 } left && !left.Dependencies.Any(d => d.Name == "com.private.kit"),
                () => $"the package to go with its pin:\n{File.ReadAllText(manifest)}");

            // A login the registry refuses is said to be, by the file that holds it.
            Volatile.Write(ref wanted, "another");
            view.ChosenRegistry = $"{locked.Root}/company";
            view.Query = "kit";
            string refused = UnityPackagesWords.LoginRefused(Words.Verbatim("Company"), Words.Verbatim(App.Welcome.RecentRow.Home(logins))).Shown;
            Ui.WaitFor(() => view.ListSays?.Contains(refused, StringComparison.Ordinal) == true, () => $"the refused login to be said: {view.ListSays}; {view.Status}");

            // Taken out once agreed, and put back by Undo.
            string before = File.ReadAllText(manifest);
            IReadOnlyList<UnityScopedRegistry> shown = view.RegistriesView.Registries;
            view.ShowRegistries();
            Ui.WaitFor(() => view.RegistriesView.Registries is { Count: 2 } again && !ReferenceEquals(again, shown), "the registries listed again");
            Ui.Settle();
            Ui.Click(view.GetVisualDescendants().OfType<Button>().Last(b => ToolTip.GetTip(b) as string == UnityPackagesWords.RemoveRegistry.Shown && b.IsEffectivelyVisible));
            Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible), "the question before the registry goes");
            Ui.Press(window.OwnedWindows.OfType<ConfirmDialog>().Single(d => d.IsVisible), "ENTER");
            Ui.WaitFor(() => view.RegistriesView.Registries is [{ Name: "Open" }], () => $"the registry to be taken out: {view.RegistriesView.Problem}\n{File.ReadAllText(manifest)}");
            MigrationsTests.UndoFromExplorer(window, manifest);
            Ui.WaitFor(() => File.ReadAllText(manifest) == before, () => $"Undo to put the registry back:\n{File.ReadAllText(manifest)}");

            Assert.True(elsewhere.All(e => e.Login is null), $"The login kept for one registry was sent elsewhere: {string.Join(", ", elsewhere.Where(e => e.Login is not null).Select(e => e.Path))}");
        }
        finally
        {
            File.Delete(logins);
            window.Close();
        }

        static string? LoginOf(StandInHttp.Exchange exchange) =>
            exchange.Headers.FirstOrDefault(h => h.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase)).Value;

        static void Fill(UnityRegistryDialog dialog, string field, string text)
        {
            TextBox box = dialog.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == field);
            box.Focus();
            box.SelectAll();
            dialog.KeyTextInput(text);
            Ui.Settle();
        }
    }

    /// <summary>The window's control of a name, where it is seen; null where it is not.</summary>
    private static Control? Shown(UnityPackagesView view, string name) =>
        view.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == name && c.IsEffectivelyVisible);

    /// <summary>A folder not trusted lists nothing of its Unity project's packages, asks no registry and changes nothing.</summary>
    [AvaloniaFact]
    public void A_Unity_project_not_trusted_lists_no_packages_asks_no_registry_and_changes_nothing()
    {
        using StandInRegistry registry = new();
        string project = PathNames.Canonical(TestFolders.Create("unity-packages-untrusted-"));
        Directory.CreateDirectory(Path.Combine(project, UnityProject.Assets));
        TestFolders.Write(project, UnityProject.VersionFile, $"m_EditorVersion: {SupportedVersions.Unity.Tested}\n");
        string text = $$"""{ "dependencies": { "{{Kit}}": "1.0.0" }, "scopedRegistries": [ { "name": "Example", "url": "{{registry.Root}}", "scopes": [ "com.example" ] } ] }""";
        TestFolders.Write(project, "Packages/manifest.json", text);
        using IDisposable asked = WorkspaceTrust.Ask(project);
        MainWindow window = Ui.OpenFolder(project, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.AskingTrust is { IsVisible: true }, "the trust question");
            Ui.ClickButton(window.AskingTrust!, WindowWords.OpenWithoutTrusting.English);
            Ui.WaitFor(() => window.Session.Workspace?.Unity is not null, () => $"the folder to be read as a Unity project: {Ui.Said(window)}");
            Assert.True(window.Perform(AppActions.ShowUnityPackages));
            UnityPackagesView view = window.UnityPackages;
            Ui.WaitFor(() => view.ListSays == Refusals.Untrusted.Shown, () => $"the list to say the folder is not trusted: {view.ListSays}; {Listed(view)}");
            PackageOutcome refused = Ui.Await(window.Session.Packages.UnitySetAsync(project, [(Kit, "2.0.0")], Words.Verbatim("stage"), Words.Verbatim("name")), "the change");
            Assert.True(refused is { Done: false } && refused.Refused?.Shown == Refusals.Untrusted.Shown, $"A change in a folder not trusted came to {refused.Refused?.English ?? "done"}");
            Assert.Equal(text, File.ReadAllText(Path.Combine(project, "Packages", UnityManifest.File)));
            Assert.Empty(registry.Asked);
        }
        finally
        {
            window.Close();
        }
    }

    private static List<string> Listed(UnityPackagesView view) =>
        [.. view.Rows.Select(r => $"{r.Name} {r.Version} {r.Source}{(r.Installed?.Transitive == true ? " brought" : "")}")];

    private static void Choose(UnityPackagesView view, string name)
    {
        view.PackageList.SelectedItem = view.Rows.First(r => r.Name == name);
        Ui.Settle();
    }

    /// <summary>The chosen package's version choice in its details, or null where it offers none.</summary>
    private static ComboBox? Picker(UnityPackagesView view) =>
        view.GetVisualDescendants().OfType<ComboBox>().FirstOrDefault(c => c.Name == "Versions" && c.IsEffectivelyVisible);

    /// <summary>The chosen package's button of a name in its details, or null where it offers none.</summary>
    private static Button? Button(UnityPackagesView view, string name) =>
        view.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == name && b.IsEffectivelyVisible);

    /// <summary>The project's Unity editor as its package links to the window, answering every request.</summary>
    private static UnityEditorStandIn Linked(MainWindow window, string project)
    {
        Ui.WaitFor(() => UnityEditorStandIn.ListingOf(project) is not null, () => $"the window to list itself for the Unity project's editors: {Ui.Said(window)}");
        UnityEditorStandIn editor = Ui.Await(Waiting.Apart(() => UnityEditorStandIn.ConnectAsync(UnityEditorStandIn.ListingOf(project)!.Value, project)), "the Unity Editor's package to link");
        Ui.WaitFor(() => window.UnityEditorsLinked == 1, () => $"the Unity Editor to be taken: {Ui.Said(window)}");
        return editor;
    }

    /// <summary>A registry of Unity packages over npm's protocol: com.example.kit at 1.0.0, 2.0.0 and a 7001.0.0 needing
    /// Unity 7001, com.example.extra at 0.3.0 its search finds, and a Git repository tagged v2.0.0 alone, each path
    /// asked recorded.</summary>
    private sealed class StandInRegistry : IDisposable
    {
        private readonly StandInHttp http;
        private readonly ConcurrentQueue<string> asked = new();

        public StandInRegistry() => http = new StandInHttp(AnswerAsync);

        /// <summary>Its address, with no slash after the port.</summary>
        public string Root => http.Root;

        public IReadOnlyList<string> Asked => [.. asked];

        public void Dispose() => http.Dispose();

        private Task AnswerAsync(StandInHttp.Exchange exchange)
        {
            asked.Enqueue(exchange.Path);
            if (exchange.Path.StartsWith("/-/v1/search?", StringComparison.Ordinal))
            {
                JsonObject found = new() { ["objects"] = new JsonArray(new JsonObject { ["package"] = Summary(Extra, "0.3.0", "Extra things") }), ["total"] = 1 };
                return exchange.ReplyAsync(200, "application/json", found.ToJsonString());
            }
            if (exchange.Path.StartsWith("/net.git/info/refs", StringComparison.Ordinal))
            {
                return exchange.ReplyAsync(200, "text/plain", $"{new string('1', 40)}\trefs/tags/v2.0.0\n");
            }
            JsonObject? document = exchange.Path switch
            {
                "/" + Kit => Document(Kit, "Kit", ("1.0.0", "2022.3"), ("2.0.0", "7000.0"), ("7001.0.0", "7001.0")),
                "/" + Extra => Document(Extra, "Extra", ("0.3.0", "7000.0")),
                _ => null,
            };
            return document is null ? exchange.ReplyAsync(404, "text/plain", "not found") : exchange.ReplyAsync(200, "application/json", document.ToJsonString());
        }

        private static JsonObject Summary(string name, string version, string description) =>
            new() { ["name"] = name, ["version"] = version, ["displayName"] = name, ["description"] = description };

        public static JsonObject Document(string name, string shown, params (string Version, string Unity)[] versions)
        {
            JsonObject each = [];
            foreach ((string version, string unity) in versions)
            {
                each[version] = new JsonObject { ["name"] = name, ["version"] = version, ["unity"] = unity, ["displayName"] = shown, ["description"] = $"{shown} {version}" };
            }
            return new JsonObject { ["name"] = name, ["dist-tags"] = new JsonObject { ["latest"] = versions[^1].Version }, ["versions"] = each };
        }
    }
}
