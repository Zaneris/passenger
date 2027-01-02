using Avalonia;
using System.Globalization;
using Avalonia.Media.Imaging;
using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Projects;
using Passenger.Xaml.Syntax;

namespace Passenger.App.Xaml;

/// <summary>One XAML file's design view, drawn from its project's last build by the previewer of its framework: Avalonia's
/// own (<see cref="AvaloniaPreviewHost"/>), Passenger's own .NET MAUI previewer (<see cref="MauiPreviewHost"/>) or, on
/// Windows, Passenger's own WPF previewer (<see cref="WpfPreviewHost"/>), each in a process of its own, sent the file's text as it stands. What the pane shows is here, whichever draws it: the
/// last frame, what the preview is doing, the error that kept the XAML from loading, and the file's elements with their
/// boxes in the frame (WPF's), kept on their XAML as it is typed. Its previewer rests while the preview is not shown,
/// the last frame kept, and starts again as it is shown. A UI-thread object.</summary>
public sealed partial class XamlPreview : Editors.IRestingView, IDisposable
{
    private readonly XamlDocument document;

    /// <summary>The window's waits held while the previewer draws what it was sent.</summary>
    private readonly AnswerHold drawing = new();
    private IPreviewHost? host;

    /// <summary>The log of the previewer of the file started last.</summary>
    private PreviewerLog? lastLog;
    private bool disposed;

    /// <summary>Counts starts, so one overtaken by another (a build finishing while it copied) lets its previewer go.</summary>
    private int starts;

    /// <summary>Whether the last previewer ended by itself, so the next edit starts another.</summary>
    private bool lapsed;

    /// <summary>A previewer that ended before its start handed it over, what the pane says of its end and the action it offers.</summary>
    private (IPreviewHost Host, Words Words, string? Offers)? endedEarly;

    /// <summary>Whether the previewer rests, ended while the preview is not shown, to start as it is shown again.</summary>
    private bool resting;

    /// <summary>A build under way that writes the project's output, which an Avalonia previewer started on Windows would
    /// hold (<see cref="LetGoForBuildAsync"/>): done as it ends; null while none is.</summary>
    private TaskCompletionSource? building;

    /// <summary>Whether the previewer ended for the build under way, to start again as it ends.</summary>
    private bool endedForBuild;
    private double scaling = 1;

    /// <summary>The elements on the ranges of their XAML and of their tags, which the text carries, and the elements as last
    /// read from both.</summary>
    private readonly AnchoredList<PreviewElement> wholes = new(e => e.Whole, (e, range) => e with { Whole = range });
    private readonly AnchoredList<TextRange> tags = new(r => r, (_, range) => range);
    private (IReadOnlyList<PreviewElement> Wholes, IReadOnlyList<TextRange> Tags, IReadOnlyList<PreviewElement> Read) elements = ([], [], []);

    public XamlPreview(XamlDocument document) => this.document = document;

    /// <summary>The frame, its status, its error or its elements changed; raised on the UI thread.</summary>
    public event EventHandler? Changed;

    /// <summary>The last frame drawn, its pixels at 96 DPI whatever it was drawn at, since an image control draws a
    /// bitmap's size in its own units from its pixels.</summary>
    public Bitmap? Frame { get; internal set; }

    /// <summary>The frame's size in the window's units: its pixels over the scale it was drawn at.</summary>
    public Size FrameSize { get; internal set; }

    /// <summary>What the preview is doing, or why it shows nothing.</summary>
    public Words Status { get; internal set; } = XamlWords.StartingPreviewer;

    /// <summary>Which framework's build is drawn where it is not the one the code is read in; null where it is.</summary>
    public Words? Notice { get; private set; }

    /// <summary>What the previewer said of the XAML it could not load, with its line; null when the last load went well.</summary>
    public Words? Error { get; private set; }

    /// <summary>That error as the pane says it: without its place, which is given apart; null when the last load went well.</summary>
    internal PreviewFault? Fault { get; private set; }

    /// <summary>The XAML sent did not load: what the previewer said of it, at the line and column it names in
    /// <paramref name="sent"/>, from one (<see cref="Where"/>), <paramref name="shown"/> in the pane where it says it otherwise.</summary>
    internal void Fail(Words message, TextSnapshot sent, int? line, int? column, Words? shown = null)
    {
        Error = Where(message, sent, line, column);
        Fault = new PreviewFault(shown ?? message, OffsetOf(sent, line, column));
        pressed = null;
    }

