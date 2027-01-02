using System.Diagnostics;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Passenger.NetFramework;

/// <summary>The libraries a machine has for projects that name them with no path, as a bought control's setup leaves them: in the
/// folders registered for .NET Framework's references, then in its assembly cache, where Visual Studio's build looks and .NET's
/// MSBuild doesn't. What Visual Studio itself put there is told apart, as a project builds alike with and without it.</summary>
internal static class InstalledLibraries
{
    private const string Framework = @"SOFTWARE\Microsoft\.NETFramework";

    /// <summary>The folders Visual Studio and its build tools register or keep their libraries in.</summary>
    private static readonly Regex VisualStudios = new(@"\\Microsoft Visual Studio|\\MSEnv\\|\\Primary Interop Assemblies(\\|$)|\\Reference Assemblies\\|\\Microsoft SDKs\\", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Writes where each library named lies: found|NAME|FILE, cached|NAME|FILE for one of the assembly cache, or
    /// visualstudio|NAME for one Visual Studio alone put there; nothing for one the machine hasn't.</summary>
    public static void Find(IEnumerable<string> names, Version framework, string list)
    {
        string[] folders = [.. Registered(framework)];
        List<string> found = [];
        foreach (string name in names)
        {
            AssemblyName asked;
            try
            {
                asked = new AssemblyName(name);
            }
            catch (Exception unread) when (unread is IOException or ArgumentException)
            {
                continue;
            }
            bool theirs = false;
            string? file = Best(asked, folders.SelectMany(folder => ((string[])[".dll", ".exe"]).Select(kind => Path.Combine(folder, asked.Name + kind))), ref theirs);
            string? cached = file is null ? Best(asked, Cached(asked.Name), ref theirs) : null;
            if (file is not null || cached is not null)
            {
                found.Add(file is not null ? $"found|{name}|{file}" : $"cached|{name}|{cached}");
            }
            else if (theirs)
            {
                found.Add($"visualstudio|{name}");
            }
        }
        File.WriteAllLines(list, found);
    }

    /// <summary>The library asked for among files that may be it: at its version, else the newest, of its key where one is
    /// asked for. <paramref name="theirs"/> says that Visual Studio's own was passed over.</summary>
    private static string? Best(AssemblyName asked, IEnumerable<string> files, ref bool theirs)
    {
        List<KeyValuePair<Version, string>> fitting = [];
        foreach (string file in files.Where(File.Exists))
        {
            AssemblyName its;
            try
            {
                its = AssemblyName.GetAssemblyName(file);
            }
            catch (Exception unread) when (unread is IOException or BadImageFormatException or UnauthorizedAccessException)
            {
                continue;
            }
            if (asked.GetPublicKeyToken() is { Length: > 0 } key && !key.SequenceEqual(its.GetPublicKeyToken() ?? []))
            {
                continue;
            }
            if (VisualStudios.IsMatch(file) || FileVersionInfo.GetVersionInfo(file).ProductName is { } product && product.IndexOf("Visual Studio", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                theirs = true;
                continue;
            }
            fitting.Add(new KeyValuePair<Version, string>(its.Version, file));
        }
        return fitting.OrderBy(f => f.Key == asked.Version ? 0 : 1).ThenByDescending(f => f.Key).Select(f => f.Value).FirstOrDefault();
    }

    /// <summary>The folders registered for a framework and those before it, the newest first, for this person and the machine.</summary>
    private static IEnumerable<string> Registered(Version framework)
    {
        List<string> folders = [];
        foreach (RegistryHive hive in (RegistryHive[])[RegistryHive.CurrentUser, RegistryHive.LocalMachine])
        {
            foreach (RegistryView view in (RegistryView[])[RegistryView.Registry64, RegistryView.Registry32])
            {
                using RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
                using RegistryKey? versions = root.OpenSubKey(Framework);
                foreach (string version in (versions?.GetSubKeyNames() ?? []).Where(v => Number(v) is { } number && number <= framework).OrderByDescending(Number))
                {
                    folders.AddRange(Named(versions!, version + @"\AssemblyFoldersEx"));
                }
                if (versions is not null)
                {
                    folders.AddRange(Named(versions, "AssemblyFolders"));
                }
            }
        }
        return folders.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> Named(RegistryKey parent, string key)
    {
        using RegistryKey? components = parent.OpenSubKey(key);
        foreach (string component in components?.GetSubKeyNames() ?? [])
        {
            using RegistryKey? named = components!.OpenSubKey(component);
            if (named?.GetValue(null) is string { Length: > 0 } folder)
            {
                yield return folder.Trim('"');
            }
        }
    }

    /// <summary>The version a key is for by its first two numbers, as v4.5.25000 is for 4.5; null for one that is none.</summary>
    private static Version? Number(string key) =>
        Regex.Match(key, @"^v(\d+)\.(\d+)") is { Success: true } number ? new Version(int.Parse(number.Groups[1].Value), int.Parse(number.Groups[2].Value)) : null;

    /// <summary>A library's files in the assembly cache, those for a program of this one's bits or any.</summary>
    private static IEnumerable<string> Cached(string name)
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string own = Environment.Is64BitProcess ? "GAC_64" : "GAC_32";
        return ((string[])[@"Microsoft.NET\assembly\GAC_MSIL", $@"Microsoft.NET\assembly\{own}", @"assembly\GAC_MSIL", $@"assembly\{own}", @"assembly\GAC"])
            .Select(kind => Path.Combine(windows, kind, name)).Where(Directory.Exists)
            .SelectMany(Directory.GetDirectories).Select(version => Path.Combine(version, name + ".dll"));
    }
}
