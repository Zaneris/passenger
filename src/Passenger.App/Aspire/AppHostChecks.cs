using System.Collections.Concurrent;
using Passenger.App.CSharp;
using Passenger.App.Web;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.Aspire;
using Passenger.Text;

namespace Passenger.App.Aspire;

/// <summary>Each open AppHost of another language than C# (<see cref="AspireAppHosts.RunsThroughCli"/>) read as Passenger reads
/// one (<see cref="AppHostScripts"/>), by the SDK the aspire CLI generated beside it, as it opens, once its typing pauses and as
/// the folder's AppHosts change: a name given where a resource's is taken that no resource has, one added twice and one
/// Aspire's rule refuses, each a warning beside its language server's marks (<see cref="WebDocument.ShowBeside"/>). Every
/// TypeScript, Python and Go file is followed, as the folder's AppHosts may be known only after it opened, and only an
/// AppHost's is read. What it read of each stays for the code help (<see cref="ReadAsync"/>). A UI-thread object.</summary>
internal sealed class AppHostChecks(Func<string, bool> isAppHost, Func<OpenDocument, WebDocument?> webOf) : OpenFileChecks<AppHostChecks.Kept>(Settle)
{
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
    }

    /// <summary>Whether a file is an AppHost of another language whose code help Passenger gives.</summary>
    public bool IsAppHost(string path) => AppHostScripts.LanguageOf(path) is not null && isAppHost(path);

    protected override (string Checker, Kept Kept)? Follow(OpenDocument document) =>
        AppHostScripts.LanguageOf(document.Path) is not null ? (Checker, new Kept()) : null;

    protected override async Task CheckAsync(OpenDocument document, Kept kept)
    {
        int version = document.Text.Version;
        AppHostRead? read = IsAppHost(document.Path) ? await ReadAsync(document, again: true) : null;
        if (!Stands(document, version))
        {
            return;
        }
        Marker[] marks = read is null ? [] : [.. AppHostScripts.Findings(read.Code).Select(Mark)];
        if (webOf(document) is { } web)
        {
            web.ShowBeside(marks);
        }
        else if (marks.Length > 0 || read is not null && document.Markers.Count > 0)
        {
            document.Markers = marks;
        }
    }

    /// <summary>A finding's warning, in the words of Aspire's rule where it refuses the name.</summary>
    private static Marker Mark(AppHostFinding found)
    {
        Words said = found.Refused is { } refused ? refused.Said
            : found.Twice ? Roslyn.Extension.Wordings.ResourceNamedAlready(found.Name).Said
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

    /// <summary>The SDK generated beside an AppHost, read again only where its file changed; null where none is generated yet.</summary>
    private static AppHostSdk? SdkOf(string appHost, AppHostLanguage language)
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
