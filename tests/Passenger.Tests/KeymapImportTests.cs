using Passenger.App;
using Passenger.App.Settings;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>A Rider or IntelliJ IDEA keymap as Passenger would take it: a known parent names the preset, an unknown one asks,
/// a listed action's shortcuts become overrides where they differ from the preset, an action listed with none unbinds it,
/// several Rider actions mapping to one of Passenger's take the union of those the file lists, one Rider action mapping to
/// several of Passenger's gives each the same shortcuts, a listed Rider action with no counterpart is left out, and an
/// action the preset already maps keeps the base, the imported, or both as chosen.</summary>
public sealed class KeymapImportTests
{
    /// <summary>A parent Passenger has a preset for names that preset; one it has none for asks.</summary>
    [Fact]
    public void A_known_parent_names_the_preset_and_an_unknown_one_asks()
    {
        Assert.Equal(KeymapPreset.IntelliJ, KeymapImport.PresetOf("Mac OS X 10.5+"));
        Assert.Equal(KeymapPreset.IntelliJ, KeymapImport.PresetOf("$default"));
        Assert.Equal(KeymapPreset.VisualStudio, KeymapImport.PresetOf("Visual Studio"));
        Assert.Equal(KeymapPreset.VisualStudio, KeymapImport.PresetOf("Visual Studio OSX"));
        Assert.Equal(KeymapPreset.VSCode, KeymapImport.PresetOf("VSCode"));
        Assert.Equal(KeymapPreset.VSCode, KeymapImport.PresetOf("VSCode OSX"));
        Assert.Equal(KeymapPreset.Emacs, KeymapImport.PresetOf("Emacs"));
        Assert.Null(KeymapImport.PresetOf("ReSharper OSX"));
        Assert.Null(KeymapImport.PresetOf("Visual Studio 2022"));
        KeymapImportPlan asked = KeymapImport.Of(File("Copy", "ReSharper OSX",
            new IntelliJKeymapAction("GotoAction", ["meta shift A"])));
        Assert.True(asked.AsksPreset, "A keymap whose parent is none of Passenger's presets was taken without asking which preset to put it over");
        Assert.Null(asked.Preset);
        Assert.Empty(asked.Overrides);
        KeymapImportPlan chosen = KeymapImport.Of(File("Copy", "ReSharper OSX",
            new IntelliJKeymapAction("GotoAction", ["meta alt shift F24"])), KeymapPreset.VisualStudio);
        Assert.False(chosen.AsksPreset);
        Assert.Equal(KeymapPreset.VisualStudio, chosen.Preset);
    }

    /// <summary>A listed action whose shortcuts differ from the preset becomes an override; one whose shortcuts are the
    /// preset's does not; an unlisted action stays as the preset has it.</summary>
    [Fact]
    public void A_listed_change_becomes_an_override_and_an_unlisted_action_stays()
    {
        Keymap defaults = AppActions.Keymap(KeymapPreset.IntelliJ, new Dictionary<string, string[]>());
        string[] current = ShortcutsOf(defaults, AppActions.FindAction);
        KeymapImportPlan same = KeymapImport.Of(File("Same", "Mac OS X 10.5+",
            new IntelliJKeymapAction("GotoAction", current)));
        Assert.False(same.Overrides.ContainsKey(AppActions.FindAction),
            "A listed action whose shortcuts are the preset's was kept as an override");
        KeymapImportPlan changed = KeymapImport.Of(File("Changed", "Mac OS X 10.5+",
            new IntelliJKeymapAction("GotoAction", ["meta alt shift F24"])));
        Assert.Equal(KeymapPreset.IntelliJ, changed.Preset);
        Assert.Equal(["meta alt shift F24"], changed.Overrides[AppActions.FindAction]);
        Assert.Contains(changed.Changes, c => c.Action == AppActions.FindAction && c.After.SequenceEqual(["meta alt shift F24"]));
        Assert.False(changed.Overrides.ContainsKey(AppActions.Save),
            "An action the file does not list was overridden");
    }

