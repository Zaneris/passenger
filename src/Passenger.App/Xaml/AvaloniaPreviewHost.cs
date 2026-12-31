using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Remote.Protocol;
using Avalonia.Remote.Protocol.Designer;
using Avalonia.Remote.Protocol.Viewport;
using RemoteFormat = Avalonia.Remote.Protocol.Viewport.PixelFormat;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Projects;

namespace Passenger.App.Xaml;

/// <summary>An Avalonia file's design view, drawn by the project's Avalonia.Designer.HostApp (in its Avalonia package,
/// MIT) run through ChildProcesses on the project's last build: its frames come over Avalonia.Remote.Protocol to a port
/// of Passenger's on loopback, and the file's text as it stands goes to it as it is typed. Passenger's inspector, loaded into
/// it, says where each frame shows each element of the file (<see cref="PlaceAsync"/>). A UI-thread object: the protocol's
/// messages cross to it through <see cref="UiThread"/>.</summary>
internal sealed class AvaloniaPreviewHost : IPreviewHost
{
    private readonly XamlPreview preview;
    private readonly string output;

    /// <summary>The assembly of the file's XAML as the previewer loads it: the app's own, or a library's copy beside the
    /// program running it (<see cref="PreviewedBuild.Library"/>).</summary>
    private readonly string xamlAssembly;
    private readonly PreviewerLog log;
    private IDisposable? listening;
    private IAvaloniaRemoteTransportConnection? connection;
    private Process? host;
    private bool disposed;

    /// <summary>Whether the previewer's process has ended, whose end the pane says with its exit code and last words.</summary>
    private bool ended;
    private Stopwatch? starting;
    private bool empty;
    private double drawnAt;

    /// <summary>Whether the host on the connection has said its session started, so it hears what is sent: until then it is
    /// still setting up, holding what comes and handing it over in a race that may lose a message or give it out of order.</summary>
    private bool session;

    /// <summary>The texts sent and not yet answered, in order, as the host answers them: what an answer's line is read in, and
    /// the design-time data each was sent with.</summary>
    private readonly Queue<Sent> unanswered = new();

    /// <summary>A text as sent, and where the design-time data sent with it is; none where it has none or it was left out.</summary>
    private sealed record Sent(TextSnapshot Text, (TextRange Range, string Type)? Data);

    /// <summary>Ends what waits on the previewer as it ends.</summary>
    private readonly CancellationTokenSource ending = new();

    /// <summary>Passenger's inspector in the host, which says where its frame shows each element; null where it cannot be
    /// loaded.</summary>
    private LiveTree.LiveApp? inspector;

    /// <summary>The text last loaded whose elements' boxes are yet to be asked for, once its frame is drawn.</summary>
    private TextSnapshot? unplaced;

    /// <summary>The frame of a page just loaded, kept back until the parts chosen are shown again, and whether another came
    /// meanwhile, which has them: a tab chosen would else give way to the first at each edit. None while none is kept back.</summary>
    private (FrameMessage Frame, bool Followed)? keptBack;

    /// <summary>The text whose elements the inspector was last asked to place, which the frame shows.</summary>
    private TextSnapshot? placedText;

    /// <summary>The text last sent whose frame stands with its elements placed; null while one is on its way.</summary>
    private TextSnapshot? settled;

    /// <summary>The texts sent so far: a placing begun before the last of them says nothing of what it draws.</summary>
    private int loads;

    /// <summary>The inspector's dressings under way, each ending in the text sent again: until then what stands was made before
    /// the inspector could say where, so it answers nothing.</summary>
    private int dressing;

    /// <summary>The last placing begun (<see cref="Place"/>).</summary>
    private Task placing = Task.CompletedTask;

