using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Passenger.App;
using Passenger.Win32;

namespace Passenger.FormsWindows;

/// <summary>The system's own panels for files and folders, as a program's dialogs ask for them.</summary>
internal static class FilePanels
{
    /// <summary>Asks on the windows' own thread. The program waits for an answer: a panel that can't be shown is one that was left.</summary>
    public static void Ask(TopLevel over, FilesAsked asked, Action<FilesChosen> answered) => Unawaited.Observe(AskAsync(over, asked, answered));

    private static async Task AskAsync(TopLevel over, FilesAsked asked, Action<FilesChosen> answered)
    {
        FilesChosen chosen = new([], null);
        try
        {
            chosen = await FilesPortal.AskAsync(over, panels => ChosenAsync(panels, PanelKeys.Over(over), asked));
        }
        catch (Exception e)
        {
            Failures.Tell($"the system's panel for files could not be shown: {e}");
        }
        finally
        {
            answered(chosen);
        }
    }

    private static async Task<FilesChosen> ChosenAsync(IStorageProvider panels, nint over, FilesAsked asked)
    {
        IStorageFolder? start = asked.Folder is { } folder ? await panels.TryGetFolderFromPathAsync(folder) : null;
        List<FilePickerFileType> kinds = [.. asked.Kinds.Select(kind => new FilePickerFileType(kind.Name) { Patterns = [.. kind.Patterns.Select(Pattern)] })];
        FilePickerFileType? first = asked.Kind < kinds.Count ? kinds[asked.Kind] : null;
        switch (asked.For)
        {
            case FilesAskedFor.Folder:
                return new FilesChosen(PathsOf(await PanelKeys.AskAsync(over, () => panels.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = asked.Title, SuggestedStartLocation = start, SuggestedFileName = asked.Name, AllowMultiple = asked.TakesMany }))), null);
            case FilesAskedFor.Save:
                (string? named, FilePickerFileType? of) = await SavePanel.AskAsync(panels, new FilePickerSaveOptions
                {
                    Title = asked.Title, SuggestedStartLocation = start, SuggestedFileName = asked.Name, FileTypeChoices = kinds, SuggestedFileType = first, DefaultExtension = asked.Extension, ShowOverwritePrompt = asked.AsksToReplace,
                }, OperatingSystem.IsLinux(), over);
                return new FilesChosen(named is null ? [] : [named], PlaceOf(of));
            default:
                OpenFilePickerResult opened = await PanelKeys.AskAsync(over, () => panels.OpenFilePickerWithResultAsync(new FilePickerOpenOptions
                {
                    Title = asked.Title, SuggestedStartLocation = start, SuggestedFileName = asked.Name, FileTypeFilter = kinds, SuggestedFileType = first, AllowMultiple = asked.TakesMany,
                }));
                return new FilesChosen(PathsOf(opened.Files), PlaceOf(opened.SelectedFileType));
        }

        int? PlaceOf(FilePickerFileType? kind) => kind is not null && kinds.IndexOf(kind) is >= 0 and int at ? at : null;
    }

    /// <summary>Windows' pattern for every file is one with an extension elsewhere.</summary>
    private static string Pattern(string pattern) => pattern == "*.*" ? "*" : pattern;

    /// <summary>What has no path of this machine's can't be told to the program: the log says so, as it looks like a panel that was left.</summary>
    private static IReadOnlyList<string> PathsOf(IReadOnlyCollection<IStorageItem> items)
    {
        string[] paths = [.. items.Select(item => item.TryGetLocalPath()).OfType<string>()];
        if (paths.Length < items.Count)
        {
            Failures.Tell($"{items.Count - paths.Length} of {items.Count} files chosen are where this machine has no path to them, so the program isn't told of them");
        }
        return paths;
    }
}