    /// <summary>An action listed with no shortcuts is unbound.</summary>
    [Fact]
    public void An_action_listed_with_no_shortcuts_is_unbound()
    {
        KeymapImportPlan plan = KeymapImport.Of(File("Unbound", "$default",
            new IntelliJKeymapAction("GotoAction", [])));
        Assert.Empty(plan.Overrides[AppActions.FindAction]);
        Assert.Contains(plan.Changes, c => c.Action == AppActions.FindAction && c.After.Length == 0);
    }

    /// <summary>Several Rider actions mapping to one of Passenger's take the union of those the file lists; one Rider action
    /// mapping to several of Passenger's gives each the same shortcuts.</summary>
    [Fact]
    public void Mapped_actions_take_the_union_of_listed_Rider_ids_and_share_one_Rider_ids_shortcuts()
    {
        KeymapImportPlan union = KeymapImport.Of(File("Union", "$default",
            new IntelliJKeymapAction("$Delete", ["meta alt shift F24"]),
            new IntelliJKeymapAction("EditorDelete", ["meta alt shift F23"])));
        Assert.Equal(["meta alt shift F24", "meta alt shift F23"], union.Overrides[EditorActions.Delete]);
        KeymapImportPlan shared = KeymapImport.Of(File("Shared", "$default",
            new IntelliJKeymapAction("CommentByLineComment", ["meta alt shift F24"])));
        Assert.Equal(["meta alt shift F24"], shared.Overrides[EditorActions.ToggleLineComment]);
        Assert.Equal(["meta alt shift F24"], shared.Overrides[EditorActions.Comment]);
        Assert.Equal(["meta alt shift F24"], shared.Overrides[EditorActions.Uncomment]);
    }

    /// <summary>A listed Rider action Passenger has no counterpart for is left out, and the file's unreadable shortcuts stay
    /// with the plan.</summary>
    [Fact]
    public void A_Rider_action_with_no_counterpart_is_left_out()
    {
        IntelliJKeymap file = new("Left", "$default",
            [new IntelliJKeymapAction("GotoAction", ["meta alt shift F24"]), new IntelliJKeymapAction("SomePluginAction", ["meta P"])],
            ["GotoAction: odd"]);
        KeymapImportPlan plan = KeymapImport.Of(file);
        Assert.Equal(["SomePluginAction"], plan.LeftOut);
        Assert.Equal(["GotoAction: odd"], plan.Unreadable);
        Assert.False(plan.Overrides.ContainsKey("SomePluginAction"));
    }

    /// <summary>Rider's Build Solution action is taken as Build, so a custom keymap that binds Cmd+Shift+B there puts it
    /// over the preset.</summary>
    [Fact]
    public void Build_takes_Rider_Build_Solution_and_puts_its_shortcut_over_the_preset()
    {
        KeymapImportPlan plan = KeymapImport.Of(File("IntelliJ copy", "Mac OS X 10.5+",
            new IntelliJKeymapAction("BuildWholeSolutionAction", ["meta shift B"])));
        Assert.Equal(KeymapPreset.IntelliJ, plan.Preset);
        Assert.Equal(["meta shift B"], plan.Overrides[AppActions.Build]);
        Assert.DoesNotContain("BuildWholeSolutionAction", plan.LeftOut);
    }

    /// <summary>A built-in parent Passenger has no preset for still names the closest one, and the shortcuts that parent
    /// gives an action the file does not list go over the preset the person puts them over.</summary>
    [Fact]
    public void A_built_in_parent_names_the_closest_preset_and_its_unlisted_shortcuts_go_over_the_chosen_one()
    {
        IntelliJKeymap file = new("ReSharper copy", "ReSharper OSX",
            [new IntelliJKeymapAction("GotoAction", ["meta alt shift F24"])], [],
            Effective:
            [
                new IntelliJKeymapAction("GotoAction", ["meta alt shift F24"]),
                new IntelliJKeymapAction("BuildSolutionAction", ["meta shift B"]),
            ],
            BuiltInParents: new Dictionary<string, string> { ["ReSharper OSX"] = "Visual Studio OSX" });
        Assert.Equal(KeymapPreset.VisualStudio, KeymapImport.Closest(file));
        KeymapImportPlan overIntelliJ = KeymapImport.Of(file, KeymapPreset.IntelliJ);
        Assert.Equal(["meta shift B"], overIntelliJ.Overrides[AppActions.Build]);
        Assert.Equal(["meta alt shift F24"], overIntelliJ.Overrides[AppActions.FindAction]);
    }