    /// <summary>The XAML sent loaded, or there is none to load.</summary>
    internal void Loaded() => (Error, Fault) = (null, null);

    /// <summary>The file's elements the frame draws, parents before children, each with its XAML (carried through what was
    /// typed since) and its box in the frame; empty when the previewer gives none or the text drawn is gone.</summary>
    public IReadOnlyList<PreviewElement> Elements
    {
        get
        {
            IReadOnlyList<PreviewElement> carried = wholes.Items;
            IReadOnlyList<TextRange> tagged = tags.Items;
            if (!ReferenceEquals(carried, elements.Wholes) || !ReferenceEquals(tagged, elements.Tags))
            {
                elements = (carried, tagged, [.. carried.Select((element, i) => element with { Tag = tagged[i] })]);
            }
            return elements.Read;
        }
        internal set
        {
            wholes.Set(document.Document.Text, value);
            tags.Set(document.Document.Text, [.. value.Select(e => e.Tag)]);
            TellPlaced();
        }
    }

    /// <summary>Raised once the previewer has told where its frame shows the file's elements, which it can then be asked of
    /// (<see cref="PropertiesOfAsync"/>), and as it tells what it was asked.</summary>
    public event EventHandler? Placed;

    internal void TellPlaced() => Placed?.Invoke(this, EventArgs.Empty);

    /// <summary>Every property of an element of the file's text as the previewer drew it, with its value and where that comes
    /// from; null where the previewer tells none, or has not drawn that text.</summary>
    public Task<IReadOnlyList<Passenger.Inspector.PropertyValue>?> PropertiesOfAsync(TextSnapshot text, Passenger.Xaml.Syntax.XmlElement element) =>
        host?.PropertiesOfAsync(text, element) ?? Task.FromResult<IReadOnlyList<Passenger.Inspector.PropertyValue>?>(null);

    internal XamlDocument Document => document;

    /// <summary>Whether each element's look is asked for with its box (<see cref="PreviewElement.Look"/>), for whoever reads the
    /// preview in place of seeing it.</summary>
    public bool Looks { get; init; }

    /// <summary>With <see cref="Looks"/>, the page's picture made with its elements' places, and its size in units; null where
    /// the previewer gives its frame alone. A frame may be sent before the page is laid out whole, so it can lack what the
    /// places tell of.</summary>
    public (Bitmap Picture, Size Size)? Drawn { get; internal set; }

    /// <summary>The language the page is drawn in, by its culture's name; null for the system's.</summary>
    public string? Language { get; init; }

    /// <summary>The text what stands here is of, frame, elements and error alike, once the previewer has answered all it was
    /// asked, at the scale it was asked at; null while an answer is on its way.</summary>
    public TextSnapshot? Answered { get; internal set; }

    /// <summary>Why the page's bound texts are blank, and the design-time data that would fill them; null where they lack none.</summary>
    public Passenger.Xaml.Features.DesignData? Missing { get; private set; }

