namespace Passenger.Win32;

/// <summary>What each function of Windows' that nobody answers yet is for, in words a program's author reads (Unanswered.txt).</summary>
internal static class Purposes
{
    private const string List = "Unanswered.txt";

    /// <summary>Each line what some functions are for, a colon, and their names; or a comment after a #.</summary>
    public static Dictionary<string, string> Read()
    {
        using StreamReader lines = new(typeof(Purposes).Assembly.GetManifestResourceStream(List)!);
        return lines.ReadToEnd().Split('\n').Where(line => !line.StartsWith('#')).Select(line => line.Split(':', 2)).Where(parts => parts.Length == 2)
            .SelectMany(parts => parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(name => (Name: name.TrimEnd('\r'), Purpose: parts[0]))).ToDictionary(each => each.Name, each => each.Purpose, StringComparer.Ordinal);
    }
}