    /// <summary>What the previewer needs that a project published with AOT has turned off in every build: Avalonia's runtime
    /// loader makes code of the XAML, and the inspector goes in as a startup hook. Every other switch stays as the build has
    /// it, so what the project's own code asks for as it is drawn answers as in the app.</summary>
    private static readonly string[] Needed = [RuntimeSwitches.DynamicCode, RuntimeSwitches.StartupHooks];

    /// <summary>The runtime configuration made for the previewer; null where it runs on the build's own.</summary>
    private ConfigurationCopy? configured;

    private AvaloniaPreviewHost(XamlPreview preview, PreviewedBuild build)
    {
        this.preview = preview;
        log = preview.LogOf("Avalonia");
        Build = build;
        output = build.Assembly;
        xamlAssembly = build.Library ?? build.Assembly;
    }

    public PreviewedBuild Build { get; }

    /// <summary>Starts the host on the project's last build; null, having said why, when there is none to start.</summary>
    public static async Task<AvaloniaPreviewHost?> StartAsync(XamlPreview preview, ProjectInputs inputs)
    {
        string? built = await BackgroundWork.Run(() => XamlPreview.Output(inputs));
        string? library = null;
        if (built is null)
        {
            // A library's views, a cross-platform app's shared ones, are drawn in a program that runs them.
            IReadOnlyList<string> programs = preview.ProgramsRunning(inputs.ProjectPath);
            if (await BackgroundWork.Run(() => XamlPreview.Hosted(inputs, programs)) is not var (program, copy))
            {
                preview.SayUnbuilt(inputs, programs);
                return null;
            }
            (built, library) = (program, copy);
        }
        string? runs = await BackgroundWork.Run(() => RuntimeConfig.Read(built)?.TargetFramework) ?? inputs.TargetFramework;
        if (HostApp(inputs, runs) is not { } designer)
        {
            Words why = NoHostApp(inputs, runs);
            IdeLog.Write(IdeLog.Ide, $"Preview of {Path.GetFileName(preview.Document.Document.Path)}: {why.English}");
            preview.Say(why);
            return null;
        }
        AvaloniaPreviewHost started = new(preview, await BackgroundWork.Run(() => PreviewedBuild.Of(built, configured: true) with { Library = library }));
        try
        {
            await started.RunAsync(designer);
            return started;
        }
        catch (Exception error) when (error is SocketException or IOException or UnauthorizedAccessException || ChildFailures.Of(error))
        {
            started.Dispose();
            preview.Say(XamlWords.CouldNotStart(RefusedException.Of(error)));
            return null;
        }
    }

    /// <summary>The host started on the build, its fork off the window's thread, held as background work until the
    /// frame it draws.</summary>
    private async Task RunAsync(string designer)
    {
        int port = WebAddress.FreeLoopbackPort();
        listening = new BsonTcpTransport().Listen(IPAddress.Loopback, port, Accepted);
        string folder = Path.GetDirectoryName(output)!;
        string name = Path.GetFileNameWithoutExtension(output);
        configured = await ConfigurationCopy.OfAsync(output, Needed);
        string configuration = configured?.Path ?? RuntimeConfig.FileOf(output);
        (DotnetFound? runs, _) = await BackgroundWork.Run(() => ProgramRuntimes.Of(folder, RuntimeConfig.Read(output), new Dictionary<string, string>()));
        string[] arguments = ["exec", "--runtimeconfig", configuration,
            "--depsfile", Path.Combine(folder, name + ".deps.json"), designer, "--transport", string.Create(CultureInfo.InvariantCulture, $"tcp-bson://127.0.0.1:{port}/"), "--method", "avalonia-remote",
            "--session-id", Guid.NewGuid().ToString("N"), output];
        ProcessStartInfo start = ProgramRuntimes.Command(runs, arguments, folder);
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        if (LiveTree.LiveApp.ForPreview(preview.Document.Document.Path, EnvironmentOf(start)) is var (live, added))
        {
            inspector = live;
            ChildProcesses.WithVariables(start, added);
            // Its loads record where they make each element only from the inspector's start: the text is loaded again.
            live.StateChanged += (_, _) =>
            {
                if (live == inspector && live.State == LiveTree.LiveAppState.Connected)
                {
                    Dress();
                }
            };
        }
        Process started;
        using (BackgroundWork.Scope())
        {
            started = await ChildProcesses.StartAsync(start);
        }
        host = started;
        Task heard = ChildProcesses.Hear(started, log.Heard, log.Heard);
        IdeErrors.Observe(heard);
        HearEnd(started, [heard], () => Ended(started));
        starting = Stopwatch.StartNew();
        preview.Say(XamlWords.StartingPreviewerOn(Words.Verbatim(Path.GetFileName(output))));
        preview.Hold();
    }

