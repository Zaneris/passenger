using System.Collections.Concurrent;
using Passenger.App.CSharp;
using Passenger.App.Web;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.Aspire;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App.Aspire;

/// <summary>Each open AppHost of another language than C# (<see cref="AspireAppHosts.RunsThroughCli"/>) read as Passenger reads
/// one (<see cref="AppHostScripts"/>), by the SDK the aspire CLI generated beside it, as it opens, once its typing pauses and as
/// the folder's AppHosts change: a name given where a resource's is taken that no resource has, one added twice and one
/// Aspire's rule refuses, and a parameter with no value of its own that the AppHost's Aspire secrets give none
/// (<see cref="AspireParameters.ScriptHasValue"/>), each a warning beside its language server's marks
/// (<see cref="WebDocument.ShowBeside"/>). Every
/// TypeScript, Python and Go file is followed, as the folder's AppHosts may be known only after it opened, and only an
/// AppHost's is read. What it read of each stays for the code help (<see cref="ReadAsync"/>), and each read is told
/// (<see cref="Read"/>), as what the AppHost gives its services may have changed. A UI-thread object.</summary>
internal sealed class AppHostChecks(Func<string, bool> isAppHost, Func<OpenDocument, WebDocument?> webOf, Func<Editors.OpenTexts> texts)
    : OpenFileChecks<AppHostChecks.Kept>(Settle)
{
    /// <summary>An open AppHost was read again as its text stood, by its path.</summary>
    public event Action<string>? Read;

    /// <summary>Who checks an AppHost, as an agent is told while a check is under way.</summary>
    public const string Checker = "Passenger's reading of the AppHost";

    /// <summary>How long typing pauses before the AppHost is read again.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(250);

    /// <summary>Each generated SDK as last read, by its path, with the stamp it was read at: read again only once it changed.
    /// Shared by every window, so touched only off the window's thread.</summary>
    private static readonly ConcurrentDictionary<string, (FileStamp Stamp, AppHostSdk Sdk)> Sdks = new(PathNames.Comparer);

    /// <summary>What it last read of an open file.</summary>
    internal sealed class Kept
    {
        public AppHostRead? Last { get; set; }

        /// <summary>The parameters its last check found with no value, at the text's version it read.</summary>
        public (int Version, IReadOnlyList<AppHostParameter> Parameters) Unset { get; set; } = (-1, []);

        /// <summary>The file's path as its last check read it.</summary>
        public string? Path { get; set; }
    }

    /// <summary>The parameters an open AppHost's last check found with no value, where its text is unchanged since; none otherwise.</summary>
    public IReadOnlyList<AppHostParameter> Unset(OpenDocument document) =>
        KeptOf(document)?.Unset is ({ } version, { } unset) && version == document.Text.Version ? unset : [];

    /// <summary>For a test: the hold the next check begun takes (<see cref="HoldNextCheck"/>).</summary>
    private CheckHold? holding;

    /// <summary>For a test: the next check begun holds once it has read the AppHost's Aspire secrets, until let go.</summary>
    internal CheckHold HoldNextCheck() => holding = new CheckHold();

    /// <summary>The AppHost's parameters checked again, its Aspire secrets maybe written since.</summary>
    public void SecretsChanged(string appHost) => Changed(kept => kept.Path is { } path && PathNames.Same(path, appHost));

    /// <summary>Whether a file is an AppHost of another language whose code help Passenger gives.</summary>
    public bool IsAppHost(string path) => AppHostScripts.LanguageOf(path) is not null && isAppHost(path);

    protected override (string Checker, Kept Kept)? Follow(OpenDocument document) =>
        AppHostScripts.LanguageOf(document.Path) is not null ? (Checker, new Kept()) : null;

    protected override async Task CheckAsync(OpenDocument document, Kept kept)
    {
        Reading reading = Begin(document);
        CheckHold? held = holding;
        holding = null;
        AppHostRead? read = IsAppHost(document.Path) ? await ReadAsync(document, again: true) : null;
        if (!Stands(document, reading))
        {
            return;
        }
        IReadOnlyList<AppHostParameter> unset = [];
        kept.Path = document.Path;
        if (read is not null)
        {
            Read?.Invoke(document.Path);
            if (read.Code.Parameters.Count > 0)
            {
                Func<string, string?> text = texts().Text;
                string path = document.Path;
                unset = await BackgroundWork.Run(() => (IReadOnlyList<AppHostParameter>)[.. read.Code.Parameters.Where(p => !AspireParameters.ScriptHasValue(path, p.Name, text))]);
                if (held is not null)
                {
                    await held.HoldAsync();
                }
                if (!Stands(document, reading))
                {
                    return;
                }
            }
        }
        kept.Unset = (reading.Version, unset);
        Marker[] marks = read is null ? [] : [.. AppHostScripts.Findings(read.Code).Select(Mark), .. unset.Select(Unvalued)];
        if (webOf(document) is { } web)
        {
            web.ShowBeside(marks);
        }
        else if (marks.Length > 0 || read is not null && document.Markers.Count > 0)
        {
            document.Markers = marks;
        }
    }

    /// <summary>A parameter's warning that it has no value, which it asks for as the AppHost runs.</summary>
    private static Marker Unvalued(AppHostParameter parameter)
    {
        Words said = AssistWords.ParameterUnsetAspire(Words.Verbatim(parameter.Name));
        return new Marker(parameter.At, MarkerKind.Warning, said.English) { Worded = said };
    }

    /// <summary>A finding's warning, in the words of its problem where it has one.</summary>
    private static Marker Mark(AppHostFinding found)
    {
        Words said = found.Problem is { } problem ? problem.Said
            : found.Near is [{ } near, ..] ? AssistWords.AppHostNamesNoResourceNear(Words.Verbatim(found.Name), Words.Verbatim(near))
            : AssistWords.AppHostNamesNoResource(Words.Verbatim(found.Name));
        return new Marker(found.At, MarkerKind.Warning, said.English) { Worded = said };
    }

    /// <summary>The AppHost an open file is read as its text stands, by its SDK as it stands on disk: what the last check read
    /// where the text is unchanged since (unless read <paramref name="again"/>, the SDK maybe made since), else read now off
    /// the window's thread.</summary>
    public async Task<AppHostRead?> ReadAsync(OpenDocument document, bool again = false)
    {
        UiThread.Check();
        if (AppHostScripts.LanguageOf(document.Path) is not { } language || !isAppHost(document.Path))
        {
            return null;
        }
        Kept? kept = KeptOf(document);
        int version = document.Text.Version;
        if (!again && kept?.Last is { } last && last.Version == version)
        {
            return last;
        }
        string text = document.Text.Snapshot.ToString();
        string path = document.Path;
        AppHostRead read = await BackgroundWork.Run(() =>
        {
            AppHostSdk? sdk = SdkOf(path, language);
            return new AppHostRead(version, language, sdk, AppHostScripts.Read(language, text, sdk ?? AppHostSdk.None), text);
        });
        if (kept is not null && document.Text.Version == version)
        {
            kept.Last = read;
        }
        return read;
    }

    /// <summary>What the last read of an open file read, where its text is unchanged since; null otherwise.</summary>
    public AppHostRead? Last(OpenDocument document) => KeptOf(document)?.Last is { } last && last.Version == document.Text.Version ? last : null;

    /// <summary>The .NET projects an AppHost of another language adds by a path written plainly, as its file on disk reads by
    /// its SDK, each by its full path; none where it or its SDK cannot be read. Reads the disk.</summary>
    internal static IReadOnlyList<string> ProjectsOf(string appHost)
    {
        if (AppHostScripts.LanguageOf(appHost) is not { } language || SdkOf(appHost, language) is not { } sdk)
        {
            return [];
        }
        string text;
        try
        {
            text = File.ReadAllText(appHost);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return [];
        }
        string folder = Path.GetDirectoryName(appHost)!;
        return [.. AppHostScripts.Read(language, text, sdk).Resources.Select(r => r.Project is { } path ? AspireServices.ProjectOf(path, folder) : null)
            .OfType<string>().Select(PathNames.Canonical).Distinct(PathNames.Comparer)];
    }

    /// <summary>The graph an AppHost of another language gives its services (<see cref="AspireGivenGraph"/>), read from
    /// <paramref name="text"/> by its SDK: each resource with its project, whether it gives a connection string or is a .NET
    /// project found by service discovery, the references and the resources environed; null where it is not read whole
    /// (<see cref="AppHostCode.Graphed"/>), unless <paramref name="whole"/> is false (a rename's), or with no SDK yet. Reads
    /// the SDK from the disk.</summary>
    internal static AspireGivenGraph? GraphOf(string appHost, string text, bool whole = true)
    {
        if (AppHostScripts.LanguageOf(appHost) is not { } language || SdkOf(appHost, language) is not { } sdk
            || AppHostScripts.Read(language, text, sdk) is not { } code || whole && !code.Graphed)
        {
            return null;
        }
        string folder = Path.GetDirectoryName(appHost)!;
        return new AspireGivenGraph(appHost, [.. code.Resources.Select(r => new AspireGivenResource(r.Name,
                r.Project is { } path && AspireServices.ProjectOf(path, folder) is { } project ? PathNames.Canonical(project) : null,
                sdk.Connecting.Contains(r.Call), sdk.Projects.ContainsKey(r.Call), r.Variable is not null))],
            [.. code.References.Select(r => new AspireGivenEdge(r.Service, r.Target))], [.. code.Environed]);
    }

    /// <summary>The SDK generated beside an AppHost, read again only where its file changed; null where none is generated yet.</summary>
    internal static AppHostSdk? SdkOf(string appHost, AppHostLanguage language)
    {
        if (AppHostScripts.SdkOf(appHost) is not { } path || FileStamp.Of(path) is not { } stamp)
        {
            return null;
        }
        if (Sdks.TryGetValue(path, out (FileStamp Stamp, AppHostSdk Sdk) known) && known.Stamp == stamp)
        {
            return known.Sdk;
        }
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        AppHostSdk sdk = AppHostScripts.Sdk(language, text);
        Sdks[path] = (stamp, sdk);
        return sdk;
    }
}

/// <summary>An AppHost of another language read as its text stood at <paramref name="Version"/>: its language, the SDK it was
/// read by (null where none is generated yet), what it says, and the text read.</summary>
internal sealed record AppHostRead(int Version, AppHostLanguage Language, AppHostSdk? Sdk, AppHostCode Code, string Text);
