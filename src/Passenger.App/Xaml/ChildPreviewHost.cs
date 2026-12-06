using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Channels;
using Avalonia;
using Avalonia.Media.Imaging;
using Passenger.App.Run;
using Passenger.App.State;
using Passenger.Core;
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
    private readonly Channel<Sent> outgoing = Channel.CreateUnbounded<Sent>(new UnboundedChannelOptions { SingleReader = true });

    /// <summary>The texts sent and not yet answered, by sequence: what an answer's boxes are placed on, read by the reader.</summary>
    private readonly ConcurrentDictionary<int, TextSnapshot> unanswered = new();
    private Process? process;
    private Stopwatch? starting;
    private int sequence;
    private bool disposed;

    /// <param name="previewer">Whose previewer it is, as the log names it.</param>
    protected ChildPreviewHost(XamlPreview preview, XamlProjectBuilder builder, PreviewedBuild build, string assembly, string shadow, string previewer)
    {
        Preview = preview;
        Builder = builder;
        Build = build;
        Assembly = assembly;
        Shadow = shadow;
        Log = new XamlPreview.PreviewerLog(preview, previewer);
    }

    public PreviewedBuild Build { get; }

    protected XamlPreview Preview { get; }

    protected XamlProjectBuilder Builder { get; }

    /// <summary>The project's assembly in the copy.</summary>
    protected string Assembly { get; }

    /// <summary>The copy's folder.</summary>
    protected string Shadow { get; }

    protected XamlPreview.PreviewerLog Log { get; }

    /// <summary>Where the builds previewed are copied, a folder per preview named for the IDE's process.</summary>
    private static string Copies => Path.Combine(StateStore.DefaultRoot, "previews");

    /// <summary>What a previewer (Windows Forms' designer too, <paramref name="previewer"/>) runs on where the assembly it loads,
    /// in a copy of its build, is built for 32-bit x86, which no 64-bit process loads, else none: run on the build's runtime
    /// (<paramref name="configured"/> the assembly), a self-contained build's apphost made to start it on the runtime the
    /// build carries (<see cref="AppHosts.Carrying"/>); else the x86 .NET, or why not, where it lacks a framework the runtime
    /// configuration of <paramref name="configured"/> names.</summary>
    internal static async Task<(X86Start? Start, Words? Refused)> X86Async(string assembly, string configured, string previewer)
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

    /// <summary>A build's folder copied for a previewer (Windows Forms' designer too) to load from, and the build as it stood;
    /// null, having said why through <paramref name="say"/>, when it could not be copied.</summary>
    internal static async Task<(PreviewedBuild Build, string Shadow)?> CopyAsync(Action<Words> say, string built)
    {
        say(XamlWords.Copying(Words.Verbatim(Path.GetFileName(built))));
        string shadow = Path.Combine(Copies, string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessId}-{Guid.NewGuid():N}"));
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
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        Process started;
        using (BackgroundWork.Scope())
        {
            started = await ChildProcesses.StartAsync(start);
        }
        process = started;
        Task errors = ChildProcesses.Hear(started, errors: Log.Heard);
        IdeErrors.Observe(errors);
        starting = Stopwatch.StartNew();
        // Long-lived readers of the previewer's streams: each answer holds the window's work itself (UiThread.Post).
        IdeErrors.Observe(BackgroundWork.Unheld(() => WriteAsync(started)));
        Task output = BackgroundWork.Unheld(() => ReadAsync(started));
        IdeErrors.Observe(output);
        AvaloniaPreviewHost.HearEnd(started, [errors, output], () => Ended(started));
        Preview.Say(said);
        Update();
    }

    /// <summary>Sends the file's text as it stands, with App.xaml's as it stands when it is open.</summary>
    public void Update()
    {
        if (disposed || process is null)
        {
            return;
        }
        sequence++;
        TextSnapshot text = Preview.Document.Document.Text.Snapshot;
        unanswered[sequence] = text;
        string? application = Builder.Current.Application?.Path;
        Preview.Hold();
        outgoing.Writer.TryWrite(new Sent(application, application is null ? null : Preview.Document.Service.OpenText(application)?.ToString(),
            Request(sequence, text)));
    }

    /// <summary>The window's scale changed: the file drawn again at it.</summary>
    public void Rescale(double scaling) => Update();

    /// <summary>A request of the file's text as it stands, made on the window's thread with what else it is drawn as; the
    /// line it returns is written off it, given App.xaml's path and text where the project has one.</summary>
    protected abstract Func<(string Path, string Xaml)?, string> Request(int sequence, TextSnapshot text);

    /// <summary>Writes each request off the UI thread: App.xaml read from disk when it is not open, and the text, which may
    /// be long, sent in order.</summary>
    private async Task WriteAsync(Process to)
    {
        try
        {
            await foreach (Sent request in outgoing.Reader.ReadAllAsync())
            {
                (string Path, string Xaml)? application = null;
                if (request.Application is { } path)
                {
                    string? text = request.ApplicationText;
                    if (text is null && File.Exists(path))
                    {
                        text = await File.ReadAllTextAsync(path);
                    }
                    application = text is null ? null : (path, text);
                }
                await to.StandardInput.WriteLineAsync(request.Line(application));
                await to.StandardInput.FlushAsync();
            }
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // The previewer ended, which Ended says.
        }
    }

    /// <summary>Reads the previewer's answers off the UI thread, each frame decoded and its boxes placed on the XAML it
    /// answers before it is shown.</summary>
    private async Task ReadAsync(Process from)
    {
        try
        {
            // A line that is not the protocol's is the previewer's own output.
            await foreach (PreviewReply answer in JsonLines.ReadAsync(ChildProcesses.OutputStream(from), PreviewWire.Reply, (line, _) => Log.Heard(line)))
            {
                TextSnapshot? sent = unanswered.GetValueOrDefault(answer.Sequence);
                Bitmap? frame = null;
                IReadOnlyList<PreviewElement> elements = [];
                if (answer is { Kind: PreviewKinds.Frame, Png: { } png })
                {
                    using MemoryStream bytes = new(png);
                    frame = new Bitmap(bytes);
                    elements = sent is null ? [] : XamlPreview.Placed(sent, [.. (answer.Elements ?? []).Select(b => (b.Line, b.Column, new Rect(b.X, b.Y, b.Width, b.Height)))]);
                }
                UiThread.Post(() => Received(answer, frame, sent, elements));
            }
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // The previewer ended, which Ended says.
        }
    }

    private void Received(PreviewReply answer, Bitmap? frame, TextSnapshot? sent, IReadOnlyList<PreviewElement> elements)
    {
        if (disposed)
        {
            return;
        }
        foreach (int answered in unanswered.Keys.Where(k => k <= answer.Sequence))
        {
            unanswered.TryRemove(answered, out _);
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
                // Boxes placed on a text since typed over would land on the wrong elements: the next frame brings them.
                Preview.Elements = sent == Preview.Document.Document.Text.Snapshot ? elements : [];
                Preview.Error = null;
                Preview.Status = answer.Notes is { Count: > 0 } notes
                    ? XamlWords.LiveNoted(notes.Select(n => XamlPreview.Where(Words.Verbatim(n.Message), sent ?? Preview.Document.Document.Text.Snapshot, n.Line, null)).Aggregate(Clauses.Then))
                    : XamlWords.Live;
                break;
            case PreviewKinds.Error:
                Preview.Error = XamlPreview.Where(Words.Verbatim(answer.Message ?? string.Empty), sent ?? Preview.Document.Document.Text.Snapshot, answer.Line, answer.Column);
                Preview.Status = XamlWords.NotLoaded;
                break;
            default:
                Preview.Frame = null;
                Preview.Elements = [];
                Preview.Error = null;
                Preview.Status = answer.Message is { } said ? Words.Verbatim(said) : XamlWords.NothingToDraw;
                break;
        }
        if (answer.Sequence >= sequence)
        {
            Preview.Let();
        }
        Preview.Tell();
    }

    private void Ended(Process ended)
    {
        if (!disposed && ended == process)
        {
            Log.Ended(this, ended.ExitCode);
        }
    }

    /// <summary>A build's folder copied, its subfolders too (satellite assemblies, runtimes/), for the previewer to load from.</summary>
    private static void Copy(string from, string to)
    {
        SweepCopies();
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    /// <summary>Copies left by an IDE that is no longer running (one that crashed, or could not delete them as it ended).</summary>
    private static void SweepCopies()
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
        outgoing.Writer.TryComplete();
        Process? running = process;
        process = null;
        if (running is not null)
        {
            ChildProcesses.Kill(running);
        }
        Forget(Shadow, running);
    }

    /// <summary>A request as the UI thread made it, for the writer to finish: App.xaml's path, and its text when it is open.</summary>
    private sealed record Sent(string? Application, string? ApplicationText, Func<(string Path, string Xaml)?, string> Line);
}