    /// <summary>An imported action the preset already gives shortcuts is a clash; keeping the base drops the change,
    /// keeping the imported takes the file's, and keeping both unions them.</summary>
    [Fact]
    public void A_clash_keeps_the_base_the_imported_or_both()
    {
        KeymapImportPlan plan = KeymapImport.Of(File("Changed", "Mac OS X 10.5+",
            new IntelliJKeymapAction("GotoAction", ["meta alt shift F24"])));
        KeymapImportChange clash = Assert.Single(KeymapImport.Clashes(plan));
        Assert.Equal(AppActions.FindAction, clash.Action);
        Assert.NotEmpty(clash.Before);
        KeymapImportPlan keptBase = KeymapImport.With(plan, new Dictionary<string, KeymapImportKeep> { [AppActions.FindAction] = KeymapImportKeep.Base });
        Assert.False(keptBase.Overrides.ContainsKey(AppActions.FindAction),
            "Keeping the base left the imported shortcuts as an override");
        Assert.Empty(keptBase.Changes);
        KeymapImportPlan keptImported = KeymapImport.With(plan, new Dictionary<string, KeymapImportKeep> { [AppActions.FindAction] = KeymapImportKeep.Imported });
        Assert.Equal(["meta alt shift F24"], keptImported.Overrides[AppActions.FindAction]);
        KeymapImportPlan keptBoth = KeymapImport.With(plan, new Dictionary<string, KeymapImportKeep> { [AppActions.FindAction] = KeymapImportKeep.Both });
        Assert.Equal([.. clash.Before, "meta alt shift F24"], keptBoth.Overrides[AppActions.FindAction]);
    }

    /// <summary>Applying a plan chooses its preset and replaces that preset's shortcuts with the plan's overrides; another
    /// preset's shortcuts stay.</summary>
    [Fact]
    public void Applying_a_plan_chooses_its_preset_and_replaces_that_presets_shortcuts()
    {
        AppSettings before = new AppSettings() with
        {
            Keymap = KeymapPreset.VisualStudio,
            Shortcuts = new Dictionary<string, string[]> { [AppActions.FindAction] = ["meta alt shift F23"] },
            IntelliJShortcuts = new Dictionary<string, string[]> { [AppActions.Save] = ["meta alt shift F22"] },
        };
        KeymapImportPlan plan = KeymapImport.Of(File("Changed", "Mac OS X 10.5+",
            new IntelliJKeymapAction("GotoAction", ["meta alt shift F24"])));
        AppSettings after = KeymapImport.Applied(before, plan);
        Assert.Equal(KeymapPreset.IntelliJ, after.Keymap);
        Assert.Equal(["meta alt shift F24"], after.IntelliJShortcuts[AppActions.FindAction]);
        Assert.False(after.IntelliJShortcuts.ContainsKey(AppActions.Save),
            "A shortcut the IntelliJ IDEA keymap had before the import was kept");
        Assert.Equal(["meta alt shift F23"], after.Shortcuts[AppActions.FindAction]);
    }

    private static IntelliJKeymap File(string name, string parent, params IntelliJKeymapAction[] actions) =>
        new(name, parent, actions, []);

    private static string[] ShortcutsOf(Keymap keymap, string action) =>
        [.. keymap.ShortcutsFor(action).Select(s => s.Notation()), .. keymap.MouseShortcutsFor(action).Select(g => g.Notation())];
}
