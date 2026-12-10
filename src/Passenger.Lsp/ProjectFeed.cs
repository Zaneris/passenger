using Passenger.Core;
using Passenger.Roslyn.Extension;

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
}

/// <summary>The projects a feed gives a server as it starts, and when the earliest of the builds among them began reading
/// what it read (the project file, its imports, a restore's assets), a build kept from before counting from when its
/// inputs were found as they were; null with none among them. <see cref="Inputs"/>: the files each project's builds
/// among them read, as they read them, by the project.</summary>
public sealed record FedProjects(IReadOnlyList<ProjectToOpen> First, IReadOnlyList<ProjectToOpen> Later, DateTime? Read,
    IReadOnlyDictionary<string, IReadOnlyList<InputRead>>? Inputs = null);

/// <summary>A project's design-time builds as a feed gives them, and the files they read that have changed since, by their
/// canonical paths: a restore that landed as they were made. <see cref="Inputs"/>: the files they read, as they read them.</summary>
public sealed record FedProject(ProjectInfoResult Info, IReadOnlyList<FileEvent> Changed, IReadOnlyList<InputRead>? Inputs = null);

/// <summary>A file design-time builds read (the project's assets, an import), as they read it: null where it was not there.</summary>
public readonly record struct InputRead(string Path, FileStamp? Stamp);

/// <summary>A project's design-time builds given to the server's loader (<see cref="LanguageServer.ProjectGiven"/>): the
/// project, when the server asked for them (UTC), whether what they read has changed since (<see cref="FedProject.Changed"/>),
/// so the project is to be loaded again from builds made after it, and the builds (null for none, which loads nothing).</summary>
public readonly record struct ProjectGiven(string Project, DateTime Asked, bool Stale, string? Infos);
