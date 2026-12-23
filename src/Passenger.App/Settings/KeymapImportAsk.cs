using Avalonia.Controls;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>Asks the person for a Rider or IntelliJ IDEA keymap, which preset to put it over when its parent is none of
/// Passenger's, and whether to import what the preview lists. Null where they cancelled.</summary>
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
        return await new KeymapImportPreviewDialog(file, plan, titleOf).ShowDialog<bool>(owner) ? plan : null;
    }
}
