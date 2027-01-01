using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Passenger.WindowsForms;

/// <summary>Programs, pages, files and folders an app starts as on Windows: each is the call it is marked for, asked of what does it here
/// (<see cref="ProgramPlan"/>). What isn't here .NET refuses by its name, as it does there.</summary>
[DebuggerNonUserCode]
public static class Programs
{
    [InsteadOf(typeof(Process), "Start")]
    public static Process Start(string fileName) => Start(new ProcessStartInfo(fileName))!;

    [InsteadOf(typeof(Process), "Start")]
    public static Process Start(string fileName, string? arguments) => Start(new ProcessStartInfo(fileName, arguments ?? string.Empty))!;

    [InsteadOf(typeof(Process), "Start")]
    public static Process Start(string fileName, IEnumerable<string> arguments)
    {
        ProcessStartInfo info = new(fileName);
        foreach (string argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }
        return Start(info)!;
    }

    [InsteadOf(typeof(Process), "Start")]
    public static Process? Start(ProcessStartInfo startInfo) => As(startInfo, () => Process.Start(startInfo));

    [InsteadOf(typeof(Process), "Start")]
    public static bool Start(Process process) => As(process.StartInfo, process.Start);

    /// <summary>Starts by an app's own description of the start, which says what does it here only for as long as that takes.</summary>
    private static T As<T>(ProcessStartInfo info, Func<T> starts)
    {
        if (OperatingSystem.IsWindows() || info is null || string.IsNullOrEmpty(info.FileName))
        {
            return starts();
        }
        (string name, string arguments, bool byShell, string folder, string[] list) = (info.FileName, info.Arguments, info.UseShellExecute, info.WorkingDirectory, [.. info.ArgumentList]);
        ProgramPlan plan = ProgramPlan.Of(name, list.Length > 0 ? string.Join(' ', list.Select(ProgramPlan.Quoted)) : arguments, byShell, ProgramPlaces.Here, folder);
        try
        {
            (info.FileName, info.UseShellExecute) = (plan.Program, plan.ByShell);
            info.WorkingDirectory = folder.Length == 0 ? folder : Here.At(folder);
            if (!plan.KeepsArguments)
            {
                info.Arguments = string.Empty;
                info.ArgumentList.Clear();
            }
            if (info.ArgumentList.Count > 0)
            {
                for (int i = 0; i < plan.First.Length; i++)
                {
                    info.ArgumentList.Insert(i, plan.First[i]);
                }
            }
            else
            {
                info.Arguments = string.Join(' ', plan.First.Select(ProgramPlan.Quoted).Append(info.Arguments)).TrimEnd();
            }
            return starts();
        }
        finally
        {
            info.ArgumentList.Clear();
            (info.FileName, info.Arguments, info.UseShellExecute, info.WorkingDirectory) = (name, arguments, byShell, folder);
            foreach (string argument in list)
            {
                info.ArgumentList.Add(argument);
            }
        }
    }
}

/// <summary>What a plan asks of this system: where a path of the app's is, what is there, and how the app itself runs.</summary>
internal sealed record ProgramPlaces
{
    /// <summary>Where a path the app gives is here.</summary>
    public required Func<string, string> At { get; init; }

    public required Func<string, bool> IsFile { get; init; }

    public required Func<string, bool> IsFolder { get; init; }

    /// <summary>Whether a file is one the system runs.</summary>
    public required Func<string, bool> Runs { get; init; }

    /// <summary>A program by its name alone, where the person's PATH has one.</summary>
    public required Func<string, string?> OnPath { get; init; }

    /// <summary>The program this process is, and the folder of the app's own files.</summary>
    public required string Own { get; init; }

    public required string AppFolder { get; init; }

    /// <summary>The folder the app works in now.</summary>
    public required Func<string> Current { get; init; }

    /// <summary>What runs the app where its own program doesn't: the program and its arguments, the app's assembly last.</summary>
    public required string[] RunBy { get; init; }

    public required bool IsMac { get; init; }

