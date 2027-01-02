using System.Globalization;
using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>Asks the answers Windows Forms runs on where there is no Windows (src/Passenger.Win32) what Windows was asked, and holds them to what it told: tests/Win32Asks asks
/// either, an area at a time, and Told/ keeps what Windows said. Where the answers are told otherwise, Told/Differs.txt says so and why.</summary>
internal static partial class Win32Asked
{
    public const string OnlyElsewhere = "Windows Forms runs on Passenger's answers only where there is no Windows";

    public static string Told(string name) => Path.Combine(Debuggees.Root, "tests", "Win32Asks", "Told", name);

    private static string Built(string name) => Path.Combine(Debuggees.Root, "artifacts", "bin", name, Path.GetFileName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)), name + ".dll");

    private static string Asks => Built("Win32Asks");

    /// <summary>Windows Management is asked by a program compiled against Passenger's, as an app is against .NET's.</summary>
    public const string Managed = "management", Pages = "pages";

    /// <summary>What is asked of windows somebody sees, over off-screen ones: a message box waits for a person only there, and a window
    /// has the keys.</summary>
    public const string Boxes = "boxes", Dark = "dark", Common = "common", DarkCommon = "dark-common", Hooks = "hooks", Menus = "menus";

    /// <summary>An app's windows inside its main one: asked of plain windows and of Windows Forms', and drawn.</summary>
    public const string Mdi = "mdi", DarkMdi = "dark-mdi", MdiForms = "mdi-forms", MdiStands = "mdi-stands", MdiBorders = "mdi-borders", MdiHands = "mdi-hands", MdiMenus = "mdi-menus";

    private static readonly string[] Shown = [Boxes, Dark, Common, DarkCommon, Hooks, Menus];

    /// <summary>What a reason begins with where the answer goes by the faces a machine has: it may be Windows' on one system and not on another.</summary>
    private const string ByFaces = "by this machine's faces";

    /// <summary>What one begins with where the answer is another each time, on Windows too: it may be the one told by chance.</summary>
    private const string ByChance = "by chance";

    /// <summary>An area's differences allowed: the start of each question told otherwise, and whether it is so on every system. A line that is neither one nor a remark fails.</summary>
    private static List<(string Start, bool Always)> Allowed(string area)
    {
        string[][] all = [.. File.ReadLines(Told("Differs.txt")).Where(line => !line.StartsWith('#')).Select(line => line.Split(" | "))];
        string[]? other = Array.Find(all, parts => parts.Length != 3 || Array.Exists(parts, string.IsNullOrWhiteSpace));
        Assert.True(other is null, $"Told/Differs.txt has a line that is no area, question and reason: {string.Join(" | ", other ?? [])}");
        return [.. all.Where(parts => parts[0] == area).Select(parts => (parts[1], !parts[2].StartsWith(ByFaces, StringComparison.Ordinal) && !parts[2].StartsWith(ByChance, StringComparison.Ordinal)))];
    }

    /// <summary>Asks the questions over the answers, as the designer runs; what the program said.</summary>
    public static Task AskAsync(params string[] arguments) => AskOnAsync(display: null, arguments);

    /// <summary>The same, in the windows of an X server where one is named: what its web view and GTK say of the machine there is no fault of the program's.</summary>
    private static async Task AskOnAsync(string? display, params string[] arguments)
    {
        const string PipeVariable = "PASSENGER_UNSEEN_PIPE", Nobody = "unseen-nobody";
        string program = arguments[0] == Managed ? Built("FormsApp") : Asks;
        System.Diagnostics.ProcessStartInfo start = ChildProcesses.FormsCommand(program, arguments);
        Forms.FormsAppRun.AtHome(start, PathNames.Canonical(TestFolders.Create("asks-home-")));
        // A web page lies in a window somebody sees, as those of Shown do.
        if (arguments.Intersect(Shown).Any() || arguments[0] == Pages)
        {
            int at = start.ArgumentList.IndexOf(program);
            start.ArgumentList.Insert(at, Built("FormsUnseen"));
            start.ArgumentList.Insert(at, "--windows");
            start.Environment[PipeVariable] = Nobody;
        }
        if (display is not null)
        {
            int at = start.ArgumentList.IndexOf(program);
            start.ArgumentList.Insert(at, Built("Passenger.FormsWindows"));
            start.ArgumentList.Insert(at, "--windows");
            start.Environment["DISPLAY"] = display;
        }
        ChildResult result = await ChildProcesses.RunAsync(start, cancel: TestContext.Current.CancellationToken);
        // It asks for what there are limits to as well, each of which is told as to any program.
        string[] errors = display is not null ? [] : [.. result.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(line => !line.StartsWith("passenger-forms: ", StringComparison.Ordinal))];
        Assert.True(result.ExitCode == 0 && errors.Length == 0, $"Win32Asks {string.Join(' ', arguments)} ended with {result.ExitCode}: {result.Error}{result.Output}");
    }

    public static void HoldToList(string area, List<(string Question, string Why)> differing)
    {
        List<(string Start, bool Always)> allowed = Allowed(area);
        List<string> unexpected = [.. differing.Where(each => !allowed.Any(one => each.Question.StartsWith(one.Start, StringComparison.Ordinal))).Select(each => $"{each.Question}\n{each.Why}")];
        Assert.True(unexpected.Count == 0, $"{unexpected.Count} answers are no longer Windows' ({area}):\n{string.Join('\n', unexpected.Take(20))}");
        string[] stale = [.. allowed.Where(one => one.Always && !differing.Any(each => each.Question.StartsWith(one.Start, StringComparison.Ordinal))).Select(one => one.Start)];
        Assert.True(stale.Length == 0, $"Told/Differs.txt lists what is Windows' answer now ({area}): {string.Join(", ", stale)}");
    }

    /// <summary>An area asked over the answers, as the designer runs: numbers with a fraction are Windows' to within a third of a pixel or two in a hundred, as two drawings of a
    /// curve differ.</summary>
    public static Task HoldAsync(string area)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), OnlyElsewhere);
        return HoldAsync(area, display: null);
    }

    public static async Task HoldAsync(string area, string? display)
    {
        string told = Path.Combine(TestFolders.Create("win32-asks-"), area + ".txt");
        await AskOnAsync(display, area, told);
        Dictionary<string, string> here = Read(told);
        HoldToList(area, [.. Read(Told(area + ".txt")).Where(asked => !here.TryGetValue(asked.Key, out string? answer) || !Same(asked.Value, answer))
            .Select(asked => (asked.Key, $"  Windows: {asked.Value}\n  here:    {here.GetValueOrDefault(asked.Key, "(not answered)")}"))]);
    }

    private static Dictionary<string, string> Read(string file) =>
        File.ReadLines(file).Where(line => line.Contains(" = ", StringComparison.Ordinal)).Select(line => line.Split(" = ", 2)).GroupBy(parts => parts[0]).ToDictionary(group => group.Key, group => group.Last()[1]);

    private static bool Same(string told, string answer)
    {
        const double Near = 0.35, Part = 0.02;
        return told == answer || (Number().Replace(told, "#") == Number().Replace(answer, "#") && Number().Matches(told).Zip(Number().Matches(answer)).All(pair => IsNear(pair.First.Value, pair.Second.Value)));

        static bool IsNear(string a, string b)
        {
            (double one, double two) = (double.Parse(a, CultureInfo.InvariantCulture), double.Parse(b, CultureInfo.InvariantCulture));
            return one == two || ((a + b).Contains('.', StringComparison.Ordinal) && Math.Abs(one - two) <= Math.Max(Near, Math.Abs(one) * Part));
        }
    }

    [GeneratedRegex(@"-?\d+(\.\d+)?", RegexOptions.CultureInvariant)]
    private static partial Regex Number();
}