    public void Update()
    {
        if (connection is not { } open || !session || disposed)
        {
            return;
        }
        // The load's first frame lets the hold go, at whatever scale its window takes.
        preview.Hold();
        preview.Answered = settled = null;
        preview.Drawn = null;
        loads++;
        TextSnapshot text = preview.Document.Document.Text.Snapshot;
        string written = text.ToString();
        (TextRange Range, string Type)? data = preview.DataOf(written, Build);
        if (data is { } left && preview.WithoutData)
        {
            written = Passenger.Xaml.Features.DesignData.Without(written, left.Range);
            data = null;
        }
        Sent sent = new(text, data);
        unanswered.Enqueue(sent);
        if (data is not null)
        {
            IdeErrors.Observe(HearDataAsync(sent));
        }
        string xaml = preview.Size is { } size ? size.Sized(written) : written;
        IdeErrors.Observe(open.Send(new UpdateXamlMessage { Xaml = xaml, AssemblyPath = xamlAssembly, XamlFileProjectPath = preview.ProjectPath() }));
    }

    public bool TakesThemes => inspector is { State: LiveTree.LiveAppState.Connected };

    /// <summary>The app told its theme through the inspector, then the text loaded again, as what it took of the theme once
    /// (a StaticResource) keeps the last one's.</summary>
    public void Dress() => IdeErrors.Observe(DressAsync());

    private async Task DressAsync()
    {
        using IDisposable held = BackgroundWork.Scope();
        dressing++;
        try
        {
            if (inspector is { State: LiveTree.LiveAppState.Connected } live)
            {
                await live.DressAsync(preview.Dark, preview.SystemDark, preview.Language);
            }
        }
        catch (LiveTree.LiveAppException error)
        {
            // Passenger's own words, never the previewer's last ones, which say why it ended.
            IdeErrors.Write($"Preview of {Path.GetFileName(preview.Document.Document.Path)}: its theme was not set: {error.Message}");
        }
        finally
        {
            dressing--;
        }
        Update();
    }

    /// <summary>A text whose design-time data is never made (its constructor waits on what does not come) holds the previewer for
    /// good: past the limit another is started, and draws the page without.</summary>
    private async Task HearDataAsync(Sent sent)
    {
        TimeSpan limit = preview.DataLimit;
        await BackgroundWork.Unheld(() => Task.Delay(Waits.Of(limit), ending.Token)).Ended();
        if (disposed || sent.Data is not { } data || !unanswered.Any(u => ReferenceEquals(u, sent)))
        {
            return;
        }
        preview.Refuse(sent.Text.ToString(), data.Range, Build, XamlWords.DataHung(Words.Verbatim(data.Type), Durations.Words(limit)));
        await preview.RestartAsync();
    }

    /// <summary>The host's window made again at a scale, the text loaded afresh where it has one drawn (none before its first
    /// frame, after a load it refused or at 0 × 0): a window the host draws at a new scale keeps its size in whole pixels of
    /// the scale it stood at, rounded up again, so a root drawn small and then large would stand pixels past its own size.
    /// Screenshots and tests are held for the load's frame.</summary>
    public void Rescale(double scaling)
    {
        if (connection is not { } open || !session || disposed)
        {
            return;
        }
        double dpi = 96 * scaling;
        // Ahead of the load, so the window it makes takes this scale from the one it replaces.
        IdeErrors.Observe(open.Send(new ClientRenderInfoMessage { DpiX = dpi, DpiY = dpi }));
        if (preview.Frame is not null && preview.Error is null && !empty)
        {
            Update();
        }
    }

