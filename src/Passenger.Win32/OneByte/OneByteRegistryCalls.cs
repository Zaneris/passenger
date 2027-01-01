namespace Passenger.Win32;

/// <summary>The registry's functions of one byte a letter: names are, and the values that are texts.</summary>
[Answers(Failed = NotFound)]
internal static unsafe class OneByteRegistryCalls
{
    private const int NotFound = 2, MoreData = 234, MostLetters = 16384;

    public static int RegOpenKeyExA(nint key, byte* name, int options, int access, nint* made)
    {
        using Lent named = Lent.Of(name);
        return RegistryCalls.RegOpenKeyExW(key, named.At, options, access, made);
    }

    public static int RegCreateKeyExA(nint key, byte* name, int reserved, byte* className, int options, int access, void* security, nint* made, int* how)
    {
        using Lent named = Lent.Of(name);
        return RegistryCalls.RegCreateKeyExW(key, named.At, reserved, null, options, access, security, made, how);
    }

    public static int RegDeleteKeyExA(nint key, byte* name, int access, int reserved)
    {
        using Lent named = Lent.Of(name);
        return RegistryCalls.RegDeleteKeyExW(key, named.At, access, reserved);
    }

    public static int RegDeleteTreeA(nint key, byte* name)
    {
        using Lent named = Lent.Of(name);
        return RegistryCalls.RegDeleteTreeW(key, named.At);
    }

    public static int RegDeleteValueA(nint key, byte* name)
    {
        using Lent named = Lent.Of(name);
        return RegistryCalls.RegDeleteValueW(key, named.At);
    }

    [Same]
    public static int RegConnectRegistryA(byte* machine, nint key, nint* made) => RegistryCalls.RegConnectRegistryW(null, key, made);

    /// <summary>Windows has this one by name alone: it says it isn't made.</summary>
    public static int RegLoadMUIStringA(nint key, byte* name, byte* into, uint room, uint* length, uint flags, byte* folder)
    {
        const int NotMade = 120;
        return NotMade;
    }

    public static int RegQueryInfoKeyA(nint key, byte* className, int* classRoom, nint reserved, int* keys, int* keyRoom, int* classMost, int* values, int* nameRoom, int* valueRoom, int* security, int* written) =>
        RegistryCalls.RegQueryInfoKeyW(key, null, classRoom, reserved, keys, keyRoom, classMost, values, nameRoom, valueRoom, security, written);

    public static int RegEnumKeyExA(nint key, int index, [GivesText] byte* name, int* room, int* reserved, byte* className, int* classRoom, long* written)
    {
        char* wide = stackalloc char[MostLetters];
        int length = MostLetters, told = RegistryCalls.RegEnumKeyExW(key, index, wide, &length, reserved, null, classRoom, written);
        return told != 0 ? told : Named(wide, length, name, room);
    }

    /// <summary>Gives a name, or as much of it as there is room for, and then that there is more alone.</summary>
    private static int Named(char* given, int length, byte* name, int* room)
    {
        int written = OneByte.Put(new ReadOnlySpan<char>(given, length), name, *room);
        bool isWhole = *room > length;
        *room = isWhole ? written : *room;
        return isWhole ? 0 : MoreData;
    }

    private delegate int Reads(int* kind, byte* data, uint* length);

    public static int RegQueryValueExA(nint key, byte* name, int* reserved, int* kind, [HasText, GivesText] byte* data, uint* length)
    {
        using Lent named = Lent.Of(name);
        nint at = (nint)named.At;
        return Value((told, made, room) => RegistryCalls.RegQueryValueExW(key, (char*)at, reserved, told, made, room), kind, data, length);
    }

    public static int RegEnumValueA(nint key, int index, [GivesText] byte* name, int* room, nint reserved, int* kind, [HasText, GivesText] byte* data, int* length)
    {
        char* wide = stackalloc char[MostLetters];
        int had = MostLetters, told = RegistryCalls.RegEnumValueW(key, index, wide, &had, reserved, null, null, null);
        told = told != 0 ? told : Value((of, made, most) =>
        {
            int letters = MostLetters;
            return RegistryCalls.RegEnumValueW(key, index, wide, &letters, reserved, of, made, (int*)most);
        }, kind, data, (uint*)length);
        return told != 0 ? told : Named(wide, had, name, room);
    }

    private static bool IsText(int kind) => kind is 1 or 2 or 6 or 7;

    /// <summary>Gives a value, a text with one byte a letter, or how many bytes there are where there is no room for them.</summary>
    private static int Value(Reads reads, int* kind, byte* data, uint* length)
    {
        int of;
        uint size;
        int told = reads(&of, null, &size);
        if (told != 0)
        {
            return told;
        }
        byte[] bytes = new byte[size + sizeof(char)];
        char[]? letters = null;
        fixed (byte* made = bytes)
        {
            told = reads(&of, made, &size);
            if (told != 0)
            {
                return told;
            }
            if (kind != null)
            {
                *kind = of;
            }
            if (IsText(of))
            {
                // Each letter's byte lies before the letters still to be read.
                size /= sizeof(char);
                letters = new ReadOnlySpan<char>(made, (int)size).ToArray();
                OneByte.Write(letters, bytes);
            }
        }
        uint room = length == null ? 0 : *length;
        if (length != null)
        {
            *length = size;
        }
        if (data != null && room >= size && letters is not null && OneByte.IsTurned(data))
        {
            OneByte.Turn(letters, data);
        }
        else if (data != null && room >= size)
        {
            bytes.AsSpan(0, (int)size).CopyTo(new Span<byte>(data, (int)size));
        }
        return data != null && room < size ? MoreData : 0;
    }

    public static int RegSetValueExA(nint key, byte* name, int reserved, int kind, [HasText] byte* data, int length)
    {
        using Lent named = Lent.Of(name);
        if (!IsText(kind) || data == null || length <= 0)
        {
            return RegistryCalls.RegSetValueExW(key, named.At, reserved, kind, data, length);
        }
        string text = OneByte.Read(new ReadOnlySpan<byte>(data, length));
        fixed (char* wide = text)
        {
            return RegistryCalls.RegSetValueExW(key, named.At, reserved, kind, (byte*)wide, text.Length * sizeof(char));
        }
    }
}
