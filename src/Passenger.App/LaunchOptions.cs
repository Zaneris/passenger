using System.Globalization;
using Avalonia;
using Avalonia.Input;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>The command line: <c>passenger [PATH | --worktree NAME] [--file F]... [--caret L:C [--zero-based]] [--theme T] [--look L|SOURCE::NAME] [--scheme S|SOURCE::NAME] [--language TAG]
/// [--run [NAME] | --debug [NAME]]</c>, PATH a folder, a file, or a solution or project opened as the workspace, whose run
/// configuration NAME (as Edit Configurations names it; the one chosen without) Run or Debug starts once its projects are read, a name none has fatal,
/// <c>--worktree</c> a worktree, by branch or folder, of the repository Passenger is started in, opened as Open Worktree… opens one (<see cref="WorktreeLaunch"/>);
/// a screenshot with the steps before it, <c>--run</c> and <c>--debug</c> steps too, and pictures along the way in another language or theme (<c>--set-language</c>,
/// <c>--set-theme</c>, <c>--set-look</c>, <c>--set-scheme</c>, <c>--picture</c>); or the Model Context Protocol server: <c>--mcp [PATH]</c> (an IDE with no window, on standard input and output),
/// <c>--mcp-attach [PID] [FOLDER]</c> (the agent's server, joining the window over the folder at its first call), and
/// <c>--no-mcp</c> (a window that never lets agents in; a screenshot's lets in only its own <c>--agent</c>);
/// <c>--headless</c> is a person's window with nobody at it; <c>--new-window</c> a window with nothing open. A flag it does not know, a value it cannot read or out of
/// range, or one the mode does not take is fatal, never ignored.</summary>
public sealed record LaunchOptions(string? Folder, IReadOnlyList<string> Files, TextPosition? Caret, ThemeChoice? Theme, ScreenshotOptions? Screenshot)
{
    /// <summary>What sets a theme's source apart from its name on the command line.</summary>
    private const string SourceAndName = "::";

    /// <summary>A theme or scheme as <c>SOURCE::NAME</c> names it: its source as Settings | Appearance takes one (a folder's
    /// full path, owner/name, an address), then its name; fetched and kept as a person's choice is where not kept yet.</summary>
    private static NamedTheme Sourced(string flag, string text)
    {
        int split = text.LastIndexOf(SourceAndName, StringComparison.Ordinal);
        string name = text[(split + SourceAndName.Length)..].Trim();
        if (split <= 0 || name.Length == 0)
        {
            throw new MalformedException(CommandLineWords.SourceAndNameTaken(Words.Verbatim(flag), Words.Verbatim(text)));
        }
        ThemeSource source = ThemeSource.Of(text[..split], out Words? why)
            ?? throw new MalformedException(CommandLineWords.NoSourceNamed(Words.Verbatim(flag), Words.Verbatim(text), why ?? Words.Verbatim(string.Empty)));
        return new NamedTheme(new SourcedTheme(source.Name, name));
    }

    /// <summary>The flags that may be given more than once: each is one more file or one more step.</summary>
    private static readonly HashSet<string> Repeatable = ["--file", "--type", "--key", "--click", "--click-name", "--double-click", "--right-click", "--middle-click", "--drag", "--drag-hold", "--hover", "--scroll", "--wait", "--wait-for", "--open", "--agent",
        "--set-language", "--set-theme", "--set-look", "--set-scheme", "--picture"];

    /// <summary>What only a screenshot takes: its window, its picture and the steps before it.</summary>
    private static readonly HashSet<string> ScreenshotOnly = ["--size", "--scale", "--crop", "--window-buttons", "--untrusted", "--first-start", "--offer-agents", "--type", "--key", "--click", "--click-name", "--double-click", "--right-click", "--middle-click", "--drag", "--drag-hold", "--hover", "--scroll", "--wait", "--wait-for", "--open", "--agent",
        "--set-language", "--set-theme", "--set-look", "--set-scheme", "--picture"];

    /// <summary>A screenshot's longest side in pixels: a frame 16384 pixels square is already a gigabyte, and the headless
    /// window draws none at 24000.</summary>
    private const double LargestSide = 16384;

    public McpMode Mcp { get; init; }

    /// <summary><c>--headless</c>: a person's window on the headless platform, which <c>--mcp-attach</c> starts in
    /// place of the installed app under <see cref="Mcp.McpProxy.StartVariable"/>.</summary>
    public bool Headless { get; init; }

    /// <summary>The process <c>--mcp-attach</c> names, or null for any Passenger's windows.</summary>
    public int? AttachTo { get; init; }

    /// <summary>Whether the window may listen for agents on its socket once its Enable MCP Server setting is on
    /// (<c>--no-mcp</c> says never).</summary>
    public bool ListenForAgents { get; init; } = true;

    /// <summary>The solution (.sln, .slnx), solution filter (.slnf) or C# project (.csproj) PATH names, the workspace over
    /// <see cref="Folder"/>, its own folder.</summary>
    public string? Workspace { get; init; }

