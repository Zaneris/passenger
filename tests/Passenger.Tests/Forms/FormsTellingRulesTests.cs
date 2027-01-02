using System.Text.RegularExpressions;

namespace Passenger.Tests.Forms;

/// <summary>What the Windows Forms layer has to say goes by one way, which a person reads (src/Passenger.FormsLayer's Telling): nothing in it writes anywhere by itself.</summary>
public sealed partial class FormsTellingRulesTests
{
    private static readonly string[] Layer = ["Passenger.Win32", "Passenger.WindowsForms", "Passenger.WindowsForms.SqlServer", "Passenger.FormsWindows", "Passenger.FormsHost", "Passenger.FormsLayer", "Passenger.FormsBrowser", "Passenger.Management"];

    /// <summary>The one way itself, and the host's word to who starts it with no program.</summary>
    private static readonly string[] Allowed = ["Telling.cs", "Program.cs"];

    [Fact]
    public void Nothing_in_the_layer_writes_a_line_by_itself()
    {
        string source = Path.Combine(Debugging.Helpers.Debuggees.Root, "src");
        string[] files = [.. Layer.Select(name => Path.Combine(source, name)).Where(Directory.Exists).SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))];
        Assert.True(files.Length > Layer.Length, "the layer's sources aren't where they were");
        string[] writing = [.. files.Where(file => !Allowed.Contains(Path.GetFileName(file)) && Writes().IsMatch(File.ReadAllText(file))).Select(file => Path.GetRelativePath(source, file))];
        Assert.True(writing.Length == 0, $"these write by themselves, where nobody may read it: tell it by Failures.Tell, by Failures.TellCaller where only the program's own call matters, or by Passenger.WindowsForms' App.Tell in what lies beside the app: {string.Join(", ", writing)}");
    }

    [GeneratedRegex(@"\bConsole\.(Error|Out|Write)|\b(Debug|Trace)\.(Write|Print|Trace)|\bEventLog\.Write", RegexOptions.CultureInvariant)]
    private static partial Regex Writes();
}
