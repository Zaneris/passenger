using Passenger.App.Editors;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.CSharp;

/// <summary>The files a game engine keeps beside a file or folder of its project (<see cref="CompanionFiles"/>) following
/// it within the command that moves, copies or deletes it, whoever asks: the Explorer, a rename, a code action, an agent.</summary>
internal sealed partial class CSharpAssist
{
    /// <summary>What follows files and folders moved within their command (<paramref name="recording"/>), the moves made:
    /// the companions beside each go with it (<see cref="CompanionFiles.Moving"/>), a Unity asset renamed gives the object its
    /// file names its new name (<see cref="UnityNamesFollowAsync"/>), then the Godot projects' files follow
    /// (<see cref="GodotFollowAsync"/>) and the XAML that names one by its path (<see cref="XamlFollowAsync"/>). Null once they follow,
    /// else why one could not; what Passenger cannot rewrite said into <paramref name="left"/>.</summary>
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
        return await UnityNamesFollowAsync(moved, recording, left) ?? await GodotFollowAsync(moved, companions, recording, left) ?? await XamlFollowAsync(moved, recording, left);
    }

    /// <summary>The XAML that names a file moved by its path (an include's Source, StartupUri) naming it where it is now, and a XAML file moved
    /// what it named from its own folder (<see cref="Xaml.XamlService.SourcesFollowAsync"/>), within the command. Null once they follow, else why
    /// one could not; a path that can't, to another project now, said into <paramref name="left"/>.</summary>
    private async Task<Words?> XamlFollowAsync(IReadOnlyList<(string From, string To)> moved, CommandHistory.Recording recording, List<string> left)
    {
        // XAML names no C# file by its path, and looking for one reads every XAML file of the projects.
        if (moved.All(m => Languages.Language.ForPath(m.To) == Languages.Language.CSharp) || context.Xaml?.Invoke() is not { } xaml)
        {
            return null;
        }
        using Asked asked = WorkspaceEdits.Track(context.Editors);
        IReadOnlyList<(string Path, TextSnapshot Text, IReadOnlyList<TextEdit> Edits, IReadOnlyList<string> Left)> followed = await xaml.SourcesFollowAsync(moved);
        left.AddRange(followed.Where(f => f.Left.Count > 0).Select(f => AssistWords.XamlSourceLeft(file: Words.Verbatim(Path.GetFileName(f.Path)), sources: Plural.Listed(Words.Names(f.Left))).Shown));
        return await FollowedAsync([.. followed.Where(f => f.Edits.Count > 0).Select(f => (f.Path, ServerPlaces.EditsOf(f.Text, f.Edits)))], recording, asked);
    }

    /// <summary>The edits what follows a move takes in files, open or not, made within its command: null once made, else why not.</summary>
    private async Task<Words?> FollowedAsync(IReadOnlyList<(string Path, IReadOnlyList<LspTextEdit> Edits)> files, CommandHistory.Recording recording, Asked asked)
    {
        if (files.Count == 0)
        {
            return null;
        }
        System.Text.Json.JsonElement changes = TypeRename.With(System.Text.Json.JsonSerializer.SerializeToElement(new { changes = new Dictionary<string, object>() }), files);
        List<string> dropped = [];
        try
        {
            await context.ChangeFilesAsync([.. files.Select(f => f.Path)], recording, () => WorkspaceEdits.ApplyAsCommand(context.Editors, changes, recording, asked, dropped));
        }
        catch (WorkspaceEditFailed failed)
        {
            return failed.Why;
        }
        return dropped.Count > 0 ? AssistWords.CouldNotFollow(Plural.Listed(Words.Names(dropped)), Refusals.EditedMeanwhile(dropped.Count)) : null;
    }

    /// <summary>Each Unity asset renamed within its project (its .meta with it) giving the object its file names (a native
    /// asset's main object, a prefab's root) the name of its file, as Unity's own rename does, the text as the editor holds
    /// it, within the command; one Unity keeps in binary said into <paramref name="left"/> and left as it was. Null once
    /// they follow, else why one could not.</summary>
    private async Task<Words?> UnityNamesFollowAsync(IReadOnlyList<(string From, string To)> moved, CommandHistory.Recording recording, List<string> left)
    {
        List<(string Path, string Name)> renamed = [.. moved.Where(m => context.CompanionsOf(m.To) is { Engine: GameEngine.Unity } project
                && context.CompanionsOf(m.From) is { } was && was.Is(project) && File.Exists(m.To)
                && !string.Equals(Path.GetFileNameWithoutExtension(m.From), Path.GetFileNameWithoutExtension(m.To), StringComparison.Ordinal))
            .Select(m => (m.To, Path.GetFileNameWithoutExtension(m.To)))];
        if (renamed.Count == 0)
        {
            return null;
        }
        using Asked asked = WorkspaceEdits.Track(context.Editors);
        OpenTexts open = context.Editors.Texts();
        IReadOnlyList<(string Path, string? Text, UnityNaming Naming)> named = await BackgroundWork.Run(() =>
            (IReadOnlyList<(string, string?, UnityNaming)>)[.. renamed.Select(r => (r.Path, open.Text(r.Path), UnityNamingOf(r.Path, r.Name, open)))]);
        List<(string Path, IReadOnlyList<LspTextEdit> Edits)> files = [];
        foreach ((string path, string? text, UnityNaming naming) in named)
        {
            if (naming.Binary is { } held)
            {
                left.Add(AssistWords.UnityNameLeft(Path.GetFileName(path), held).Shown);
            }
            else if (naming.Edit is { } edit && text is not null)
            {
                files.Add((path, [new LspTextEdit(ServerLines.Of(TextSnapshot.From(text)).RangeOf(new TextRange(edit.Start, edit.Length)), edit.Text)]));
            }
        }
        return await FollowedAsync(files, recording, asked);
    }

    /// <summary>What naming the object a Unity asset's file names after it takes (<see cref="UnityAssetNames"/>): the edit of
    /// its text, none where it names none or the object has the name, or, for an asset Unity keeps in binary, the name it keeps.</summary>
    private readonly record struct UnityNaming(TextEdit? Edit, string? Binary);

    /// <summary>The naming of the asset at <paramref name="path"/> after <paramref name="name"/>, its .meta beside it; off the
    /// window's thread.</summary>
    private static UnityNaming UnityNamingOf(string path, string name, OpenTexts open)
    {
        if (open.Text(path + ".meta") is not { } meta || !UnityAssetNames.NamesAnObject(meta))
        {
            return default;
        }
        if (!UnityStoresAsText(path))
        {
            return new UnityNaming(null, name);
        }
        return open.Text(path) is { } text ? new UnityNaming(UnityAssetNames.Named(meta, text, name), null) : default;
    }

    /// <summary>Whether an asset's file begins as Unity's text serialization does; an empty or unreadable one is taken as text.</summary>
    private static bool UnityStoresAsText(string path)
    {
        try
        {
            using FileStream file = File.OpenRead(path);
            Span<byte> start = stackalloc byte[UnityAssetNames.TextStart.Length];
            int read = file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
            return read == 0 || start[..read].SequenceEqual(UnityAssetNames.TextStart);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return true;
        }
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
                return AssistWords.CouldNotGoWith(Words.Verbatim(Path.GetFileName(companion)), Words.Verbatim(Path.GetFileNameWithoutExtension(companion)), RefusedException.Of(error));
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
    /// the same import settings under an id of its own (<see cref="CompanionFiles.UnityCopied"/>), the object its file names
    /// named after the copy's file (<see cref="UnityAssetNames"/>); what it references kept as it was, as Unity keeps it. Off
    /// the window's thread, links passed over: the files made beside the copy, or why not, and a name Unity's binary kept.</summary>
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
            return (made, null, UnityCopyNamed(source, target));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (made, error.Message, []);
        }

        // A file copied under a name of its own gives the object it names that name, where Unity keeps it as text.
        static IReadOnlyList<string> UnityCopyNamed(string source, string target)
        {
            string name = Path.GetFileNameWithoutExtension(target);
            if (!File.Exists(target) || string.Equals(Path.GetFileNameWithoutExtension(source), name, StringComparison.Ordinal))
            {
                return [];
            }
            UnityNaming naming = UnityNamingOf(target, name, OpenTexts.None);
            if (naming.Binary is not null)
            {
                return [AssistWords.UnityNameLeft(Path.GetFileName(target), name).Shown];
            }
            if (naming.Edit is { } edit && FileText.Load(target) is { } had && had.Text.Length >= edit.Start + edit.Length)
            {
                FileText.SaveOver(target, had, string.Concat(had.Text.AsSpan(0, edit.Start), edit.Text, had.Text.AsSpan(edit.Start + edit.Length)));
            }
            return [];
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
