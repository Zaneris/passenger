using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Avalonia.Controls;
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
                "com.example.net": "https://github.com/example/net.git#v2.0.0",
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
                "com.example.net": { "version": "https://github.com/example/net.git#v2.0.0", "depth": 0, "source": "git", "dependencies": {} },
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
            Assert.Equal(["com.example.core 1.0.0 Registry brought", "com.example.kit 1.0.0 Registry", "com.example.net https://github.com/example/net.git#v2.0.0 Git",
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
            Ui.ClickButton(window.AskingTrust!, WorkspaceTrustDialog.Untrusted);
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
    /// Unity 7001, com.example.extra at 0.3.0 its search finds, each path asked recorded.</summary>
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

        private static JsonObject Document(string name, string shown, params (string Version, string Unity)[] versions)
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
