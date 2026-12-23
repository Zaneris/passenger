using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>One action whose shortcuts an imported keymap would change: what the preset gives it now, and what the file
/// gives it.</summary>
public sealed record KeymapImportChange(string Action, string[] Before, string[] After);

/// <summary>What to do with an imported action whose shortcuts the preset already gives: keep the preset's, take the
/// imported ones, or keep both.</summary>
public enum KeymapImportKeep
{
    Base,
    Imported,
    Both,
}

/// <summary>What importing a Rider or IntelliJ IDEA keymap would do: the preset its changes go over, the overrides those
/// changes are, each action whose shortcuts would change, each listed Rider action Passenger has no counterpart for, and
/// each shortcut the file wrote that Passenger has no notation for. <see cref="AsksPreset"/> where the parent is none of
/// Passenger's presets, so the person chooses which one the changes go over.</summary>
public sealed record KeymapImportPlan(
    KeymapPreset? Preset,
    bool AsksPreset,
    string? Parent,
    Dictionary<string, string[]> Overrides,
    IReadOnlyList<KeymapImportChange> Changes,
    IReadOnlyList<string> LeftOut,
    IReadOnlyList<string> Unreadable);

/// <summary>A Rider or IntelliJ IDEA keymap as Passenger would take it: the closest preset, and the file's listed changes
/// over that preset. A parent Passenger has no preset for asks which preset to put the changes over.</summary>
public static class KeymapImport
{
    /// <summary>The Passenger preset a Rider or IntelliJ IDEA keymap's parent is, or null where it is none of them.</summary>
    public static KeymapPreset? PresetOf(string? parent) => parent switch
    {
        "Visual Studio" or "Visual Studio OSX" => KeymapPreset.VisualStudio,
        "VSCode" or "VSCode OSX" => KeymapPreset.VSCode,
        "$default" or "Mac OS X 10.5+" => KeymapPreset.IntelliJ,
        "Emacs" => KeymapPreset.Emacs,
        _ => null,
    };

