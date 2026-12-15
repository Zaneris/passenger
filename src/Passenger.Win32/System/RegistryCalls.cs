namespace Passenger.Win32;

/// <summary>advapi32's registry, which holds next to nothing: no key opens but those every registry has and the one Windows
/// keeps a link's colors in, and none is made.</summary>
[Answers(Failed = NotFound)]
internal static unsafe class RegistryCalls
{
    private const int Ok = 0, NotFound = 2, Denied = 5, MoreData = 234, NoMore = 259;

    /// <summary>HKEY_CURRENT_USER, and the key below it a link's colors are in, opened.</summary>
    private const uint Person = 0x80000001, Links = 0x70000001;

    private const string LinksName = @"Software\Microsoft\Internet Explorer\Settings";

    /// <summary>A link's colors as Windows has them from its installation, by the names Windows Forms' links ask for.</summary>
    private static readonly Dictionary<string, string> LinkColors = new(StringComparer.OrdinalIgnoreCase) { ["Anchor Color"] = "0,0,255", ["Anchor Color Visited"] = "128,0,128" };

    /// <summary>The first of the keys every registry has (HKEY_CLASSES_ROOT), which the others follow.</summary>
    private const uint First = 0x80000000, Count = 10;

    private static bool IsRoot(nint key) => (uint)key - First < Count;

    public static int RegCloseKey(nint key) => Ok;

    public static int RegFlushKey(nint key) => Ok;

    /// <summary>One of the roots again where no key below it is named, or the links' own.</summary>
    public static int RegOpenKeyExW(nint key, char* name, int options, int access, nint* made)
    {
        string below = name == null ? string.Empty : new string(name);
        *made = !IsRoot(key) ? 0 : below.Length == 0 ? key : (uint)key == Person && string.Equals(below, LinksName, StringComparison.OrdinalIgnoreCase) ? (nint)Links : 0;
        return *made == 0 ? NotFound : Ok;
    }

    [Same]
    public static int RegCreateKeyExW(nint key, char* name, int reserved, char* className, int options, int access, void* security, nint* made, int* how)
    {
        *made = 0;
        return Denied;
    }

    public static int RegConnectRegistryW(char* machine, nint key, nint* made)
    {
        *made = 0;
        return Denied;
    }

    public static int RegDeleteKeyExW(nint key, char* name, int access, int reserved) => NotFound;

    public static int RegDeleteTreeW(nint key, char* name) => NotFound;

    public static int RegDeleteValueW(nint key, char* name) => NotFound;

    public static int RegQueryValueExW(nint key, char* name, int* reserved, int* kind, byte* data, uint* length)
    {
        const int Text = 1;
        if ((uint)key != Links || name == null || !LinkColors.TryGetValue(new string(name), out string? value))
        {
            return NotFound;
        }
        if (kind != null)
        {
            *kind = Text;
        }
        uint needed = (uint)((value.Length + 1) * sizeof(char));
        uint room = length == null ? 0 : *length;
        if (length != null)
        {
            *length = needed;
        }
        if (data == null)
        {
            return Ok;
        }
        if (room < needed)
        {
            return MoreData;
        }
        Span<char> into = new(data, value.Length + 1);
        value.CopyTo(into);
        into[^1] = '\0';
        return Ok;
    }

    [Same]
    public static int RegSetValueExW(nint key, char* name, int reserved, int kind, byte* data, int length) => Denied;

    public static int RegEnumKeyExW(nint key, int index, char* name, int* room, int* reserved, char* className, int* classRoom, long* written) => NoMore;

    public static int RegEnumValueW(nint key, int index, char* name, int* room, nint reserved, int* kind, byte* data, int* length) => NoMore;

    public static int RegQueryInfoKeyW(nint key, char* className, int* classRoom, nint reserved, int* keys, int* keyRoom, int* classMost, int* values, int* nameRoom, int* valueRoom, int* security, int* written)
    {
        foreach (nint into in new[] { (nint)keys, (nint)keyRoom, (nint)classMost, (nint)values, (nint)nameRoom, (nint)valueRoom, (nint)security })
        {
            if (into != 0)
            {
                *(int*)into = 0;
            }
        }
        return Ok;
    }

    public static int RegLoadMUIStringW(nint key, char* name, char* into, uint room, uint* length, uint flags, char* folder) => NotFound;
}
