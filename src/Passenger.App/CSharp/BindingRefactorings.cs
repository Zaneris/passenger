using System.Text;
using Passenger.Core;

namespace Passenger.App.CSharp;

/// <summary>The language server's refactoring providers found binding code at some place, by their types' full names, kept
/// in the state's cache (cache/binding-refactorings.txt) across sessions: the part of a list that binds nothing, asked as a
/// load ends, runs only the providers never found binding (<see cref="Roslyn.Extension.CodeActionParts.Binding"/>), as a
/// provider that binds stops there and costs the server a compilation of its own. On the window's thread.</summary>
internal sealed class BindingRefactorings
{
    private Task<HashSet<string>>? kept;

    private static string PathOf => State.StateStore.Cache("binding-refactorings.txt");

    /// <summary>The providers found binding before, read once.</summary>
    public async Task<IReadOnlyList<string>> KnownAsync() => [.. await (kept ??= BackgroundWork.Run(Load))];

    /// <summary>Keeps the providers an answer says it found binding, where any is new.</summary>
    public async Task LearnAsync(IReadOnlyList<string> found)
    {
        HashSet<string> known = await (kept ??= BackgroundWork.Run(Load));
        if (found.All(known.Contains))
        {
            return;
        }
        known.UnionWith(found);
        byte[] written = Encoding.UTF8.GetBytes(string.Join('\n', known.Order(StringComparer.Ordinal)));
        await BackgroundWork.Run(() =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathOf)!);
            AtomicFile.Write(PathOf, written);
        });
    }

    private static HashSet<string> Load()
    {
        try
        {
            return File.Exists(PathOf) ? [.. File.ReadAllLines(PathOf).Where(l => l.Length > 0)] : [];
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            // Found again as lists are asked.
            return [];
        }
    }
}