    /// <summary>A connection as the listener makes it, on its thread: heard from at once, as a message coming before its
    /// handler waits for one and is handed over in a race that may lose it; taken on the window's thread before anything it says.</summary>
    private void Accepted(IAvaloniaRemoteTransportConnection opened)
    {
        UiThread.Post(() => Connected(opened));
        opened.OnMessage += (_, message) => UiThread.Post(() => Received(opened, message));
        // A connection broken by the previewer's end says nothing over the end's own words, whichever is heard first.
        opened.OnException += (_, error) => UiThread.Post(() =>
        {
            if (!ended && !disposed)
            {
                preview.Say(XamlWords.ConnectionFailed(RefusedException.Of(error)));
            }
        });
        opened.Start();
    }

    /// <summary>The connection the host made, to which nothing is sent until its session starts (<see cref="Begin"/>).</summary>
    private void Connected(IAvaloniaRemoteTransportConnection opened)
    {
        if (disposed)
        {
            opened.Dispose();
            return;
        }
        connection = opened;
        session = false;
    }

    /// <summary>The host's session started, so it hears what comes: what it draws in and at, and the file, sent.</summary>
    private void Begin(IAvaloniaRemoteTransportConnection open)
    {
        session = true;
        double dpi = 96 * preview.Scaling;
        IdeErrors.Observe(open.Send(new ClientSupportedPixelFormatsMessage { Formats = [RemoteFormat.Bgra8888, RemoteFormat.Rgba8888] }));
        IdeErrors.Observe(open.Send(new ClientRenderInfoMessage { DpiX = dpi, DpiY = dpi }));
        Update();
    }

