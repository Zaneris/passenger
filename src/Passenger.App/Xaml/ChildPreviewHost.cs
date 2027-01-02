using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Media.Imaging;
using Passenger.App.Run;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Inspector;
using Passenger.Text;
using Passenger.Xaml.Projects;

namespace Passenger.App.Xaml;

/// <summary>What a previewer runs a build for 32-bit x86 on (<see cref="ChildPreviewHost.X86Async"/>): the dotnet of the x86 .NET
/// installation in <paramref name="Root"/>, or the apphost a self-contained build carries, made to start the previewer
/// (<paramref name="Carried"/>), which takes the previewer's own arguments alone.</summary>
internal sealed record X86Start(string? Root, string? Carried);

/// <summary>A previewer of Passenger's own (WPF's, MAUI's) in a process of its own, run through ChildProcesses on a copy of
/// the project's last build (the state's <c>previews/</c>, so a build never meets its assemblies locked). Each request
/// goes as a JSON line with App.xaml's text, open or on disk; each answer comes back as one (<see cref="PreviewWire"/>), a
/// frame as a PNG with its elements' boxes, the error that kept the XAML from loading, or why there is nothing to draw.
/// What a previewer is asked is its own; the rest is here. A UI-thread object.</summary>
internal abstract class ChildPreviewHost : IPreviewHost
{
    /// <summary>The texts sent and not yet answered, by sequence: what an answer's boxes are placed on, read by the reader.</summary>
    private readonly ConcurrentDictionary<int, TextSnapshot> unanswered = new();
    private PreviewerProcess<PreviewReply>? peer;
    private Stopwatch? starting;
    private int sequence;
    private bool disposed;

    /// <summary>The element whose properties are asked for with each frame, and those last told, of the text drawn then.</summary>
    private PreviewPlace? asked;
    private (TextSnapshot Text, PreviewPlace Place, IReadOnlyList<PropertyValue> Values)? told;

    /// <summary>The frame last drawn, whose element's properties are yet to be told.</summary>
    private (int Sequence, TextSnapshot Text)? untold;

    /// <param name="previewer">Whose previewer it is, as the log names it.</param>
    protected ChildPreviewHost(XamlPreview preview, XamlProjectBuilder builder, PreviewedBuild build, string assembly, string shadow, string previewer)
    {
        Preview = preview;
        Builder = builder;
        Build = build;
        Assembly = assembly;
        Shadow = shadow;
        Log = preview.LogOf(previewer);
    }

    public PreviewedBuild Build { get; }

    protected XamlPreview Preview { get; }

    protected XamlProjectBuilder Builder { get; }

    /// <summary>The project's assembly in the copy.</summary>
    protected string Assembly { get; }

    /// <summary>The copy's folder.</summary>
    protected string Shadow { get; }

    protected PreviewerLog Log { get; }

    /// <summary>Where the builds previewed are copied, a folder per preview named for the IDE's process.</summary>
    private static string Copies => Path.Combine(StateStore.DefaultRoot, "previews");

