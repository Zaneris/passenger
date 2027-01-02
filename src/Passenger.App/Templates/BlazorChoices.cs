using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Templates;

/// <summary>What Blazor's choices come to, which their names leave to be found out: a Blazor Web App's render mode and where
/// it is set, with the second project two of the modes bring, and a new component's; and which modes a project allows.</summary>
internal static partial class BlazorChoices
{
    /// <summary>A new component's options, those of <see cref="OwnTemplates.RazorComponent"/>.</summary>
    public const string Route = "route";
    public const string Mode = "rendermode";
    public const string CodeBehind = "code-behind";
    public const string Styles = "styles";
    public const string Script = "script";

    /// <summary>A component given no mode of its own.</summary>
    public const string Inherited = "None";

    private const string AppMode = "InteractivityPlatform";
    private const string Location = "InteractivityLocation";
    private const string OnServer = "InteractiveServer";
    private const string InBrowser = "InteractiveWebAssembly";
    private const string Either = "InteractiveAuto";

    /// <summary>What a choice comes to in a project of a name; null for any but Blazor's.</summary>
    public static Words? Of(TemplateOption option, string value, string project) => (option.Name, value) switch
    {
        (AppMode, "None") => TemplateWords.RenderModeNone,
        (AppMode, "Server") or (Mode, OnServer) => TemplateWords.RenderModeServer,
        (AppMode, "WebAssembly") => TemplateWords.RenderModeWebAssembly(Client(project)),
        (AppMode, "Auto") => TemplateWords.RenderModeAuto(Client(project)),
        (Location, "InteractivePerPage") => TemplateWords.InteractivityPerPage(Words.Code("@rendermode")),
        (Location, "InteractiveGlobal") => TemplateWords.InteractivityGlobal,
        (Mode, Inherited) => TemplateWords.ComponentModeNone,
        (Mode, InBrowser) => TemplateWords.ComponentModeBrowser,
        (Mode, Either) => TemplateWords.ComponentModeAuto,
        _ => null,
    };

    private static string Client(string project) => $"{project}.Client";

    /// <summary>The render modes a new component of a project may give itself: the server's where its program registers them, the
    /// browser's in a client, and both where the server that sends it registers its own too. None where the app sets one for
    /// every page, which a component's own would break, or where that can't be read.</summary>
    public static IReadOnlyList<string> ModesOf(ProjectModel project, IReadOnlyList<ProjectModel> projects, Func<string, string?> read)
    {
        IReadOnlyList<ProjectModel> servers = project.IsBrowserClient
            ? [.. projects.Where(p => p.IsRunnable && p.InBrowser(projects).Any(b => PathNames.Same(b.Path, project.Path)))] : project.IsWeb ? [project] : [];
        if (servers.Count == 0 || servers.Any(s => Everywhere(s, read)))
        {
            return [];
        }
        bool server = servers.All(s => read(Path.Combine(Path.GetDirectoryName(s.Path)!, "Program.cs"))?.Contains("AddInteractiveServerComponents", StringComparison.Ordinal) == true);
        return project.IsBrowserClient ? server ? [InBrowser, Either] : [InBrowser] : server ? [OnServer] : [];
    }

    private static bool Everywhere(ProjectModel server, Func<string, string?> read)
    {
        string folder = Path.GetDirectoryName(server.Path)!;
        return new[] { Path.Combine(folder, "Components", "App.razor"), Path.Combine(folder, "App.razor") }.Any(f => read(f) is { } app && RoutesMode().IsMatch(app));
    }

    [GeneratedRegex(@"<Routes\b[^>]*@rendermode", RegexOptions.CultureInvariant)]
    private static partial Regex RoutesMode();
}