    private void Received(IAvaloniaRemoteTransportConnection from, object message)
    {
        if (disposed || from != connection)
        {
            return;
        }
        switch (message)
        {
            case StartDesignerSessionMessage when !session:
                Begin(from);
                break;
            case RequestViewportResizeMessage resize:
                // Never answered: an answer lays out a root sized to its content again, which asks again.
                empty = resize.Width < 1 || resize.Height < 1;
                break;
            case UpdateXamlResultMessage result:
                Sent asked = unanswered.TryDequeue(out Sent? sent) ? sent : new Sent(preview.Document.Document.Text.Snapshot, null);
                TextSnapshot answered = asked.Text;
                if (result.Error is { Length: > 0 })
                {
                    // A failure that is none of the XAML's is its data's, which it is drawn without: the text alone then says.
                    if (asked.Data is { } data && result.Exception is { LineNumber: null } thrown && !OfXaml(thrown))
                    {
                        preview.Refuse(answered.ToString(), data.Range, Build, XamlWords.DataFailed(Words.Verbatim(data.Type), Words.Verbatim(ChildResult.FirstLineOf(thrown.Message))));
                        Update();
                        break;
                    }
                    Fail(result, answered);
                }
                else
                {
                    preview.Loaded();
                }
                if (preview.Error is not null)
                {
                    preview.Let();
                }
                else if (preview.Frame is null || Math.Abs(drawnAt - (96 * preview.Scaling)) > 0.5)
                {
                    // The host's window takes its scale from what arrives once it exists; a reload keeps the one it had.
                    double scale = 96 * preview.Scaling;
                    IdeErrors.Observe(from.Send(new ClientRenderInfoMessage { DpiX = scale, DpiY = scale }));
                }
                unplaced = preview.Error is null ? answered : null;
                if (preview.Error is null)
                {
                    preview.Status = XamlWords.Live;
                    IdeErrors.Observe(preview.ReadDataAsync());
                }
                else
                {
                    preview.Status = XamlWords.NotLoaded;
                }
                if (preview.Error is not null || empty)
                {
                    preview.Answered = unanswered.Count == 0 ? answered : null;
                }
                if (preview.Error is null && empty)
                {
                    preview.Frame = null;
                    preview.Status = XamlWords.EmptyRoot;
                    preview.Let();
                }
                preview.Tell();
                break;
            case FrameMessage frame:
                bool loaded = unplaced is not null && unanswered.Count == 0 && inspector is { State: LiveTree.LiveAppState.Connected };
                bool waits = keptBack is not null || (loaded && preview.HasChosenParts);
                if (waits)
                {
                    keptBack = (frame, keptBack is not null);
                }
                else
                {
                    Draw(frame);
                }
                if (starting is { } clock)
                {
                    starting = null;
                    IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Preview of {Path.GetFileName(preview.Document.Document.Path)}: first frame {frame.Width}x{frame.Height} after {clock.ElapsedMilliseconds} ms"));
                }
                // Unanswered while a load is on its way: its new window counts frames from one and would take this answer as its own.
                if (unanswered.Count == 0)
                {
                    IdeErrors.Observe(from.Send(new FrameReceivedMessage { SequenceId = frame.SequenceId }));
                }
                if (unplaced is { } drawn && unanswered.Count == 0 && inspector is { State: LiveTree.LiveAppState.Connected } live)
                {
                    unplaced = null;
                    Place(live, drawn);
                }
                if (waits)
                {
                    break;
                }
                Settle();
                preview.Status = XamlWords.Live;
                preview.Tell();
                // The hold waits for a load's own frame over one of the window that load replaces.
                if (unanswered.Count == 0)
                {
                    preview.Let();
                }
                break;
        }
    }

    /// <summary>What stands is the answer to the last text sent once its frame is drawn at the scale asked and its elements are
    /// placed; no placing is waited for where no inspector answers.</summary>
    private void Settle()
    {
        TextSnapshot? stands = inspector is null or { State: LiveTree.LiveAppState.Refused or LiveTree.LiveAppState.Ended } ? preview.Document.Document.Text.Snapshot : settled;
        if (stands is not null && dressing == 0 && unanswered.Count == 0 && keptBack is null && preview.Error is null && Math.Abs(drawnAt - (96 * preview.Scaling)) <= 0.5)
        {
            preview.Answered = stands;
        }
    }

    /// <summary>A part of the page chosen or pressed on is shown in the page as it stands; one being loaded shows it as it lands.</summary>
    public void Show()
    {
        if (inspector is { State: LiveTree.LiveAppState.Connected } live && unplaced is null && unanswered.Count == 0 && placedText is { } drawn)
        {
            Place(live, drawn);
        }
    }

    /// <summary>A placing begun once the one before it ended, so it asks for the parts that one left chosen.</summary>
    private void Place(LiveTree.LiveApp live, TextSnapshot drawn)
    {
        placing = PlaceAsync(placing, live, drawn, loads);
        IdeErrors.Observe(placing);
    }

    /// <summary>The frame kept back drawn, once the parts chosen are shown; where showing them <paramref name="changed"/> the page,
    /// the frame that follows is, unless it came already.</summary>
    private void LetFrameGo(bool changed)
    {
        if (keptBack is not var (frame, followed))
        {
            return;
        }
        keptBack = null;
        if (disposed || (changed && !followed))
        {
            return;
        }
        Draw(frame);
        preview.Status = XamlWords.Live;
        preview.Tell();
        if (unanswered.Count == 0)
        {
            preview.Let();
        }
    }

