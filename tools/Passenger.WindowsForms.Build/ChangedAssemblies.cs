using System.Collections.Concurrent;

namespace Passenger.WindowsForms.Build;

/// <summary>Which of the assemblies a running program loaded its build changed. Only a program that carries the helpers has any, so they
/// are looked for first: for any other, that look into the folders its modules came from is all this costs, and nothing is read.</summary>
internal sealed class ChangedAssemblies
{
    /// <summary>By module, each read once; null for one the build left as it was.</summary>
    private readonly ConcurrentDictionary<Guid, ChangedAssembly?> known = new();
    private readonly ConcurrentDictionary<Guid, string> unread = new();
    private volatile string[] folders = [];

    /// <summary>The folders the program's modules were loaded from: with others than before, one not found may be there.</summary>
    public void Take(IReadOnlyList<string> loaded)
    {
        string[] holding = [.. loaded.Where(folder => File.Exists(Path.Combine(folder, Helpers.FileName)))];
        if (!holding.SequenceEqual(folders))
        {
            foreach (KeyValuePair<Guid, ChangedAssembly?> missed in known.Where(each => each.Value is null))
            {
                known.TryRemove(missed);
            }
            folders = holding;
        }
    }

    /// <summary>What the program loaded of an assembly built to a path, where that was changed; its module is asked for only where one may be.</summary>
    public ChangedAssembly? Of(string? built, Func<Guid?> module)
    {
        if (folders is not { Length: > 0 } holding || built is null || module() is not { } id)
        {
            return null;
        }
        try
        {
            return known.GetOrAdd(id, _ => holding.Select(folder => Path.Combine(folder, Path.GetFileName(built))).Where(File.Exists).Select(path => ChangedAssembly.Of(path, id)).FirstOrDefault(found => found is not null));
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            unread[id] = failed.Message;
            return null;
        }
    }

    /// <summary>The assembly of a module met before; null for one the build left as it was.</summary>
    /// <exception cref="EditException">Whether it did could not be read.</exception>
    public ChangedAssembly? Known(Guid module) =>
        known.TryGetValue(module, out ChangedAssembly? found) && found is not null ? found : unread.TryGetValue(module, out string? why) ? throw new EditException(why) : null;

    /// <summary>The updates given last were applied: later ones number their names after theirs.</summary>
    public void Commit()
    {
        foreach (ChangedAssembly? module in known.Values)
        {
            module?.Commit();
        }
    }

    public void Discard()
    {
        foreach (ChangedAssembly? module in known.Values)
        {
            module?.Discard();
        }
    }
}
