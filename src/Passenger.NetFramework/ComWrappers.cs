using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using Microsoft.Win32;

namespace Passenger.NetFramework;

/// <summary>A COM library a project refers to: by its registered id and version, or by the file that holds its description;
/// what the project asks it wrapped by (tlbimp, aximp, primary, or none named), and what its item says of the wrapper.</summary>
internal sealed class ComReference(string name)
{
    public string Name { get; } = name;

    public Guid Id { get; set; }

    public int Major { get; set; }

    public int Minor { get; set; }

    public int Language { get; set; }

    public string? File { get; set; }

    public string Tool { get; set; } = string.Empty;

    public bool Embedded { get; set; }

    public bool? Copied { get; set; }

    public bool IsActiveX => Tool.Equals("aximp", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether it asks for a wrapper made rather than its maker's, whose names may differ.</summary>
    public bool AsksMade => Tool.Equals("tlbimp", StringComparison.OrdinalIgnoreCase);
}

/// <summary>The libraries of .NET types over the COM libraries a project refers to, which tlbimp.exe and aximp.exe of the
/// Windows SDK's make, made by .NET Framework's own converter. Each is made here, whatever wrapper a component's maker or
/// Visual Studio registered on this machine, so a project builds alike on every one. The registry and the libraries'
/// descriptions are read; nothing is registered and no component is started.</summary>
internal sealed class ComWrappers(string folder, string processor, StrongNameKeyPair? key) : ITypeLibImporterNotifySink
{
    private const int NotRegistered = unchecked((int)0x8002801D);

    /// <summary>Says a library's name in .NET, where it has another than its own (Microsoft.Office.Interop.Excel, of Excel).</summary>
    private static readonly Guid ManagedName = new("0F21F359-AB84-41E8-9A78-36D110E6D2F9");

    /// <summary>The library of HTML documents, MSHTML, whose maker's own wrapper writes its name in small letters, as the code
    /// written for that one does; a project that asks for one by tlbimp has the library's.</summary>
    private static readonly Guid Html = new("3050F1C5-98B5-11CF-BB82-00AA00BDCE0B");

    /// <summary>A wrapper made, as the build takes it.</summary>
    private sealed class Wrapper(string path, Assembly? built)
    {
        public string Path { get; } = path;

        public Assembly? Built { get; } = built;

        public bool Embedded { get; set; }

        public bool? Copied { get; set; }
    }

    private readonly Dictionary<string, Wrapper> wrappers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What the project says of each library it refers to itself.</summary>
    private readonly Dictionary<Guid, ComReference> asked = [];
    private readonly List<string> read = [];

    /// <summary>Whether the library being wrapped has its types embedded, as then has one it names that the project doesn't.</summary>
    private bool embedding;

    /// <summary>Wraps each library, one that can't be said as MSBuild reads a warning, and tells the list <paramref name="made"/>
    /// what was read and what came of it, as a part to be made again where not every one could or <paramref name="whole"/> is false.</summary>
    public void Make(IReadOnlyList<ComReference> references, string project, string made, bool whole)
    {
        Directory.CreateDirectory(folder);
        AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve += (_, wanted) => Read(wanted.Name);
        Dictionary<ComReference, ITypeLib> libraries = [];
        foreach (ComReference reference in references)
        {
            whole &= Try(reference, project, () => libraries[reference] = Read(reference));
        }
        foreach (KeyValuePair<ComReference, ITypeLib> each in libraries.Where(l => !l.Key.IsActiveX))
        {
            Guid id = About(each.Value).guid;
            asked[id] = each.Key;
            // A control's class derives from no type embedded.
            each.Key.Embedded &= !libraries.Any(l => l.Key.IsActiveX && About(l.Value).guid == id);
        }
        // An ActiveX control's wrapper stands on its library's.
        foreach (KeyValuePair<ComReference, ITypeLib> each in libraries.OrderBy(l => l.Key.IsActiveX ? 1 : 0))
        {
            ComReference reference = each.Key;
            ITypeLib library = each.Value;
            whole &= Try(reference, project, () =>
            {
                embedding = reference is { Embedded: true, IsActiveX: false };
                Wrap(library);
                if (reference.IsActiveX)
                {
                    string controls = Path.Combine(folder, $"AxInterop.{NameOf(library)}.dll");
                    ActiveX.Wrap(library, controls, key, other => Path.GetFullPath(other is AssemblyName wrapper ? Path.Combine(folder, wrapper.Name + ".dll") : Wrap((ITypeLib)other).Path));
                    wrappers[controls] = new Wrapper(controls, null) { Copied = reference.Copied };
                }
            });
        }
        File.WriteAllLines(made, [whole ? "whole" : "part", .. read, .. wrappers.Values.Select(w => $"wrapper|{w.Path}|{Written(w.Embedded)}|{Written(w.Copied ?? !w.Embedded)}")]);
    }