    /// <summary>The parts of the page chosen shown, and the elements of the text drawn placed on the frame, as the inspector in the
    /// host says it shows them, while that text is still the file's; the root element, which the designer makes the frame of, on the whole frame where it has no
    /// box of its own. One the inspector cannot answer leaves the elements as they were.</summary>
    private async Task PlaceAsync(Task before, LiveTree.LiveApp live, TextSnapshot drawn, int load)
    {
        using IDisposable held = BackgroundWork.Scope();
        await before.Ended();
        IReadOnlyList<Passenger.Inspector.PlacedBox> boxes;
        Passenger.Inspector.Picture? picture = null;
        PreviewShown? shown = null;
        try
        {
            (IReadOnlyList<PreviewChoice> choices, PreviewPoint? pressed) = preview.AskedParts(drawn);
            shown = await live.ShowAsync(preview.Document.Document.Path, choices, pressed);
        }
        catch (LiveTree.LiveAppException error)
        {
            IdeErrors.Write($"Preview of {Path.GetFileName(preview.Document.Document.Path)}: its parts were not shown: {error.Message}");
        }
        finally
        {
            LetFrameGo(shown?.Changed == true);
        }
        try
        {
            if (preview.Looks)
            {
                (boxes, picture) = await live.LooksAsync(preview.Document.Document.Path, preview.Scaling);
            }
            else
            {
                boxes = await live.PlacedAsync(preview.Document.Document.Path);
            }
        }
        catch (LiveTree.LiveAppException)
        {
            // The frame stands, its elements unplaced.
            settled = disposed || load != loads ? settled : drawn;
            Settle();
            return;
        }
        if (disposed || live != inspector || drawn != preview.Document.Document.Text.Snapshot)
        {
            return;
        }
        List<PreviewElement> placed = XamlPreview.PlacedIn(drawn, [.. boxes.Select(b => (b.Line, b.Column, new Rect(b.Box.X, b.Box.Y, b.Box.Width, b.Box.Height), b.Look))]);
        Passenger.Xaml.Syntax.XmlTree tree = Passenger.Xaml.Syntax.XmlTree.Parse(drawn.ToString());
        if (tree.Root is { } root && !placed.Any(p => p.Whole.Start == root.Start))
        {
            placed.Insert(0, new PreviewElement(TextRange.FromBounds(root.Start, root.StartTagEnd), TextRange.FromBounds(root.Start, root.End), new Rect(preview.FrameSize)));
        }
        if (picture is not null && load == loads)
        {
            using MemoryStream png = new(picture.Png);
            preview.Drawn = (new Bitmap(png), new Size(picture.Width / picture.Scale, picture.Height / picture.Scale));
        }
        placedText = drawn;
        settled = load == loads ? drawn : settled;
        preview.Elements = placed;
        Settle();
        if (shown is not null)
        {
            preview.Take(drawn, XamlPreview.PartsIn(drawn, shown));
        }
        preview.Tell();
    }

    public async Task<IReadOnlyList<Passenger.Inspector.PropertyValue>?> PropertiesOfAsync(TextSnapshot text, Passenger.Xaml.Syntax.XmlElement element)
    {
        if (inspector is not { State: LiveTree.LiveAppState.Connected } live || text != placedText)
        {
            return null;
        }
        using IDisposable held = BackgroundWork.Scope();
        PreviewPlace place = XamlPreview.PlaceOf(text, element);
        string? root = element.Parent is null ? Passenger.Xaml.XamlFile.Directive(element, "Class")?.Value : null;
        Passenger.Inspector.XamlSpot spot = new(place.Line, place.From + 1, root, []);
        try
        {
            Passenger.Inspector.XamlValues made = await live.MadeAsync(new Passenger.Inspector.XamlRead(preview.Document.Document.Path, [spot], null));
            return made.Elements is [{ Id: long id }, ..] ? (await live.DetailsAsync(id)).Properties : null;
        }
        catch (LiveTree.LiveAppException)
        {
            return null;
        }
    }