    /// <summary>Every worktree's folder of the repository <c>--worktree</c> names one of, <see cref="Folder"/>, or null for
    /// a launch naming none: a running Passenger's window on any of them chooses what opens there over <see cref="Workspace"/>,
    /// which Recent Solutions chose.</summary>
    public IReadOnlyList<string>? Worktrees { get; init; }

    /// <summary>The folder git keeps the repository of <see cref="Worktrees"/> in (its common folder), whose trust the
    /// worktree opens with, as Open Worktree… opens one; null for a launch naming none.</summary>
    public string? Repository { get; init; }

    /// <summary>The theme <c>--look</c> names over the one kept, or null for that one: Passenger's own, one it carries, one
    /// it carried before its themes moved to its themes repository, read from there, or any by <c>SOURCE::NAME</c>.</summary>
    public NamedTheme? Look { get; init; }

    /// <summary>The code's colours <c>--scheme</c> names over the ones kept, or null for those: the theme's own, the
    /// scheme Passenger carried before, read from its themes repository, or any by <c>SOURCE::NAME</c>.</summary>
    public NamedTheme? Scheme { get; init; }

    /// <summary>The language <c>--language</c> names over the one kept, or null for that one: English (<c>en</c>), a language
    /// Passenger carries, or a pseudo-locale (<c>qps-ploc</c>, <c>qps-plocm</c>), which shows every word extracted. One no
    /// installed face draws is refused as Avalonia is set up, which alone can tell (<see cref="ScriptFonts.Lacking"/>).</summary>
    public UiLanguage? Language { get; init; }

    /// <summary>The run configuration <c>--run</c> or <c>--debug</c> starts in the window once the folder opened has read
    /// its projects (<see cref="MainWindow.StartedRun"/>), or null; a screenshot's is one of its steps.</summary>
    public ConfigurationStart? Starts { get; init; }

    /// <summary><c>--new-window</c>: a window with nothing open, the running Passenger's when one takes the launch, else the
    /// first window, which then reopens nothing.</summary>
    public bool NewWindow { get; init; }

    /// <summary>The flag asking for <see cref="NewWindow"/>, which the taskbar's New Window task starts Passenger with.</summary>
    public const string NewWindowFlag = "--new-window";

    /// <summary>The flag alone, which says what this Passenger is (<see cref="Product.Named"/>) and starts nothing.</summary>
    public const string VersionFlag = "--version";

    public static LaunchOptions Empty { get; } = new(null, [], null, null, null);

    /// <summary>Whether the argument at <paramref name="at"/> is, on macOS, a key of AppKit's argument domain before its value
    /// (<c>-AppleLanguages (de)</c>, as <c>open --args</c> gives it), which the system reads from the process's own
    /// arguments: one dash and a key of Apple's or AppKit's, never one of Passenger's flags.</summary>
    private static bool IsAppKitArgument(IReadOnlyList<string> args, int at) => OperatingSystem.IsMacOS() && at + 1 < args.Count
        && args[at] is ['-', 'A', 'p', 'p', 'l', 'e', >= 'A' and <= 'Z', ..] or ['-', 'N', 'S', >= 'A' and <= 'Z', ..]
        && args[at].Skip(1).All(char.IsAsciiLetterOrDigit);

