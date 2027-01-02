using System.Runtime.InteropServices;

namespace Passenger.Core;

public static partial class Dotnet
{
    /// <summary>The installation a program built in a folder starts on, by its build's runtime configuration
    /// (<paramref name="runs"/>): the first that lacks none of the shared frameworks it names, and those looked in; null with
    /// none. The one the folder takes whatever its projects target comes first, so an app stays on the .NET the person named
    /// where another project's newer target has the folder build with another, then the one that builds, then every other.
    /// Off the window's thread.</summary>
    public static (DotnetFound? Found, IReadOnlyList<string> Looked) Running(string folder, RuntimeConfig runs, string? rollForward)
    {
        if (Find(folder) is not { } building)
        {
            return (null, []);
        }
        DotnetFound? first = HostSearch is null ? Choose(Every(), folder, DotnetInstallation.Read).Found : null;
        return Running([first ?? building, building, .. Every()], building.Host, runs, rollForward);
    }

    /// <summary><see cref="Running(string, RuntimeConfig, string?)"/> of these installations in their order, but those of
    /// another processor than the dotnet that builds (<paramref name="building"/>), which its apphost cannot load.</summary>
    internal static (DotnetFound? Found, IReadOnlyList<string> Looked) Running(IEnumerable<DotnetFound> candidates, string building, RuntimeConfig runs, string? rollForward)
    {
        IReadOnlyList<Architecture> processors = ProgramProcessors.Of(building);
        List<string> looked = [];
        foreach (DotnetFound each in candidates.DistinctBy(f => f.Root, PathNames.Comparer))
        {
            if (ProgramProcessors.Of(each.Host) is { Count: > 0 } own && processors.Count > 0 && !own.Intersect(processors).Any())
            {
                continue;
            }
            looked.Add(each.Root);
            if (DotnetInstallation.Lacking(runs, name => DotnetInstallation.Framework(each.Root, name), rollForward).Count == 0)
            {
                return (each, looked);
            }
        }
        return (null, looked);
    }

    /// <summary>Where dotnetup keeps .NET below the person's local data.</summary>
    public static string DotnetupBelow => Path.Combine("dotnetup", "dotnet");

    /// <summary>The dotnet dotnetup keeps for the person whose home is <paramref name="home"/>; null where it keeps none.</summary>
    internal static string? DotnetupHost(string home) =>
        DotnetupFolder(home, Environment.GetEnvironmentVariable) is { } folder && Programs.Runs(Path.Combine(folder, HostName)) ? Path.Combine(folder, HostName) : null;

    /// <summary>An installation by the folder that outlives its upgrade: Homebrew's <c>opt/dotnet/libexec</c>, a link, for the
    /// one version's folder in its Cellar it leads to, which the next upgrade takes away; any other as it is.</summary>
    public static string Lasting(string root)
    {
        string[] parts = root.Split('/');
        int cellar = Array.LastIndexOf(parts, "Cellar");
        if (cellar < 0 || parts.Length < cellar + 3)
        {
            return root;
        }
        string link = string.Join('/', [.. parts[..cellar], "opt", parts[cellar + 1], .. parts[(cellar + 3)..]]);
        return Directory.Exists(link) && PathNames.Same(PathNames.Canonical(link), PathNames.Canonical(root)) ? link : root;
    }

    /// <summary>What <see cref="Use"/> last put in DOTNET_ROOT; null while it has put nothing there.</summary>
    private static string? putRoot;

    /// <summary>What the person had in DOTNET_ROOT where <see cref="putRoot"/> stands in its place; null for nothing.</summary>
    private static string? personsRoot;

    /// <summary>What the person's shell put in DOTNET_ROOT, null for nothing: what the variable holds, but where that is Passenger's
    /// own choice, what it was put over.</summary>
    private static string? PersonsRoot =>
        Environment.GetEnvironmentVariable(RuntimeVariables.Root) is { Length: > 0 } now ? putRoot is not null && PathNames.Same(now, putRoot) ? personsRoot : now : null;

    /// <summary>The folder the person's DOTNET_ROOT names where no .NET is there: Passenger passes over it, but a program started
    /// outside Passenger looks nowhere else. Null for one that holds a dotnet, or none named; on Windows, the user's own as it
    /// is now. Off the window's thread.</summary>
    public static string? RootGone()
    {
        ShellEnvironment.Ready();
        string? named = OperatingSystem.IsWindows() ? UserEnvironment.Get(RuntimeVariables.Root) is { } own ? Environment.ExpandEnvironmentVariables(own) : null : PersonsRoot;
        return named is { Length: > 0 } && !Programs.Runs(Path.Combine(named, HostName)) ? named : null;
    }

    /// <summary>The PATH as a shell has it once its startup file no longer names <paramref name="root"/>: less the first entry
    /// that is it, where DOTNET_ROOT names it too, as the lines set both. One the system's own files name (macOS's
    /// /etc/paths.d) stays, as it does in every shell started after.</summary>
    internal static string[] PathWithout(string root)
    {
        List<string> path = [.. (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator)];
        if (PathNames.Same(PersonsRoot ?? string.Empty, root) && path.FindIndex(at => at.Length > 0 && PathNames.Same(at, root)) is >= 0 and int first)
        {
            path.RemoveAt(first);
        }
        return [.. path];
    }

    /// <summary>Has this process and what it starts from now on find .NET as a shell does once its startup file no longer names
    /// <paramref name="root"/>: by <see cref="PathWithout"/>, and by no DOTNET_ROOT where it named it.</summary>
    public static void LetGo(string root)
    {
        if (Chosen is { } own && PathNames.Same(own, PathNames.Canonical(root)))
        {
            Chosen = null;
        }
        OwnEnvironment.Set("PATH", string.Join(Path.PathSeparator, PathWithout(root)));
        if (PathNames.Same(personsRoot ?? string.Empty, root))
        {
            personsRoot = null;
        }
        if (PathNames.Same(Environment.GetEnvironmentVariable(RuntimeVariables.Root) ?? string.Empty, root))
        {
            OwnEnvironment.Set(RuntimeVariables.Root, null);
        }
        ForgetSdks();
    }

    /// <summary>The folder dotnetup keeps .NET in, by its own documentation: <c>dotnet</c> in its data folder, which
    /// <see cref="RuntimeVariables.DotnetupData"/> names, else dotnetup's below the person's local data (Application Support on a Mac,
    /// XDG_DATA_HOME's elsewhere) under <paramref name="home"/>; null where none names a full path.</summary>
    public static string? DotnetupFolder(string home, Func<string, string?> variable)
    {
        if (variable(RuntimeVariables.DotnetupData) is { Length: > 0 } named && Path.IsPathRooted(named))
        {
            return Path.Combine(named, "dotnet");
        }
        string? local = OperatingSystem.IsWindows() ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            : OperatingSystem.IsMacOS() ? Path.Combine(home, "Library", "Application Support")
            : XdgFolders.Data(name => name == "HOME" ? home : variable(name));
        return local is { Length: > 0 } ? Path.Combine(local, DotnetupBelow) : null;
    }
}