    /// <summary>The command that starts <paramref name="previewer"/>, a previewer of Passenger's own (WPF's, Windows Forms'
    /// designer), on <paramref name="assembly"/> in a copy of its build (<see cref="CopyAsync"/>): on the copy's runtime
    /// configuration and dependencies, packages probed for in <paramref name="caches"/> too, on the .NET that has its runtime
    /// (<see cref="ProgramRuntimes"/>, for 32-bit x86 <see cref="X86Async"/>); on its own configuration, rolling forward to the
    /// newest runtime, for a build of none or before .NET 8, or no assembly. Null with why where it cannot start.</summary>
    internal static async Task<(ProcessStartInfo? Start, Words? Refused)> CommandAsync(string previewer, string? assembly, IEnumerable<string> caches, IEnumerable<string>? more = null)
    {
        string configuration = Path.ChangeExtension(previewer, ".runtimeconfig.json");
        string folder = Path.GetDirectoryName(assembly ?? previewer)!;
        bool own = true;
        X86Start? x86 = null;
        DotnetFound? found = null;
        List<string> hosting = ["exec"];
        if (assembly is not null)
        {
            string name = Path.GetFileNameWithoutExtension(assembly);
            string? runs = await BackgroundWork.Run(() => RuntimeConfig.Read(assembly)?.TargetFramework);
            own = FrameworkNames.Major(runs) is not >= 8;
            if (!own)
            {
                configuration = Path.Combine(folder, name + ".runtimeconfig.json");
            }
            (x86, Words? refused) = await X86Async(assembly, own ? previewer : assembly, previewer);
            if (refused is not null)
            {
                return (null, refused);
            }
            if (!own && x86 is null)
            {
                (found, Words? without) = await BackgroundWork.Run(() => ProgramRuntimes.Of(folder, RuntimeConfig.Read(assembly), new Dictionary<string, string>()));
                if (without is not null)
                {
                    return (null, without);
                }
            }
            hosting.AddRange(["--runtimeconfig", configuration]);
            string dependencies = Path.Combine(folder, name + ".deps.json");
            if (File.Exists(dependencies))
            {
                hosting.AddRange(["--depsfile", dependencies]);
            }
            foreach (string cache in caches)
            {
                hosting.AddRange(["--additionalprobingpath", cache]);
            }
        }
        else
        {
            hosting.AddRange(["--runtimeconfig", configuration]);
        }
        string[] loads = [.. assembly is null ? [] : new[] { "--assembly", assembly }, .. more ?? []];
        // The previewer, built for any processor, runs as the x86 dotnet or the build's own apphost runs it.
        ProcessStartInfo start = x86 switch
        {
            { Carried: { } carried } => ChildProcesses.Command(carried, loads, folder),
            { Root: { } root } => ChildProcesses.DotnetCommand(Path.Combine(root, Dotnet.HostName), [.. hosting, previewer, .. loads], folder),
            _ => ProgramRuntimes.Command(found, [.. hosting, previewer, .. loads], folder),
        };
        if (own)
        {
            // Its own configuration rolls forward to the newest runtime, which a project on a preview of .NET needs.
            start.Environment[RuntimeVariables.RollForwardToPrerelease] = "1";
        }
        return (start, null);
    }