    /// <summary>Whether what is done for a component could be, said of it where not.</summary>
    private static bool Try(ComReference reference, string project, Action work)
    {
        try
        {
            work();
            return true;
        }
        catch (Exception error) when (error is COMException or IOException or UnauthorizedAccessException or BadImageFormatException or TypeLoadException or ArgumentException
            or InvalidOperationException or TargetInvocationException or ReflectionTypeLoadException or NotSupportedException or System.Security.SecurityException)
        {
            string why = error is COMException { ErrorCode: NotRegistered } ? $"{reference.Name} is a COM component that isn't registered on this machine, so the code has none of its types: the setup that installs it registers it"
                : $"{reference.Name}'s COM library can't be used: {Program.Reason(error)}";
            Console.WriteLine($"{project}: warning PNF0006: {why}");
            return false;
        }
    }

    /// <summary>A library asked for by a name as what reads the wrappers comes on it: one made here, else .NET Framework's own.</summary>
    private Assembly Read(string name)
    {
        string own = Path.Combine(folder, new AssemblyName(name).Name + ".dll");
        return wrappers.ContainsKey(own) ? Assembly.ReflectionOnlyLoadFrom(own) : Assembly.ReflectionOnlyLoad(name);
    }

    private static string Written(bool value) => value ? "true" : "false";

    /// <summary>A library's description, and with it where it was found: its file with the time it was written, and the key
    /// that names the file.</summary>
    private ITypeLib Read(ComReference reference)
    {
        string key = string.Empty;
        string named = reference.File ?? Registered(reference, out key);
        string path = Real(named.Trim('"'), out string seen);
        Marshal.ThrowExceptionForHR(LoadTypeLibEx(path, RegistersNothing, out ITypeLib library));
        // The number of one description among a file's own may follow the file's name.
        bool whole = File.Exists(path);
        string file = whole ? path : Path.GetDirectoryName(path) ?? path;
        read.Add($"library|{(whole ? seen : Path.GetDirectoryName(seen) ?? seen)}|{File.GetLastWriteTimeUtc(file).Ticks.ToString(CultureInfo.InvariantCulture)}|{key}|{named}");
        return library;
    }

    /// <summary>The file this program is given at a path, and that file as the build's 64-bit MSBuild names it: Windows gives a
    /// 32-bit program its 32-bit system folder in place of the other, unsaid, and the other by a name of its own.</summary>
    private static string Real(string path, out string seen)
    {
        seen = path;
        string system = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32") + Path.DirectorySeparatorChar;
        if (Environment.Is64BitProcess || !Environment.Is64BitOperatingSystem || !path.StartsWith(system, StringComparison.OrdinalIgnoreCase))
        {
            return path;
        }
        string below = path.Substring(system.Length);
        string own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), below);
        if (File.Exists(own) || File.Exists(Path.GetDirectoryName(own)))
        {
            return seen = own;
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Sysnative", below);
    }

