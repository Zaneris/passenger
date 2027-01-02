using System.Reflection;
using System.Runtime.InteropServices;
using Passenger.App.Godot;
using SkiaSharp;
using static Passenger.Tests.Win32Asked;

namespace Passenger.Tests;

/// <summary>The answers Windows Forms runs on where there is no Windows (<see cref="Win32Asked"/>), and the pictures drawn by them.</summary>
[Collection(Beside.Name)]
public sealed class Win32AnswersTests
{
    /// <summary>Windows' functions, controls, theme and drawing answered as Windows does; the areas that take longest have classes of their own beside this one.</summary>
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
    [InlineData("through")]
    [InlineData("bare")]
    [InlineData("clicks")]
    [InlineData("registry")]
    [InlineData("counters")]
    [InlineData("inis")]
    [InlineData("onebyte")]
    [InlineData(Hooks)]
    [InlineData(Pages)]
    [InlineData("addresses")]
    [InlineData("byhand")]
    [InlineData("byhandclips")]
    [InlineData(Managed)]
    [InlineData("clips")]
    [InlineData("copies")]
    [InlineData("titles")]
    [InlineData("dialogs")]
    [InlineData("helps")]
    [InlineData("help-windows")]
    [InlineData("colors")]
    [InlineData("fonts")]
    [InlineData("prints")]
    [InlineData("setups")]
    [InlineData("readers")]
    [InlineData("emoji")]
    [InlineData("headings")]
    [InlineData("sent")]
    [InlineData("strips")]
    [InlineData(Menus)]
    [InlineData("strip-boxes")]
    [InlineData(Boxes)]
    [InlineData("saves")]
    [InlineData("gif-frames")]
    [InlineData("icon-pictures")]
    [InlineData("gone")]
    [InlineData("unseen")]
    [InlineData("formats")]
    [InlineData(Dark)]
    [InlineData("controls")]
    [InlineData("theme")]
    [InlineData("drawing")]
    [InlineData("breaks")]
    [InlineData("fitted")]
    [InlineData("contained")]
    [InlineData("tabs")]
    [InlineData("tab-states")]
    [InlineData("regions")]
    [InlineData("emptied")]
    public Task The_answers_windows_forms_runs_on_are_windows_own(string area) => HoldAsync(area);

    /// <summary>Whichever class asks it.</summary>
    [Fact]
    public void Every_area_windows_was_asked_is_asked_here_once()
    {
        // A web page's are asked below, and the designer's by WinFormsAnswersTests.
        string[] apart = ["Differs", "elements", "scripts", "queries", "says", "forms", "page-states", "page-least", "page-markup", "page-mode"];
        string[] told = [.. Directory.EnumerateFiles(Path.GetDirectoryName(Told("Differs.txt"))!, "*.txt").Select(file => Path.GetFileNameWithoutExtension(file)).Except(apart).Order(StringComparer.Ordinal)];
        string[] asked = [.. typeof(Win32AnswersTests).Assembly.GetTypes().SelectMany(type => type.GetMethods()).Where(method => method.Name == nameof(The_answers_windows_forms_runs_on_are_windows_own))
            .SelectMany(method => method.GetCustomAttributes<InlineDataAttribute>()).Select(each => (string)each.Data[0]!).Order(StringComparer.Ordinal)];
        Assert.Equal(told, asked);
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
        await HoldAsync("queries", display);
        await HoldAsync("says", display);
        await HoldAsync("page-states", display);
        await HoldAsync("page-least", display);
        await HoldAsync("page-markup", display);
        await HoldAsync("page-mode", display);
    }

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
