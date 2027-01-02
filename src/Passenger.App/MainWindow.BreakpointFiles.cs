using Avalonia.Platform.Storage;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App;

/// <summary>The folder's breakpoints as a file of their own (<see cref="BreakpointFiles"/>): Export Breakpoints writes them
/// where the person names, Import Breakpoints adds a file's beside those there are.</summary>
public partial class MainWindow
{
    /// <summary>Asks the person where to export the breakpoints, in the system's own panel, starting in the open folder; null
    /// where they chose nowhere.</summary>
    public Func<Task<string?>> PickBreakpointsExport
    {
        get => pickBreakpointsExport ?? (() => PickBreakpointsFileAsync(save: true));
        set => pickBreakpointsExport = value;
    }

    /// <summary>Asks the person for a file of breakpoints to import; null where they chose none.</summary>
    public Func<Task<string?>> PickBreakpointsImport
    {
        get => pickBreakpointsImport ?? (() => PickBreakpointsFileAsync(save: false));
        set => pickBreakpointsImport = value;
    }

    private Func<Task<string?>>? pickBreakpointsExport;
    private Func<Task<string?>>? pickBreakpointsImport;

    /// <summary>Remove All Breakpoints, as one command of global Undo, which sets them again.</summary>
    private void RemoveAllBreakpoints()
    {
        BreakpointStore breakpoints = session.Debug.Breakpoints;
        BreakpointStore.RemovedBreakpoints removed = breakpoints.RemoveAllInCode();
        if (removed.IsEmpty)
        {
            return;
        }
        using CommandHistory.Recording made = Editors.Commands.Record(ActionTitles.RemoveAllBreakpoints);
        made.Also(new CommandHistory.Part(DebuggingWords.BreakpointsPart(removed.Count), _ => null, redo =>
        {
            if (redo)
            {
                BreakpointStore.RemovedBreakpoints before = removed;
                removed = breakpoints.RemoveAgain(before);
                before.LetGo();
            }
            else
            {
                breakpoints.PutBack(removed);
            }
            return Task.FromResult<Words?>(null);
        })
        {
            Dropped = () => removed.LetGo(),
        });
    }

    /// <summary>Unpin All Values, as one command of global Undo, which pins them again.</summary>
    private void UnpinAll()
    {
        PinnedValues pins = session.Debug.Breakpoints.Pins;
        IReadOnlyList<PinnedValue> taken = pins.Take(pins.All);
        if (taken.Count == 0)
        {
            return;
        }
        using CommandHistory.Recording made = Editors.Commands.Record(ActionTitles.UnpinAll);
        made.Also(new CommandHistory.Part(DebuggingWords.PinsPart(taken.Count), _ => null, redo =>
        {
            taken = redo ? pins.Take(taken) : pins.PutBack(taken);
            return Task.FromResult<Words?>(null);
        })
        {
            Dropped = () => PinnedValues.LetGo(taken),
        });
    }

    /// <summary>Export Breakpoints: every line, method and exception breakpoint written where the person names, as one step
    /// of Undo where that is the folder's.</summary>
    private async Task ExportBreakpointsAsync()
    {
        if (Folder is not { } folder || await PickBreakpointsExport() is not { } path)
        {
            return;
        }
        string text = BreakpointFiles.Write(session.Debug.Breakpoints.Capture(), folder);
        Words? refused = await ExportAsync(DebuggingWords.ExportBreakpointsCommand, path, text);
        Say(refused is null ? DebuggingWords.BreakpointsExported(PathNames.Shown(path, folder)) : DebuggingWords.BreakpointsNotExported(refused));
    }

    /// <summary>Import Breakpoints: the breakpoints of a file the person picks added beside those there are, each file it
    /// names found from the open folder; a file that is none says why.</summary>
    private async Task ImportBreakpointsAsync()
    {
        ProjectSession asked = session;
        if (Folder is not { } folder || await PickBreakpointsImport() is not { } path)
        {
            return;
        }
        BreakpointsState read;
        try
        {
            read = await BackgroundWork.Run(() => BreakpointFiles.Read(FileText.Load(path)?.Text ?? throw new MalformedException(DebuggingWords.BreakpointsFileUnread), folder));
        }
        catch (Exception unread) when (unread is FormatException or IOException or UnauthorizedAccessException)
        {
            Say(DebuggingWords.BreakpointsNotImported(PathNames.Shown(path, folder), RefusedException.Of(unread)));
            return;
        }
        if (session != asked)
        {
            return;
        }
        int added = asked.Debug.Breakpoints.Import(read);
        Say(added == 0 ? DebuggingWords.NoBreakpointImported(PathNames.Shown(path, folder)) : DebuggingWords.BreakpointsImported(added, PathNames.Shown(path, folder)));
    }

    private async Task<string?> PickBreakpointsFileAsync(bool save)
    {
        FilePickerFileType type = Pickers.Type(DebuggingWords.BreakpointsFileType, ["*.json"]);
        return save
            ? await Pickers.SaveAsync(this, ActionTitles.ExportBreakpoints.TrimmedEnd('…'), "breakpoints.json", "json", type, Folder)
            : await Pickers.FileAsync(this, ActionTitles.ImportBreakpoints.TrimmedEnd('…'), Folder, [type]);
    }
}
