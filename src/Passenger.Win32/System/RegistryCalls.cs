using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>advapi32's registry: the person's part is one for all their apps, kept in files (<see cref="RegistryFiles"/>); the machine's says what is true here
/// (<see cref="RegistryGiven"/>) and is only read, as by a person on Windows who is no administrator.</summary>
[Answers(Failed = NotFound)]
internal static unsafe class RegistryCalls
{
    private const int Ok = 0, NotFound = 2, Denied = 5, Invalid = 87, BadPath = 161, MoreData = 234, NoMore = 259, Gone = 1018, MustPass = 1021;

    /// <summary>The first of the keys every registry has (HKEY_CLASSES_ROOT), which the others follow: the person's, the machine's, and its performance counters.</summary>
    private const uint Classes = 0x80000000, Person = 0x80000001, OfMachine = 0x80000002, Counts = 0x80000004, Roots = 10;

    /// <summary>Where the person's apps keep it: of no one app, and named after what a published one runs over.</summary>
    private static readonly Lazy<RegistryFiles> Persons = new(() =>
        new RegistryFiles(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "Passenger.WindowsForms", "Registry"), Say));

    /// <summary>What of the person's part is Windows' own to go by: written here it would change nothing, and seem to have.</summary>
    private static readonly string[][] OfWindows = [["Control Panel"], ["Environment"], ["Keyboard Layout"], ["Printers"], ["Software", "Policies"], ["Software", "Microsoft", "Windows"], ["Software", "Microsoft", "Windows NT"]];

    /// <summary>Whose values name what starts with the person's session: the one key of Windows' a program changes, which makes items of the system's own.</summary>
    internal static readonly string[] Run = ["Software", "Microsoft", "Windows", "CurrentVersion", "Run"];

    private static bool IsRun(string[] path) => path.SequenceEqual(Run, StringComparer.OrdinalIgnoreCase);

    /// <summary>What was said already.</summary>
    private static readonly HashSet<string> Told = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Kinds of files are the person's own where they are any's, and else the machine's.</summary>
    private static readonly string[] ClassesPath = ["Software", "Classes"];

    /// <summary>An opened key: of the person's or not, by its path, and whether it may be changed. One taken away stays so, whatever is made in its place.</summary>
    private sealed class Opened(bool isPersons, string root, string[] path, bool writes)
    {
        public bool IsPersons { get; } = isPersons;
        public string Root { get; } = root;
        public string[] Path { get; } = path;
        public bool Writes { get; } = writes;
        public bool IsGone { get; set; }
    }

    private static readonly HashSet<Opened> Open = [];

    /// <summary>Says something to the program's author, once.</summary>
    private static void Say(string words)
    {
        lock (Told)
        {
            if (!Told.Add(words))
            {
                return;
            }
        }
        Failures.Once(words);
        Answers.Said?.Invoke(words);
    }

    /// <summary>Whether a key is one of those Windows goes by, which is said where it is to be changed.</summary>
    private static bool IsWindows(string[] path)
    {
        bool isWindows = !IsRun(path) && OfWindows.Any(each => path.Length >= each.Length && path.AsSpan(0, each.Length).SequenceEqual(each, StringComparer.OrdinalIgnoreCase));
        if (isWindows)
        {
            Say($@"the registry's {RegistryFiles.Top}\{string.Join('\\', path)} is Windows' own to go by and changes nothing here: writing it fails, and the program goes on");
        }
        return isWindows;
    }

    private static Opened? Of(nint key) => (uint)key switch
    {
        Person => new Opened(true, RegistryFiles.Top, [], true),
        Classes => new Opened(true, RegistryFiles.Top, ClassesPath, false),
        OfMachine => new Opened(false, RegistryGiven.OfMachine, [], false),
        >= Classes and < Classes + Roots => new Opened(false, string.Empty, [], false),
        _ => Handles.Of<Opened>(key),
    };

    /// <summary>The names of a path below a key; null for one Windows takes for none.</summary>
    private static string[]? Below(Opened key, char* name)
    {
        string path = name == null ? string.Empty : new string(name).TrimEnd('\\');
        return path.Length == 0 ? key.Path : path.Split('\\') is var names && names.Any(each => each.Length == 0) ? null : [.. key.Path, .. names];
    }

    /// <summary>Asks of a key what is its own and what Windows has of it, either of which may not be there.</summary>
    private static T Asked<T>(Opened key, string[] path, Func<RegistryNode?, RegistryNode?, T> asks)
    {
        RegistryNode? given = RegistryGiven.Find(key.Root, path);
        return key.IsPersons ? Persons.Value.Read(path, own => asks(own, given)) : asks(null, given);
    }

    /// <summary>Whether a key is there: a root always is.</summary>
    private static bool IsThere(Opened key, string[] path) => path.Length == 0 || Asked(key, path, (own, given) => own is not null || given is not null) || (key.IsPersons && path.SequenceEqual(ClassesPath, StringComparer.OrdinalIgnoreCase));

    /// <summary>Runs what may find the files closed to it.</summary>
    private static int Trying(Func<int> does)
    {
        try
        {
            return does();
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            Failures.Once($"the registry's files: {failed.Message}");
            return Denied;
        }
    }

    private static nint Add(Opened key)
    {
        lock (Open)
        {
            Open.Add(key);
        }
        return Handles.Add(key);
    }

    /// <summary>What was opened of a key taken away, or below it, is so for good.</summary>
    private static void Leave(string[] path)
    {
        lock (Open)
        {
            foreach (Opened each in Open.Where(each => each.IsPersons && each.Path.Length >= path.Length && each.Path.AsSpan(0, path.Length).SequenceEqual(path, StringComparer.OrdinalIgnoreCase)))
            {
                each.IsGone = true;
            }
        }
    }

    public static int RegCloseKey(nint key)
    {
        if (Handles.Of<Opened>(key) is { } opened)
        {
            lock (Open)
            {
                Open.Remove(opened);
            }
            Handles.Remove(key);
        }
        return Ok;
    }

    /// <summary>Each change is in its file already.</summary>
    public static int RegFlushKey(nint key) => Ok;

    public static int RegOpenKeyExW(nint key, char* name, int options, int access, nint* made)
    {
        const int SetsValues = 0x2, MakesKeys = 0x4;
        *made = 0;
        if (Of(key) is not { IsGone: false } from)
        {
            return Of(key) is null ? Invalid : Gone;
        }
        if (Below(from, name) is not { } path)
        {
            return BadPath;
        }
        bool writes = (access & (SetsValues | MakesKeys)) != 0;
        nint opened = 0;
        int told = Trying(() =>
        {
            if (writes && from.IsPersons && IsWindows(path))
            {
                return Denied;
            }
            if (!IsThere(from, path))
            {
                if (!from.IsPersons)
                {
                    Failures.Once($@"the registry has no {from.Root}\{string.Join('\\', path)}");
                }
                return NotFound;
            }
            if (writes && !from.IsPersons)
            {
                return Denied;
            }
            opened = path.Length == 0 && name == null ? key : Add(new Opened(from.IsPersons, from.Root, path, writes));
            return Ok;
        });
        *made = opened;
        return told;
    }

    public static int RegCreateKeyExW(nint key, char* name, int reserved, char* className, int options, int access, void* security, nint* made, int* how)
    {
        const int Passing = 1, Made = 1, Found = 2, LongestName = 255;
        *made = 0;
        if (Of(key) is not { IsGone: false } from)
        {
            return Of(key) is null ? Invalid : Gone;
        }
        if (Below(from, name) is not { } path)
        {
            return BadPath;
        }
        if (path.Any(each => each.Length > LongestName || !RegistryText.Holds(each)))
        {
            return Invalid;
        }
        (nint opened, bool isNew) = (0, false);
        int told = Trying(() =>
        {
            if (!IsThere(from, path))
            {
                // A kind of file no one has is made for all the machine's people, which a person may not.
                if (!from.IsPersons || (uint)key == Classes || IsWindows(path))
                {
                    return Denied;
                }
                try
                {
                    isNew = Persons.Value.Make(path, (options & Passing) != 0);
                }
                catch (InvalidOperationException)
                {
                    return MustPass;
                }
            }
            else if (!from.IsPersons || IsWindows(path))
            {
                return Denied;
            }
            opened = Add(new Opened(true, from.Root, path, writes: true));
            return Ok;
        });
        *made = opened;
        if (told == Ok && how != null)
        {
            *how = isNew ? Made : Found;
        }
        return told;
    }

    [Same]
    public static int RegConnectRegistryW(char* machine, nint key, nint* made)
    {
        *made = 0;
        return Denied;
    }

    public static int RegDeleteKeyExW(nint key, char* name, int access, int reserved) => Of(key) is not { } from || Below(from, name) is not { } path ? Invalid : from.IsGone ? Gone : Trying(() =>
    {
        (bool there, bool holdsMore) = path.Length < 2 ? (false, true) : Persons.Value.Read(path, own => (own is not null, own?.Below.Count > 0));
        if (!from.IsPersons || holdsMore || !there || IsRun(path) || IsWindows(path))
        {
            return IsThere(from, path) ? Denied : NotFound;
        }
        Leave(path);
        return Persons.Value.Remove(path) ? Ok : NotFound;
    });

    /// <summary>Takes away all below a key and its values, and the key too where it is named.</summary>
    public static int RegDeleteTreeW(nint key, char* name) => Of(key) is not { } from || Below(from, name) is not { } path ? Invalid : from.IsGone ? Gone : Trying(() =>
    {
        if (!from.IsPersons || path.Length < 2 || Run.AsSpan(0, Math.Min(Run.Length, path.Length)).SequenceEqual(path.AsSpan(0, Math.Min(Run.Length, path.Length)), StringComparer.OrdinalIgnoreCase))
        {
            return IsThere(from, path) ? Denied : NotFound;
        }
        if (path.Length > from.Path.Length)
        {
            Leave(path);
            return Persons.Value.Remove(path) ? Ok : NotFound;
        }
        foreach (string below in Persons.Value.Read(path, own => own?.Below.Keys.ToArray() ?? []))
        {
            Leave([.. path, below]);
        }
        return Persons.Value.Change(path, own =>
        {
            own.Below.Clear();
            own.Values.Clear();
            return true;
        }) ? Ok : NotFound;
    });

    public static int RegDeleteValueW(nint key, char* name)
    {
        string value = name == null ? string.Empty : new string(name);
        return Of(key) is not { } from ? Invalid : from.IsGone ? Gone : !from.Writes ? Denied : Trying(() =>
        {
            if (IsRun(from.Path))
            {
                LoginItems.Persons.Remove(value);
            }
            return Persons.Value.Change(from.Path, own => own.Remove(value)) ? Ok : NotFound;
        });
    }

    public static int RegQueryValueExW(nint key, char* name, int* reserved, int* kind, byte* data, uint* length)
    {
        string named = name == null ? string.Empty : new string(name);
        if ((uint)key == Counts)
        {
            RegistryValue? counted = PerformanceData.Of(named);
            if (counted is not null && kind != null)
            {
                *kind = counted.Kind;
            }
            return counted is null ? NotFound : Give(counted.Bytes, data, length);
        }
        RegistryValue? found = null;
        int told = Reads(key, (own, given) => (found = (own?.Values ?? []).Concat(given?.Values ?? []).FirstOrDefault(each => each.IsNamed(named))) is null ? NotFound : Ok);
        if (found is null)
        {
            return told;
        }
        if (kind != null)
        {
            *kind = found.Kind;
        }
        return Give(found.Bytes, data, length);
    }

    /// <summary>Gives a value's bytes in a buffer of the program's, or how many there are where it has no room for them.</summary>
    private static int Give(byte[] bytes, byte* data, uint* length)
    {
        uint room = length == null ? 0 : *length;
        if (length != null)
        {
            *length = (uint)bytes.Length;
        }
        if (data == null)
        {
            return Ok;
        }
        if (room < bytes.Length)
        {
            return MoreData;
        }
        bytes.CopyTo(new Span<byte>(data, bytes.Length));
        return Ok;
    }

    /// <summary>Asks something of an opened key, what is its own first and what Windows has of it second.</summary>
    private static int Reads(nint key, Func<RegistryNode?, RegistryNode?, int> asks) => Of(key) is not { } from ? Invalid : from.IsGone ? Gone : Trying(() => Asked(from, from.Path, asks));

    public static int RegSetValueExW(nint key, char* name, int reserved, int kind, byte* data, int length)
    {
        string named = name == null ? string.Empty : new string(name);
        if (Of(key) is not { } from || !RegistryText.Holds(named))
        {
            return Invalid;
        }
        if (from.IsGone || !from.Writes)
        {
            return from.IsGone ? Gone : Denied;
        }
        RegistryValue value = new(named, kind, new ReadOnlySpan<byte>(data, length).ToArray());
        if (from.Path.Length > ClassesPath.Length && from.Path.AsSpan(0, ClassesPath.Length).SequenceEqual(ClassesPath, StringComparer.OrdinalIgnoreCase))
        {
            Say("the kinds of files and addresses the program registers are kept in the registry, but the system doesn't open them with it");
        }
        return Trying(() =>
        {
            if (IsRun(from.Path) && !StartsAtLogin(value))
            {
                return Denied;
            }
            if (Persons.Value.Change(from.Path, Puts))
            {
                return Ok;
            }
            // One Windows has of itself is the person's once they write to it; any other went in another program.
            if (from.Path.Length > 1 && RegistryGiven.Find(from.Root, from.Path) is null)
            {
                return Gone;
            }
            Persons.Value.Make(from.Path, isPassing: false);
            return Persons.Value.Change(from.Path, Puts) ? Ok : Gone;
        });

        bool Puts(RegistryNode own)
        {
            own.Put(value);
            return true;
        }
    }

    /// <summary>Has the system start at login what a value names. One that is there already is left as it is: the person may have switched its item off since, or
    /// taken it away, and the program writes it at each start.</summary>
    private static bool StartsAtLogin(RegistryValue value)
    {
        string command = value.Kind is RegistryValue.Text or RegistryValue.Expands ? new string(MemoryMarshal.Cast<byte, char>(value.Bytes)).TrimEnd('\0') : string.Empty;
        if (Persons.Value.Read(Run, own => own?.Values.Exists(each => each.IsNamed(value.Name) && each.Bytes.AsSpan().SequenceEqual(value.Bytes)) == true))
        {
            return true;
        }
        if (Answers.AtLogin(command) is not { } starts)
        {
            Say($"what is to start at login as {value.Name} names no program that is here: writing it fails, and the program goes on");
            return false;
        }
        LoginItems.Persons.Put(value.Name, starts.Program, starts.Arguments);
        return true;
    }

    private static string[] NamesOf(RegistryNode? own, RegistryNode? given) => given is null ? [.. own?.Below.Keys ?? Enumerable.Empty<string>()]
        : [.. (own?.Below.Keys ?? Enumerable.Empty<string>()).Union(given.Below.Keys, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    private static RegistryValue[] ValuesOf(RegistryNode? own, RegistryNode? given) => [.. (own?.Values ?? []).Concat((given?.Values ?? []).Where(each => own?.Values.Exists(mine => mine.IsNamed(each.Name)) != true))];

    public static int RegEnumKeyExW(nint key, int index, char* name, int* room, int* reserved, char* className, int* classRoom, long* written) => Reads(key, (own, given) =>
    {
        string[] names = NamesOf(own, given);
        return index < 0 || index >= names.Length ? NoMore : Named(names[index], name, room);
    });

    /// <summary>Gives a name in a buffer with room for so many characters, its end among them, and says how many it has without.</summary>
    private static int Named(string given, char* name, int* room)
    {
        if (*room <= given.Length)
        {
            return MoreData;
        }
        *room = Strings.Put(given, name, *room);
        return Ok;
    }

    public static int RegEnumValueW(nint key, int index, char* name, int* room, nint reserved, int* kind, byte* data, int* length) => Reads(key, (own, given) =>
    {
        RegistryValue[] values = ValuesOf(own, given);
        if (index < 0 || index >= values.Length)
        {
            return NoMore;
        }
        int told = Named(values[index].Name, name, room);
        if (told == Ok && kind != null)
        {
            *kind = values[index].Kind;
        }
        return told == Ok ? Give(values[index].Bytes, data, (uint*)length) : told;
    });

    public static int RegQueryInfoKeyW(nint key, char* className, int* classRoom, nint reserved, int* keys, int* keyRoom, int* classMost, int* values, int* nameRoom, int* valueRoom, int* security, int* written) => Reads(key, (own, given) =>
    {
        (string[] names, RegistryValue[] held) = (NamesOf(own, given), ValuesOf(own, given));
        Say(keys, names.Length);
        Say(keyRoom, names.Select(name => name.Length).DefaultIfEmpty().Max());
        Say(classMost, 0);
        Say(values, held.Length);
        Say(nameRoom, held.Select(value => value.Name.Length).DefaultIfEmpty().Max());
        Say(valueRoom, held.Select(value => value.Bytes.Length).DefaultIfEmpty().Max());
        Say(security, 0);
        return Ok;

        static void Say(int* into, int number)
        {
            if (into != null)
            {
                *into = number;
            }
        }
    });

    public static int RegLoadMUIStringW(nint key, char* name, char* into, uint room, uint* length, uint flags, char* folder) => NotFound;
}
