using System.Diagnostics;
using System.Text.Json;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Languages.CSharp;
using Passenger.Text;
using Passenger.WpfPreview;
using Passenger.Xaml;
using Passenger.Xaml.Projects;

namespace Passenger.App.Xaml;

/// <summary>A WPF file's design view, drawn by Passenger's own previewer (src/Passenger.WpfPreview, under
/// <c>wpfpreview/</c> on Windows) run by the machine's dotnet on the project's runtime configuration (the previewer's
/// own, rolling forward, for a class library or a project before .NET 8) and dependencies, from a copy of its last build
/// (<see cref="ChildPreviewHost"/>), or of a build for .NET Framework by the previewer made for it (<see cref="NetFrameworkPreviewer"/>). Each request carries the pack URIs the file and App.xaml have in the project's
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
        if (await BackgroundWork.Run(() => XamlPreview.Output(inputs, configured: false)) is not { } built)
        {
            preview.SayUnbuilt(inputs);
            return null;
        }
        bool netFramework = (inputs.PreviewFramework ?? inputs.TargetFramework) is { } previewed && FrameworkNames.IsNetFramework(previewed);
        if (await ShadowedAsync(preview, built, netFramework ? NetFrameworkPreviewer.Carried : Previewer, "WPF", "wpfpreview") is not { } copied)
        {
            return null;
        }
        WpfPreviewHost started = new(preview, builder, copied.Build, Path.Combine(copied.Shadow, Path.GetFileName(built)), copied.Shadow);
        try
        {
            if (await started.RunAsync(inputs, netFramework) is { } refused)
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

    /// <summary>The previewer started on the copy (<see cref="ChildPreviewHost.CommandAsync"/>), a class library's packages
    /// probed for where restore put them, which its dependencies name as a cache does; null once started, else why not.</summary>
    private async Task<Words?> RunAsync(ProjectInputs inputs, bool netFramework)
    {
        (ProcessStartInfo? start, Words? refused) = netFramework ? (await BackgroundWork.Run(() => NetFrameworkPreviewer.Command(Assembly)), null)
            : await CommandAsync(Previewer, Assembly, PackageCaches(inputs));
        if (start is null)
        {
            return refused;
        }
        start.Environment[RuntimeVariables.XamlDiagnosticsSourceInfo] = "1";
        await StartAsync(start, XamlWords.StartingPreviewerOn(Words.Verbatim(Path.GetFileName(Assembly))));
        return null;
    }

    protected override Func<(string Path, string Xaml)?, string> Request(int sequence, TextSnapshot text)
    {
        string path = Preview.Document.Document.Path;
        double scale = Preview.Scaling;
        (bool? dark, bool systemDark) = (Preview.Dark, Preview.SystemDark);
        XamlProject project = Builder.Current;
        PreviewPlace? asked = Asked;
        XamlFileSummary? page = project.Files.GetValueOrDefault(path);
        Dictionary<string, TextSnapshot> open = Preview.Document.Service.OpenTexts();
        (IReadOnlyList<PreviewChoice> choices, PreviewPoint? pressed) = Preview.AskedParts(text);
        return application => JsonSerializer.Serialize(new WpfPreviewRequest
        {
            Sequence = sequence,
            Path = path,
            Xaml = text.ToString(),
            BaseUri = BaseUri(project, path),
            Application = application is { } app ? new PreviewSource(app.Path, app.Xaml, BaseUri(project, app.Path)) : null,
            Scale = scale,
            Dark = dark,
            SystemDark = systemDark,
            Asked = asked,
            Choices = choices.Count > 0 ? choices : null,
            Pressed = pressed,
            Looks = Preview.Looks,
            Language = Preview.Language,
            ApplicationTheme = Theme(project.Application, ofApplication: true),
            PageTheme = Theme(page, ofApplication: false),
        }, PeerJson.Options);

        CodeTheme? Theme(XamlFileSummary? of, bool ofApplication) => of?.Class is { } name
            && ThemesSet.In(project.Types.PlacesOf(name).Select(p => p.Path).Append(of.Path + ".cs").Distinct(PathNames.Comparer).Select(file => TextOf(open, file)).OfType<string>(),
                name[(name.LastIndexOf('.') + 1)..], ofApplication) is { } set ? new CodeTheme(set.Mode, set.AfterXaml) : null;
    }

    /// <summary>WPF's themes are an app's own to ask for: offered once the previewer said of a frame whether this one's can be
    /// chosen.</summary>
    public override bool TakesThemes => Theme is not null;

    public override Words? WhyOneTheme => Theme switch
    {
        PreviewThemes.Unasked => XamlWords.ThemeUnasked,
        PreviewThemes.Missing => XamlWords.ThemeMissing,
        PreviewThemes.Page => XamlWords.ThemeOfPage,
        _ => null,
    };

    /// <summary>A file's pack URI in the project's assembly, which relative URIs in it resolve against as in the build: a WPF
    /// project's files all have one.</summary>
    private static string BaseUri(XamlProject project, string path) => project.UriOf(path)!;
}
