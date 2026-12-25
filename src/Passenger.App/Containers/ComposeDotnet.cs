using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App.Containers;

/// <summary>What the folder's Compose configurations say, by their files as written and with no engine asked, of their
/// services running no .NET project, so Debug and Profile grey before a start that would refuse. Read off the window's
/// thread as a configuration comes, is chosen or has one of its files changed, and kept: asked, it answers what is kept,
/// nothing for one not read yet. Said only where sure: a service with a label, a merge, an extension or a choice of the
/// person's that may name a project, a build whose Dockerfile can't be told or names dotnet, and files that include others
/// are left to the start, which asks Compose.</summary>
public sealed class ComposeDotnet
{
    private const string Services = "services";
    private const string Build = "build";

    /// <summary>What of a service, or over them, may name a project the files' own text doesn't.</summary>
    private static readonly HashSet<string> MayName = new(StringComparer.Ordinal) { "<<", "extends", "labels", "label_file", "provider" };

    /// <summary>What was read of a configuration: the services that surely run no .NET, whether that is each it has, and the
    /// files that said so, one not there among them.</summary>
    private sealed record Said(IReadOnlySet<string> None, bool Each, IReadOnlySet<string> Files);

    private readonly Dictionary<string, Said> kept = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RunConfiguration> due = new(StringComparer.Ordinal);
    private IReadOnlyList<RunConfiguration> followed = [];
    private bool reading;

    /// <summary>What is kept changed, so what greys by it is asked again.</summary>
    public event EventHandler? Changed;

    /// <summary>Why a configuration (or one <paramref name="service"/> of it) has nothing to <paramref name="verb"/> (debug,
    /// profile): what it starts is surely no .NET service; null for one that may or isn't read yet, and for any but
    /// Compose's. Asks the disk nothing.</summary>
    public Words? WhyNothing(RunConfiguration? configuration, string verb, string? service = null) =>
        configuration is not null && Read(configuration) && kept.TryGetValue(KeyOf(configuration), out Said? said) && (service is null ? said.Each : said.None.Contains(service))
            ? LaunchWords.NoDotnetService(verb, service is null ? configuration.Name : $"{configuration.Name}: {service}") : null;

    /// <summary>Follows the folder's configurations: each not read yet is, and the one chosen again.</summary>
    public void Follow(IReadOnlyList<RunConfiguration> all, RunConfiguration? chosen)
    {
        UiThread.Check();
        followed = [.. all.Where(Read)];
        HashSet<string> keys = [.. followed.Select(KeyOf)];
        foreach (string gone in kept.Keys.Where(key => !keys.Contains(key)).ToList())
        {
            kept.Remove(gone);
        }
        Ask(followed.Where(configuration => ReferenceEquals(configuration, chosen) || !kept.ContainsKey(KeyOf(configuration))));
    }

    /// <summary>Files of the folder changed: the configurations read from them are read again, what was kept of them standing
    /// until then.</summary>
    public void FilesChanged(FolderChanges changes)
    {
        UiThread.Check();
        Ask(followed.Where(configuration => changes.Lost || !kept.TryGetValue(KeyOf(configuration), out Said? said) || said.Files.Overlaps(changes.Paths)));
    }

    private void Ask(IEnumerable<RunConfiguration> configurations)
    {
        foreach (RunConfiguration configuration in configurations)
        {
            due[KeyOf(configuration)] = configuration;
        }
        if (due.Count > 0 && !reading)
        {
            IdeErrors.Observe(ReadAsync());
        }
    }

