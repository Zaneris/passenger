using Avalonia;
using Passenger.App.Navigation;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>What a person sees first in a folder that opens with no tabs of its own: one file, chosen once
/// (<see cref="FirstFiles"/>). A solution just made shows its project's main file, to type in; any other folder its README,
/// to read, the keys in the Explorer. A tab kept, a file the command line names or one opened meanwhile goes before
/// both.</summary>
public partial class MainWindow
{
    /// <summary>Whether the person closed the open folder's README, which it then opens on no more.</summary>
    private bool readmeClosed;

    /// <summary>The README the open folder opened on, by the path its tab has.</summary>
    private string? readmeShown;

    private void AddFirstShown() => Editors.TabClosed += (_, document) =>
    {
        if (session.Folder is { } folder && (document.Path == readmeShown
            || FirstFiles.IsReadme(Path.GetFileName(document.Path)) && PathNames.Same(Path.GetDirectoryName(document.Path) ?? string.Empty, folder)))
        {
            readmeClosed = true;
        }
    };

    /// <summary>The folder just opened shows its README, where it opened on nothing else, Settings lets it, and the person has
    /// not closed it there; nobody reads one in an agent's own Passenger.</summary>
    private void ShowFirst(ProjectSession opened)
    {
        readmeShown = null;
        if (!AgentsOwn && settings.ShowReadmeOnOpen && !readmeClosed && Editors.NothingOpen)
        {
            IdeErrors.Observe(ShowReadmeAsync(opened));
        }
    }

    private async Task ShowReadmeAsync(ProjectSession opened)
    {
        bool shown = false;
        object? held = FocusManager?.GetFocusedElement();
        void Shown(object? sender, EventArgs e) => shown = true;
        Editors.ActiveChanged += Shown;
        OpenDocument.FileRead? found;
        try
        {
            found = await BackgroundWork.Run(() => ReadmeOf(opened.Folder!));
        }
        finally
        {
            Editors.ActiveChanged -= Shown;
        }
        if (found is not { } readme || shown || session != opened || opened.IsEnded)
        {
            return;
        }
        // The Explorer stays as it opened: following a file nobody asked for would open its folder.
        followed = readmeShown = readme.Path;
        Editors.OpenToRead(readme);
        // The keys go to the Explorer's rows unless the person took them elsewhere meanwhile, or a question has them.
        object? now = FocusManager?.GetFocusedElement();
        if (AskingTrust is null && (now == held || now is null or Visual { IsEffectivelyVisible: false }))
        {
            Explorer.FocusRows();
        }
    }

    private static OpenDocument.FileRead? ReadmeOf(string folder)
    {
        try
        {
            return FirstFiles.ReadmeIn(folder) is { } readme ? OpenDocument.Read(readme, asBytes: false) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The main file of what New Solution made, the projects' folders given, found off the window's thread.</summary>
    private static Task<string?> MainFileAsync(IReadOnlyList<string> folders) => BackgroundWork.Run(() => FirstFiles.MainIn(folders));

    /// <summary>A new solution's main file opened as the person would open it, its editor taking the keys.</summary>
    private void ShowMain(string? file)
    {
        if (file is not null)
        {
            OpenFile(file, OpenedAs.Whole);
        }
    }
}