    /// <summary>What a previewer (<paramref name="previewer"/>) runs on where the assembly it loads, in a copy of its build, is
    /// built for 32-bit x86, which no 64-bit process loads, else none: run on the build's runtime
    /// (<paramref name="configured"/> the assembly), a self-contained build's apphost made to start it on the runtime the
    /// build carries (<see cref="AppHosts.Carrying"/>); else the x86 .NET, or why not, where it lacks a framework the runtime
    /// configuration of <paramref name="configured"/> names.</summary>
    private static async Task<(X86Start? Start, Words? Refused)> X86Async(string assembly, string configured, string previewer)
    {
        if (!OperatingSystem.IsWindows() || !await BackgroundWork.Run(() => X86Programs.Requires(assembly)))
        {
            return (null, null);
        }
        try
        {
            if (await BackgroundWork.Run(() => RuntimeConfig.Read(configured) is { SelfContained: true } ? AppHosts.Carrying(Path.GetDirectoryName(assembly)!, assembly, previewer) : null) is { } carried)
            {
                return (new X86Start(null, carried), null);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (null, XamlWords.CopyFailed(RefusedException.Of(error)));
        }
        string root = X86Programs.Root(new Dictionary<string, string>());
        return await BackgroundWork.Run(() => X86Programs.Lacking(root, configured, new Dictionary<string, string>())) is { Count: > 0 } lacking
            ? (null, Refusals.X86RuntimeMissing(root, lacking)) : (new X86Start(root, null), null);
    }

    /// <summary>A folder yet to be made for what one previewer alone loads, its maker's to <see cref="Forget"/>, and swept
    /// (<see cref="SweepCopies"/>) once this Passenger is gone.</summary>
    internal static string NewCopy() => Path.Combine(Copies, string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessId}-{Guid.NewGuid():N}"));

    /// <summary>A build's folder copied for a previewer (Windows Forms' designer too) to load from, and the build as it stood;
    /// null, having said why through <paramref name="say"/>, when it could not be copied.</summary>
    internal static async Task<(PreviewedBuild Build, string Shadow)?> CopyAsync(Action<Words> say, string built)
    {
        say(XamlWords.Copying(Words.Verbatim(Path.GetFileName(built))));
        string shadow = NewCopy();
        try
        {
            PreviewedBuild copied = await BackgroundWork.Run(() =>
            {
                PreviewedBuild build = PreviewedBuild.Of(built, configured: false);
                Copy(Path.GetDirectoryName(built)!, shadow);
                return build;
            });
            return (copied, shadow);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Forget(shadow);
            say(XamlWords.CopyFailed(RefusedException.Of(error)));
            return null;
        }
    }

    /// <summary>A build's folder copied for <paramref name="previewer"/> to load from (<see cref="CopyAsync"/>) where Passenger
    /// carries that previewer; null, said in the pane, where it does not (named by its framework and folder) or the copy failed.</summary>
    protected static async Task<(PreviewedBuild Build, string Shadow)?> ShadowedAsync(XamlPreview preview, string built, string previewer, string framework, string folder)
    {
        if (!File.Exists(previewer))
        {
            preview.Say(XamlWords.PreviewerMissing(Words.Verbatim(framework), Words.Verbatim(folder)));
            return null;
        }
        return await CopyAsync(said => preview.Say(said), built);
    }

    /// <summary>The caches a project's packages were restored into, which a previewer's dependencies name as caches.</summary>
    protected static IEnumerable<string> PackageCaches(ProjectInputs inputs) =>
        inputs.PackageFolders.Values.Select(f => Path.GetDirectoryName(Path.GetDirectoryName(f))).OfType<string>().Distinct(StringComparer.Ordinal);

    /// <summary>The previewer started, its fork off the window's thread, held as background work until the frame it draws;
    /// the pane says <paramref name="said"/> meanwhile.</summary>
    protected async Task StartAsync(ProcessStartInfo start, Words said)
    {
        peer = await PreviewerProcess<PreviewReply>.StartAsync(start, PreviewWire.Reply, Log, Read, exitCode => Preview.Ended(this, Log.Ended(exitCode)));
        starting = Stopwatch.StartNew();
        Preview.Say(said);
        Update();
    }

    /// <summary>Sends the file's text as it stands, with App.xaml's as it stands when it is open: read from disk off the
    /// window's thread when it is not.</summary>
    public void Update()
    {
        if (disposed || peer is null)
        {
            return;
        }
        int sent = ++sequence;
        Preview.Answered = null;
        TextSnapshot text = Preview.Document.Document.Text.Snapshot;
        unanswered[sequence] = text;
        string? application = Builder.Current.Application?.Path;
        string? open = application is null ? null : Preview.Document.Service.OpenText(application)?.ToString();
        Func<(string Path, string Xaml)?, string> line = Request(sequence, text);
        Preview.Hold();
        peer.Send(async () =>
        {
            string? xaml = application is null ? null : open ?? (File.Exists(application) ? await File.ReadAllTextAsync(application) : null);
            return line(xaml is null ? null : (application!, xaml));
        }, unsent: () => UiThread.Post(() =>
        {
            // The last picture stands until the next edit, or the file's own change, asks again: nothing is waited for.
            if (!disposed && sent == sequence)
            {
                Preview.Let();
            }
        }));
    }

    /// <summary>The window's scale changed: the file drawn again at it.</summary>
    public void Rescale(double scaling) => Update();

    /// <summary>Whether it draws the file in the theme its requests say, or says why it draws it in one alone.</summary>
    public virtual bool TakesThemes => false;

    public virtual Words? WhyOneTheme => null;

    /// <summary>What the previewer said of the last frame's theme (<see cref="PreviewThemes"/>); null before one, or of nothing.</summary>
    protected string? Theme { get; private set; }

    /// <summary>Whether it draws another of the project's files from its text; none but MAUI's does.</summary>
    public virtual bool Includes(string path) => false;

    /// <summary>The properties told of the last frame where they are the element's; else asked for with the next, and said to have
    /// come as they are told (<see cref="XamlPreview.Placed"/>).</summary>
    public Task<IReadOnlyList<PropertyValue>?> PropertiesOfAsync(TextSnapshot text, Passenger.Xaml.Syntax.XmlElement element)
    {
        PreviewPlace place = XamlPreview.PlaceOf(text, element);
        if (told is var (drawn, of, values) && drawn == text && of == place)
        {
            return Task.FromResult<IReadOnlyList<PropertyValue>?>(values);
        }
        if (asked != place && text == Preview.Document.Document.Text.Snapshot)
        {
            asked = place;
            Update();
        }
        return Task.FromResult<IReadOnlyList<PropertyValue>?>(null);
    }

    /// <summary>The element whose properties a request asks for.</summary>
    protected PreviewPlace? Asked => asked;

    /// <summary>A request of the file's text as it stands, made on the window's thread with what else it is drawn as; the
    /// line it returns is written off it, given App.xaml's path and text where the project has one.</summary>
    protected abstract Func<(string Path, string Xaml)?, string> Request(int sequence, TextSnapshot text);

    /// <summary>Another file's text as its editor holds it, else as the disk does; null where it can't be read, gone or held as the
    /// page is sent. Read off the window's thread.</summary>
    protected static string? TextOf(Dictionary<string, TextSnapshot> open, string path)
    {
        if (open.FirstOrDefault(o => PathNames.Same(o.Key, path)).Value is { } held)
        {
            return held.ToString();
        }
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>An answer read off the UI thread, its frame decoded and its boxes placed on the XAML it answers before it is
    /// shown.</summary>
    private void Read(PreviewReply answer)
    {
        TextSnapshot? sent = unanswered.GetValueOrDefault(answer.Sequence);
        Bitmap? frame = null;
        IReadOnlyList<PreviewElement> elements = [];
        PreviewParts? parts = sent is not null && answer.Shown is { } shown ? XamlPreview.PartsIn(sent, shown) : null;
        if (answer is { Kind: PreviewKinds.Frame, Png: { } png })
        {
            using MemoryStream bytes = new(png);
            frame = new Bitmap(bytes);
            elements = sent is null ? [] : XamlPreview.PlacedIn(sent, [.. (answer.Elements ?? []).Select(b => (b.Line, b.Column, new Rect(b.X, b.Y, b.Width, b.Height), b.Look))]);
        }
        UiThread.Post(() => Received(answer, frame, sent, elements, parts));
    }

    /// <summary>The properties an answer tells of an element of a text, kept for whoever asks (<see cref="PropertiesOfAsync"/>).</summary>
    private void Take(TextSnapshot? of, PreviewReply answer) =>
        told = of is not null && answer is { Asked: { } place, Values: { } values } && values.Deserialize<IReadOnlyList<PropertyValue>>(PeerJson.Options) is { } rows ? (of, place, rows) : null;

    private void Received(PreviewReply answer, Bitmap? frame, TextSnapshot? sent, IReadOnlyList<PreviewElement> elements, PreviewParts? parts)
    {
        if (disposed)
        {
            return;
        }
        foreach (int answered in unanswered.Keys.Where(k => k <= answer.Sequence))
        {
            unanswered.TryRemove(answered, out _);
        }
        if (answer.Kind == PreviewKinds.Values)
        {
            if (untold is var (drawn, text) && drawn == answer.Sequence)
            {
                untold = null;
                Take(text, answer);
                Preview.TellPlaced();
            }
            return;
        }
        switch (answer.Kind)
        {
            case PreviewKinds.Frame when frame is not null:
                if (starting is { } clock)
                {
                    starting = null;
                    IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Preview of {Path.GetFileName(Preview.Document.Document.Path)}: first frame {frame.PixelSize.Width}x{frame.PixelSize.Height} after {clock.ElapsedMilliseconds} ms"));
                }
                Preview.Frame = frame;
                Preview.FrameSize = new Size(frame.PixelSize.Width / answer.Scale, frame.PixelSize.Height / answer.Scale);
                Theme = answer.Theme;
                Take(sent, answer);
                untold = sent is not null && answer is { Asked: not null, Values: null } ? (answer.Sequence, sent) : null;
                // Boxes placed on a text since typed over would land on the wrong elements: the next frame brings them.
                Preview.Elements = sent == Preview.Document.Document.Text.Snapshot ? elements : [];
                if (sent is not null && parts is not null)
                {
                    Preview.Take(sent, parts);
                }
                Preview.Loaded();
                Preview.Status = answer.Notes is { Count: > 0 } notes
                    ? XamlWords.LiveNoted(notes.Select(n => XamlPreview.Where(Words.Verbatim(n.Message), sent ?? Preview.Document.Document.Text.Snapshot, n.Line, null)).Aggregate(Clauses.Then))
                    : XamlWords.Live;
                break;
            case PreviewKinds.Error:
                Preview.Fail(Words.Verbatim(answer.Message ?? string.Empty), sent ?? Preview.Document.Document.Text.Snapshot, answer.Line, answer.Column);
                Preview.Status = XamlWords.NotLoaded;
                break;
            default:
                Preview.Frame = null;
                Preview.Elements = [];
                Preview.Loaded();
                Preview.Status = answer.Message is { } said ? Words.Verbatim(said) : XamlWords.NothingToDraw;
                break;
        }
        if (answer.Sequence >= sequence)
        {
            Preview.Answered = sent;
            Preview.Let();
        }
        Preview.Tell();
    }

    /// <summary>A build's folder copied, its subfolders too (satellite assemblies, runtimes/), for the previewer to load from.</summary>
    private static void Copy(string from, string to)
    {
        SweepCopies();
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            HeldFiles.Copy(file, target, overwrite: true);
        }
    }

    /// <summary>Copies left by an IDE that is no longer running (one that crashed, or could not delete them as it ended).</summary>
    internal static void SweepCopies()
    {
        if (!Directory.Exists(Copies))
        {
            return;
        }
        foreach (string folder in Directory.EnumerateDirectories(Copies))
        {
            string name = Path.GetFileName(folder);
            int dash = name.IndexOf('-', StringComparison.Ordinal);
            if (dash > 0 && int.TryParse(name[..dash], out int owner) && owner != Environment.ProcessId && !DotnetProcesses.Runs(owner))
            {
                Delete(folder);
            }
        }
    }

    private static void Delete(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Still held by a previewer as it ends: the next sweep takes it.
        }
    }

    /// <summary>A copy let go once its previewer has let go of its files, off the UI thread; nothing drawn waits for it.</summary>
    internal static void Forget(string folder, Process? ending = null) => IdeErrors.Observe(BackgroundWork.Unheld(async () =>
    {
        try
        {
            if (ending is not null)
            {
                await ending.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            }
        }
        catch (TimeoutException)
        {
            // Deleted as far as it lets go; the rest is swept later.
        }
        finally
        {
            ending?.Dispose();
        }
        for (int attempt = 0; attempt < 5 && Directory.Exists(folder); attempt++)
        {
            Delete(folder);
            if (Directory.Exists(folder))
            {
                await Task.Delay(200);
            }
        }
    }));

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        peer?.End();
        Forget(Shadow, peer?.Process);
    }
}
