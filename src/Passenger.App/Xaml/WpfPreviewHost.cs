using System.Diagnostics;
using System.Text.Json;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Text;
using Passenger.WpfPreview;
using Passenger.Xaml;
using Passenger.Xaml.Projects;

namespace Passenger.App.Xaml;

/// <summary>A WPF file's design view, drawn by Passenger's own previewer (src/Passenger.WpfPreview, under
/// <c>wpfpreview/</c> on Windows) run by the machine's dotnet on the project's runtime configuration (the previewer's
/// own, rolling forward, for a class library or a project before .NET 8) and dependencies, from a copy of its last build
/// (<see cref="ChildPreviewHost"/>). Each request carries the pack URIs the file and App.xaml have in the project's
/// assembly. A UI-thread object.</summary>
internal sealed class WpfPreviewHost : ChildPreviewHost
{
    private WpfPreviewHost(XamlPreview preview, XamlProjectBuilder builder, PreviewedBuild build, string assembly, string shadow)
        : base(preview, builder, build, assembly, shadow, "WPF")
    {
    }

    /// <summary>Where the app carries the previewer.</summary>
    public static string Previewer => Path.Combine(AppContext.BaseDirectory, "wpfpreview", "Passenger.WpfPreview.dll");

    /// <summary>Starts the previewer on a copy of the project's last build; null, having said why, when there is none to
    /// start.</summary>
    public static async Task<WpfPreviewHost?> StartAsync(XamlPreview preview, XamlProjectBuilder builder)
    {
        ProjectInputs inputs = builder.Current.Inputs;
        if (XamlPreview.Output(inputs, configured: false) is not { } built)
        {
            preview.SayUnbuilt(inputs);
            return null;
        }
        if (await ShadowedAsync(preview, built, Previewer, "WPF", "wpfpreview") is not { } copied)
        {
            return null;
        }
        WpfPreviewHost started = new(preview, builder, copied.Build, Path.Combine(copied.Shadow, Path.GetFileName(built)), copied.Shadow);
        try
        {
            if (await started.RunAsync(inputs) is { } refused)
            {
                started.Dispose();
                preview.Say(XamlWords.CouldNotStart(refused));
                return null;
            }
            return started;
        }
        catch (Exception error) when (ChildFailures.Of(error))
        {
            started.Dispose();
            preview.Say(XamlWords.CouldNotStart(RefusedException.Of(error)));
            return null;
        }
    }

    /// <summary>The previewer started on the copy with the project's runtime configuration and dependencies, for a build for
    /// 32-bit x86, whose assembly no 64-bit process loads, on the runtime a self-contained one carries or else the x86 .NET
    /// (<see cref="ChildPreviewHost.X86Async"/>); null once started, else why not.</summary>
    private async Task<Words?> RunAsync(ProjectInputs inputs)
    {
        string name = Path.GetFileNameWithoutExtension(Assembly);
        string configuration = Path.Combine(Shadow, name + ".runtimeconfig.json");
        // A class library has no runtime configuration, and a build for one older than .NET 8 runs no previewer built for 8.
        string assembly = Assembly;
        string? runs = await BackgroundWork.Run(() => RuntimeConfig.Read(assembly)?.TargetFramework);
        bool own = FrameworkNames.Major(runs) is not >= 8;
        if (own)
        {
            configuration = Path.ChangeExtension(Previewer, ".runtimeconfig.json");
        }
        (X86Start? x86, Words? refused) = await X86Async(assembly, own ? Previewer : assembly, Previewer);
        if (refused is not null)
        {
            return refused;
        }
        List<string> arguments = ["exec", "--runtimeconfig", configuration];
        string dependencies = Path.Combine(Shadow, name + ".deps.json");
        if (File.Exists(dependencies))
        {
            arguments.AddRange(["--depsfile", dependencies]);
        }
        // A class library's build leaves its packages where restore put them, which its dependencies name as a cache does.
        foreach (string cache in PackageCaches(inputs))
        {
            arguments.AddRange(["--additionalprobingpath", cache]);
        }
        string[] previewer = ["--assembly", Assembly];
        // The previewer, built for any processor, runs as the x86 dotnet or the build's own apphost runs it.
        ProcessStartInfo start = x86 switch
        {
            { Carried: { } carried } => ChildProcesses.Command(carried, previewer, Shadow),
            { Root: { } root } => ChildProcesses.DotnetCommand(Path.Combine(root, Dotnet.HostName), [.. arguments, Previewer, .. previewer], Shadow),
            _ => ChildProcesses.DotnetCommand([.. arguments, Previewer, .. previewer], Shadow),
        };
        start.Environment[RuntimeVariables.XamlDiagnosticsSourceInfo] = "1";
        if (own)
        {
            // Its own configuration rolls forward to the newest runtime, which a project on a preview of .NET needs.
            start.Environment[RuntimeVariables.RollForwardToPrerelease] = "1";
        }
        await StartAsync(start, XamlWords.StartingPreviewerOn(Words.Verbatim(Path.GetFileName(Assembly))));
        return null;
    }

    protected override Func<(string Path, string Xaml)?, string> Request(int sequence, TextSnapshot text)
    {
        string path = Preview.Document.Document.Path;
        double scale = Preview.Scaling;
        XamlProject project = Builder.Current;
        return application => JsonSerializer.Serialize(new WpfPreviewRequest
        {
            Sequence = sequence,
            Path = path,
            Xaml = text.ToString(),
            BaseUri = BaseUri(project, path),
            Application = application is { } app ? new PreviewSource(app.Path, app.Xaml, BaseUri(project, app.Path)) : null,
            Scale = scale,
        }, PeerJson.Options);
    }

    /// <summary>A file's pack URI in the project's assembly, which relative URIs in it resolve against as in the build: a WPF
    /// project's files all have one.</summary>
    private static string BaseUri(XamlProject project, string path) => project.UriOf(path)!;
}