    /// <summary>How long the page's design-time data may take to be made before the previewer is taken to hang in it.</summary>
    public TimeSpan DataLimit { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>The design-time data the previewer could not make, and what is said of it; drawn without while the page and the
    /// build have the same.</summary>
    private (string Markup, DateTime Built, Words Said)? refused;

    /// <summary>The page's design-time data as a text holds it; what was refused of other data, or of another build's, is
    /// forgotten.</summary>
    internal (TextRange Range, string Type)? DataOf(string text, PreviewedBuild build)
    {
        if (Passenger.Xaml.Features.DesignData.In(text) is not { } data)
        {
            refused = null;
            return null;
        }
        if (refused is { } no && (no.Built != build.Written || !text.AsSpan(data.Range.Start, data.Range.Length).SequenceEqual(no.Markup)))
        {
            refused = null;
        }
        return data;
    }

    /// <summary>Whether the page's design-time data was refused, so it is drawn without.</summary>
    internal bool WithoutData => refused is not null;

    /// <summary>The page's design-time data could not be made: it is drawn without from now, saying so.</summary>
    internal void Refuse(string text, TextRange data, PreviewedBuild build, Words said) =>
        refused = (text.Substring(data.Start, data.Length), build.Written, said);

    /// <summary>Why the page is drawn without data where none can be added: its data could not be made, or takes arguments; null
    /// where it lacks none, or it can be added.</summary>
    public Words? WithoutDataFor => refused?.Said ?? (Missing is { Add: null } blank ? XamlWords.BlankData(Words.Verbatim(blank.Type)) : null);

    /// <summary>What the page's bindings lack read again, off the window's thread, as its text was drawn.</summary>
    internal async Task ReadDataAsync()
    {
        using IDisposable held = BackgroundWork.Scope();
        XamlFile? file = await document.FileAsync();
        Passenger.Xaml.Features.DesignData? missing = file is null ? null : await BackgroundWork.Run(() => Passenger.Xaml.Features.DesignData.Missing(file));
        if (disposed || missing == Missing)
        {
            return;
        }
        Missing = missing;
        Tell();
    }

    /// <summary>Starts the previewer of the file's framework on the project's last build, once the project's XAML has been
    /// read; or says why there is none, the folder not trusted among them.</summary>
    public async Task StartAsync()
    {
        UiThread.Check();
        int start = ++starts;
        lapsed = false;
        if (await document.Loading.Builder is not { } builder || await document.Loaded is null || disposed)
        {
            Say(XamlWords.PreviewsFor);
            return;
        }
        if (start != starts)
        {
            return;
        }
        ProjectInputs project = builder.Current.Inputs;
        Notice = null;
        if (PreviewsHere(builder.Dialect) && (project.PreviewFramework ?? project.TargetFramework) is { } previewed)
        {
            if (builder.Dialect is not WpfDialect && FrameworkNames.IsNetFramework(previewed))
            {
                Say(XamlWords.NetFrameworkNotPreviewed(Words.Verbatim(Path.GetFileNameWithoutExtension(project.ProjectPath))));
                return;
            }
            if (project.ChosenFramework is { } read && read != previewed && FrameworkNames.IsNetFramework(read))
            {
                Notice = XamlWords.PreviewedForAnother(Words.Verbatim(previewed), Words.Verbatim(read));
            }
        }
        // A previewer runs the project's built assemblies: none of a folder not trusted, the next edit asking again.
        if (PreviewsHere(builder.Dialect) && !WorkspaceTrust.Trusts(document.Document.Path))
        {
            lapsed = true;
            Say(Refusals.Untrusted);
            return;
        }
        switch (builder.Dialect)
        {
            case AvaloniaDialect:
                if (building is { } held)
                {
                    Say(XamlWords.WaitsForBuild);
                    await held.Task;
                    if (disposed || start != starts)
                    {
                        return;
                    }
                }
                IPreviewHost? drawing = await AvaloniaPreviewHost.StartAsync(this, builder.Current.Inputs);
                if (disposed || start != starts)
                {
                    drawing?.Dispose();
                    return;
                }
                // Started as a build began, it holds what the build writes: it ends, to start again as the build ends.
                if (building is not null && drawing is AvaloniaPreviewHost late)
                {
                    endedForBuild = true;
                    Say(XamlWords.WaitsForBuild);
                    await late.EndAsync();
                    return;
                }
                Adopt(drawing);
                break;
            case WpfDialect when !OperatingSystem.IsWindows():
                // WPF draws with Windows' own graphics, which no other system has: said in its place, rather than a pane that never draws.
                Say(XamlWords.WpfOnWindows);
                break;
            case WpfDialect:
                IPreviewHost? started = await WpfPreviewHost.StartAsync(this, builder);
                if (disposed || start != starts)
                {
                    started?.Dispose();
                    return;
                }
                Adopt(started);
                break;
            case MauiDialect:
                IPreviewHost? maui = await MauiPreviewHost.StartAsync(this, builder);
                if (disposed || start != starts)
                {
                    maui?.Dispose();
                    return;
                }
                Adopt(maui);
                break;
            case WinUIDialect:
                // WinUI draws a page only in its own app's process, on its own window: no previewer of Passenger's can host one.
                Say(XamlWords.WinUINoPreview, AppActions.RunProgram);
                break;
            default:
                Say(XamlWords.NoPreview(Words.Verbatim(builder.Dialect.Name)));
                break;
        }
    }

    /// <summary>Whether a previewer of Passenger's draws a dialect's XAML on this system, which only a folder's trust then
    /// keeps from it: elsewhere what keeps it is said whatever the trust, as trusting would draw nothing.</summary>
    private static bool PreviewsHere(XamlDialect dialect) => dialect is AvaloniaDialect or MauiDialect || dialect is WpfDialect && OperatingSystem.IsWindows();

    /// <summary>Whether the previewer draws another of the project's files from its text, which an edit there sends again.</summary>
    public bool Includes(string path) => host?.Includes(path) ?? false;

    /// <summary>The file's text as it stands, sent to the previewer to draw, or to a new one where the last ended.</summary>
    public void Update()
    {
        UiThread.Check();
        if (disposed || resting)
        {
            return;
        }
        if (lapsed)
        {
            IdeErrors.Observe(StartAsync());
            return;
        }
        host?.Update();
    }

    /// <summary>The previewer a start handed over, let go of at once where it has ended already.</summary>
    private void Adopt(IPreviewHost? started)
    {
        host = started;
        (IPreviewHost Host, Words Words, string? Offers)? early = endedEarly;
        endedEarly = null;
        if (started is not null && early is { } end && end.Host == started)
        {
            Lapsed(started, end.Words, end.Offers);
        }
    }

    /// <summary>A previewer ended by itself: let go of, the pane saying how and offering the action given, so the next edit
    /// or change of the project starts another.</summary>
    internal void Lapsed(IPreviewHost ended, Words words, string? offers = null)
    {
        if (disposed)
        {
            return;
        }
        if (host != ended)
        {
            endedEarly = (ended, words, offers);
            return;
        }
        Stop();
        lapsed = true;
        Say(words, offers);
    }

    /// <summary>The scale the previewer is asked to draw at: the pane's window's, times the share of its design's size the
    /// pane has room to show it at.</summary>
    public double Scaling
    {
        get => scaling;
        set
        {
            if (Math.Abs(value - scaling) < 0.01)
            {
                return;
            }
            scaling = value;
            if (!disposed)
            {
                host?.Rescale(value);
            }
        }
    }

    /// <summary>The size the root is drawn at in place of its design size (a phone's, a tablet's); null for its design
    /// size. Only an Avalonia previewer takes one (<see cref="TakesSizes"/>), sent the file again as it changes.</summary>
    public Passenger.Xaml.Features.PreviewSize? Size
    {
        get => size;
        set
        {
            UiThread.Check();
            if (value == size)
            {
                return;
            }
            size = value;
            if (!disposed)
            {
                host?.Update();
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private Passenger.Xaml.Features.PreviewSize? size;

    /// <summary>What a MAUI file's preview is drawn as (its screen, platform and theme), sent the file again as it changes.</summary>
    public MauiLook Look
    {
        get => look;
        set
        {
            UiThread.Check();
            if (value == look)
            {
                return;
            }
            look = value;
            if (!disposed)
            {
                host?.Update();
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private MauiLook look = MauiLook.AsBuilt;

    /// <summary>Whether the file is drawn dark or light, at once as it changes; null, as a preview starts, for the app's own
    /// theme: the one it asks for, else the system's.</summary>
    public bool? Dark
    {
        get => dark;
        set
        {
            UiThread.Check();
            if (value == dark)
            {
                return;
            }
            dark = value;
            Dress();
        }
    }

    private bool? dark;

    /// <summary>Whether the system is dark, as the previewer was last told it.</summary>
    internal bool SystemDark { get; private set; } = Themes.SystemDark == true;

    /// <summary>The system's theme may have changed: a preview in the app's own is drawn in it.</summary>
    internal void FollowSystem()
    {
        if ((Themes.SystemDark == true) != SystemDark)
        {
            SystemDark = !SystemDark;
            if (dark is null)
            {
                Dress();
            }
        }
    }

    private void Dress()
    {
        if (!disposed)
        {
            host?.Dress();
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Whether the file's previewer draws it in the theme given it (<see cref="Dark"/>).</summary>
    public bool TakesThemes => host?.TakesThemes == true;

    /// <summary>Why the file is drawn in one theme whichever is chosen; null where the choice holds.</summary>
    public Words? WhyOneTheme => host?.WhyOneTheme;

    /// <summary>The platform a MAUI preview is drawn for where <see cref="Look"/> chooses none: that of the build drawn.</summary>
    public string BuiltPlatform { get; internal set; } = Passenger.MauiPreview.MauiPreviewDevices.Android;

    /// <summary>Whether the file's previewer is MAUI's, which draws it as <see cref="Look"/> says.</summary>
    public bool TakesLooks => host is MauiPreviewHost;

    /// <summary>Whether the file's previewer draws its root at a size given it: Avalonia's, while the root is a control's
    /// (<see cref="Passenger.Xaml.Features.PreviewSize.Fits"/>).</summary>
    public bool TakesSizes
    {
        get
        {
            if (host is not AvaloniaPreviewHost)
            {
                return false;
            }
            TextSnapshot text = document.Document.Text.Snapshot;
            if (fits.Text != text)
            {
                fits = (text, Passenger.Xaml.Features.PreviewSize.Fits(text.ToString()));
            }
            return fits.Fits;
        }
    }

    /// <summary>Whether the root of the text last asked about takes a size, kept until the text changes.</summary>
    private (TextSnapshot? Text, bool Fits) fits;

    /// <summary>The deepest of the file's elements drawn at a point of the frame, in its units; null for none.</summary>
    public PreviewElement? ElementAt(Point point) => Elements.LastOrDefault(e => e.Box.Contains(point));

    /// <summary>The innermost of the file's drawn elements whose XAML holds an offset; null for none.</summary>
    public PreviewElement? ElementAround(int offset) =>
        Elements.Where(e => e.Whole.Start <= offset && offset < e.Whole.End).OrderBy(e => e.Whole.Length).FirstOrDefault();

    /// <summary>Whether a previewer runs for the file, rather than the pane saying why none does.</summary>
    public bool Running => host is not null;

    /// <summary>The previewer started again on the project's newest build, the last frame shown until the new one comes;
    /// one resting starts as it is shown.</summary>
    public Task RestartAsync()
    {
        UiThread.Check();
        if (disposed || resting)
        {
            return Task.CompletedTask;
        }
        Stop();
        return StartAsync();
    }

    /// <summary>The preview is no longer shown: its previewer ends, a start under way letting its own go, and the last frame
    /// stays for when it is shown again.</summary>
    public void Rest()
    {
        UiThread.Check();
        if (disposed || resting)
        {
            return;
        }
        resting = true;
        lapsed = false;
        starts++;
        Stop();
        Say(XamlWords.PreviewerRests);
    }

    /// <summary>The preview is shown again: a previewer that rested starts on the project's newest build.</summary>
    public Task WakeAsync()
    {
        UiThread.Check();
        if (disposed || !resting)
        {
            return Task.CompletedTask;
        }
        resting = false;
        Say(XamlWords.StartingPreviewer);
        return StartAsync();
    }

    /// <summary>A build is about to write the project's output. On Windows an Avalonia previewer loads its build where the
    /// build lies, and no build may write a file it holds: it ends, its last frame kept, and no previewer of the file
    /// starts until the build has ended (<see cref="BuiltAsync"/>, <see cref="BuildFailedAsync"/>). Done once its process
    /// has let go of the build's files.</summary>
    public async Task LetGoForBuildAsync()
    {
        UiThread.Check();
        if (disposed || !OperatingSystem.IsWindows())
        {
            return;
        }
        building ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (host is not AvaloniaPreviewHost holding)
        {
            return;
        }
        Let();
        host = null;
        starts++;
        endedForBuild = true;
        Say(XamlWords.WaitsForBuild);
        await holding.EndAsync();
    }

    /// <summary>The build under way has ended: a previewer may start from here on; whether one ended for it.</summary>
    private bool BuildEnded()
    {
        building?.TrySetResult();
        building = null;
        bool ended = endedForBuild;
        endedForBuild = false;
        return ended;
    }

    /// <summary>A build failed, was stopped or never started: a previewer that ended for it starts again on the build that
    /// stands while the preview is <paramref name="shown"/>, and rests while it is not.</summary>
    public Task BuildFailedAsync(bool shown)
    {
        UiThread.Check();
        if (!BuildEnded() || disposed || resting)
        {
            return Task.CompletedTask;
        }
        if (shown)
        {
            return RestartAsync();
        }
        Rest();
        return Task.CompletedTask;
    }

    /// <summary>A build succeeded: a previewer whose build it changed (or with a newer one beside it), or that ended for it,
    /// starts again on the newest while the preview is <paramref name="shown"/>, and rests while it is not; one whose build
    /// stands goes on, and a preview with no previewer is started where shown.</summary>
    public async Task BuiltAsync(bool shown)
    {
        UiThread.Check();
        BuildEnded();
        if (disposed || resting)
        {
            return;
        }
        if (host is { } running && await document.Loading.Builder is { } builder)
        {
            ProjectInputs inputs = builder.Current.Inputs;
            PreviewedBuild drawn = running.Build;
            if (await BackgroundWork.Run(() => drawn.Stands(inputs)) || host != running)
            {
                return;
            }
        }
        if (shown)
        {
            await RestartAsync();
        }
        else
        {
            Rest();
        }
    }

    /// <summary>Says what the preview is doing, or why it shows nothing, and the action that would give it a build to draw,
    /// which the pane offers (<see cref="Offers"/>).</summary>
    internal void Say(Words status, string? offers = null)
    {
        Status = status;
        Offers = offers;
        Tell();
    }

    /// <summary>The programs on this machine that run a library's code, by their projects' paths, each by the assembly its
    /// build makes: what a library's views (a cross-platform app's shared ones) are drawn in. The window gives them; none
    /// by default.</summary>
    public Func<string, IReadOnlyList<string>> ProgramsRunning { get; set; } = _ => [];

    /// <summary>A library's build as a program running it carries it: the newest of <paramref name="programs"/>' builds
    /// that holds the library's assembly beside the program's runtime configuration, and that copy; null where none does.
    /// Read off the window's thread.</summary>
    internal static (string Program, string Library)? Hosted(ProjectInputs inputs, IReadOnlyList<string> programs) =>
        programs.Where(p => File.Exists(p) && File.Exists(Path.ChangeExtension(p, ".deps.json"))
                && File.Exists(Path.Combine(Path.GetDirectoryName(p)!, inputs.AssemblyName + ".dll")))
            .OrderByDescending(File.GetLastWriteTimeUtc).Where(CanRun)
            .Select(p => ((string, string)?)(p, Path.Combine(Path.GetDirectoryName(p)!, inputs.AssemblyName + ".dll"))).FirstOrDefault();

    /// <summary>Says the project has no build to draw (<see cref="Unbuilt(ProjectInputs)"/>), which Build for XAML Preview makes;
    /// of a library, that the program running it has none (<paramref name="programs"/>, the first of which that builds).</summary>
    internal void SayUnbuilt(ProjectInputs inputs, IReadOnlyList<string>? programs = null) =>
        Say(programs is [{ } program, ..]
            ? XamlWords.BuildRunning(Words.Verbatim(Path.GetFileNameWithoutExtension(program)), Words.Verbatim(Path.GetFileNameWithoutExtension(inputs.ProjectPath)))
            : Unbuilt(inputs), AppActions.BuildForPreview);

    /// <summary>The action, by its id, that would give the preview a build to draw, which the pane offers under what it says:
    /// Build for XAML Preview where the project has none, Rebuild Solution where its build's XAML was never compiled; null
    /// for none.</summary>
    public string? Offers { get; private set; }

    /// <summary>Whether what it says is that the project has no build to draw, which Build for XAML Preview makes.</summary>
    public bool WantsBuild => Offers == AppActions.BuildForPreview;

    internal void Tell() => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>Holds screenshots and tests for the previewer's answer to what was just sent, a while at most.</summary>
    internal void Hold() => drawing.Hold();

    internal void Let() => drawing.Let();

    /// <summary>The file's path in its project's assembly, as Avalonia's previewer reads it (<c>/Views/MainWindow.axaml</c>).</summary>
    internal string ProjectPath() => "/" + XamlProject.PathIn(document.Loading.Folder, document.Document.Path);

    /// <summary>The project's newest build of the framework previewed (<see cref="ProjectInputs.Builds"/>), with a runtime
    /// configuration and a .NET entry point when <paramref name="configured"/>.</summary>
    public static string? Output(ProjectInputs inputs, bool configured = true) => inputs.Builds().FirstOrDefault(f => !configured || CanRun(f));

    private static bool CanRun(string assembly) =>
        File.Exists(Path.ChangeExtension(assembly, ".runtimeconfig.json")) && AssemblyFacts.Read(assembly)?.HasEntryPoint == true;

    /// <summary>What the pane says of a project with no build to preview (<see cref="Output"/>): of a multi-targeted one,
    /// that the framework previewed has none.</summary>
    internal static Words Unbuilt(ProjectInputs inputs)
    {
        Words project = Words.Verbatim(Path.GetFileNameWithoutExtension(inputs.ProjectPath));
        return inputs.PreviewFramework is { } previewed
            ? XamlWords.BuildForFramework(project, Words.Verbatim(previewed))
            : XamlWords.BuildToPreview(project);
    }

    /// <summary>A previewer's boxes on the elements of the text it drew: a box's line and column (from one) are its element's
    /// name, or its '&lt;', as an XML reader places it, a lone '\r' ending a line (<see cref="Lsp.ServerLines.OfXml"/>).</summary>
    internal static List<PreviewElement> PlacedIn(TextSnapshot text, IReadOnlyList<(int Line, int Column, Rect Box, ElementLook? Look)> boxes)
    {
        XmlTree tree = XmlTree.Parse(text.ToString());
        List<PreviewElement> placed = [];
        foreach ((int line, int column, Rect box, ElementLook? look) in boxes)
        {
            if (ElementAt(text, tree, line, column) is { } element)
            {
                placed.Add(new PreviewElement(TextRange.FromBounds(element.Start, element.StartTagEnd), TextRange.FromBounds(element.Start, element.End),
                    new Rect(box.X, box.Y, Math.Max(0, box.Width), Math.Max(0, box.Height))) { Look = look });
            }
        }
        return placed;
    }

    /// <summary>The element of a text whose start tag, to its name's end, holds a place a previewer names; null for none.</summary>
    private static XmlElement? ElementAt(TextSnapshot sent, XmlTree tree, int line, int column)
    {
        Lsp.ServerLines lines = Lsp.ServerLines.OfXml(sent);
        if (line < 1 || line > lines.LineCount)
        {
            return null;
        }
        int offset = lines.OffsetOf(line - 1, Math.Max(0, column - 1));
        return tree.Elements.Where(e => e.Start <= offset && offset <= e.NameEnd).MaxBy(e => e.Start);
    }

    /// <summary>Where a previewer knows an element of the text it was sent by, from its '&lt;' to its name's end (<see cref="PlacedIn"/>).</summary>
    internal static PreviewPlace PlaceOf(TextSnapshot sent, XmlElement element)
    {
        Lsp.ServerLines lines = Lsp.ServerLines.OfXml(sent);
        (Lsp.LspPosition from, Lsp.LspPosition to) = (lines.PositionOf(element.Start), lines.PositionOf(element.NameEnd));
        return new PreviewPlace(from.Line + 1, from.Character + 1, to.Character + 1);
    }

    /// <summary>What a previewer says of the XAML it was sent, at the line and column it names, from one, as the editor counts
    /// that text's lines; as it is with no line. Both previewers read the file as an XML reader does, a lone '\r' ending a
    /// line, so below one theirs run ahead of the editor's (<see cref="Lsp.ServerLines.OfXml"/>).</summary>
    internal static Words Where(Words message, TextSnapshot sent, int? line, int? column)
    {
        if (OffsetOf(sent, line, column) is not { } offset)
        {
            return message;
        }
        TextPosition at = sent.GetPosition(offset);
        Words shownLine = Words.Verbatim((at.Line + 1).ToString(CultureInfo.InvariantCulture));
        return column is null ? XamlWords.AtLine(message, shownLine) : XamlWords.AtLineColumn(message, shownLine, Words.Verbatim((at.Column + 1).ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Where in the text sent the line and column a previewer names are; null where it names none.</summary>
    private static int? OffsetOf(TextSnapshot sent, int? line, int? column) =>
        line is int reported && reported >= 1 ? Lsp.ServerLines.OfXml(sent).OffsetOf(reported - 1, Math.Max(0, (column ?? 1) - 1)) : null;

    private void Stop()
    {
        Let();
        host?.Dispose();
        host = null;
    }

    public void Dispose()
    {
        disposed = true;
        BuildEnded();
        Stop();
        wholes.Clear();
        tags.Clear();
        LetGoOfParts();
    }

    /// <summary>The file's previewer ended by itself (<see cref="PreviewerLog.Ended"/>): the preview lets go of it and says how,
    /// its exit code and the exception it ended on, else its last line.</summary>
    internal void Ended(IPreviewHost host, PreviewerEnd end)
    {
        Words words = XamlWords.PreviewerEnded(end.Exit, end.Last);
        if (end.Thrown?.Contains(UncompiledXaml.RuntimeRefusal, StringComparison.Ordinal) == true)
        {
            IdeErrors.Observe(UncompiledAsync(host, words));
            return;
        }
        Lapsed(host, words);
    }

    /// <summary>A previewer Avalonia's runtime ended for want of a class's compiled XAML: where the build it ran holds
    /// assemblies whose XAML was never compiled, looked for off the window's thread, the pane says so, offering Rebuild
    /// Solution, which compiles it; else how the previewer ended.</summary>
    private async Task UncompiledAsync(IPreviewHost host, Words words)
    {
        string folder = Path.GetDirectoryName(host.Build.Assembly)!;
        IReadOnlyList<string> uncompiled = await BackgroundWork.Run(() => UncompiledXaml.AssembliesIn(folder));
        if (uncompiled.Count > 0)
        {
            Lapsed(host, Refusals.XamlUncompiled(uncompiled), AppActions.RebuildSolution);
        }
        else
        {
            Lapsed(host, words);
        }
    }

    /// <summary>The log of a previewer of the file, its framework's (<paramref name="framework"/>) as the log names it, kept
    /// as the last previewer's (<see cref="PreviewerSaid"/>).</summary>
    internal PreviewerLog LogOf(string framework) => lastLog = new($"{framework} previewer of {Path.GetFileName(document.Document.Path)}");

    /// <summary>The last lines the previewer of the file started last wrote to its log, kept for when it ends.</summary>
    public IReadOnlyList<string> PreviewerSaid => lastLog?.Kept ?? [];
}

/// <summary>A previewer of one framework's XAML, run for one file: told when the file's text changes and when the
/// window's scale does; it puts what it draws on its <see cref="XamlPreview"/>.</summary>
internal interface IPreviewHost : IDisposable
{
    /// <summary>The project's build it draws from, as the build left it.</summary>
    PreviewedBuild Build { get; }

    void Update();

    void Rescale(double scaling);

    /// <summary>A part of the page was chosen or pressed on (<see cref="XamlPreview.AskedParts"/>).</summary>
    void Show() => Update();

    /// <summary>Whether it draws the file dark or light as asked (<see cref="XamlPreview.Dark"/>).</summary>
    bool TakesThemes => false;

    /// <summary>What <see cref="XamlPreview.WhyOneTheme"/> says.</summary>
    Words? WhyOneTheme => null;

    /// <summary>The theme to draw in changed.</summary>
    void Dress() => Update();

    /// <summary>Whether it draws another of the project's files from its text (a view the file includes), so an edit there
    /// draws the file again.</summary>
    bool Includes(string path) => false;

    /// <summary>What <see cref="XamlPreview.PropertiesOfAsync"/> answers; null from a previewer that tells none.</summary>
    Task<IReadOnlyList<Passenger.Inspector.PropertyValue>?> PropertiesOfAsync(TextSnapshot text, Passenger.Xaml.Syntax.XmlElement element) =>
        Task.FromResult<IReadOnlyList<Passenger.Inspector.PropertyValue>?>(null);
}

/// <summary>A build a previewer draws from: its assembly, found as <see cref="XamlPreview.Output"/> finds it
/// (<paramref name="Configured"/>), and the newest write among the files beside it, which a build of the project or of one
/// it references changes.</summary>
internal sealed record PreviewedBuild(string Assembly, DateTime Written, bool Configured)
{
    /// <summary>A library's assembly beside the program it is drawn in (<see cref="Assembly"/>, the program's), where the
    /// file's project is a library; null for an app's own.</summary>
    public string? Library { get; init; }

    /// <summary>The build at an assembly as it stands; read off the window's thread.</summary>
    public static PreviewedBuild Of(string assembly, bool configured) => new(assembly, Newest(Path.GetDirectoryName(assembly)!), configured);

    /// <summary>How the project's newest build is found, where it is not as <see cref="XamlPreview.Output"/> finds it (a MAUI
    /// project's of any target); null for that.</summary>
    public Func<ProjectInputs, string?>? Finder { get; init; }

    /// <summary>Whether this is still the project's newest build, unwritten since; read off the window's thread.</summary>
    public bool Stands(ProjectInputs inputs) =>
        (Library is not null ? File.Exists(Library) ? Assembly : null : Finder is { } finder ? finder(inputs) : XamlPreview.Output(inputs, Configured)) is { } newest
            && Stands(newest);

    /// <summary>Whether this is still the build at <paramref name="newest"/>, the newest its project names, unwritten since;
    /// read off the window's thread.</summary>
    public bool Stands(string newest) =>
        Written != DateTime.MinValue && PathNames.Same(newest, Assembly) && Newest(Path.GetDirectoryName(newest)!) == Written;

    /// <summary>The newest write among a folder's files; the least time where it cannot be read, which no build stands as.</summary>
    private static DateTime Newest(string folder)
    {
        try
        {
            return Directory.EnumerateFiles(folder).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return DateTime.MinValue;
        }
    }
}

/// <summary>What a previewer said of the XAML it could not load, and where in the text it was sent; no place where it named
/// none.</summary>
internal sealed record PreviewFault(Words Message, int? At);

/// <summary>An element of the file as the frame draws it: its start tag and its whole markup in the file's text, and its
/// box in the frame, in the frame's units.</summary>
public sealed record PreviewElement(TextRange Tag, TextRange Whole, Rect Box)
{
    /// <summary>How it is drawn, where the preview asks (<see cref="XamlPreview.Looks"/>).</summary>
    public ElementLook? Look { get; init; }
}
