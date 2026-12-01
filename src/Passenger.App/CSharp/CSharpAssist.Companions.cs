using Passenger.App.Editors;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.CSharp;

/// <summary>The files a game engine keeps beside a file or folder of its project (<see cref="CompanionFiles"/>) following
/// it within the command that moves, copies or deletes it, whoever asks: the Explorer, a rename, a code action, an agent.</summary>
internal sealed partial class CSharpAssist
{
    /// <summary>What follows files and folders moved within their command (<paramref name="recording"/>), the moves made:
    /// the companions beside each go with it (<see cref="CompanionFiles.Moving"/>), then the Godot projects' files follow
    /// (<see cref="GodotFollowAsync"/>). Null once they follow, else why one could not; what Passenger cannot rewrite said
    /// into <paramref name="left"/>.</summary>
    internal async Task<Words?> MovesFollowAsync(IReadOnlyList<(string From, string To)> moved, CommandHistory.Recording recording, List<string> left)
    {
        IReadOnlyList<(string From, string To)> companions = CompanionFiles.Moving(moved, context.CompanionsOf);
        foreach ((string from, string to) in companions)
        {
            if (recording.Move(from, to) is { } refused)
            {
                return AssistWords.CouldNotGoWith(Words.Verbatim(Path.GetFileName(from)), Words.Verbatim(Path.GetFileNameWithoutExtension(to)), refused);
            }
        }
        return await GodotFollowAsync(moved, companions, recording, left);
    }

    /// <summary>The companions of files and folders an edit deleted (<paramref name="deleted"/>, gone) moved to the Trash after
    /// them within their command (<paramref name="recording"/>), as the Explorer's Delete takes them: null once gone, else why
    /// one stayed.</summary>
    internal Words? DeletesFollow(IReadOnlyList<string> deleted, CommandHistory.Recording recording)
    {
        foreach (string companion in CompanionFiles.Of(deleted, context.CompanionsOf))
        {
            try
            {
                WorkspaceEdits.Delete(context.Editors, companion, recursive: false, recording);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return AssistWords.CouldNotGoWith(Words.Verbatim(Path.GetFileName(companion)), Words.Verbatim(Path.GetFileNameWithoutExtension(companion)), Words.Verbatim(error.Message));
            }
        }
        return null;
    }

    /// <summary>A copy made in a project keeping companions (<paramref name="source"/> to <paramref name="target"/>, a file or a
    /// folder) left as its engine's own duplicate leaves one: a Godot project's as <see cref="GodotCopiedAsync"/> leaves it,
    /// a Unity project's as <see cref="UnityCopied"/> does. The files it made beside the copy, or why it could not; and what
    /// of it keeps its original's id, saying why.</summary>
    internal async Task<(IReadOnlyList<string> Made, string? Why, IReadOnlyList<string> Kept)> CompanionsCopiedAsync(string source, string target) =>
        context.CompanionsOf(target) switch
        {
            { Engine: GameEngine.Godot } => await GodotCopiedAsync(source, target),
            { Engine: GameEngine.Unity } project when context.CompanionsOf(source) is { } from && from.Is(project) => await BackgroundWork.Run(() => UnityCopied(source, target)),
            _ => ([], null, []),
        };

    /// <summary>A copy of a Unity project's file or folder within it as Unity's own copy of an asset leaves one: each .meta of
    /// the copy, and the one beside it made from its original's where none is there (a replaced file's, whose id it keeps),
    /// the same import settings under an id of its own (<see cref="CompanionFiles.UnityCopied"/>); what it references kept
    /// as it was, as Unity keeps it. Off the window's thread, links passed over: the files made beside the copy, or why not.</summary>
    private static (IReadOnlyList<string> Made, string? Why, IReadOnlyList<string> Kept) UnityCopied(string source, string target)
    {
        List<string> made = [];
        try
        {
            if (Directory.Exists(target))
            {
                foreach (string meta in Metas(target))
                {
                    if (FileText.Load(meta) is { } had && CompanionFiles.UnityCopied(had.Text, Random.Shared) is { } renewed)
                    {
                        FileText.SaveOver(meta, had, renewed);
                    }
                }
            }
            string original = source + ".meta";
            if (File.Exists(original) && new FileInfo(original).LinkTarget is null && FileText.Load(original) is { } text
                && CompanionFiles.UnityCopied(text.Text, Random.Shared) is { } copied && FileText.SaveNewOnly(target + ".meta", copied) is not null)
            {
                made.Add(target + ".meta");
            }
            return (made, null, []);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (made, error.Message, []);
        }

        // The .meta files under a copied folder, those of its links passed over.
        static IEnumerable<string> Metas(string under)
        {
            foreach (FileSystemInfo entry in new DirectoryInfo(under).EnumerateFileSystemInfos())
            {
                if (entry.LinkTarget is not null)
                {
                    continue;
                }
                if (entry is DirectoryInfo)
                {
                    foreach (string meta in Metas(entry.FullName))
                    {
                        yield return meta;
                    }
                }
                else if (entry.Name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                {
                    yield return entry.FullName;
                }
            }
        }
    }
}