    /// <summary>Where a library is registered: the version asked for or the next of the same major one, in this program's bits or
    /// else the other's, which describe the same types.</summary>
    private static string Registered(ComReference reference, out string key)
    {
        string root = $@"TypeLib\{reference.Id:B}";
        using RegistryKey? versions = Registry.ClassesRoot.OpenSubKey(root);
        IEnumerable<string> fitting = (versions?.GetSubKeyNames() ?? [])
            .Where(v => Hex(v.Split('.')[0]) == reference.Major && MinorOf(v) >= reference.Minor)
            .OrderBy(v => MinorOf(v) == reference.Minor ? 0 : 1).ThenByDescending(MinorOf);
        string[] bits = Environment.Is64BitProcess ? ["win64", "win32"] : ["win32", "win64"];
        foreach (string version in fitting)
        {
            using RegistryKey? languages = versions!.OpenSubKey(version);
            string asked = reference.Language.ToString("x", CultureInfo.InvariantCulture);
            foreach (string language in (languages?.GetSubKeyNames() ?? []).Where(l => Hex(l) >= 0).OrderBy(l => l.Equals(asked, StringComparison.OrdinalIgnoreCase) ? 0 : 1))
            {
                foreach (string bit in bits)
                {
                    using RegistryKey? place = languages!.OpenSubKey($@"{language}\{bit}");
                    if (place?.GetValue(null) is string { Length: > 0 } path)
                    {
                        key = $@"{root}\{version}\{language}\{bit}";
                        return path;
                    }
                }
            }
        }
        throw new COMException(string.Empty, NotRegistered);
    }

    private static int MinorOf(string version) => version.IndexOf('.') is var dot && dot >= 0 ? Hex(version.Substring(dot + 1)) : -1;

    private static int Hex(string number) => int.TryParse(number, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int value) ? value : -1;

    /// <summary>The wrapper of a library, made the first time it is asked for: by the project, or for a type of another's.</summary>
    private Wrapper Wrap(ITypeLib library)
    {
        string name = NameOf(library);
        string path = Path.Combine(folder, $"Interop.{name}.dll");
        if (wrappers.TryGetValue(path, out Wrapper? made))
        {
            return made;
        }
        System.Runtime.InteropServices.ComTypes.TYPELIBATTR about = About(library);
        ComReference? itself = asked.TryGetValue(about.guid, out ComReference? named) ? named : null;
        bool embedded = itself?.Embedded ?? embedding;
        // Code whose types are embedded can name no class of the wrapper's, whose members are most of the work.
        TypeLibImporterFlags flags = (embedded ? TypeLibImporterFlags.PreventClassMembers : 0) | TypeLibImporterFlags.SafeArrayAsSystemArray | TypeLibImporterFlags.TransformDispRetVals
            | (processor.ToUpperInvariant() switch { "X86" => TypeLibImporterFlags.ImportAsX86, "AMD64" => TypeLibImporterFlags.ImportAsX64, _ => TypeLibImporterFlags.ImportAsAgnostic });
        string space = about.guid == Html && itself?.AsksMade != true ? "mshtml" : name;
        AssemblyBuilder built = new TypeLibConverter().ConvertTypeLibToAssembly(library, path, flags, this, null, key, space, new Version(about.wMajorVerNum, about.wMinorVerNum));
        File.Delete(path);
        // It is saved where it was told to be, by its name alone.
        built.Save(Path.GetFileName(path));
        return wrappers[path] = new Wrapper(path, built) { Embedded = embedded, Copied = itself?.Copied };
    }

    /// <summary>A library's name in .NET, which its wrapper's types are under: its own unless it says another.</summary>
    private static string NameOf(ITypeLib library)
    {
        library.GetDocumentation(-1, out string name, out _, out _, out _);
        if (library is not ITypeLib2 says)
        {
            return name;
        }
        Guid asked = ManagedName;
        says.GetCustData(ref asked, out object? said);
        return said is not string { Length: > 0 } other ? name : other.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? other.Substring(0, other.Length - 4) : other;
    }

    private static System.Runtime.InteropServices.ComTypes.TYPELIBATTR About(ITypeLib library)
    {
        library.GetLibAttr(out IntPtr at);
        try
        {
            return Marshal.PtrToStructure<System.Runtime.InteropServices.ComTypes.TYPELIBATTR>(at);
        }
        finally
        {
            library.ReleaseTLibAttr(at);
        }
    }

    void ITypeLibImporterNotifySink.ReportEvent(ImporterEventKind kind, int code, string message)
    {
    }

    /// <summary>The wrapper of another library this one's types name.</summary>
    Assembly ITypeLibImporterNotifySink.ResolveRef(object library) => Wrap((ITypeLib)library).Built!;

    private const int RegistersNothing = 2;

    [DllImport("oleaut32.dll", CharSet = CharSet.Unicode)]
    private static extern int LoadTypeLibEx(string file, int registers, out ITypeLib library);
}
