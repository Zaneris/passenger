using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Passenger.App.Godot;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>The answers Windows Forms runs on where there is no Windows (src/Passenger.Win32) held to what Windows told of the
/// same questions: tests/Win32Asks asks them of either, and Told/ keeps what Windows said and the pictures it drew. Where the
/// answers are told otherwise, Told/Differs.txt says so and why.</summary>
[Collection(Beside.Name)]
public sealed partial class Win32AnswersTests
{
    private const string OnlyElsewhere = "Windows Forms runs on Passenger's answers only where there is no Windows";

    private static string Told(string name) => Path.Combine(Debuggees.Root, "tests", "Win32Asks", "Told", name);

    private static string Built(string name) => Path.Combine(Debuggees.Root, "artifacts", "bin", name, Path.GetFileName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)), name + ".dll");

    private static string Asks => Built("Win32Asks");

    /// <summary>Windows Management is asked by a program compiled against Passenger's, as an app is against .NET's.</summary>
    private const string Managed = "management", Pages = "pages";

    /// <summary>What is asked of windows somebody sees, over off-screen ones: a message box waits for a person only there, and a window
    /// has the keys.</summary>
    private const string Boxes = "boxes", Dark = "dark", Common = "common", DarkCommon = "dark-common", Hooks = "hooks", Menus = "menus";

    /// <summary>An app's windows inside its main one: asked of plain windows and of Windows Forms', and drawn.</summary>
    private const string Mdi = "mdi", DarkMdi = "dark-mdi", MdiForms = "mdi-forms", MdiStands = "mdi-stands", MdiBorders = "mdi-borders", MdiHands = "mdi-hands", MdiMenus = "mdi-menus";

    private static readonly string[] Shown = [Boxes, Dark, Common, DarkCommon, Hooks, Menus];

    /// <summary>An area's differences allowed: the start of each question told otherwise. A line that is neither one nor a remark fails.</summary>
    private static List<string> Allowed(string area)
    {
        string[][] all = [.. File.ReadLines(Told("Differs.txt")).Where(line => !line.StartsWith('#')).Select(line => line.Split(" | "))];
        string[]? other = Array.Find(all, parts => parts.Length != 3 || Array.Exists(parts, string.IsNullOrWhiteSpace));
        Assert.True(other is null, $"Told/Differs.txt has a line that is no area, question and reason: {string.Join(" | ", other ?? [])}");
        return [.. all.Where(parts => parts[0] == area).Select(parts => parts[1])];
    }

    /// <summary>Asks the questions over the answers, as the designer runs; what the program said.</summary>
    private static Task AskAsync(params string[] arguments) => AskOnAsync(display: null, arguments);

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

    private static void HoldToList(string area, List<(string Question, string Why)> differing)
    {
        List<string> allowed = Allowed(area);
        List<string> unexpected = [.. differing.Where(each => !allowed.Any(start => each.Question.StartsWith(start, StringComparison.Ordinal))).Select(each => $"{each.Question}\n{each.Why}")];
        Assert.True(unexpected.Count == 0, $"{unexpected.Count} answers are no longer Windows' ({area}):\n{string.Join('\n', unexpected.Take(20))}");
        string[] stale = [.. allowed.Where(start => !differing.Any(each => each.Question.StartsWith(start, StringComparison.Ordinal)))];
        Assert.True(stale.Length == 0, $"Told/Differs.txt lists what is Windows' answer now ({area}): {string.Join(", ", stale)}");
    }

    /// <summary>Windows' functions, controls, theme and drawing answered as Windows does: numbers with a fraction to within a
    /// third of a pixel or two in a hundred, as two drawings of a curve differ.</summary>
    [Theory]
    [InlineData("windows")]
    [InlineData(Mdi)]
    [InlineData(MdiForms)]
    [InlineData(MdiStands)]
    [InlineData(MdiBorders)]
    [InlineData(MdiHands)]
    [InlineData(MdiMenus)]
    [InlineData("fronts")]
    [InlineData("stacked")]
    [InlineData("clicks")]
    [InlineData("bars")]
    [InlineData("typing")]
    [InlineData("steps")]
    [InlineData("dates")]
    [InlineData("datewords")]
    [InlineData("rich")]
    [InlineData("registry")]
    [InlineData("counters")]
    [InlineData("inis")]
    [InlineData(Hooks)]
    [InlineData(Pages)]
    [InlineData("addresses")]
    [InlineData("byhand")]
    [InlineData("byhandclips")]
    [InlineData(Managed)]
    [InlineData("drags")]
    [InlineData("clips")]
    [InlineData("lists")]
    [InlineData("combos")]
    [InlineData("tips")]
    [InlineData("shown-tips")]
    [InlineData("completes")]
    [InlineData("views")]
    [InlineData("framed")]
    [InlineData("trees")]
    [InlineData("grids")]
    [InlineData("dialogs")]
    [InlineData("colors")]
    [InlineData("fonts")]
    [InlineData("prints")]
    [InlineData("setups")]
    [InlineData("readers")]
    [InlineData("emoji")]
    [InlineData("headings")]
    [InlineData("sent")]
    [InlineData("buttons")]
    [InlineData("strips")]
    [InlineData(Menus)]
    [InlineData("sendkeys")]
    [InlineData("strip-boxes")]
    [InlineData("links")]
    [InlineData("scrolled")]
    [InlineData("mirrored")]
    [InlineData(Boxes)]
    [InlineData(Dark)]
    [InlineData("controls")]
    [InlineData("theme")]
    [InlineData("drawing")]
    public async Task The_answers_windows_forms_runs_on_are_windows_own(string area)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), OnlyElsewhere);
        await HoldAsync(area, display: null);
    }

    /// <summary>A page's elements, its scripts and what is written into it, in a real web view: only one that runs scripts has any to tell of.</summary>
    [Fact]
    public async Task What_a_pages_elements_and_scripts_give_a_program_is_windows_own()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() && NativeLibrary.TryLoad("libwebkit2gtk-4.1.so.0", out _), "Needs WebKitGTK, which alone shows a page in the windows of an X server of the test's");
        string? display = await VirtualDisplays.OpenAsync(TestContext.Current.CancellationToken);
        Assert.SkipWhen(display is null, "Xvfb is not installed, so no X server draws to memory here");
        await HoldAsync("elements", display);
        await HoldAsync("scripts", display);
        await HoldAsync("says", display);
    }

    private static async Task HoldAsync(string area, string? display)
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

    private const string Lists = "lists", DarkLists = "dark-lists", Turned = "turned";

    /// <summary>The system's controls and GDI+'s shapes look as they do on Windows 11: no more of a picture's pixels than its letters'
    /// edges are lighter or darker by a quarter, and an area of one color, which may say that a thing is chosen or greyed, is of that color.</summary>
    [Fact]
    public async Task The_systems_controls_and_drawings_look_as_they_do_on_windows()
    {
        const double Most = 0.04;
        Assert.SkipWhen(OperatingSystem.IsWindows(), OnlyElsewhere);
        string folder = TestFolders.Create("win32-pictures-");
        await AskAsync("pictures", folder);
        // An app is dark from its start on, so each of these is one of its own.
        foreach (string only in new[] { Boxes, Common, DarkCommon, "dark-theme", "dark-keys", "dark-combo-open", Lists, DarkLists, Turned, Mdi, DarkMdi, MdiMenus, "dark-mdi-menus" })
        {
            await AskAsync("pictures", folder, only);
        }
        List<(string, string)> differing = [];
        foreach (string told in Directory.EnumerateFiles(Told("pictures"), "*.png").Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(told);
            double share = Differing(told, Path.Combine(folder, name + ".png"));
            if (share > Most)
            {
                differing.Add((name, $"  {share:P1} of its pixels differ"));
            }
            else if (OtherGround(told, Path.Combine(folder, name + ".png")) is { } ground)
            {
                differing.Add((name, $"  {ground}"));
            }
            else if (Unread(told, Path.Combine(folder, name + ".png")) is { } words)
            {
                differing.Add((name, $"  {words}"));
            }
        }
        HoldToList("pictures", differing);
    }

    /// <summary>The share of a picture's pixels that differ in light by more than a quarter; all where it is of another size or none.</summary>
    private static double Differing(string told, string drawn)
    {
        const int Quarter = 60;
        using SKBitmap windows = SKBitmap.Decode(told);
        using SKBitmap? here = File.Exists(drawn) ? SKBitmap.Decode(drawn) : null;
        if (here is null || here.Width != windows.Width || here.Height != windows.Height)
        {
            return 1;
        }
        return windows.Pixels.Zip(here.Pixels).Count(pair => Math.Abs(Light(pair.First) - Light(pair.Second)) > Quarter) / (double)windows.Pixels.Length;

        static int Light(SKColor color) => ((color.Red * 299) + (color.Green * 587) + (color.Blue * 114)) / 1000;
    }

    /// <summary>The first place where what stands out from its ground on Windows by 4.5 to 1 at least, as words that can be read do, stands out here by less, and by less
    /// than half as much: white words on white are few enough pixels to pass as the edges of letters.</summary>
    private static string? Unread(string told, string drawn)
    {
        const int Across = 24, Down = 12, Near = 2;
        const double Read = 4.5, Part = 0.5;
        using SKBitmap windows = SKBitmap.Decode(told);
        using SKBitmap here = SKBitmap.Decode(drawn);
        for (int y = 0; y + Down <= windows.Height; y += Down)
        {
            for (int x = 0; x + Across <= windows.Width; x += Across)
            {
                SKRectI at = SKRectI.Create(x, y, Across, Down);
                if (StandsOut(windows, at) is >= Read and double theirs && StandsOut(here, SKRectI.Inflate(at, Near, Near)) is < Read and double ours && ours < theirs * Part)
                {
                    return $"at {x},{y} what stands out by {theirs:0.0} to 1 on Windows does by {ours:0.0} here";
                }
            }
        }
        return null;
    }

    /// <summary>How far a part of a picture stands out from its most common color, as WCAG reckons contrast: by as much as a few of its pixels do, more than one letter's
    /// edge that falls into it.</summary>
    private static double StandsOut(SKBitmap picture, SKRectI at)
    {
        const int Few = 6;
        at.Intersect(new SKRectI(0, 0, picture.Width, picture.Height));
        Dictionary<SKColor, int> colors = [];
        for (int y = at.Top; y < at.Bottom; y++)
        {
            for (int x = at.Left; x < at.Right; x++)
            {
                SKColor color = picture.GetPixel(x, y);
                colors[color] = colors.GetValueOrDefault(color) + 1;
            }
        }
        double ground = Light(colors.MaxBy(each => each.Value).Key);
        int left = Few;
        foreach ((double contrast, int count) in colors.Select(each => (Contrast(Light(each.Key), ground), each.Value)).OrderByDescending(each => each.Item1))
        {
            left -= count;
            if (left <= 0)
            {
                return contrast;
            }
        }
        return 1;

        static double Contrast(double one, double other) => (Math.Max(one, other) + 0.05) / (Math.Min(one, other) + 0.05);

        static double Light(SKColor color) => (0.2126 * Part(color.Red)) + (0.7152 * Part(color.Green)) + (0.0722 * Part(color.Blue));

        static double Part(byte of) => of / 255.0 is var share && share <= 0.03928 ? share / 12.92 : Math.Pow((share + 0.055) / 1.055, 2.4);
    }

    /// <summary>The first color that fills an area of Windows' picture and is another here, for more than a fifth of what it fills: light grey for white
    /// differs too little in light to be seen by it.</summary>
    private static string? OtherGround(string told, string drawn)
    {
        const int Least = 20, Near = 6, LeastShare = 200, Fifth = 5;
        using SKBitmap windows = SKBitmap.Decode(told);
        using SKBitmap here = SKBitmap.Decode(drawn);
        SKColor[] theirs = windows.Pixels, ours = here.Pixels;
        Dictionary<SKColor, (int All, int Other, SKColor As)> grounds = [];
        for (int i = windows.Width + 1; i < theirs.Length - windows.Width - 1; i++)
        {
            SKColor color = theirs[i];
            if (!IsInside(i, color))
            {
                continue;
            }
            (int all, int other, SKColor before) = grounds.GetValueOrDefault(color);
            bool differs = Math.Abs(color.Red - ours[i].Red) > Near || Math.Abs(color.Green - ours[i].Green) > Near || Math.Abs(color.Blue - ours[i].Blue) > Near;
            grounds[color] = (all + 1, other + (differs ? 1 : 0), differs ? ours[i] : before);
        }
        foreach ((SKColor color, (int all, int other, SKColor before)) in grounds)
        {
            if (all >= Math.Max(Least, theirs.Length / LeastShare) && other * Fifth > all)
            {
                return $"{color} fills {all} of its pixels, {other} of them here of another color, as {before}";
            }
        }
        return null;

        // One whose neighbors are all of its color, so no edge of a letter's or a line's.
        bool IsInside(int at, SKColor color)
        {
            for (int row = -windows.Width; row <= windows.Width; row += windows.Width)
            {
                if (theirs[at + row - 1] != color || theirs[at + row] != color || theirs[at + row + 1] != color)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
