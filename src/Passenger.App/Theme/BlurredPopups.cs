using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Passenger.App;

/// <summary>Popups on a desktop that blurs what is behind a window wherever the window is see-through, as Hyprland does
/// (#3818): the room a popup's shadow is drawn in would stand round it as a blurred frame, and its rounded corners as four
/// blurred bits. So there every popup, a menu, a tip, a drop-down's list and a card alike, is its square frame alone, by
/// the tokens they all draw it from, laid over every theme's.</summary>
public static class BlurredPopups
{
    /// <summary>What Hyprland gives every program it starts, naming its own instance.</summary>
    public const string HyprlandVariable = "HYPRLAND_INSTANCE_SIGNATURE";

    private static readonly (string Key, object Plain)[] Tokens =
    [
        (TokenKeys.PopupShadow, new BoxShadows(default)),
        (TokenKeys.MenuShadowRoom, default(Thickness)),
        (TokenKeys.PopupShadowRoom, default(Thickness)),
        (TokenKeys.PopupRadius, default(CornerRadius)),
    ];

    /// <summary>Puts popups' plain frames in force under Hyprland, told by its variable's value, and the theme's elsewhere.</summary>
    public static void Follow(Application app, string? hyprland)
    {
        foreach ((string key, object plain) in Tokens)
        {
            if (string.IsNullOrEmpty(hyprland))
            {
                app.Resources.Remove(key);
            }
            else
            {
                app.Resources[key] = plain;
            }
        }
    }
}
