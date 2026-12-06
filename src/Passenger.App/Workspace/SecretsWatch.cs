using Passenger.App.Aspire;
using Passenger.Core;

namespace Passenger.App.Workspace;

/// <summary>The secrets files outside a window's folder that its configuration reads (<see cref="SecretStores"/>), each
/// watched alone (<see cref="WatchedFile"/>), no folder of a store made for it, so a change another program makes there
/// (<c>dotnet user-secrets set</c>, <c>aspire secret set</c>) is told on the window's thread (<see cref="Changed"/>), as a
/// settings file in the folder is. A UI-thread object.</summary>
public sealed class SecretsWatch : IDisposable
{
    private readonly Dictionary<string, WatchedFile> watched = new(PathNames.Comparer);
    private bool disposed;

    /// <summary>A file watched was found changed, made or deleted since it was last seen, by its path.</summary>
    public event Action<string>? Changed;

    /// <summary>The files watched, for a test.</summary>
    public IReadOnlyCollection<string> Files => watched.Keys;

    /// <summary>The watch of a file watched (a canonical path), for a test; null for one not watched.</summary>
    public WatchedFile? WatchOf(string file) => watched.GetValueOrDefault(file);

    /// <summary>Watches these files (canonical paths) from now on, as they stand taken for seen, and no others.</summary>
    public void Follow(IReadOnlyCollection<string> files)
    {
        UiThread.Check();
        if (disposed)
        {
            return;
        }
        HashSet<string> kept = new(files, PathNames.Comparer);
        foreach (string gone in watched.Keys.Where(f => !kept.Contains(f)).ToList())
        {
            watched.Remove(gone, out WatchedFile? watch);
            watch!.Dispose();
        }
        foreach (string file in kept.Where(f => !watched.ContainsKey(f)))
        {
            watched[file] = new WatchedFile(file, "Secrets' watch", _ =>
            {
                UiThread.Post(() =>
                {
                    if (!disposed && watched.ContainsKey(file))
                    {
                        Changed?.Invoke(file);
                    }
                });
                return true;
            }, asSeen: true, makesFolder: false);
        }
    }

    /// <summary>Each file looked at again, for a change the system dropped without a word.</summary>
    public void LookAgain()
    {
        UiThread.Check();
        foreach (WatchedFile watch in watched.Values)
        {
            watch.LookAgain();
        }
    }

    public void Dispose()
    {
        disposed = true;
        foreach (WatchedFile watch in watched.Values)
        {
            watch.Dispose();
        }
        watched.Clear();
    }

    /// <summary>The secrets files a folder's configuration reads: each project's user secrets by its id, a C# AppHost's Aspire
    /// secrets of the environments its launch profiles run it in, and an AppHost of another language's of the one it runs
    /// in (<see cref="AspireSecrets.EnvironmentOf"/>), the text of an open file as <paramref name="text"/> has it, by their
    /// canonical paths. Reads the disk.</summary>
    public static IReadOnlyList<string> ReadBy(IReadOnlyList<(string Project, string? Id, bool AppHost)> projects, IReadOnlyList<string> scripts,
        Func<string, string?> text)
    {
        HashSet<string> files = new(PathNames.Comparer);
        foreach ((string project, string? id, bool appHost) in projects)
        {
            if (UserSecrets.FileOf(id) is { } secrets)
            {
                files.Add(secrets);
            }
            if (appHost && id is not null)
            {
                AspireAppHostSettings host = new(project, id);
                foreach (string environment in ConfigurationFiles.Environments(host.LaunchSettings, text, AspireSecrets.AppHostDefault))
                {
                    if (AspireSecrets.FileIn(id, environment) is { } aspire)
                    {
                        files.Add(aspire);
                    }
                }
            }
        }
        foreach (string script in scripts)
        {
            files.Add(AspireSecrets.FileOf(script, AspireSecrets.EnvironmentOf(script)));
        }
        return [.. files.Select(PathNames.Canonical).Distinct(PathNames.Comparer)];
    }
}
