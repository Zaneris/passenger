using System.Text.Json;
using Passenger.Core;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.Lsp;

/// <summary>Where a server with Passenger's project loader (Passenger.Roslyn.Extension's ProjectLoader) gets its projects:
/// the client's design-time builds of them, in place of the builds the server would run itself. Asked on any
/// thread.</summary>
public interface IProjectFeed
{
    /// <summary>The projects to load: those to load first (the file shown's, and those it references), then the rest, each
    /// with its design-time builds when the client has them standing now, else to be asked for; null when the client can
    /// build none (its project host would not start), and the server builds its projects itself.</summary>
    Task<FedProjects?> ProjectsAsync(CancellationToken cancel);

    /// <summary>One project's design-time builds, which the server asks for as it loads it or finds it changed.</summary>
    Task<FedProject> InfoAsync(string path, CancellationToken cancel);

    /// <summary>The global properties the server's own restores are given from its next load on, those of the build
    /// configuration the builds are made under; null leaves them as they were. Read on any thread.</summary>
    IReadOnlyDictionary<string, string>? Restored => null;

    /// <summary>The server's turn at restoring, once no build or package change of the client's restores: disposed as its
    /// restore has ended, or the server has. Null where the client restores nothing meanwhile. Asked on any thread.</summary>
    Task<IDisposable?> RestoresAsync(CancellationToken cancel) => Task.FromResult<IDisposable?>(null);

    /// <summary>What the server restores the projects <paramref name="due"/> by, asked before each restore of its own, on any thread: by the
    /// solution and each project alone, unless the client knows better.</summary>
    Task<RestoreTurn> RestoredByAsync(IReadOnlyList<string> due) => Task.FromResult(new RestoreTurn(null, [], null));

    /// <summary>Whether a file is compiled with code that isn't known here (a part of a web site that ASP.NET writes some of), so that a name not
    /// found in it is no mistake to be told of. Asked on any thread.</summary>
    bool IsUnread(string path) => false;

    /// <summary>The places of an answer as a person is shown them: one in code the client wrote for a project (a page's controls' fields) where
    /// what it is made of stands, or none. Asked on any thread.</summary>
    Task<IReadOnlyList<LspLocation>> ShownAsync(IReadOnlyList<LspLocation> places) => Task.FromResult(places);

    /// <summary>Whether a file is such code, which no edit changes: it is written anew of what it is made of. Asked on any thread.</summary>
    bool IsWritten(string path) => false;

    /// <summary>A symbol's uses without those in such code, and with what that is made of in their place where no one else finds it. Asked on any
    /// thread.</summary>
    Task<IReadOnlyList<LspLocation>> UsedAsync(IReadOnlyList<LspLocation> places) => Task.FromResult(places);

    /// <summary>A rename's edit without what it changes in such code, and with what that is made of changed in its place where no one else sees to
    /// it, in its text as <paramref name="texts"/> has it: the rename fails where that holds it no more. Asked on any thread.</summary>
    JsonElement Kept(JsonElement edit, Func<string, TextSnapshot?>? texts) => edit;
}

/// <summary>The projects a feed gives a server as it starts, and when the earliest of the builds among them began reading
/// what it read (the project file, its imports, a restore's assets), a build kept from before counting from when its
/// inputs were found as they were; null with none among them. <see cref="Inputs"/>: the files each project's builds
/// among them read, as they read them, by the project. <see cref="Rest"/>: the projects that wait for something still, a
/// restore, given once it is done; null where there are none. <see cref="Shown"/>: what <see cref="First"/> would be now, asked as
/// they are sent, as the file shown may have come since.</summary>
public sealed record FedProjects(IReadOnlyList<ProjectToOpen> First, IReadOnlyList<ProjectToOpen> Later, DateTime? Read,
    IReadOnlyDictionary<string, IReadOnlyList<InputRead>>? Inputs = null, Func<Task<FedProjects>>? Rest = null, Func<Task<IReadOnlyList<string>>>? Shown = null);

/// <summary>A project's design-time builds as a feed gives them, and the files they read that have changed since, by their
/// canonical paths: a restore that landed as they were made. <see cref="Inputs"/>: the files they read, as they read them.</summary>
public sealed record FedProject(ProjectInfoResult Info, IReadOnlyList<FileEvent> Changed, IReadOnlyList<InputRead>? Inputs = null);

/// <summary>A file design-time builds read (the project's assets, an import), as they read it: null where it was not there.</summary>
public readonly record struct InputRead(string Path, FileStamp? Stamp);

/// <summary>A project's design-time builds given to the server's loader (<see cref="LanguageServer.ProjectGiven"/>): the
/// project, when the server asked for them (UTC), whether what they read has changed since (<see cref="FedProject.Changed"/>),
/// so the project is to be loaded again from builds made after it, and the builds (null for none, which loads nothing).</summary>
public readonly record struct ProjectGiven(string Project, DateTime Asked, bool Stale, string? Infos);

/// <summary>The compiler's errors that say a name isn't found, or follow from one that isn't: what is left unsaid of a file whose code isn't
/// all known (<see cref="IProjectFeed.IsUnread"/>).</summary>
public static class UnknownNames
{
    private static readonly HashSet<string> Codes = new(StringComparer.Ordinal)
    {
        "CS0012", "CS0103", "CS0115", "CS0117", "CS0234", "CS0246", "CS0400", "CS0426", "CS1061", "BC30002", "BC30451", "BC30456", "BC30057", "BC30284",
    };

    public static bool Says(Diagnostic diagnostic) => diagnostic.Code is { } code && Codes.Contains(code);
}
