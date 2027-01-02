using System.Diagnostics;
using System.Text.Json;
using Passenger.App.Packages;
using Passenger.App.Run;
using Passenger.App.Xaml;
using Passenger.Core;

namespace Passenger.App.WinForms;

/// <summary>Windows Forms' own designer in a process of its own (src/Passenger.WinFormsDesigner, under
/// <c>winformsdesigner/</c>), on a copy of the project's last build (the state's <c>previews/</c>, so a build never meets its
/// assemblies locked), or with none where the project has no build to draw from: on Windows started as WPF's previewer is
/// (<see cref="ChildPreviewHost.CommandAsync"/>), elsewhere through the forms host beside the app, on the Windows Forms it
/// carries (<see cref="ChildProcesses.FormsCommand"/>). It is spoken to as a previewer is
/// (<see cref="PreviewerProcess{TReply}"/>): each request a JSON line, the newest waiting while one is drawn; each answer one,
/// told on the window's thread.</summary>
internal sealed class FormDesignHost : IDisposable
{
    private readonly PreviewerLog log;
    private readonly Action<FormDesignReply> answered;
    private readonly Action<Words> ended;
    private PreviewerProcess<FormDesignReply>? peer;
    private string? shadow;
    private bool disposed;

    private FormDesignHost(string form, Action<FormDesignReply> answered, Action<Words> ended)
    {
        log = new PreviewerLog($"Windows Forms designer of {form}");
        this.answered = answered;
        this.ended = ended;
    }

    /// <summary>Where the app carries the designer.</summary>
    public static string Program => Path.Combine(AppContext.BaseDirectory, "winformsdesigner", "Passenger.WinFormsDesigner.dll");

    /// <summary>The build it draws from, as the build left it; null where it draws without the project's build.</summary>
    public PreviewedBuild? Build { get; private set; }

    /// <summary>The designer of <paramref name="form"/> (its file's name, as the log names it) started on a copy of the
    /// project's build at <paramref name="built"/> (null for none), offering what the Windows Forms the project is compiled
    /// against has, its reference assembly at <paramref name="forms"/> (null for one not known), with the licences in <paramref name="licences"/>, answering through <paramref name="answered"/> and saying
    /// how it ended through <paramref name="ended"/>; null, having said why through <paramref name="say"/>, where it could
    /// not start.</summary>
    public static async Task<FormDesignHost?> StartAsync(string form, string? built, string? forms, IReadOnlyList<string> licences, Action<Words> say, Action<FormDesignReply> answered, Action<Words> ended)
    {
        if (!File.Exists(Program))
        {
            say(FormWords.DesignerMissing(Words.Verbatim(Path.GetFileName(Path.GetDirectoryName(Program)) + "/")));
            return null;
        }
        FormDesignHost host = new(form, answered, ended);
        try
        {
            if (await host.RunAsync(built, forms, licences, say) is { } refused)
            {
                host.Dispose();
                say(FormWords.CouldNotStart(refused));
                return null;
            }
            return host;
        }
        catch (Exception error) when (ChildFailures.Of(error))
        {
            host.Dispose();
            say(FormWords.CouldNotStart(RefusedException.Of(error)));
            return null;
        }
    }

    /// <summary>The designer started on a copy of the build, else on its own configuration; null once started, else why not.</summary>
    private async Task<Words?> RunAsync(string? built, string? forms, IReadOnlyList<string> licences, Action<Words> say)
    {
        string? assembly = null;
        if (built is not null && await ChildPreviewHost.CopyAsync(say, built) is { } copied)
        {
            Build = copied.Build;
            shadow = copied.Shadow;
            assembly = Path.Combine(copied.Shadow, Path.GetFileName(built));
            await BackgroundWork.Run(() => LicenceFiles.Bring(licences, copied.Shadow));
            if (OperatingSystem.IsWindows())
            {
                await BackgroundWork.Run(() => X86Programs.TakePreferenceOff(copied.Shadow));
            }
        }
        string[] compiled = forms is null ? [] : ["--forms", forms];
        (ProcessStartInfo? start, Words? refused) = OperatingSystem.IsWindows() ? await ChildPreviewHost.CommandAsync(Program, assembly, PackageFolders.All, compiled)
            : (ChildProcesses.FormsCommand(Program, [.. assembly is null ? [] : new[] { "--assembly", assembly }, .. PackageFolders.All.SelectMany(f => new[] { "--packages", f }), .. compiled], shadow), null);
        if (start is null)
        {
            return refused;
        }
        peer = await PreviewerProcess<FormDesignReply>.StartAsync(start, FormDesignWire.Reply, log, Read, Exited);
        say(assembly is null ? FormWords.StartingWithoutBuild : FormWords.StartingOn(Words.Verbatim(Path.GetFileName(assembly))));
        return null;
    }

    /// <summary>A request sent, the newest the designer reads replacing any it has yet to draw.</summary>
    public void Send(FormDesignRequest request)
    {
        if (!disposed && peer is not null)
        {
            string line = JsonSerializer.Serialize(request, PeerJson.Options);
            peer.Send(() => Task.FromResult(line));
        }
    }

    private void Read(FormDesignReply answer) => UiThread.Post(() =>
    {
        if (!disposed)
        {
            answered(answer);
        }
    });

    private void Exited(int exitCode)
    {
        if (!disposed)
        {
            PreviewerEnd end = log.Ended(exitCode);
            ended(FormWords.DesignerEnded(end.Exit, end.Last));
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        peer?.End();
        if (shadow is not null)
        {
            ChildPreviewHost.Forget(shadow, peer?.Process);
        }
        else
        {
            peer?.Process.Dispose();
        }
    }
}
