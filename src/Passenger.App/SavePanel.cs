using Avalonia.Platform.Storage;

namespace Passenger.App;

/// <summary>The system's panel for a file to save in, answering the name as the person left it. Avalonia adds an extension to a name typed
/// without one on Linux, but only once the panel has closed, so the panel asked before replacing "list" and "list.csv" came back. The panel
/// is given an extension there that no one types, which tells such a name apart: whoever asks adds the extension, and asks itself about
/// the file of that name. Shared with Passenger.FormsWindows.</summary>
public static class SavePanel
{
    /// <summary>A pattern no file's name fits, of a character nobody sees, as a desktop may show a kind's patterns: the last of each kind's.
    /// Given as the extension too, it is what Avalonia adds for every kind that has it.</summary>
    private const string Untyped = "*.\u2063";

    /// <summary>The path as the person named it, and the kind they chose where the system tells it; no path where they chose none.</summary>
    public static async Task<(string? Path, FilePickerFileType? Kind)> AskAsync(IStorageProvider panels, FilePickerSaveOptions options, bool addsLate, nint over = 0)
    {
        List<FilePickerFileType> kinds = [.. options.FileTypeChoices ?? []];
        List<FilePickerFileType> marked = !addsLate ? kinds : [.. kinds.Select(kind => new FilePickerFileType(kind.Name) { Patterns = [.. kind.Patterns ?? [], Untyped], MimeTypes = kind.MimeTypes })];
        SaveFilePickerResult saved = await PanelKeys.AskAsync(over, () => panels.SaveFilePickerWithResultAsync(new FilePickerSaveOptions
        {
            Title = options.Title, SuggestedFileName = options.SuggestedFileName, SuggestedStartLocation = options.SuggestedStartLocation, ShowOverwritePrompt = options.ShowOverwritePrompt,
            FileTypeChoices = marked, SuggestedFileType = options.SuggestedFileType is { } first && kinds.IndexOf(first) is >= 0 and int at ? marked[at] : null,
            DefaultExtension = addsLate ? Untyped : options.DefaultExtension,
        }));
        string? path = saved.File?.TryGetLocalPath();
        path = path is not null && path.EndsWith("." + Untyped, StringComparison.Ordinal) ? path[..^(Untyped.Length + 1)] : path;
        return (path, saved.SelectedFileType is { } chosen && marked.IndexOf(chosen) is >= 0 and int place ? kinds[place] : null);
    }
}
