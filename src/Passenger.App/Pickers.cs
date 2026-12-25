using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Passenger.Core;

namespace Passenger.App;

/// <summary>Every folder or file the person picks in the system's own panel, asked here alike: the panel titled, its kinds of
/// file named (<see cref="Type"/>), opened in the folder given where it stands, and its answer the picked local path, null
/// or none where the person cancelled or picked what has none. UiRulesTests fails a panel asked anywhere else.</summary>
public static class Pickers
{
    /// <summary>A kind of file a panel offers, by the words naming it, the patterns its files match ("*.json") and, where a
    /// system's panel filters by them, its media types ("text/csv").</summary>
    public static FilePickerFileType Type(Words name, IEnumerable<string> patterns, IEnumerable<string>? mediaTypes = null) =>
        new(name.Shown) { Patterns = [.. patterns], MimeTypes = mediaTypes is null ? null : [.. mediaTypes] };

    /// <summary>A folder picked; null where none was.</summary>
    public static async Task<string?> FolderAsync(Visual over, Words title, string? start = null)
    {
        if (TopLevel.GetTopLevel(over) is not { StorageProvider: var storage } window)
        {
            return null;
        }
        IReadOnlyList<IStorageFolder> picked = await PanelKeys.AskAsync(PanelKeys.Over(window), async () => await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title.Shown,
            SuggestedStartLocation = await StartAsync(storage, start),
        }));
        return picked is [{ } one] ? one.TryGetLocalPath() : null;
    }

    /// <summary>The files picked, of <paramref name="types"/> (any file with none), one alone unless <paramref name="several"/>.</summary>
    public static async Task<IReadOnlyList<string>> FilesAsync(Visual over, Words title, string? start = null, IReadOnlyList<FilePickerFileType>? types = null,
        bool several = false)
    {
        if (TopLevel.GetTopLevel(over) is not { StorageProvider: var storage } window)
        {
            return [];
        }
        IReadOnlyList<IStorageFile> picked = await PanelKeys.AskAsync(PanelKeys.Over(window), async () => await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title.Shown,
            AllowMultiple = several,
            SuggestedStartLocation = await StartAsync(storage, start),
            FileTypeFilter = types,
        }));
        return [.. picked.Select(f => f.TryGetLocalPath()).OfType<string>()];
    }

    /// <summary>A file picked, of <paramref name="types"/> (any file with none); null where none was.</summary>
    public static async Task<string?> FileAsync(Visual over, Words title, string? start = null, IReadOnlyList<FilePickerFileType>? types = null) =>
        await FilesAsync(over, title, start, types) is [{ } one] ? one : null;

    /// <summary>Where a file is to be written, named <paramref name="name"/> at first, of the one kind <paramref name="type"/>,
    /// its extension <paramref name="extension"/> (no dot) where the person types none; null where they chose nowhere. A file
    /// that is there is one they agreed to replace.</summary>
    public static async Task<string?> SaveAsync(Visual over, Words title, string name, string extension, FilePickerFileType type, string? start = null)
    {
        if (TopLevel.GetTopLevel(over) is not { StorageProvider: var storage } window)
        {
            return null;
        }
        return await SaveAsync(storage, new FilePickerSaveOptions
        {
            Title = title.Shown,
            SuggestedFileName = name,
            DefaultExtension = extension,
            FileTypeChoices = [type],
            SuggestedStartLocation = await StartAsync(storage, start),
            ShowOverwritePrompt = true,
        }, OperatingSystem.IsLinux(), file => window is Window owner
            ? new ConfirmDialog(WindowWords.FilesAlreadyExistTitle, WindowWords.FileAlreadyExistsAsked(Path.GetFileName(file), Path.GetFileName(Path.GetDirectoryName(file)) ?? string.Empty),
                WindowWords.ReplaceAnswer) { Lasting = false }.ShowDialog<bool>(owner)
            : Task.FromResult(false), PanelKeys.Over(window));
    }

    /// <summary>Asks until a name is chosen that is no file's yet or whose file the person agrees to replace: the panel asks about the
    /// name as it was typed, <paramref name="replaces"/> about one its extension was added to since.</summary>
    public static async Task<string?> SaveAsync(IStorageProvider storage, FilePickerSaveOptions options, bool addsLate, Func<string, Task<bool>> replaces, nint over = 0)
    {
        while ((await SavePanel.AskAsync(storage, options, addsLate, over)).Path is { } typed)
        {
            string named = Path.HasExtension(typed) || options.DefaultExtension is not { Length: > 0 } extension ? typed : $"{typed.TrimEnd('.')}.{extension}";
            if (named == typed || !await BackgroundWork.Run(() => File.Exists(named)) || await replaces(named))
            {
                return named;
            }
            options.SuggestedFileName = Path.GetFileName(named);
            options.SuggestedStartLocation = await StartAsync(storage, Path.GetDirectoryName(named));
        }
        return null;
    }

    private static async Task<IStorageFolder?> StartAsync(IStorageProvider storage, string? start) =>
        start is { Length: > 0 } && Path.IsPathFullyQualified(start) && Directory.Exists(start) ? await storage.TryGetFolderFromPathAsync(start) : null;
}
