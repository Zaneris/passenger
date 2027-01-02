using System.Globalization;
using System.Runtime.InteropServices;

namespace Passenger.WinFormsDesigner;

/// <summary>What GNOME's settings say of a title bar: the font, which is that of its programs in bold (font-name, and not titlebar-font, which its frames pass over), and which buttons it has on each side.
/// Where there is no GNOME, or its settings have another form, it is as Ubuntu has it.</summary>
internal static partial class GnomeSettings
{
    private const string Gio = "libgio-2.0.so.0", Fontconfig = "libfontconfig.so.1";

    /// <summary>The family fontconfig has in the place of the one asked for, where that isn't installed, as what GNOME draws goes by the same, and its height in points; null where nobody says.</summary>
    public static (string Family, float Points)? Font { get; } = AskFont();

    /// <summary>The buttons at the left and at the right, each in their order; GNOME alone has a close only, and Ubuntu all three at the right.</summary>
    public static (string[] Left, string[] Right) Buttons { get; } = AskButtons();

    private static (string[] Left, string[] Right) AskButtons()
    {
        string[] sides = (Asked("org.gnome.desktop.wm.preferences", "button-layout") ?? ":minimize,maximize,close").Split(':');
        return (sides[0].Split(','), sides.Length > 1 ? sides[1].Split(',') : []);
    }

    private static (string Family, float Points)? AskFont()
    {
        string asked = Asked("org.gnome.desktop.interface", "font-name") ?? string.Empty;
        int size = asked.LastIndexOf(' ');
        return size > 0 && float.TryParse(asked.AsSpan(size + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float points) && points is > 4 and < 60 && Installed(Family(asked[..size])) is { } family ? (family, points) : null;
    }

    private static string? Asked(string settings, string key)
    {
        if (!OperatingSystem.IsLinux())
        {
            return null;
        }
        try
        {
            // GLib ends the program that asks for settings nobody has described, so that is looked at first.
            nint source = g_settings_schema_source_get_default(), schema = source == 0 ? 0 : g_settings_schema_source_lookup(source, settings, 1);
            if (schema == 0 || g_settings_schema_has_key(schema, key) == 0)
            {
                return null;
            }
            nint text = g_settings_get_string(g_settings_new(settings), key);
            string? asked = Marshal.PtrToStringUTF8(text);
            g_free(text);
            return asked;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    /// <summary>The family without its weight, as Pango writes the two together.</summary>
    private static string Family(string named)
    {
        const string Bold = " Bold";
        return named.EndsWith(Bold, StringComparison.OrdinalIgnoreCase) ? named[..^Bold.Length] : named;
    }

    private static string? Installed(string family)
    {
        const int Pattern = 0, Found = 0;
        nint asked = FcNameParse(family.Replace("-", "\\-", StringComparison.Ordinal) + ":bold");
        if (asked == 0)
        {
            return null;
        }
        FcConfigSubstitute(0, asked, Pattern);
        FcDefaultSubstitute(asked);
        nint found = FcFontMatch(0, asked, out _);
        FcPatternDestroy(asked);
        string? name = found != 0 && FcPatternGetString(found, "family", 0, out nint held) == Found ? Marshal.PtrToStringUTF8(held) : null;
        if (found != 0)
        {
            FcPatternDestroy(found);
        }
        return name;
    }

    [LibraryImport(Gio)]
    private static partial nint g_settings_schema_source_get_default();

    [LibraryImport(Gio, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint g_settings_schema_source_lookup(nint source, string schema, int above);

    [LibraryImport(Gio, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int g_settings_schema_has_key(nint schema, string key);

    [LibraryImport(Gio, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint g_settings_new(string schema);

    [LibraryImport(Gio, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint g_settings_get_string(nint settings, string key);

    [LibraryImport("libglib-2.0.so.0")]
    private static partial void g_free(nint held);

    [LibraryImport(Fontconfig, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint FcNameParse(string name);

    [LibraryImport(Fontconfig)]
    private static partial int FcConfigSubstitute(nint config, nint pattern, int kind);

    [LibraryImport(Fontconfig)]
    private static partial void FcDefaultSubstitute(nint pattern);

    [LibraryImport(Fontconfig)]
    private static partial nint FcFontMatch(nint config, nint pattern, out int result);

    [LibraryImport(Fontconfig, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int FcPatternGetString(nint pattern, string name, int which, out nint value);

    [LibraryImport(Fontconfig)]
    private static partial void FcPatternDestroy(nint pattern);
}