    private static readonly Lazy<ProgramPlaces> Found = new(() => new ProgramPlaces
    {
        At = path => OwnFolder.Real(WindowsForms.Here.At(path)),
        IsFile = File.Exists,
        IsFolder = Directory.Exists,
        Runs = IsProgram,
        OnPath = name => (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Select(folder => Path.Combine(folder, name)).FirstOrDefault(IsProgram),
        Own = Environment.ProcessPath ?? string.Empty,
        AppFolder = AppContext.BaseDirectory,
        Current = Directory.GetCurrentDirectory,
        RunBy = AppContext.GetData(App.RunByData) as string[] ?? [],
        IsMac = OperatingSystem.IsMacOS(),
    });

    public static ProgramPlaces Here => Found.Value;

    private static bool IsProgram(string file) => File.Exists(file) && (OperatingSystem.IsWindows() || (File.GetUnixFileMode(file) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0);
}

/// <summary>What does here what an app asks of Windows by a program's name: the program, the arguments that come first, whether the app's own follow, and whether
/// the system's shell opens it with what it opens such things with.</summary>
internal sealed partial record ProgramPlan(string Program, string[] First, bool KeepsArguments, bool ByShell)
{
    private const string Ending = ".exe";

    /// <summary>Windows' own programs of whose names another system has one that means something else by the same arguments.</summary>
    internal static readonly HashSet<string> OthersHere = new(StringComparer.OrdinalIgnoreCase)
    {
        "arp", "at", "calc", "expand", "fc", "find", "ipconfig", "label", "mode", "net", "netstat", "ping", "print", "replace", "route", "sc", "shutdown", "sort", "timeout", "tracert", "write",
    };

    /// <param name="folder">Where it is to work (WorkingDirectory), which is where the shell looks for it too; where the app works itself for none.</param>
    public static ProgramPlan Of(string name, string arguments, bool byShell, ProgramPlaces places, string folder = "")
    {
        string asked = name.Trim().Trim('"');
        if (IsAddress(ref asked, byShell))
        {
            return new ProgramPlan(asked, [], true, byShell && !OfWindows().IsMatch(asked));
        }
        string file = asked[(asked.LastIndexOfAny(['\\', '/']) + 1)..], bare = file.EndsWith(Ending, StringComparison.OrdinalIgnoreCase) ? file[..^Ending.Length] : file;
        bool isExplorer = string.Equals(bare, "explorer", StringComparison.OrdinalIgnoreCase);
        if ((isExplorer || string.Equals(bare, "notepad", StringComparison.OrdinalIgnoreCase)) && Shown(isExplorer, arguments, places) is { } shown)
        {
            return shown;
        }
        bool isPath = file.Length < asked.Length || asked.Contains(':', StringComparison.Ordinal);
        string here = isPath ? places.At(asked) : asked;
        if (places.Own.Length > 0 && string.Equals(here, places.Own, StringComparison.Ordinal))
        {
            return places.RunBy is [string runs, .. string[] rest] ? new ProgramPlan(runs, rest, true, false) : new ProgramPlan(here, [], true, false);
        }
        bool isLookedFor = byShell && !Path.IsPathRooted(here);
        return (isLookedFor ? There(Path.Combine(folder.Length > 0 ? places.At(folder) : places.Current(), here)) : null) ?? There(isPath ? here : Path.Combine(places.AppFolder, file))
            ?? (!isPath && !OthersHere.Contains(bare) && (places.OnPath(file) ?? places.OnPath(bare)) is { } found ? new ProgramPlan(found, [], true, false) : null)
            // Not asked of the shell, whose opener is there and would say nothing of what it doesn't find.
            ?? new ProgramPlan(!isPath && OthersHere.Contains(bare) ? bare + Ending : here, [], true, false);

        ProgramPlan? There(string at) => OwnProgram(at, places) ?? (byShell && !places.Runs(at) && (places.IsFile(at) || places.IsFolder(at)) ? new ProgramPlan(at, [], true, true) : null)
            ?? (places.Runs(at) ? new ProgramPlan(at, [], true, false) : null);
    }

    /// <summary>What a command as Windows keeps one starts here: its program, in quotes or as far as it takes to name one that is here, and its arguments; null
    /// where none is.</summary>
    public static (string Program, string[] Arguments)? OfCommand(string command, ProgramPlaces places)
    {
        command = command.Trim();
        int quote = command.StartsWith('"') ? command.IndexOf('"', 1) + 1 : 0;
        foreach (int end in quote > 0 ? [quote] : Enumerable.Range(0, command.Length).Where(at => command[at] == ' ').Append(command.Length))
        {
            string rest = command[end..].Trim();
            ProgramPlan plan = Of(command[..end], rest, byShell: false, places);
            if (Path.IsPathRooted(plan.Program) && places.Runs(plan.Program))
            {
                return (plan.Program, [.. plan.First, .. plan.KeepsArguments ? Split(rest) : []]);
            }
        }
        return null;
    }

    /// <summary>Arguments taken apart as a program finds them on Windows: at spaces outside quotes, a backslash before a quote standing for that quote.</summary>
    internal static List<string> Split(string arguments)
    {
        List<string> found = [];
        StringBuilder? one = null;
        bool isQuoted = false;
        for (int at = 0; at < arguments.Length; at++)
        {
            int slashes = 0;
            for (; at < arguments.Length && arguments[at] == '\\'; at++)
            {
                slashes++;
            }
            bool isQuote = at < arguments.Length && arguments[at] == '"';
            one = slashes > 0 ? (one ?? new StringBuilder()).Append('\\', isQuote ? slashes / 2 : slashes) : one;
            if (isQuote && slashes % 2 == 0)
            {
                one ??= new StringBuilder();
                isQuoted = !isQuoted;
            }
            else if (at < arguments.Length && (isQuoted || !char.IsWhiteSpace(arguments[at])))
            {
                (one ??= new StringBuilder()).Append(arguments[at]);
            }
            else if (one is not null)
            {
                found.Add(one.ToString());
                one = null;
            }
        }
        return one is null ? found : [.. found, one.ToString()];
    }

    /// <summary>A program of the app's own that it calls by its name on Windows: the one built for this system beside it, or its assembly.</summary>
    private static ProgramPlan? OwnProgram(string path, ProgramPlaces places)
    {
        if (!path.EndsWith(Ending, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        string stem = path[..^Ending.Length], assembly = stem + ".dll";
        return places.Runs(stem) ? new ProgramPlan(stem, [], true, false)
            : !places.IsFile(assembly) || !places.IsFile(stem + ".runtimeconfig.json") ? null
            : places.RunBy is [string runs, .. string[] rest, _] ? new ProgramPlan(runs, [.. rest, assembly], true, false)
            : places.OnPath("dotnet") is { } dotnet ? new ProgramPlan(dotnet, [assembly], true, false) : null;
    }

    /// <summary>What Explorer or Notepad is given to show, shown by what does so here; null where it is given nothing.</summary>
    private static ProgramPlan? Shown(bool byExplorer, string arguments, ProgramPlaces places)
    {
        string opens = places.IsMac ? "/usr/bin/open" : "xdg-open", asked = arguments.Trim();
        bool selects = false;
        while (byExplorer && Switch().Match(asked) is { Success: true } first)
        {
            selects |= first.Value.Contains("select", StringComparison.OrdinalIgnoreCase);
            asked = asked[first.Length..];
        }
        asked = asked.Trim('"');
        if (asked.Length == 0)
        {
            return null;
        }
        if (byExplorer && IsAddress(ref asked, byShell: true))
        {
            return OfWindows().IsMatch(asked) ? null : new ProgramPlan(opens, [asked], false, false);
        }
        string path = places.At(asked);
        if (!places.IsFile(path) && !(byExplorer && places.IsFolder(path)))
        {
            return new ProgramPlan(path, [], false, false);
        }
        return new ProgramPlan(opens, (places.IsMac, byExplorer, selects) switch
        {
            (true, false, _) => ["-t", path],
            (true, true, true) => ["-R", path],
            (false, true, true) => [path.LastIndexOf('/') is > 0 and var ends ? path[..ends] : path],
            _ => [path],
        }, false, false);
    }

    /// <summary>Whether it is an address and no path. A file's is the path it names, and one that begins with www. is a page's to Windows' shell.</summary>
    private static bool IsAddress(ref string asked, bool byShell)
    {
        if (byShell && asked.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
        {
            asked = "http://" + asked;
            return true;
        }
        if (asked.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(asked, UriKind.Absolute, out Uri? file))
        {
            asked = file.LocalPath;
            return false;
        }
        return Address().IsMatch(asked);
    }

    /// <summary>An argument as .NET takes it apart again.</summary>
    public static string Quoted(string argument)
    {
        string inside = BeforeQuote().Replace(argument, "$1$1\\$2");
        return $"\"{inside}{new string('\\', inside.Length - inside.TrimEnd('\\').Length)}\"";
    }

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.\-]+:")]
    private static partial Regex Address();

    /// <summary>The addresses of Windows' own parts.</summary>
    [GeneratedRegex(@"^(ms-|shell:|microsoft-edge:)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OfWindows();

    [GeneratedRegex(@"^/(e|n|root|select)\s*,\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Switch();

    [GeneratedRegex(@"(\\*)("")")]
    private static partial Regex BeforeQuote();
}
