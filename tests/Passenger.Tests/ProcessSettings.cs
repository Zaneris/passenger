using Avalonia;
using Avalonia.Styling;
using Passenger.App;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>The settings in force for the whole process, which outlive the window that chose them: the keymap, the language,
/// dark or light, the theme, the fonts and sizes, the wheel, the logs' switches and the container engine. A window test
/// leaves them as the run began with them (<see cref="TestsLeaveNothingBehindAttribute"/>), or the next test's keys run
/// other actions, or none, and its words and colours are another's.</summary>
internal static class ProcessSettings
{
    /// <summary>The dark or light and the language the run began with, read before its first window test.</summary>
    private static (ThemeVariant? Variant, UiLanguage Language)? began;

    /// <summary>The settings of the test's windows as each closed.</summary>
    private static readonly List<AppSettings> Closed = [];

    /// <summary>A window test begins, with no window's settings to put back.</summary>
    public static void Begin()
    {
        began ??= (Application.Current!.RequestedThemeVariant, UiLanguage.InForce);
        Closed.Clear();
    }

    /// <summary>A window closed with these settings, what they changed for the process still in force.</summary>
    public static void WindowClosed(AppSettings with) => Closed.Add(with);

    /// <summary>Puts back what the test's windows and the test itself left in force, its windows closed.</summary>
    public static void PutBack()
    {
        foreach (AppSettings left in Closed)
        {
            // As a person setting each back to its default does: what the window left at its default is not touched.
            using SettingsStore store = SettingsStore.Unkept(left);
            store.Update(_ => new AppSettings());
        }
        Closed.Clear();
        PutKeymapBack();
        if (began is not { } run)
        {
            return;
        }
        if (Application.Current!.RequestedThemeVariant != run.Variant)
        {
            Themes.UseVariant(Application.Current, run.Variant ?? ThemeVariant.Default);
        }
        UiLanguage.Put(run.Language);
    }

    /// <summary>Puts the platform's keymap in force with no shortcut of a person's over it, for the next test or a flow's next step.</summary>
    public static void PutKeymapBack()
    {
        KeymapPreset platforms = new AppSettings().Keymap;
        if (AppActions.Preset != platforms || AppActions.UserShortcuts.Count > 0)
        {
            AppActions.Choose(platforms, new Dictionary<string, string[]>());
        }
    }
}
