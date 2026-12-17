namespace Passenger.Win32;

/// <summary>advapi32's registry, which holds nothing: no key opens but those every registry has, none has a value or a key in
/// it, and none is made.</summary>
[Answers(Failed = NotFound)]
internal static unsafe class RegistryCalls
{
    private const int Ok = 0, NotFound = 2, Denied = 5, NoMore = 259;

    /// <summary>The first of the keys every registry has (HKEY_CLASSES_ROOT), which the others follow.</summary>
    private const uint First = 0x80000000, Count = 10;

    private static bool IsRoot(nint key) => (uint)key - First < Count;

    public static int RegCloseKey(nint key) => Ok;

    public static int RegFlushKey(nint key) => Ok;

    /// <summary>One of the roots again where no key below it is named; nothing is below one.</summary>
    public static int RegOpenKeyExW(nint key, char* name, int options, int access, nint* made)
    {
        *made = IsRoot(key) && (name == null || *name == '\0') ? key : 0;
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

    public static int RegQueryValueExW(nint key, char* name, int* reserved, int* kind, byte* data, uint* length) => NotFound;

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