    /// <summary>The options the arguments ask for, the folder and files among them paths that exist, as the disk names
    /// them; anything malformed, out of range or not for the chosen mode is a <see cref="MalformedException"/> whose words
    /// name it.</summary>
    public static LaunchOptions Parse(IReadOnlyList<string> args)
    {
        // Every flag and path as given, in order, so the first one the mode does not take is the one named.
        List<string> given = [];
        HashSet<string> once = [];
        string? path = null;
        string? worktreeName = null;
        List<string> named = [];
        string? caretText = null;
        bool zeroBased = false;
        ThemeChoice? theme = null;
        NamedTheme? look = null;
        NamedTheme? scheme = null;
        UiLanguage? language = null;
        string? shot = null;
        LogicalSize size = new(1600, 1000);
        double scale = 2;
        Rect? crop = null;
        string? cropText = null;
        bool windowButtons = false;
        bool untrusted = false;
        List<ScriptStep> steps = [];
        List<(string Flag, string Text, Point At)> points = [];
        McpMode mcp = McpMode.None;
        int? attachTo = null;
        bool listen = true;
        bool headless = false;
        bool newWindow = false;
        ConfigurationStart? start = null;
        // Whether a screenshot's step opened a folder before its start's step, for a start given no PATH.
        bool openedFirst = false;
        for (int i = 0; i < args.Count; i++)
        {
            string flag = args[i];
            if (flag.Length == 0)
            {
                // Names nothing: Godot's editor fills in an empty project for a script outside its project.
                continue;
            }
            if (IsAppKitArgument(args, i))
            {
                i++;
                continue;
            }
            given.Add(flag);
            if (!flag.StartsWith('-'))
            {
                if (path is not null)
                {
                    throw new MalformedException(CommandLineWords.SecondPath(Words.Verbatim(flag), Words.Verbatim(path)));
                }
                path = flag;
                continue;
            }
            if (!Repeatable.Contains(flag) && !once.Add(flag))
            {
                throw new MalformedException(CommandLineWords.GivenTwice(Words.Verbatim(flag)));
            }
            switch (flag)
            {
                case "--mcp":
                    mcp = McpMode.Stdio;
                    break;
                case "--mcp-attach":
                    mcp = McpMode.Attach;
                    if (i + 1 < args.Count && args[i + 1].Length > 0 && args[i + 1].All(char.IsAsciiDigit))
                    {
                        i++;
                        attachTo = int.TryParse(args[i], NumberStyles.None, CultureInfo.InvariantCulture, out int pid) && pid > 0
                            ? pid
                            : throw new MalformedException(CommandLineWords.AttachTakesProcess(Words.Verbatim(args[i])));
                    }
                    break;
                case "--headless":
                    headless = true;
                    break;
                case NewWindowFlag:
                    newWindow = true;
                    break;
                case "--no-mcp":
                    listen = false;
                    break;
                case "--worktree":
                    worktreeName = Value(args, ref i, flag);
                    break;
                case "--file":
                    named.Add(Value(args, ref i, flag));
                    break;
                case "--caret":
                    caretText = Value(args, ref i, flag);
                    break;
                case "--zero-based":
                    zeroBased = true;
                    break;
                case "--theme":
                    theme = ParseTheme(flag, Value(args, ref i, flag));
                    break;
                case "--look":
                    look = ParseLook(flag, Value(args, ref i, flag));
                    break;
                case "--scheme":
                    scheme = ParseScheme(flag, Value(args, ref i, flag));
                    break;
                case "--set-theme":
                    steps.Add(new ScriptStep.Worn(ParseTheme(flag, Value(args, ref i, flag)), null, null));
                    break;
                case "--set-look":
                    steps.Add(new ScriptStep.Worn(null, ParseLook(flag, Value(args, ref i, flag)), null));
                    break;
                case "--set-scheme":
                    steps.Add(new ScriptStep.Worn(null, null, ParseScheme(flag, Value(args, ref i, flag))));
                    break;
                case "--language":
                    language = ParseLanguage(flag, Value(args, ref i, flag));
                    break;
                case "--set-language":
                    steps.Add(new ScriptStep.InLanguage(ParseLanguage(flag, Value(args, ref i, flag))));
                    break;
                case "--screenshot":
                    shot = Value(args, ref i, flag);
                    break;
                case "--picture":
                    steps.Add(new ScriptStep.Picture(PictureFile(flag, Value(args, ref i, flag))));
                    break;
                case "--size":
                    string sizeText = Value(args, ref i, flag);
                    double[] wh = Numbers(flag, sizeText, 'x', 2, "WIDTHxHEIGHT");
                    if (wh[0] < MainWindow.SmallestWidth || wh[1] < MainWindow.SmallestHeight)
                    {
                        throw new MalformedException(CommandLineWords.SizeAtLeast(Words.Verbatim(FormattableString.Invariant($"{MainWindow.SmallestWidth}x{MainWindow.SmallestHeight}")), Words.Verbatim(sizeText)));
                    }
                    size = new LogicalSize(wh[0], wh[1]);
                    break;
                case "--scale":
                    scale = Number(flag, Value(args, ref i, flag), milliseconds: false, 0.5, 8);
                    break;
                case "--crop":
                    cropText = Value(args, ref i, flag);
                    double[] box = Numbers(flag, cropText, ',', 4, "X,Y,WIDTH,HEIGHT");
                    if (box[2] == 0 || box[3] == 0)
                    {
                        throw new MalformedException(CommandLineWords.CropKeepsNothing(Words.Verbatim(cropText)));
                    }
                    crop = new Rect(box[0], box[1], box[2], box[3]);
                    break;
                case "--window-buttons":
                    windowButtons = true;
                    break;
                case "--untrusted":
                    untrusted = true;
                    break;
                case "--first-start":
                    steps.Add(new ScriptStep.FirstStart());
                    break;
                case "--offer-agents":
                    steps.Add(new ScriptStep.OfferAgents());
                    break;
                case "--type":
                    steps.Add(new ScriptStep.Type(Value(args, ref i, flag)));
                    break;
                case "--key":
                    steps.Add(new ScriptStep.Key(ParseKey(Value(args, ref i, flag))));
                    break;
                case "--wait":
                    steps.Add(new ScriptStep.Wait(TimeSpan.FromMilliseconds(Number(flag, Value(args, ref i, flag), milliseconds: true, 1, 600_000))));
                    break;
                case "--wait-for":
                    steps.Add(ParseWaited(flag, Value(args, ref i, flag)));
                    break;
                case "--open":
                    string opened = Value(args, ref i, flag);
                    // As the window opens what it is handed: a solution, project or folder as the workspace, a file in a tab.
                    steps.Add(new ScriptStep.Open(Directory.Exists(opened) || File.Exists(opened)
                        ? PathNames.Canonical(opened)
                        : throw new MalformedException(CommandLineWords.OpenTakes(Words.Verbatim(opened)))));
                    break;
                case "--run" or "--debug":
                    if (start is not null)
                    {
                        throw new MalformedException(CommandLineWords.RunOrDebug);
                    }
                    openedFirst = steps.Any(s => s is ScriptStep.Open);
                    start = ConfigurationStart.Read(args, ref i);
                    steps.Add(new ScriptStep.Launch(start));
                    break;
                case "--agent":
                    string agentText = Value(args, ref i, flag);
                    steps.Add(new ScriptStep.Agent(agentText, AgentCommand(agentText)));
                    break;
                case "--hover":
                    string hoverText = Value(args, ref i, flag);
                    // The keys held as the pointer moves come first, joined by + as a keystroke's are: meta+400,300.
                    string[] held = hoverText.Split('+');
                    KeyModifiers holding = KeyModifiers.None;
                    foreach (string word in held[..^1])
                    {
                        holding |= Keystroke.ModifierOf(word) ?? throw new MalformedException(CommandLineWords.HoverTakes(Words.Verbatim(hoverText)));
                    }
                    double[] at = Numbers(flag, held[^1], ',', 2, "[KEYS+]X,Y");
                    points.Add((flag, hoverText, new Point(at[0], at[1])));
                    steps.Add(new ScriptStep.Hover(new Point(at[0], at[1])) { Held = holding });
                    break;
                case "--scroll":
                    string scrollText = Value(args, ref i, flag);
                    // The notches alone may be fewer than none, which turn it up.
                    int last = scrollText.LastIndexOf(',');
                    double notches = 0;
                    if (scrollText.AsSpan().Count(',') != 2 || !double.TryParse(scrollText.AsSpan(last + 1), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out notches) || !double.IsFinite(notches))
                    {
                        throw new MalformedException(CommandLineWords.NumbersShape(Words.Verbatim(flag), Words.Verbatim("X,Y,NOTCHES"), Words.Verbatim(scrollText)));
                    }
                    double[] over = Numbers(flag, scrollText[..last], ',', 2, "X,Y,NOTCHES");
                    points.Add((flag, scrollText, new Point(over[0], over[1])));
                    steps.Add(new ScriptStep.Scroll(new Point(over[0], over[1]), notches));
                    break;
                case "--click" or "--double-click" or "--right-click" or "--middle-click":
                    string clickText = Value(args, ref i, flag);
                    double[] xy = Numbers(flag, clickText, ',', 2, "X,Y");
                    points.Add((flag, clickText, new Point(xy[0], xy[1])));
                    steps.Add(new ScriptStep.Click(new Point(xy[0], xy[1]), flag == "--double-click" ? 2 : 1)
                    {
                        Button = flag switch { "--right-click" => MouseButton.Right, "--middle-click" => MouseButton.Middle, _ => MouseButton.Left },
                    });
                    break;
                case "--click-name":
                    string controlName = Value(args, ref i, flag);
                    // A control's x:Name, or an action's id (app.debug.stop).
                    steps.Add(controlName.Length > 0 && controlName.All(c => c == '.' || CSharp.AssistContext.IsIdentifierChar(c))
                        ? new ScriptStep.ClickNamed(controlName)
                        : throw new MalformedException(CommandLineWords.ClickNameTakes(Words.Verbatim(controlName))));
                    break;
                case "--drag" or "--drag-hold":
                    string dragText = Value(args, ref i, flag);
                    double[] line = Numbers(flag, dragText, ',', 4, "X1,Y1,X2,Y2");
                    points.Add((flag, dragText, new Point(line[0], line[1])));
                    points.Add((flag, dragText, new Point(line[2], line[3])));
                    steps.Add(new ScriptStep.Drag(new Point(line[0], line[1]), new Point(line[2], line[3]), Release: flag == "--drag"));
                    break;
                default:
                    throw new MalformedException(CommandLineWords.UnknownFlag(Words.Verbatim(flag)));
            }
        }

        CheckMode(given, mcp, shot is not null, listen);
        TextPosition? caret = caretText is not null ? ParseCaret(caretText, zeroBased)
            : zeroBased ? throw new MalformedException(CommandLineWords.ZeroBasedAlone) : null;
        if (headless && (mcp != McpMode.None || shot is not null || !listen))
        {
            throw new MalformedException(CommandLineWords.HeadlessTakes);
        }
        if (newWindow && given.FirstOrDefault(g => g != NewWindowFlag) is { } more)
        {
            throw new MalformedException(CommandLineWords.NewWindowAlone(Words.Verbatim(NewWindowFlag), Words.Verbatim(more)));
        }
        WorktreeLaunch.Found? worktree = null;
        if (worktreeName is not null)
        {
            // The repository is the one Passenger is started in, so a path would name a second place to open.
            if (path is not null)
            {
                throw new MalformedException(CommandLineWords.WorktreeTakesNoPath(Words.Verbatim(path)));
            }
            worktree = WorktreeLaunch.Find(worktreeName, Environment.CurrentDirectory);
            path = worktree.Folder;
        }
        // A worktree's files are read from its top, whatever lies below it that the window opens.
        (string? folder, string? workspace, List<string> files) = Opened(path, named);
        workspace = worktree is null ? workspace : worktree.Workspace;
        if (mcp == McpMode.Attach && files.Count > 0)
        {
            throw new MalformedException(CommandLineWords.AttachFile(Words.Verbatim(path!)));
        }
        if (caret is not null && files.Count == 0)
        {
            throw new MalformedException(CommandLineWords.CaretNeedsFile);
        }
        if (start is not null && folder is null && !(shot is not null && openedFirst))
        {
            throw new MalformedException(start.NoFolder);
        }
        ScreenshotOptions? screenshot = shot is null ? null : Checked(new ScreenshotOptions(shot, size, scale, steps, crop) { WindowButtons = windowButtons, Untrusted = untrusted }, cropText, points);
        return new LaunchOptions(folder, files, caret, theme, screenshot)
        {
            Workspace = workspace, Worktrees = worktree?.Worktrees, Repository = worktree?.Repository, Mcp = mcp, AttachTo = attachTo, ListenForAgents = listen, Headless = headless, Look = look, Scheme = scheme, Language = language, NewWindow = newWindow,
            Starts = shot is null ? start : null,
        };
    }

