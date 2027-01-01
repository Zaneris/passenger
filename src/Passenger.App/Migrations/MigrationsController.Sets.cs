using Passenger.App.Database;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Migrations;

/// <summary>The project shown lists its own migrations from their files, where the app uses another project's: what is shown,
/// and the set dotnet ef lists, null where it lists none.</summary>
public sealed record EfElsewhere(EfMigrationSet Shown, EfMigrationSet? Listed)
{
    /// <summary>What the window says of it.</summary>
    public Words Said => Listed is { } listed ? MigrationsWords.ReadFromFiles(shown: Shown.Named, used: listed.Named) : MigrationsWords.ReadFromFilesAlone(Shown.Named);

    /// <summary>Why a command does nothing: dotnet ef would run it on the set the app uses, not on the one shown.</summary>
    public Words Refused => Listed is { } listed ? MigrationsWords.NotTheApps(used: listed.Named, shown: Shown.Named) : MigrationsWords.NotTheAppsAlone(Shown.Named);
}

/// <summary>A context's migrations kept for each provider in a project of its own: the project shown is the one whose
/// migrations are listed, whatever dotnet ef, which lists those the app is set to use, was asked for.</summary>
public sealed partial class MigrationsController
{
    /// <summary>The project the listed migrations were found in, by path, where the person chose none.</summary>
    private string? listedIn;

    /// <summary>That the project chosen is not the one whose migrations the app uses, so its own are listed from their files
    /// and nothing is done with them; null where it is.</summary>
    public EfElsewhere? Elsewhere { get; private set; }

    /// <summary>A context's sets, one for each project holding migrations of it, as its files were last read.</summary>
    private IReadOnlyList<EfMigrationSet> SetsOf(string context) => EfMigrationSet.Of(EfTargets.ContextName(context), Projects, bound?.EfProjects.Whole ?? [], ProviderOf, bound?.Folder);

    /// <summary>The provider a project's packages name, shown beside it where there are several to choose from; null for none or
    /// several.</summary>
    public static Words? ProviderOf(ProjectModel project) =>
        project.Packages.Select(p => DatabaseEngines.All.FirstOrDefault(e => e.NamesProvider(p.Name))?.Title).OfType<Words>().Distinct().ToArray() is [var only] ? only : null;

    /// <summary>The chosen context's sets: more than one where each provider's are kept in a project of its own.</summary>
    public IReadOnlyList<EfMigrationSet> Sets => Context is { } context ? SetsOf(context) : [];

    /// <summary>The chosen context's set in the project shown; null for a project with none of it.</summary>
    public EfMigrationSet? Set => Project is { } project ? Sets.FirstOrDefault(s => s.Of(project)) : null;

    /// <summary>The chosen context's sets in the other projects.</summary>
    public IReadOnlyList<EfMigrationSet> OtherSets => Project is { } project ? [.. Sets.Where(s => !s.Of(project))] : [];

    /// <summary>What a new migration is added to, as Add Migration says first: the context, with its database's provider, and
    /// the folder where each provider's migrations are kept apart; the project where no context is known.</summary>
    public Words AddsTo
    {
        get
        {
            Words? provider = OtherSets.Count > 0 && Set is { } set ? set.Named : Opened?.Kind?.Engine.Title ?? (Project is { } project ? ProviderOf(project) : null);
            Words named = Words.Verbatim(Context ?? Project?.Name ?? string.Empty);
            return provider is null ? named : MigrationsWords.ContextOf(context: named, provider: provider);
        }
    }

    /// <summary>What one set of the context lacks that another has, by the migrations' names, a line for each other set that
    /// differs from the one shown: none where they hold the same.</summary>
    public IReadOnlyList<Words> SetsApart => Set is not { } shown ? []
        : [.. OtherSets.SelectMany(other => new[]
        {
            other.Lacks(shown) is { Count: > 0 } there ? MigrationsWords.SetLacks(other.Named, FewNames.Of(there)) : null,
            shown.Lacks(other) is { Count: > 0 } here ? MigrationsWords.SetLacks(shown.Named, FewNames.Of(here)) : null,
        }).OfType<Words>()];

    /// <summary>Puts the listing dotnet ef gave with the project whose migrations they are: that one is shown where the person
    /// chose none; one they chose keeps its place, its own migrations listed from its files.</summary>
    private async Task PlaceAsync(EfSetting setting, string context)
    {
        if (bound is { } session && !session.EfProjects.IsWholeOf(session.Projects))
        {
            await session.EfProjects.WholeAsync(() => session.Projects);
            HoldToPressed();
        }
        Elsewhere = null;
        IReadOnlyList<EfMigrationSet> sets = SetsOf(context);
        EfMigrationSet? listed = EfMigrationSet.Listed(sets, Migrations, setting.Project);
        EfMigrationSet? shown = sets.FirstOrDefault(s => s.Of(setting.Project));
        // The project's own, or none listed though its files hold the only set, which the build may leave out.
        if (listed == shown || listed is null && sets.Count == 1)
        {
            return;
        }
        if (bound?.MigrationChoices.Project is null && listed is not null)
        {
            listedIn = listed.Project.Path;
            Project = listed.Project;
            Declared = bound?.EfProjects.Of(listed.Project)?.Contexts ?? [];
            Startups = EfTargets.Startups(listed.Project, bound?.Projects ?? []);
            Startup = Startups.FirstOrDefault(s => PathNames.Same(s.Path, setting.Startup.Path)) ?? Startups.FirstOrDefault();
            // What they were listed from names the project asked for, so the next listing is made anew.
            contextsRead = null;
            migrationsRead = null;
            return;
        }
        shown ??= new EfMigrationSet(setting.Project, null, PathNames.Shown(setting.Project.Folder, bound?.Folder), []);
        Elsewhere = new EfElsewhere(shown, listed);
        Migrations = [.. shown.Ids.Select(id => new MigrationRow(id, EfMigrationSet.NameOf(id), null))];
    }

    /// <summary>Why a command is not run on the project shown (<see cref="EfElsewhere.Refused"/>), its context's migrations
    /// listed first where they were not, so it is known whose they are; null where it may run.</summary>
    private async Task<Words?> WhyElsewhereAsync(EfSetting setting, Working work)
    {
        if (!Listed && Projects.Count > 1 && (Context ?? setting.Context) is { } context && SetsOf(context).Count > 1)
        {
            string? read = await BackgroundWork.Run(() => ReadOf(setting));
            await ReadAsync(setting, read, work, contexts: false);
        }
        return Elsewhere?.Refused;
    }
}
