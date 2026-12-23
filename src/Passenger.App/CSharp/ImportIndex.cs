using System.Collections.Concurrent;
using System.Text.Json;
using Passenger.Core;
using Passenger.Roslyn.Extension;

namespace Passenger.App.CSharp;

/// <summary>The types each C# project can name, by namespace (<see cref="Importables"/>), kept in the state's cache
/// (cache/importables/, a file per project) from the language server's answer once the project has compiled, so a list
/// asked for before the server has compiled it, as a load ends, offers a missing type's using from the last session's
/// reading (<see cref="ImportableNames.UsingsAt"/>). Asked of the server again once each session. Any thread.</summary>
public sealed class ImportIndex
{
    private readonly ConcurrentDictionary<string, Task<ImportableNames?>> read = new(PathNames.Comparer);

    /// <summary>The files whose project was asked about this session.</summary>
    private readonly ConcurrentDictionary<string, bool> asked = new(PathNames.Comparer);

    /// <summary>A project's types as last kept; null where none were.</summary>
    internal Task<ImportableNames?> OfAsync(string project) => read.GetOrAdd(project, static path => BackgroundWork.Run(() => Load(path)));

    /// <summary>The types of a file's project asked of the server once this session, once its compilation stands, and kept:
    /// the window's own question, which nobody waits for. The server answers a project it gave this session as its
    /// declarations stand with its file alone.</summary>
    internal async Task RefreshAsync(Passenger.Lsp.LspDocument lsp, string file)
    {
        if (!asked.TryAdd(file, true))
        {
            return;
        }
        Passenger.Lsp.LanguageServer.NobodyWaits();
        Importables found;
        try
        {
            found = await lsp.ExtensionAsync<Importables>(Handlers.ImportableTypes, new ImportablesAsked());
        }
        catch (Passenger.Lsp.LanguageServerFailed)
        {
            // Asked again at the next list that opens before its project has compiled.
            asked.TryRemove(file, out _);
            return;
        }
        if (found is { Project: { } project, Namespaces: not null })
        {
            read[project] = Task.FromResult<ImportableNames?>(new ImportableNames(found));
            await BackgroundWork.Run(() => Keep(project, found));
        }
    }

    /// <summary>Where a project's types are kept, by its file as the disk names it.</summary>
    public static string PathOf(string project) => State.StateStore.Cache("importables", FileNames.Hash(PathNames.Canonical(project), 16) + ".json");

    private static ImportableNames? Load(string project)
    {
        try
        {
            return File.Exists(PathOf(project)) && JsonSerializer.Deserialize<Importables>(File.ReadAllBytes(PathOf(project))) is { Namespaces: not null } found
                && found.Project is { } named && PathNames.Same(named, project) ? new ImportableNames(found) : null;
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException or JsonException)
        {
            // Read again from the server once its compilation stands.
            return null;
        }
    }

    private static void Keep(string project, Importables found)
    {
        string path = PathOf(project);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        AtomicFile.Write(path, JsonSerializer.SerializeToUtf8Bytes(found));
    }
}