    /// <summary>Refuses the first flag the chosen mode does not take: a window takes all but a screenshot's, a screenshot
    /// all but <c>--no-mcp</c>, <c>--mcp</c> a path, files, a caret and a theme (its look and scheme too), and
    /// <c>--mcp-attach</c> only a process id and a folder.</summary>
    private static void CheckMode(List<string> given, McpMode mcp, bool screenshot, bool listen)
    {
        if (given.Contains("--mcp") && given.Contains("--mcp-attach"))
        {
            throw new MalformedException(CommandLineWords.McpOrAttach);
        }
        if (mcp == McpMode.Attach && given.FirstOrDefault(g => g != "--mcp-attach" && g.StartsWith('-')) is { } extra)
        {
            throw new MalformedException(CommandLineWords.AttachTakesOnly(Words.Verbatim(extra)));
        }
        if (mcp == McpMode.Stdio && screenshot)
        {
            throw new MalformedException(CommandLineWords.McpNoScreenshot);
        }
        if (mcp == McpMode.Stdio && given.FirstOrDefault(g => g is "--run" or "--debug") is { } starting)
        {
            throw new MalformedException(CommandLineWords.McpNoStart(Words.Verbatim(starting), Words.Verbatim(global::Passenger.App.Mcp.McpTools.RunStart), Words.Verbatim(global::Passenger.App.Mcp.McpTools.DebugStart)));
        }
        if (!listen && (mcp == McpMode.Stdio || screenshot))
        {
            throw new MalformedException(screenshot ? CommandLineWords.NoMcpScreenshot : CommandLineWords.NoMcpMcp);
        }
        if (!screenshot && given.FirstOrDefault(ScreenshotOnly.Contains) is { } step)
        {
            throw new MalformedException(CommandLineWords.ScreenshotOnly(Words.Verbatim(step)));
        }
    }