    /// <summary>The environment a start gives its process, which the inspector's startup hook goes before.</summary>
    private static Dictionary<string, string> EnvironmentOf(ProcessStartInfo start) =>
        start.Environment.Where(v => v.Value is not null).ToDictionary(v => v.Key, v => v.Value!, StringComparer.Ordinal);

    /// <summary>A frame's pixels in a bitmap the pane shows, row by row as its stride lays them out.</summary>
    private void Draw(FrameMessage frame)
    {
        if (frame.Width <= 0 || frame.Height <= 0 || frame.Data is null)
        {
            return;
        }
        Avalonia.Platform.PixelFormat format = frame.Format == RemoteFormat.Rgba8888 ? Avalonia.Platform.PixelFormat.Rgba8888 : Avalonia.Platform.PixelFormat.Bgra8888;
        WriteableBitmap bitmap = new(new PixelSize(frame.Width, frame.Height), new Vector(96, 96), format, AlphaFormat.Premul);
        using (ILockedFramebuffer target = bitmap.Lock())
        {
            int row = frame.Width * 4;
            for (int y = 0; y < frame.Height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(frame.Data, y * frame.Stride, target.Address + (y * target.RowBytes), row);
            }
        }
        preview.Frame = bitmap;
        drawnAt = frame.DpiX;
        preview.FrameSize = new Size(frame.Width * 96 / frame.DpiX, frame.Height * 96 / frame.DpiY);
    }

    /// <summary>What the host said of a XAML it could not load, at the line it names in the text it was sent, as the editor
    /// counts that text's lines (<see cref="XamlPreview.Where"/>), in place of the compiler's its message repeats. The pane
    /// names no exception that says only that the XAML is wrong.</summary>
    private void Fail(UpdateXamlResultMessage result, TextSnapshot sent)
    {
        if (result.Exception is not { } details)
        {
            preview.Fail(Words.Verbatim(ChildResult.FirstLineOf(result.Error)), sent, null, null);
            return;
        }
        Words message = Words.Verbatim(details.LineNumber is null ? details.Message : BuildOutput.Unplaced(details.Message));
        Words named = Words.Verbatim($"{details.ExceptionType}: {message.English}");
        preview.Fail(named, sent, details.LineNumber, details.LinePosition, OfXaml(details) ? message : null);
    }

    /// <summary>Whether what a load failed on is the XAML itself, not code it ran.</summary>
    private static bool OfXaml(ExceptionDetails thrown) =>
        thrown.ExceptionType is { } type && (type.StartsWith("Xaml", StringComparison.Ordinal) || type.StartsWith("Xml", StringComparison.Ordinal));

    /// <summary>Has <paramref name="ended"/> run once on the window's thread after a previewer's process ends, an end
    /// before this listened too (a process raises Exited once, and one that died as it started may have raised it already),
    /// once each reader of its streams has <paramref name="heard"/> what it wrote last, or a moment has passed.</summary>
    internal static void HearEnd(Process started, IReadOnlyList<Task> heard, Action ended)
    {
        int seen = 0;
        void Exited()
        {
            if (Interlocked.Exchange(ref seen, 1) == 0)
            {
                IdeErrors.Observe(EndedAsync(heard, ended));
            }
        }
        started.Exited += (_, _) => Exited();
        if (!DotnetProcesses.Runs(started))
        {
            Exited();
        }
    }

    /// <summary>The longest a previewer's last words are waited for once its process has ended.</summary>
    private static readonly TimeSpan LastWords = TimeSpan.FromSeconds(2);

    private static async Task EndedAsync(IReadOnlyList<Task> heard, Action ended)
    {
        Task limit = Task.Delay(Waits.Of(LastWords));
        foreach (Task reading in heard)
        {
            await Task.WhenAny(reading, limit).ConfigureAwait(false);
        }
        UiThread.Post(ended);
    }

