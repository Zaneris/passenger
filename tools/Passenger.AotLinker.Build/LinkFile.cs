using System.Text.RegularExpressions;

namespace Passenger.AotLinker.Build;

/// <summary>The .NET SDK's list of what to link, written for Microsoft's linker with its C++ tools beside it, made into the one for LLVM's
/// with what the package has in their place.</summary>
/// <param name="parts">The package's folder for the processor the app is for: the start-up code and the import libraries.</param>
/// <param name="isArm">Whether that is Arm64, else x64.</param>
internal sealed partial class LinkFile(string parts, bool isArm)
{
    /// <summary>The start-up code, before the libraries that Windows' own functions come from.</summary>
    private static readonly string[] Always = ["start.obj", "ucrt.lib", "ucrtbase.lib", "ntdll.lib"];

    /// <summary>What an object asks for by another name than Windows or the start-up code has it: the C library's old names, setjmp, the start of what
    /// the app isn't, a library's or a program's, and what the app's own code may have itself.</summary>
    internal static readonly string[] OtherNames =
    [
        "open=_open", "close=_close", "read=_read", "write=_write", "wmain=passenger_aot_absent", "DllMain=passenger_aot_absent",
        "_fltused=passenger_aot_fltused", "_purecall=passenger_aot_purecall", "__chkstk=passenger_aot_chkstk",
    ];

    /// <summary>The list for LLVM's linker. <paramref name="listed"/> gives a file of the app's own native code, by its path, in the form LLVM's linker
    /// needs it, or the same path.</summary>
    /// <exception cref="NotLinked">The app asks for what the package can't do.</exception>
    public string[] For(IEnumerable<string> given, Func<string, string> listed)
    {
        List<string> lines = [];
        SortedSet<string> guards = new(StringComparer.Ordinal);
        foreach (string line in given)
        {
            if (Guard().Match(line) is { Success: true } guard)
            {
                guards.UnionWith(guard.Groups["what"].Value.ToLowerInvariant().Split(','));
            }
            else if (line.StartsWith("/DELAYLOAD", StringComparison.OrdinalIgnoreCase))
            {
                throw new NotLinked("PAL0003", $"{line} has a DLL loaded only once it is used, which this package can't link: load it by NativeLibrary.Load, or take the option out");
            }
            else if (!DefaultLibrary().IsMatch(line))
            {
                lines.Add(Changed(line, listed));
            }
        }
        // LLVM's linker takes the last /guard: for the whole answer, so all is asked for at once.
        if (guards.Count > 0 && !guards.Contains("no"))
        {
            lines.Add($"/guard:cf,longjmp{(guards.Contains("ehcont") ? ",ehcont" : string.Empty)}");
        }
        return [.. lines, .. Always.Select(a => Quoted(Path.Combine(parts, a))), "/NODEFAULTLIB", .. OtherNames.Concat(isArm ? [] : ["_setjmp=__intrinsic_setjmpex"]).Select(n => $"/alternatename:{n}")];
    }

    private string Changed(string line, Func<string, string> listed)
    {
        if (File().Match(line) is { Success: true } file)
        {
            string path = file.Groups["path"].Value, own = Path.Combine(parts, path);
            // One named alone is Windows' own, by the import library Microsoft's tools would have brought.
            return Quoted(Path.GetFileName(path) == path && System.IO.File.Exists(own) ? own : listed(path));
        }
        // The managed code stays in a section of its own: LLVM's linker would put it before .NET's marks of where it begins and ends.
        return line.Replace("/MERGE:.managedcode=.text", string.Empty, StringComparison.OrdinalIgnoreCase).Trim()
            is var kept && kept.StartsWith("/SOURCELINK:", StringComparison.OrdinalIgnoreCase) ? "/pdbstream:sourcelink=" + kept["/SOURCELINK:".Length..] : kept;
    }

    private static string Quoted(string path) => $"\"{path}\"";

    [GeneratedRegex(@"^/guard:(?<what>[\w,]+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Guard();

    [GeneratedRegex("^/(NO)?DEFAULTLIB:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DefaultLibrary();

    [GeneratedRegex("^\"?(?<path>[^\"/][^\"]*\\.(obj|lib))\"?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex File();
}

/// <summary>Something the package can't link, by its code and in words for whoever publishes.</summary>
internal sealed class NotLinked(string code, string message) : Exception(message)
{
    public string Code => code;
}