    /// <summary>The folder, workspace and files that the path and the <c>--file</c>s name, as the disk names them
    /// (<see cref="PathNames.Canonical"/>) however the command line spelled them, each refused unless it exists as what it
    /// is named for. A solution or a C# project is the workspace over its folder, not a file to edit.</summary>
    private static (string? Folder, string? Workspace, List<string> Files) Opened(string? path, List<string> named)
    {
        string? folder = null;
        string? workspace = null;
        List<string> files = [];
        if (path is not null)
        {
            if (Directory.Exists(path))
            {
                folder = PathNames.Canonical(path);
            }
            else if (File.Exists(path))
            {
                string full = PathNames.Canonical(path);
                folder = Path.GetDirectoryName(full);
                if (WorkspaceModel.Opens(full))
                {
                    workspace = full;
                }
                else
                {
                    files.Add(full);
                }
            }
            else
            {
                throw new MalformedException(CommandLineWords.NeitherFolderNorFile(Words.Verbatim(path)));
            }
        }
        foreach (string file in named)
        {
            // The window opens a relative path as its folder's, so that is where it is looked for.
            string full = PathNames.Canonical(Path.GetFullPath(file, folder ?? Environment.CurrentDirectory));
            if (!File.Exists(full))
            {
                throw new MalformedException(Directory.Exists(full)
                    ? CommandLineWords.FileIsFolder(Words.Verbatim(file))
                    : CommandLineWords.FileMissing(Words.Verbatim(file), Words.Verbatim(full)));
            }
            files.Add(full);
        }
        return (folder, workspace, files);
    }

    /// <summary>The screenshot, its PNG's path made whole (Passenger leaves the folder it was started in), refused unless the
    /// PNG has a folder to go in, its frame is one the headless window draws, and its crop and every point its steps press
    /// or move to lie in the window.</summary>
    private static ScreenshotOptions Checked(ScreenshotOptions shot, string? cropText, List<(string Flag, string Text, Point At)> points)
    {
        string full = PictureFile("--screenshot", shot.Path);
        (double width, double height) = shot.Size;
        if (width * shot.Scale > LargestSide || height * shot.Scale > LargestSide)
        {
            throw new MalformedException(CommandLineWords.TooManyPixels(Words.Verbatim(FormattableString.Invariant($"{width}x{height}")), Words.Verbatim(FormattableString.Invariant($"{shot.Scale}")),
                Words.Verbatim(FormattableString.Invariant($"{width * shot.Scale}x{height * shot.Scale}")), Words.Verbatim(FormattableString.Invariant($"{LargestSide}"))));
        }
        if (shot.Crop is { } crop && (crop.Right > width || crop.Bottom > height))
        {
            throw new MalformedException(CommandLineWords.CropPast(Words.Verbatim(cropText!), Words.Verbatim(FormattableString.Invariant($"{width}x{height}"))));
        }
        foreach ((string flag, string text, Point at) in points)
        {
            if (at.X >= width || at.Y >= height)
            {
                throw new MalformedException(CommandLineWords.PointOutside(Words.Verbatim(flag), Words.Verbatim(text), Words.Verbatim(FormattableString.Invariant($"{width}x{height}"))));
            }
        }
        return shot with { Path = full };
    }