    private void Ended(Process process)
    {
        if (!disposed && process == host)
        {
            ended = true;
            preview.Ended(this, log.Ended(process.ExitCode));
        }
    }

    /// <summary>Avalonia's previewer host in the project's Avalonia package: the newest of its tools/ frameworks that is not
    /// newer than the one the build runs on (<paramref name="runs"/>).</summary>
    private static string? HostApp(ProjectInputs inputs, string? runs)
    {
        if (!inputs.PackageFolders.TryGetValue("Avalonia", out string? package) || !Directory.Exists(Path.Combine(package, "tools")))
        {
            return null;
        }
        Version target = FrameworkNames.VersionOf(runs) ?? new Version(99, 0);
        return Directory.EnumerateDirectories(Path.Combine(package, "tools"))
            .Select(d => (Folder: d, Version: ToolsFramework(Path.GetFileName(d))))
            .Where(d => d.Version is not null && d.Version <= target)
            .OrderByDescending(d => d.Version)
            .Select(d => Path.Combine(d.Folder, "designer", "Avalonia.Designer.HostApp.dll"))
            .FirstOrDefault(File.Exists);
    }

    /// <summary>Why the project has no previewer host for the framework its build runs on, naming where it was looked for.</summary>
    private static Words NoHostApp(ProjectInputs inputs, string? runs)
    {
        Words project = Words.Verbatim(Path.GetFileNameWithoutExtension(inputs.ProjectPath));
        if (!inputs.PackageFolders.TryGetValue("Avalonia", out string? package))
        {
            return inputs.AssetsFile is { } assets
                ? XamlWords.NotRestoredAvalonia(project, Words.Verbatim(PathNames.Shown(assets, null)))
                : XamlWords.NotRestored(project);
        }
        string tools = Path.Combine(package, "tools");
        string[] frameworks = Directory.Exists(tools) ? [.. Directory.EnumerateDirectories(tools).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)] : [];
        return XamlWords.NoHostApp(runs is null ? project : Words.Verbatim(runs), Words.Verbatim(PathNames.Shown(tools, null)),
            frameworks.Length == 0 ? XamlWords.NoFrameworks : Words.Verbatim(string.Join(", ", frameworks)));
    }

    /// <summary>A tools/ folder's framework: its .NET for net5.0 and later and netcoreapp, and netstandard (Avalonia 11's
    /// host, which the project's runtime runs) below them all; null for .NET Framework's.</summary>
    private static Version? ToolsFramework(string folder) =>
        FrameworkNames.VersionOf(folder)
        ?? (folder.StartsWith("netstandard", StringComparison.Ordinal) || folder.StartsWith("netcoreapp", StringComparison.Ordinal) ? new Version(1, 0) : null);

    /// <summary>The longest <see cref="EndAsync"/> waits for the previewer's process to exit once it is killed.</summary>
    private static readonly TimeSpan Exiting = TimeSpan.FromSeconds(5);

    /// <summary>Ends the previewer as <see cref="Dispose"/> does, done once its process has exited and so let go of the
    /// build's files it loaded, which Windows lets no build write while it holds them.</summary>
    public async Task EndAsync()
    {
        Process? running = host;
        host = null;
        Dispose();
        if (running is null)
        {
            return;
        }
        ChildProcesses.Kill(running);
        try
        {
            await running.WaitForExitAsync().WaitAsync(Waits.Of(Exiting));
        }
        catch (TimeoutException)
        {
            // A process that will not exit holds the files no less for a longer wait.
        }
        finally
        {
            running.Dispose();
        }
    }

    public void Dispose()
    {
        disposed = true;
        ending.Cancel();
        inspector?.Dispose();
        inspector = null;
        connection?.Dispose();
        connection = null;
        listening?.Dispose();
        listening = null;
        if (host is { } running)
        {
            host = null;
            ChildProcesses.Kill(running);
            running.Dispose();
        }
        configured?.Dispose();
        configured = null;
    }
}
