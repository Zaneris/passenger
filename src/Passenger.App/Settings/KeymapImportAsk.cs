using Avalonia.Controls;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>Asks the person for a Rider or IntelliJ IDEA keymap, which preset to put it over when its parent is none of
/// Passenger's, what to keep where an imported action already has shortcuts in that preset, and whether to import what
/// the preview lists. Null where they cancelled.</summary>
public static class KeymapImportAsk
{
    /// <summary>The plan the person agreed to import, or null where they cancelled.</summary>
    public static async Task<KeymapImportPlan?> AskAsync(Window owner, Func<string, Words> titleOf)
    {
        IReadOnlyList<FoundKeymap> found = await BackgroundWork.Run(JetBrainsKeymaps.Found);
        if (await new KeymapImportSourceDialog(found).ShowDialog<IntelliJKeymap?>(owner) is not { } file)
        {
            return null;
        }
        KeymapImportPlan plan = KeymapImport.Of(file);
        if (plan.AsksPreset)
        {
            if (await new KeymapImportPresetDialog(file.Parent).ShowDialog<KeymapPreset?>(owner) is not { } preset)
            {
                return null;
            }
            plan = KeymapImport.Of(file, preset);
        }
        if (await ResolvedAsync(owner, plan, titleOf) is not { } resolved)
        {
            return null;
        }
        return await new KeymapImportPreviewDialog(file, resolved, titleOf).ShowDialog<bool>(owner) ? resolved : null;
    }

    /// <summary>The plan with each clash resolved, or null where the person cancelled.</summary>
    private static async Task<KeymapImportPlan?> ResolvedAsync(Window owner, KeymapImportPlan plan, Func<string, Words> titleOf)
    {
        if (plan.Preset is not { } preset)
        {
            return plan;
        }
        Dictionary<string, KeymapImportKeep> kept = new(StringComparer.Ordinal);
        KeymapImportKeep? all = null;
        foreach (KeymapImportChange clash in KeymapImport.Clashes(plan))
        {
            if (all is { } chosen)
            {
                kept[clash.Action] = chosen;
                continue;
            }
            if (await new KeymapImportClashDialog(clash, titleOf(clash.Action), preset).ShowDialog<KeymapImportClashAnswer?>(owner) is not { } answer)
            {
                return null;
            }
            kept[clash.Action] = answer.Keep;
            if (answer.ForAll)
            {
                all = answer.Keep;
            }
        }
        return KeymapImport.With(plan, kept);
    }
}