    /// <summary>A picture's PNG (<c>--screenshot</c>'s, a <c>--picture</c> step's) by its whole path, refused unless it has a
    /// folder to go in and is no folder itself.</summary>
    private static string PictureFile(string flag, string path)
    {
        string full = Path.GetFullPath(path);
        if (Directory.Exists(full))
        {
            throw new MalformedException(CommandLineWords.ScreenshotIsFolder(flag: Words.Verbatim(flag), path: Words.Verbatim(path)));
        }
        return Directory.Exists(Path.GetDirectoryName(full)) ? full
            : throw new MalformedException(CommandLineWords.ScreenshotNoFolder(flag: Words.Verbatim(flag), path: Words.Verbatim(path)));
    }

    /// <summary>A language as <c>--language</c> or a screenshot's <c>--set-language</c> names it: English (<c>en</c>), a
    /// language Passenger carries, a region's of one, or a pseudo-locale, which is taken but never offered, being a
    /// translator's check rather than a language to read.</summary>
    private static UiLanguage ParseLanguage(string flag, string tag) =>
        UiLanguage.Of(tag, Settings.LanguageSetting.Carried) ?? throw new MalformedException(CommandLineWords.LanguageTakes(
            flag: Words.Verbatim(flag), tags: Words.Verbatim(string.Join(", ", Settings.LanguageSetting.Values.OfType<string>())), text: Words.Verbatim(tag)));

    /// <summary>What a screenshot's <c>--wait-for</c> names: the window standing <c>still</c>, a debugged program <c>paused</c>,
    /// or an element of Passenger's windows (<see cref="LiveTree.AwaitedElement"/>).</summary>
    private static ScriptStep.WaitFor ParseWaited(string flag, string text)
    {
        if (text is "still" or "paused")
        {
            return new ScriptStep.WaitFor(text, text == "still" ? Awaited.Still : Awaited.Paused);
        }
        try
        {
            return new ScriptStep.WaitFor(text, Awaited.Shown) { Element = LiveTree.AwaitedElement.Read(text) };
        }
        catch (ArgumentException error)
        {
            throw new MalformedException(CommandLineWords.WaitForTakes(flag: Words.Verbatim(flag), text: Words.Verbatim(text)), error);
        }
    }

    /// <summary>An agent's command line, split as a run configuration's arguments are, its program a file (from the working
    /// directory) or one on the PATH, given by its full path.</summary>
    private static IReadOnlyList<string> AgentCommand(string text)
    {
        IReadOnlyList<string> words = Run.CommandLine.Split(text);
        if (words.Count == 0)
        {
            throw new MalformedException(CommandLineWords.AgentTakes(Words.Verbatim(text)));
        }
        string program = words[0];
        string? found = program.Contains('/') || program.Contains(Path.DirectorySeparatorChar)
            ? (FileLinks.LeadsToFile(program) ? Path.GetFullPath(program) : null)
            : Core.Programs.Command(program);
        return found is null
            ? throw new MalformedException(CommandLineWords.AgentProgram(Words.Verbatim(program)))
            : [found, .. words.Skip(1)];
    }

    private static string Value(IReadOnlyList<string> args, ref int i, string flag)
    {
        if (i + 1 >= args.Count || args[i + 1].Length == 0)
        {
            throw new MalformedException(CommandLineWords.NeedsValue(Words.Verbatim(flag)));
        }
        i++;
        return args[i];
    }

