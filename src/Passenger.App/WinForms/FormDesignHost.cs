using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Passenger.App.Run;
using Passenger.App.Xaml;
using Passenger.Core;

namespace Passenger.App.WinForms;

/// <summary>Windows Forms' designer in a process of its own: on Windows, Windows Forms' own (src/Passenger.WinFormsDesigner,
/// under <c>winformsdesigner/</c>), started as WPF's previewer is (<see cref="ChildPreviewHost.CommandAsync"/>) on a copy of
/// the project's last build (the state's <c>previews/</c>, so a build never meets its assemblies locked), or on its own
/// configuration where the project has no build to draw from; elsewhere, its stand-ins (src/Passenger.FormStandIns, under
/// <c>formstandins/</c>), a helper on Passenger's runtime that runs none of the project's code. Either is spoken to as a
/// previewer is (<see cref="PreviewerProcess{TReply}"/>): each request a JSON line, the newest waiting while one is drawn;
/// each answer one, told on the window's thread.</summary>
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

    /// <summary>Where the app carries the designer: Windows Forms' own on Windows, its stand-ins elsewhere.</summary>
    public static string Program => StandsIn ? StandIns : Path.Combine(AppContext.BaseDirectory, "winformsdesigner", "Passenger.WinFormsDesigner.dll");

    /// <summary>Where the app carries the stand-ins.</summary>
    public static string StandIns => Path.Combine(AppContext.BaseDirectory, "formstandins", "Passenger.FormStandIns.dll");

    /// <summary>Whether the designer here draws stand-ins of Windows Forms' controls, close to Windows' look but not exact: on
    /// every system but Windows.</summary>
    public static bool StandsIn => !OperatingSystem.IsWindows();

    /// <summary>The build it draws from, as the build left it; null where it draws without the project's build.</summary>
    public PreviewedBuild? Build { get; private set; }

    /// <summary>The designer of <paramref name="form"/> (its file's name, as the log names it) started on a copy of the
    /// project's build at <paramref name="built"/> (null for none), the stand-ins drawing the Windows Forms of the .NET
    /// major version <paramref name="major"/> (null: the newest), answering through <paramref name="answered"/> and saying
    /// how it ended through <paramref name="ended"/>; null, having said why through <paramref name="say"/>, where it could
    /// not start.</summary>
    public static async Task<FormDesignHost?> StartAsync(string form, string? built, int? major, Action<Words> say, Action<FormDesignReply> answered, Action<Words> ended)
    {
        if (!File.Exists(Program))
        {
            say(FormWords.DesignerMissing(Words.Verbatim(Path.GetFileName(Path.GetDirectoryName(Program)) + "/")));
            return null;
        }
        FormDesignHost host = new(form, answered, ended);
        try
        {
            if (await host.RunAsync(built, major, say) is { } refused)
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
    private async Task<Words?> RunAsync(string? built, int? major, Action<Words> say)
    {
        if (StandsIn)
        {
            IEnumerable<string> arguments = major is int windowsForms ? ["--windows-forms", windowsForms.ToString(CultureInfo.InvariantCulture)] : [];
            peer = await PreviewerProcess<FormDesignReply>.StartAsync(ChildProcesses.HelperCommand(StandIns, arguments), FormDesignWire.Reply, log, Read, Exited);
            say(FormWords.Starting);
            return null;
        }
        string? assembly = null;
        if (built is not null && await ChildPreviewHost.CopyAsync(say, built) is { } copied)
        {
            Build = copied.Build;
            shadow = copied.Shadow;
            assembly = Path.Combine(copied.Shadow, Path.GetFileName(built));
        }
        (ProcessStartInfo? start, Words? refused) = await ChildPreviewHost.CommandAsync(Program, assembly, []);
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