    /// <summary>The closest Passenger preset for <paramref name="file"/>: its parent's, or the first built-in parent of that
    /// parent that is one of them; null where none is, so the person chooses.</summary>
    public static KeymapPreset? Closest(IntelliJKeymap file)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        string? at = file.Parent;
        while (at is { Length: > 0 } && seen.Add(at))
        {
            if (PresetOf(at) is { } preset)
            {
                return preset;
            }
            at = file.BuiltInParents is { } parents && parents.TryGetValue(at, out string? next) ? next : null;
        }
        return null;
    }

    /// <summary>The plan for <paramref name="file"/>, over <paramref name="over"/> where the person chose a preset, else over
    /// the one its parent is.</summary>
    public static KeymapImportPlan Of(IntelliJKeymap file, KeymapPreset? over = null)
    {
        KeymapPreset? preset = over ?? Closest(file);
        IReadOnlyList<string> leftOut = LeftOut(file);
        if (preset is not { } chosen)
        {
            return new KeymapImportPlan(null, true, file.Parent, [], [], leftOut, file.Unreadable);
        }
        Keymap defaults = AppActions.Keymap(chosen, new Dictionary<string, string[]>());
        Dictionary<string, IntelliJKeymapAction> listed = [];
        foreach (IntelliJKeymapAction action in file.Effective ?? file.Actions)
        {
            listed[action.Id] = action;
        }
        Dictionary<string, string[]> overrides = [];
        List<KeymapImportChange> changes = [];
        foreach ((string[] ours, string[] riders) in RiderActionMap.Actions)
        {
            if (Imported(listed, riders) is not { } after)
            {
                continue;
            }
            foreach (string action in ours)
            {
                string[] before = ShortcutsOf(defaults, action);
                if (!before.ToHashSet(StringComparer.Ordinal).SetEquals(after))
                {
                    overrides[action] = after;
                    changes.Add(new KeymapImportChange(action, before, after));
                }
            }
        }
        return new KeymapImportPlan(chosen, false, file.Parent, overrides, changes, leftOut, file.Unreadable);
    }

    /// <summary>Each change whose action the preset already gives shortcuts, so the person chooses what to keep.</summary>
    public static IReadOnlyList<KeymapImportChange> Clashes(KeymapImportPlan plan) =>
        [.. plan.Changes.Where(change => change.Before.Length > 0)];

    /// <summary>The plan with each clash resolved as <paramref name="kept"/> says: the preset's shortcuts, the imported
    /// ones, or both. An action whose resolved shortcuts are the preset's is no longer a change.</summary>
    public static KeymapImportPlan With(KeymapImportPlan plan, IReadOnlyDictionary<string, KeymapImportKeep> kept)
    {
        Dictionary<string, string[]> overrides = new(plan.Overrides, StringComparer.Ordinal);
        List<KeymapImportChange> changes = [];
        foreach (KeymapImportChange change in plan.Changes)
        {
            string[] after = kept.TryGetValue(change.Action, out KeymapImportKeep keep)
                ? Resolved(change, keep)
                : change.After;
            if (change.Before.ToHashSet(StringComparer.Ordinal).SetEquals(after))
            {
                overrides.Remove(change.Action);
                continue;
            }
            overrides[change.Action] = after;
            changes.Add(change with { After = after });
        }
        return plan with { Overrides = overrides, Changes = changes };
    }

    /// <summary>These settings with the plan's preset chosen and that preset's shortcuts replaced by the plan's overrides;
    /// the other presets' shortcuts stay.</summary>
    public static AppSettings Applied(AppSettings settings, KeymapImportPlan plan)
    {
        if (plan.Preset is not { } preset)
        {
            return settings;
        }
        return (settings with { Keymap = preset }).WithOwnShortcuts(new Dictionary<string, string[]>(plan.Overrides, StringComparer.Ordinal));
    }

    /// <summary>The shortcuts the file gives a mapped row, the union of each listed Rider action's, or null where the file
    /// lists none of them.</summary>
    private static string[]? Imported(Dictionary<string, IntelliJKeymapAction> listed, string[] riders)
    {
        List<string> shortcuts = [];
        bool any = false;
        foreach (string rider in riders)
        {
            if (!listed.TryGetValue(rider, out IntelliJKeymapAction? action))
            {
                continue;
            }
            any = true;
            foreach (string shortcut in action.Shortcuts)
            {
                if (!shortcuts.Contains(shortcut, StringComparer.Ordinal))
                {
                    shortcuts.Add(shortcut);
                }
            }
        }
        return any ? [.. shortcuts] : null;
    }

    /// <summary>Each listed Rider action Passenger has no counterpart for.</summary>
    private static IReadOnlyList<string> LeftOut(IntelliJKeymap file)
    {
        HashSet<string> mapped = new(StringComparer.Ordinal);
        foreach ((string[] _, string[] riders) in RiderActionMap.Actions)
        {
            foreach (string rider in riders)
            {
                mapped.Add(rider);
            }
        }
        return [.. file.Actions.Select(a => a.Id).Where(id => !mapped.Contains(id)).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>An action's shortcuts in a keymap, keys then mouse, in the notation settings keep.</summary>
    private static string[] ShortcutsOf(Keymap keymap, string action) =>
        [.. keymap.ShortcutsFor(action).Select(s => s.Notation()), .. keymap.MouseShortcutsFor(action).Select(g => g.Notation())];

    /// <summary>The shortcuts a clash leaves: the preset's, the imported ones, or the preset's then any imported one it
    /// does not already have.</summary>
    private static string[] Resolved(KeymapImportChange change, KeymapImportKeep keep) => keep switch
    {
        KeymapImportKeep.Base => change.Before,
        KeymapImportKeep.Both => [.. change.Before, .. change.After.Where(shortcut => !change.Before.Contains(shortcut, StringComparer.Ordinal))],
        _ => change.After,
    };
}