    /// <summary>Reads what is due, one round after another, so a later read of a file is the one kept.</summary>
    private async Task ReadAsync()
    {
        reading = true;
        try
        {
            while (due.Count > 0)
            {
                KeyValuePair<string, RunConfiguration>[] round = [.. due];
                due.Clear();
                (string Key, Said Said)[] read = await BackgroundWork.Run(() => round.Select(one => (one.Key, Of(one.Value))).ToArray());
                HashSet<string> keys = [.. followed.Select(KeyOf)];
                foreach ((string key, Said said) in read.Where(one => keys.Contains(one.Key)))
                {
                    kept[key] = said;
                }
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
        finally
        {
            reading = false;
        }
    }

    /// <summary>Whether a configuration's files say anything here: a Docker Compose project's services are named by its
    /// projects.</summary>
    private static bool Read(RunConfiguration configuration) => configuration.Kind == RunKind.Compose && configuration.Project.Length == 0;

    /// <summary>What a configuration is read by: its files and the services whose project the person chose.</summary>
    private static string KeyOf(RunConfiguration configuration) =>
        string.Join('\n', configuration.ComposeFiles.Concat(configuration.ServiceProjects.Keys.Order(StringComparer.Ordinal).Prepend(string.Empty)));

    private static Said Of(RunConfiguration configuration)
    {
        HashSet<string> asked = new(PathNames.Comparer);
        List<(string Folder, ComposeText Text)> files = [];
        foreach (string file in configuration.ComposeFiles)
        {
            if (Text(file) is not { } text)
            {
                return new Said(new HashSet<string>(), Each: false, asked);
            }
            files.Add((Path.GetDirectoryName(configuration.ComposeFiles[0])!, ComposeText.Of(text)));
        }
        string[] names = [.. files.SelectMany(file => file.Text.Entries).Where(e => e.Path is [Services, _]).Select(e => e.Path[1]).Distinct(StringComparer.Ordinal)];
        bool whole = files.All(file => file.Text.Entries.All(e => e.Path is not ["include", ..] and not [Services, "<<", ..]));
        HashSet<string> none = new(StringComparer.Ordinal);
        // Each is read, sure or not, so every Dockerfile that may change the answer is among the files followed.
        foreach (string name in names.Where(name => !configuration.ServiceProjects.ContainsKey(name)))
        {
            if (files.Count(file => RunsNone(file.Text, file.Folder, name, Text)) == files.Count && whole)
            {
                none.Add(name);
            }
        }
        return new Said(none, Each: names.Length > 0 && none.Count == names.Length, asked);

        string? Text(string path)
        {
            asked.Add(PathNames.Canonical(path));
            return ContainerConfigurations.Text(path);
        }
    }

    /// <summary>Whether a file says of a service nothing that may make it a .NET one; one it doesn't name is another file's.</summary>
    private static bool RunsNone(ComposeText file, string folder, string service, Func<string, string?> text)
    {
        ComposeEntry[] said = [.. file.Entries.Where(e => e.Path is [Services, var name, ..] && name == service)];
        if (said.Any(e => (e.Path.Count == 2 && e.Scalar is not null) || (e.Path.Count == 3 && MayName.Contains(e.Path[2]))))
        {
            return false;
        }
        if (said.FirstOrDefault(e => e.Path is [_, _, Build]) is not { } build)
        {
            // A flow mapping's insides are not read, so one holding the whole service says nothing of it.
            return said.Length != 1;
        }
        string? Within(string key) => said.FirstOrDefault(e => e.Path is [_, _, Build, var named] && named == key)?.Scalar;
        string? context = build.Scalar ?? Within("context");
        string dockerfile = Within("dockerfile") ?? "Dockerfile";
        return context is { Length: > 0 } && !context.Contains('$', StringComparison.Ordinal) && !dockerfile.Contains('$', StringComparison.Ordinal)
            && !context.Contains(':', StringComparison.Ordinal) && Within("dockerfile_inline") is null
            && text(Path.GetFullPath(Path.Combine(folder, context, dockerfile))) is { } recipe
            && !recipe.Contains("dotnet", StringComparison.OrdinalIgnoreCase) && !recipe.Contains(".dll", StringComparison.OrdinalIgnoreCase);
    }
}