    /// <summary>One number from the least to the most. "NaN" and "Infinity" parse as numbers, and digits past a double's
    /// range as infinity, so a number is also checked to be finite.</summary>
    private static double Number(string flag, string text, bool milliseconds, double least, double most)
    {
        if (!double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value)
            || !double.IsFinite(value) || value < least || value > most)
        {
            Words from = Words.Verbatim(FormattableString.Invariant($"{least}")), to = Words.Verbatim(FormattableString.Invariant($"{most}"));
            throw new MalformedException(milliseconds ? CommandLineWords.MillisecondsFrom(Words.Verbatim(flag), from, to, Words.Verbatim(text)) : CommandLineWords.NumberFrom(Words.Verbatim(flag), from, to, Words.Verbatim(text)));
        }
        return value;
    }

    /// <summary>Several finite numbers of zero or more split by the separator, as the shape says; whether they fit the
    /// window is for the caller, once the window's size is known.</summary>
    private static double[] Numbers(string flag, string text, char separator, int count, string shape)
    {
        string[] parts = text.Split(separator);
        double[] values = new double[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out values[i]) || !double.IsFinite(values[i]))
            {
                throw new MalformedException(CommandLineWords.NumbersEach(Words.Verbatim(flag), Words.Verbatim(shape), Words.Verbatim(text)));
            }
        }
        if (values.Length != count)
        {
            throw new MalformedException(CommandLineWords.NumbersShape(Words.Verbatim(flag), Words.Verbatim(shape), Words.Verbatim(text)));
        }
        return values;
    }

    /// <summary>A caret's line and column ("12:5"), counted from 1, or from 0 as Godot's editor fills them in for a C# script
    /// (<c>--zero-based</c>).</summary>
    private static TextPosition ParseCaret(string text, bool zeroBased)
    {
        int first = zeroBased ? 0 : 1;
        string[] parts = text.Split(':');
        int column = first;
        if (parts.Length > 2 || !Counted(parts[0], first, out int line) || (parts.Length == 2 && !Counted(parts[1], first, out column)))
        {
            throw new MalformedException(zeroBased ? CommandLineWords.CaretTakesZeroBased(Words.Verbatim(text)) : CommandLineWords.CaretTakes(Words.Verbatim(text)));
        }
        return new TextPosition(line - first, column - first);

        static bool Counted(string part, int first, out int value) =>
            int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= first;
    }

    /// <summary>"cmd+shift+L", or "meta shift L" as keymaps write it, a key by its name or the character it types on a US
    /// keyboard ("meta+,", "shift+/"), as <see cref="Keystroke.ParseJoined"/> reads it.</summary>
    private static Keystroke ParseKey(string text)
    {
        try
        {
            return Keystroke.ParseJoined(text);
        }
        catch (FormatException error)
        {
            throw new MalformedException(CommandLineWords.KeyTakes(Words.Verbatim(text), SystemFailures.Of(error)), error);
        }
    }

    /// <summary>Dark or light as <c>--theme</c> or a screenshot's <c>--set-theme</c> names it, or the system's.</summary>
    private static ThemeChoice ParseTheme(string flag, string text) => text switch
    {
        "dark" => ThemeChoice.Dark,
        "light" => ThemeChoice.Light,
        "system" => ThemeChoice.System,
        _ => throw new MalformedException(CommandLineWords.ThemeTakes(flag: Words.Verbatim(flag), text: Words.Verbatim(text))),
    };

    /// <summary>A theme as <c>--look</c> or a screenshot's <c>--set-look</c> names it: Passenger's own, one it carries, one it
    /// carried before its themes moved to its themes repository, or any by <c>SOURCE::NAME</c>.</summary>
    private static NamedTheme ParseLook(string flag, string text) => text == "passenger" ? new NamedTheme(null)
        : ThemeSource.Carried.FirstOrDefault(n => n.ToLowerInvariant() == text) is { } own ? new NamedTheme(SourcedTheme.BuiltIn(own))
        : ThemeSource.FormerlyCarried.FirstOrDefault(n => n.ToLowerInvariant() == text) is { } carried ? new NamedTheme(SourcedTheme.Repository(carried))
        : text.Contains(SourceAndName, StringComparison.Ordinal) ? Sourced(flag, text)
        : throw new MalformedException(CommandLineWords.LookTakes(flag: Words.Verbatim(flag),
            looks: Words.Verbatim(string.Join(", ", ThemeSource.Carried.Concat(ThemeSource.FormerlyCarried).Select(n => n.ToLowerInvariant()))), text: Words.Verbatim(text)));

    /// <summary>The code's colours as <c>--scheme</c> or a screenshot's <c>--set-scheme</c> names them: the theme's own, the
    /// scheme Passenger carried before (by the word 0.3 took for it too), or any by <c>SOURCE::NAME</c>.</summary>
    private static NamedTheme ParseScheme(string flag, string text) => text == "theme" ? new NamedTheme(null)
        : text == ThemeSource.FormerScheme.ToLowerInvariant() || text == "rider" ? new NamedTheme(SourcedTheme.Repository(ThemeSource.FormerScheme))
        : text.Contains(SourceAndName, StringComparison.Ordinal) ? Sourced(flag, text)
        : throw new MalformedException(CommandLineWords.SchemeTakes(flag: Words.Verbatim(flag), former: Words.Verbatim(ThemeSource.FormerScheme.ToLowerInvariant()), text: Words.Verbatim(text)));
}

/// <summary>A screenshot of the main window: its logical size, pixels per logical unit, the steps to
/// take first and the part of the window to keep (logical units), or all of it.</summary>
public sealed record ScreenshotOptions(string Path, LogicalSize Size, double Scale, IReadOnlyList<ScriptStep> Steps, Rect? Crop)
{
    /// <summary>Whether macOS's window buttons, which the headless capture has none of, are drawn in as a person sees
    /// them (<c>--window-buttons</c>); where Windows and Linux are pictured the bar's own are there already.</summary>
    public bool WindowButtons { get; init; }

    /// <summary>Whether the folder opens held to the person's answer, as in their own window (<c>--untrusted</c>): its trust
    /// question asked and its banner shown, none of its code run until the steps trust it.</summary>
    public bool Untrusted { get; init; }
}

public readonly record struct LogicalSize(double Width, double Height);

