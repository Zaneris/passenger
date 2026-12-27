using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using Microsoft.Win32;

namespace Passenger.NetFramework;

/// <summary>A COM library a project refers to: by its registered id and version, or by the file that holds its description;
/// what wraps it (tlbimp, aximp, primary, or none named), and what its item says of the wrapper.</summary>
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

    /// <summary>Whether a wrapper is to be made whatever its maker has.</summary>
    public bool AsksMade => IsActiveX || Tool.Equals("tlbimp", StringComparison.OrdinalIgnoreCase);
}

/// <summary>The libraries of .NET types over the COM libraries a project refers to, which tlbimp.exe and aximp.exe of the
/// Windows SDK's make, made by .NET Framework's own converter. The registry and the libraries' descriptions are read;
/// nothing is registered and no component is started.</summary>
internal sealed class ComWrappers(string folder, string processor, StrongNameKeyPair? key) : ITypeLibImporterNotifySink
{
    private const int NotRegistered = unchecked((int)0x8002801D);

    /// <summary>A wrapper as the build takes it: made here, or its maker's own (a primary interop assembly).</summary>
    private sealed class Wrapper(string path, bool made)
    {
        public string Path { get; } = path;

        public bool Made { get; } = made;

        public bool Embedded { get; set; }

        public bool? Copied { get; set; }
    }

    private readonly Dictionary<string, Wrapper> wrappers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Assembly> loaded = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> read = [];

    /// <summary>Wraps each library, one that can't be said as MSBuild reads a warning, and tells the list <paramref name="made"/>
    /// what was read and what came of it where every one could.</summary>
    public void Make(IReadOnlyList<ComReference> references, string project, string made)
    {
        Directory.CreateDirectory(folder);
        bool whole = true;
        // An ActiveX control's wrapper stands on its library's.
        foreach (ComReference reference in references.OrderBy(r => r.IsActiveX ? 1 : 0))
        {
            try
            {
                ITypeLib library = Read(reference);
                string wrapped = Wrap(library, reference.AsksMade, reference.Embedded, reference.Copied);
                if (reference.IsActiveX)
                {
                    string controls = Path.Combine(folder, $"AxInterop.{NameOf(library)}.dll");
                    ActiveX.Wrap(library, controls, key, asked => Path.GetFullPath(asked is ITypeLib other && NameOf(other) != NameOf(library) ? Wrap(other, asksMade: false, embedded: false, copied: null) : wrapped));
                    wrappers[controls] = new Wrapper(controls, made: true) { Copied = reference.Copied };
                }
            }
            catch (Exception error) when (error is COMException or IOException or UnauthorizedAccessException or BadImageFormatException or TypeLoadException or ArgumentException
                or InvalidOperationException or TargetInvocationException or ReflectionTypeLoadException or NotSupportedException or System.Security.SecurityException)
            {
                whole = false;
                string why = error is COMException { ErrorCode: NotRegistered } ? $"{reference.Name} is a COM component that isn't registered on this machine, so the code has none of its types: the setup that installs it registers it"
                    : $"{reference.Name}'s COM library can't be used: {Program.Reason(error)}";
                Console.WriteLine($"{project}: warning PNF0006: {why}");
            }
        }
        File.WriteAllLines(made, [whole ? "whole" : "part", .. read, .. wrappers.Values.Select(w => $"wrapper|{w.Path}|{Written(w.Embedded)}|{Written(w.Copied ?? (w.Made && !w.Embedded))}|{Written(w.Made)}")]);
    }

    private static string Written(bool value) => value ? "true" : "false";

    /// <summary>A library's description, and with it where it was found: its file with the time it was written, and the key
    /// that names the file.</summary>
    private ITypeLib Read(ComReference reference)
    {
        string key = string.Empty;
        string named = reference.File ?? Registered(reference, out key);
        string path = named.Trim('"');
        Marshal.ThrowExceptionForHR(LoadTypeLibEx(path, RegistersNothing, out ITypeLib library));
        // The number of one description among a file's own may follow the file's name.
        string file = File.Exists(path) ? path : Path.GetDirectoryName(path) ?? path;
        read.Add($"library|{file}|{File.GetLastWriteTimeUtc(file).Ticks.ToString(CultureInfo.InvariantCulture)}|{key}|{named}");
        return library;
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

    /// <summary>The wrapper of a library, its maker's own where that is registered here and the project didn't ask for one made.</summary>
    private string Wrap(ITypeLib library, bool asksMade, bool embedded, bool? copied)
    {
        string name = NameOf(library);
        System.Runtime.InteropServices.ComTypes.TYPELIBATTR about = About(library);
        string path = Path.Combine(folder, $"Interop.{name}.dll");
        if (!asksMade && Primary(about) is { } primary)
        {
            loaded[name] = primary;
            path = primary.Location;
        }
        if (!wrappers.TryGetValue(path, out Wrapper? wrapper))
        {
            wrapper = wrappers[path] = new Wrapper(path, made: !loaded.ContainsKey(name)) { Embedded = embedded, Copied = copied };
            if (wrapper.Made)
            {
                TypeLibImporterFlags flags = TypeLibImporterFlags.SafeArrayAsSystemArray | TypeLibImporterFlags.TransformDispRetVals
                    | (processor.ToUpperInvariant() switch { "X86" => TypeLibImporterFlags.ImportAsX86, "AMD64" => TypeLibImporterFlags.ImportAsX64, _ => TypeLibImporterFlags.ImportAsAgnostic });
                AssemblyBuilder built = new TypeLibConverter().ConvertTypeLibToAssembly(library, path, flags, this, null, key, name, new Version(about.wMajorVerNum, about.wMinorVerNum));
                loaded[name] = built;
                File.Delete(path);
                // It is saved where it was told to be, by its name alone.
                built.Save(Path.GetFileName(path));
            }
        }
        return path;
    }

    /// <summary>The wrapper its maker registered for a library, where this machine has it.</summary>
    private static Assembly? Primary(System.Runtime.InteropServices.ComTypes.TYPELIBATTR about)
    {
        if (!new TypeLibConverter().GetPrimaryInteropAssembly(about.guid, about.wMajorVerNum, about.wMinorVerNum, about.lcid, out string name, out string place))
        {
            return null;
        }
        try
        {
            return Assembly.Load(name);
        }
        catch (Exception absent) when (absent is IOException or BadImageFormatException)
        {
            return Uri.TryCreate(place, UriKind.Absolute, out Uri? file) && file.IsFile && File.Exists(file.LocalPath) ? Assembly.LoadFrom(file.LocalPath) : null;
        }
    }

    private static string NameOf(ITypeLib library)
    {
        library.GetDocumentation(-1, out string name, out _, out _, out _);
        return name;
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
    Assembly ITypeLibImporterNotifySink.ResolveRef(object library)
    {
        ITypeLib other = (ITypeLib)library;
        string name = NameOf(other);
        if (!loaded.ContainsKey(name))
        {
            Wrap(other, asksMade: false, embedded: false, copied: null);
        }
        return loaded[name];
    }

    private const int RegistersNothing = 2;

    [DllImport("oleaut32.dll", CharSet = CharSet.Unicode)]
    private static extern int LoadTypeLibEx(string file, int registers, out ITypeLib library);
}
