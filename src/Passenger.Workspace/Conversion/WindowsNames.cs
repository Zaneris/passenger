using System.Text.RegularExpressions;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>What an app's code and settings name that is there under Windows alone, though every call to it works anywhere: a serial port by Windows' name of it, and a SQL Server
/// elsewhere that knows the person by their Windows account.</summary>
public static partial class WindowsNames
{
    /// <summary>The names of this machine, whose SQL Server the package Passenger.WindowsForms stands in for where none answers.</summary>
    private static readonly string[] Here = [".", "(local)", "localhost", "127.0.0.1", "::1", "[::1]", "(localdb)"];

    /// <summary>Each line that names one, in a project's files.</summary>
    /// <param name="read">A file's text; null for none.</param>
    public static IReadOnlyList<PlannedNote> In(IEnumerable<string> files, Func<string, string?> read)
    {
        List<(string Path, string Text)> texts = [.. files.Select(path => (path, Text: read(path)!)).Where(file => file.Text is not null)];
        // COM3 is many a thing in a program without a serial port.
        bool hasPorts = texts.Any(file => file.Text.Contains("SerialPort", StringComparison.Ordinal));
        List<PlannedNote> notes = [];
        foreach ((string path, string text) in texts)
        {
            int line = 0;
            foreach (ReadOnlySpan<char> each in text.AsSpan().EnumerateLines())
            {
                line++;
                if (each.TrimStart().StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }
                if (hasPorts && Port().IsMatch(each))
                {
                    string port = Port().Match(each.ToString()).Value;
                    notes.Add(new PlannedNote(path, line, ConversionWords.SerialPortName(port)) { Named = port });
                }
                if (SignsIn().IsMatch(each) && Server().Match(each.ToString()) is { Success: true } match && match.Groups["server"].Value.Trim() is { Length: > 0 } server && !IsHere(server))
                {
                    notes.Add(new PlannedNote(path, line, ConversionWords.SignsInByWindows(Words.Verbatim(server.Replace(@"\\", @"\", StringComparison.Ordinal)))) { Named = server });
                }
            }
        }
        return notes;
    }

    private static bool IsHere(string server)
    {
        string machine = server.Split([',', '\\'])[0].Trim();
        machine = machine[(machine.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase) || machine.StartsWith("lpc:", StringComparison.OrdinalIgnoreCase) ? 4 : 0)..];
        return Here.Contains(machine, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>A port's name whole, or its beginning where code joins the number to it.</summary>
    [GeneratedRegex("""(?<=["'>])COM([1-9][0-9]{0,2}(?=["'<])|(?="\s*\+|\{))""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Port();

    [GeneratedRegex(@"\b(integrated\s+security|trusted_connection)\s*=\s*(true|yes|sspi)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SignsIn();

    [GeneratedRegex(@"\b(data\s+source|server|address|addr|network\s+address)\s*=\s*(?<server>[^;""'<>&{]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Server();
}