/// <summary>One thing a scripted screenshot does before it captures, through the window's real input
/// so it exercises exactly what a person's keys and clicks would.</summary>
public abstract record ScriptStep
{
    public sealed record Type(string Text) : ScriptStep;

    public sealed record Key(Keystroke Stroke) : ScriptStep;

    /// <summary>A click, or a double-click, of the left button, of the right for a control's menu, or of the middle.</summary>
    public sealed record Click(Point At, int Count) : ScriptStep
    {
        public MouseButton Button { get; init; } = MouseButton.Left;
    }

    /// <summary>A click at the centre of the control of an x:Name shown in the window, found by name rather than by a
    /// point read off a picture; with no such control, the action of that id, run as Find Action runs it.</summary>
    public sealed record ClickNamed(string Name) : ScriptStep;

    /// <summary>The left button pressed at one point and moved to another, let go there unless the capture is to show
    /// the drag itself (a tool window over its drop place).</summary>
    public sealed record Drag(Point From, Point To, bool Release) : ScriptStep;

    /// <summary>The pointer moved to a point and left to rest there, long enough for a hover card, with the keys held that
    /// are still held as the picture is taken.</summary>
    public sealed record Hover(Point At) : ScriptStep
    {
        public KeyModifiers Held { get; init; }
    }

    /// <summary>The wheel turned over a point, so many notches down, or up for fewer than none, the pointer resting there.</summary>
    public sealed record Scroll(Point At, double Notches) : ScriptStep;

    /// <summary>Time for what the screenshot does not wait on by itself: a program running.</summary>
    public sealed record Wait(TimeSpan For) : ScriptStep;

    /// <summary>What the steps before it bring, waited for until it has come (<see cref="ScreenshotWaits"/>), as written on
    /// the command line and as read: one that never comes ends the run.</summary>
    public sealed record WaitFor(string Text, Awaited For) : ScriptStep
    {
        /// <summary>The element waited for, where <see cref="For"/> is one.</summary>
        public LiveTree.AwaitedElement? Element { get; init; }
    }

    /// <summary>An agent run in a tab of the Terminal window and waited for, the picture refused unless it ends with exit
    /// code 0: its command line as given and split, the program by its full path. It joins the window as any agent does,
    /// through <c>$PASSENGER --mcp-attach $PASSENGER_PID</c>, and uses every tool unasked, since nobody is at a capture to
    /// answer.</summary>
    public sealed record Agent(string Text, IReadOnlyList<string> Command) : ScriptStep;

    /// <summary>The first start's question of the theme and of dark or light laid over the window, as a new state's first
    /// start shows it, its keys and clicks the next steps'.</summary>
    public sealed record FirstStart : ScriptStep;

    /// <summary>The offer to connect the agents found on the machine, shown over the window as a person's window shows it
    /// once, whatever was offered before; its keys and clicks the next steps'.</summary>
    public sealed record OfferAgents : ScriptStep;

    /// <summary>A folder, solution or project opened as Open Solution and Open Folder open the one chosen: with one open
    /// already, the Open Solution question asks where (Settings' default), and a window of its own opens on New Window.</summary>
    public sealed record Open(string Path) : ScriptStep;

    /// <summary>A language put in force in the window as it stands, as Settings' Language puts one: its words said in it
    /// from then on, and the C# server started again in it where that changes the server's own language.</summary>
    public sealed record InLanguage(UiLanguage Language) : ScriptStep;

    /// <summary>Dark or light, a theme or the code's colours put in force in the window as it stands, as Settings' Appearance
    /// puts them, each over the one in force where it is given; null leaves that one as it is.</summary>
    public sealed record Worn(ThemeChoice? Theme, NamedTheme? Look, NamedTheme? Scheme) : ScriptStep;

    /// <summary>A picture of the window as the steps before it left it, written to a PNG by its whole path, as the run's
    /// own last one is, and the steps going on after it: one setup pictured in each language.</summary>
    public sealed record Picture(string Path) : ScriptStep;

    /// <summary>A run configuration of the folder open run or debugged as the window's own <c>--run</c> or <c>--debug</c>
    /// starts it (<see cref="MainWindow.StartConfigurationAsync"/>), its build and start waited for, never its program;
    /// one that cannot start is refused.</summary>
    public sealed record Launch(ConfigurationStart Start) : ScriptStep;
}

/// <summary>What a screenshot's <c>--wait-for</c> waits for.</summary>
public enum Awaited
{
    /// <summary>An element shown in one of Passenger's windows, words an editor shows, or none of one.</summary>
    Shown,

    /// <summary>The window drawn alike for a moment, with nothing under way.</summary>
    Still,

    /// <summary>A debugged program at a stop no wait before took.</summary>
    Paused,
}

/// <summary>How the command line asks for the Model Context Protocol server.</summary>
public enum McpMode
{
    None,

    /// <summary>An IDE with no window, its tools on standard input and output.</summary>
    Stdio,

    /// <summary>Standard input and output joined to a running IDE's socket.</summary>
    Attach,
}

/// <summary>A theme forced from the command line over the app's own (<c>App.axaml</c>).</summary>
public enum ThemeChoice
{
    Dark,
    Light,
    System,
}
