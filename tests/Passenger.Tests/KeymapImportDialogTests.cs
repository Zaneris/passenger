using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>Importing a Rider or IntelliJ IDEA keymap as a person meets it: the keymaps found listed, a chosen one's
/// preview listing what would change and what has no counterpart, Import putting the plan in the person's hands, Cancel
/// leaving the keymap as it was, an unknown parent asking which preset to put the changes over, a clash asking what to
/// keep, and a file that is no keymap refused.</summary>
public sealed class KeymapImportDialogTests : IDisposable
{
    private readonly string folder = TestFolders.Create("keymap-import-");
    private readonly string jetbrains = TestFolders.Create("keymap-import-jetbrains-");
    private readonly string? kept = Environment.GetEnvironmentVariable(JetBrainsKeymaps.Variable);

    public KeymapImportDialogTests() => Environment.SetEnvironmentVariable(JetBrainsKeymaps.Variable, jetbrains);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(JetBrainsKeymaps.Variable, kept);
        TestFolders.Delete(folder);
        TestFolders.Delete(jetbrains);
    }

    /// <summary>The Import Keymap dialog lists every custom keymap found, not only the one a product has active.</summary>
    [AvaloniaFact]
    public void The_source_dialog_lists_every_custom_keymap_found()
    {
        WriteKeymap("Rider2026.3", "IntelliJ copy", "Mac OS X 10.5+", ("GotoAction", "meta A"));
        WriteKeymap("Rider2026.3", "Visual Studio copy", "Visual Studio OSX", ("GotoAction", "meta B"));
        WriteKeymap("IntelliJIdea2026.3", "Mine", "$default", ("GotoAction", "meta C"));
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Task<KeymapImportPlan?> asking = KeymapImportAsk.AskAsync(window, TitleOf(window));
            KeymapImportSourceDialog source = Opened<KeymapImportSourceDialog>(window);
            string[] names = [.. source.Keymaps.Items.OfType<FoundKeymap>().Select(k => k.Keymap.Name)];
            Assert.Equal(3, names.Length);
            Assert.Contains("IntelliJ copy", names);
            Assert.Contains("Visual Studio copy", names);
            Assert.Contains("Mine", names);
            Ui.Click(Cancel(source));
            Assert.Null(Ui.Await(asking, "the import to be cancelled"));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A found keymap's preview lists the change and the Rider action with no counterpart; Cancel imports nothing;
    /// Import gives the plan, which applied chooses the preset and puts the change over it.</summary>
    [AvaloniaFact]
    public void A_found_keymaps_preview_lists_what_would_change_and_Import_gives_the_plan()
    {
        WriteKeymap("Rider2026.3", "IntelliJ copy", "Mac OS X 10.5+",
            ("GotoAction", "meta alt shift F24"), ("SomePluginAction", "meta P"));
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            KeymapImportPlan? cancelled = Ask(window, preview =>
            {
                Assert.Contains(AppActions.FindAction, preview.Changes);
                Assert.Contains("SomePluginAction", preview.LeftOut);
                Ui.Click(Cancel(preview));
            });
            Assert.Null(cancelled);
            Assert.Equal(KeymapPreset.VisualStudio, window.Settings.Keymap);

            KeymapImportPlan? plan = Ask(window, preview => Ui.Click(Import(preview)));
            Assert.NotNull(plan);
            Assert.Equal(KeymapPreset.IntelliJ, plan.Preset);
            window.ApplySettings(KeymapImport.Applied(window.Settings, plan));
            Assert.Equal(KeymapPreset.IntelliJ, window.Settings.Keymap);
            Assert.Equal(["meta alt shift F24"], window.Settings.IntelliJShortcuts[AppActions.FindAction]);
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    /// <summary>A keymap whose parent is none of Passenger's asks which preset to put its changes over.</summary>
    [AvaloniaFact]
    public void An_unknown_parent_asks_which_preset_to_put_the_changes_over()
    {
        WriteKeymap("Rider2026.3", "ReSharper copy", "ReSharper OSX", ("GotoAction", "meta alt shift F24"));
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Task<KeymapImportPlan?> asking = KeymapImportAsk.AskAsync(window, TitleOf(window));
            KeymapImportSourceDialog source = Opened<KeymapImportSourceDialog>(window);
            Ui.Click(Default(source));
            KeymapImportPresetDialog presets = Opened<KeymapImportPresetDialog>(window);
            presets.Presets.SelectedIndex = Array.IndexOf(SettingsDialog.KeymapChoices, KeymapPreset.VisualStudio);
            Ui.Click(Default(presets));
            KeepImported(window);
            KeymapImportPreviewDialog preview = Opened<KeymapImportPreviewDialog>(window);
            Assert.Contains(AppActions.FindAction, preview.Changes);
            Ui.Click(Import(preview));
            KeymapImportPlan? plan = Ui.Await(asking, "the import to finish");
            Assert.Equal(KeymapPreset.VisualStudio, plan?.Preset);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Import Keymap on Settings' Keymap page puts the plan over the working copy; Cancel discards it, OK keeps
    /// it.</summary>
    [AvaloniaFact]
    public void Import_Keymap_on_Settings_puts_the_plan_over_the_working_copy_until_OK()
    {
        WriteKeymap("Rider2026.3", "IntelliJ copy", "Mac OS X 10.5+", ("GotoAction", "meta alt shift F24"));
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            SettingsDialog settings = Settings(window);
            Ui.Click(settings.ImportKeymap);
            KeymapImportSourceDialog source = Opened<KeymapImportSourceDialog>(settings);
            Ui.Click(Default(source));
            KeepImported(settings);
            Ui.Click(Import(Opened<KeymapImportPreviewDialog>(settings)));
            Ui.Settle();
            Assert.Equal(KeymapPreset.IntelliJ, settings.Working.Keymap);
            Assert.Equal(["meta alt shift F24"], settings.Working.IntelliJShortcuts[AppActions.FindAction]);
            Assert.Equal(KeymapPreset.VisualStudio, window.Settings.Keymap);
            Ui.Click(Cancel(settings));
            Ui.Settle();
            Assert.Equal(KeymapPreset.VisualStudio, window.Settings.Keymap);

            settings = Settings(window);
            Ui.Click(settings.ImportKeymap);
            source = Opened<KeymapImportSourceDialog>(settings);
            Ui.Click(Default(source));
            KeepImported(settings);
            Ui.Click(Import(Opened<KeymapImportPreviewDialog>(settings)));
            Ui.Settle();
            Ui.Click(Default(settings));
            Ui.Settle();
            Assert.Equal(KeymapPreset.IntelliJ, window.Settings.Keymap);
            Assert.Equal(["meta alt shift F24"], window.Settings.IntelliJShortcuts[AppActions.FindAction]);
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    /// <summary>A picked file that is no keymap is refused and the source dialog stays open.</summary>
    [AvaloniaFact]
    public void A_picked_file_that_is_no_keymap_is_refused()
    {
        string path = Path.Combine(folder, "notes.xml");
        File.WriteAllText(path, "<html />");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Task<KeymapImportPlan?> asking = KeymapImportAsk.AskAsync(window, TitleOf(window));
            KeymapImportSourceDialog source = Opened<KeymapImportSourceDialog>(window);
            Ui.Await(source.TakeAsync(path), "the refused file to be read");
            Assert.True(source.IsVisible, "A file that is no keymap closed the Import Keymap dialog");
            Ui.Click(Cancel(source));
            Assert.Null(Ui.Await(asking, "the import to be cancelled"));
        }
        finally
        {
            window.Close();
        }
    }

    private KeymapImportPlan? Ask(MainWindow window, Action<KeymapImportPreviewDialog> answer)
    {
        Task<KeymapImportPlan?> asking = KeymapImportAsk.AskAsync(window, TitleOf(window));
        KeymapImportSourceDialog source = Opened<KeymapImportSourceDialog>(window);
        Assert.True(source.Keymaps.ItemCount > 0, "The Import Keymap dialog listed none of the keymaps found");
        Ui.Click(Default(source));
        KeepImported(window);
        answer(Opened<KeymapImportPreviewDialog>(window));
        return Ui.Await(asking, "the import to finish");
    }

    /// <summary>An imported action the preset already maps asks what to keep; Keep Both unions the shortcuts, and For all
    /// remaining takes that choice for the next clash without asking again.</summary>
    [AvaloniaFact]
    public void A_clash_asks_what_to_keep_and_For_all_takes_that_choice_for_the_rest()
    {
        WriteKeymap("Rider2026.3", "IntelliJ copy", "Mac OS X 10.5+",
            ("GotoAction", "meta alt shift F24"), ("SaveAll", "meta alt shift F23"));
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Task<KeymapImportPlan?> asking = KeymapImportAsk.AskAsync(window, TitleOf(window));
            KeymapImportSourceDialog source = Opened<KeymapImportSourceDialog>(window);
            Ui.Click(Default(source));
            KeymapImportClashDialog first = Opened<KeymapImportClashDialog>(window);
            Assert.Contains(first.Action, (string[])[AppActions.SaveAll, AppActions.FindAction]);
            Ui.Click(first.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "ClashForAll"));
            Ui.Click(first.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "KeepBoth"));
            KeymapImportPreviewDialog preview = Opened<KeymapImportPreviewDialog>(window);
            Assert.Contains(AppActions.FindAction, preview.Changes);
            Assert.Contains(AppActions.SaveAll, preview.Changes);
            Ui.Click(Import(preview));
            KeymapImportPlan? plan = Ui.Await(asking, "the import to finish");
            Assert.NotNull(plan);
            Keymap defaults = AppActions.Keymap(KeymapPreset.IntelliJ, new Dictionary<string, string[]>());
            Assert.Equal([.. ShortcutsOf(defaults, AppActions.FindAction), "meta alt shift F24"], plan.Overrides[AppActions.FindAction]);
            Assert.Equal([.. ShortcutsOf(defaults, AppActions.SaveAll), "meta alt shift F23"], plan.Overrides[AppActions.SaveAll]);
        }
        finally
        {
            window.Close();
        }
    }

    private void WriteKeymap(string product, string name, string parent, params (string Id, string Shortcut)[] actions)
    {
        string folder = Path.Combine(jetbrains, product, "keymaps");
        Directory.CreateDirectory(folder);
        string listed = string.Join("", actions.Select(a =>
            $"<action id=\"{a.Id}\"><keyboard-shortcut first-keystroke=\"{a.Shortcut}\" /></action>"));
        File.WriteAllText(Path.Combine(folder, $"{name}.xml"), $"<keymap version=\"1\" name=\"{name}\" parent=\"{parent}\">{listed}</keymap>");
    }

    private static Func<string, Words> TitleOf(MainWindow window) => id => window.Actions[id]?.Title ?? Words.Verbatim(id);

    private static T Opened<T>(Window owner) where T : Window
    {
        Ui.WaitFor(() => owner.OwnedWindows.OfType<T>().Any(w => w.IsVisible), $"{typeof(T).Name} to open");
        return DialogButtonsTests.Check(owner.OwnedWindows.OfType<T>().Single(w => w.IsVisible));
    }

    private static Button Default(Window dialog) => dialog.GetVisualDescendants().OfType<Button>().First(b => b.IsDefault);

    private static Button Cancel(Window dialog) => dialog.GetVisualDescendants().OfType<Button>().First(b => b.IsCancel);

    private static Button Import(Window dialog) => dialog.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ImportKeymap");

    private static void KeepImported(Window owner)
    {
        while (true)
        {
            Ui.Settle();
            if (owner.OwnedWindows.OfType<KeymapImportPreviewDialog>().Any(w => w.IsVisible))
            {
                return;
            }
            KeymapImportClashDialog clash = Opened<KeymapImportClashDialog>(owner);
            Ui.Click(clash.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "KeepImported"));
        }
    }

    private static string[] ShortcutsOf(Keymap keymap, string action) =>
        [.. keymap.ShortcutsFor(action).Select(s => s.Notation()), .. keymap.MouseShortcutsFor(action).Select(g => g.Notation())];

    private static SettingsDialog Settings(MainWindow window)
    {
        Ui.Run(window, AppActions.ShowSettings);
        Ui.WaitFor(() => window.OwnedWindows.OfType<SettingsDialog>().Any(), "Settings to open");
        SettingsDialog dialog = window.OwnedWindows.OfType<SettingsDialog>().Single();
        Ui.Settle();
        dialog.Page = SettingsDialog.KeymapPage;
        Ui.Settle();
        return dialog;
    }
}
