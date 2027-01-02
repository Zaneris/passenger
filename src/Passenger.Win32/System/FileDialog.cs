using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Win32;

/// <summary>The shell's dialog for choosing files to open or folders, which Windows Forms' own dialogs show: it asks with the system's
/// panel, and tells those who listen before it takes an answer, who may refuse it, whereupon it asks again.</summary>
[GeneratedComClass]
internal sealed partial class FileOpenDialog : FileDialog, IFileOpenDialog
{
    protected override FilesAskedFor For => HasOption(PicksFolders) ? FilesAskedFor.Folder : FilesAskedFor.Open;

    public unsafe int GetResults(nint* items)
    {
        *items = 0;
        return Chosen.Count == 0 ? Results.Failed : ComCalls.Made(new ShellItems(Chosen), typeof(IShellItemArray).GUID, items);
    }

    public unsafe int GetSelectedItems(nint* items) => GetResults(items);
}

/// <summary>The same for a file to save in.</summary>
[GeneratedComClass]
internal sealed partial class FileSaveDialog : FileDialog, IFileSaveDialog
{
    protected override FilesAskedFor For => FilesAskedFor.Save;

    public unsafe int SetSaveAsItem(nint item)
    {
        if (item == 0 || ComCalls.Held<ShellItem>(item) is not { } file)
        {
            return Results.InvalidArgument;
        }
        (Folder, Name) = (Path.GetDirectoryName(file.Path), Path.GetFileName(file.Path));
        return Results.Ok;
    }

    public int SetProperties(nint store) => Results.NotImplemented;

    public int SetCollectedProperties(nint list, int appendsDefault) => Results.NotImplemented;

    public unsafe int GetProperties(nint* store)
    {
        *store = 0;
        return Results.NotImplemented;
    }

    public int ApplyProperties(nint item, nint store, nint window, nint sink) => Results.NotImplemented;
}

/// <summary>What both share.</summary>
[GeneratedComClass]
internal abstract unsafe partial class FileDialog : IFileDialog
{
    /// <summary>FILEOPENDIALOGOPTIONS, and the answer of a dialog that was left (HRESULT of ERROR_CANCELLED).</summary>
    protected const uint ReplacePrompt = 0x2, PicksFolders = 0x20, TakesMany = 0x200;

    private const int Cancelled = unchecked((int)0x800704C7);

    /// <summary>OnFileOk's place in the table of IFileDialogEvents, the first of its own.</summary>
    private const int FileOkSlot = 3;

    private readonly SortedDictionary<uint, nint> listeners = [];
    private FileKind[] kinds = [];
    private uint nextListener = 1;
    private uint options;
    private uint kind = 1;
    private string? title;
    private string? extension;
    private int? closed;

    /// <summary>Whether the name is what the program proposes, not yet looked at.</summary>
    private bool isProposed;

    protected abstract FilesAskedFor For { get; }

    protected IReadOnlyList<string> Chosen { get; private set; } = [];

    protected string? Folder { get; set; }

    protected string? Name { get; set; }

    protected bool HasOption(uint option) => (options & option) != 0;

    /// <summary>Asks until an answer is taken or the panel is left; its owner takes nothing meanwhile.</summary>
    public int Show(nint owner)
    {
        closed = null;
        if (isProposed && Name is { } given)
        {
            (Folder, Name) = SaveNames.Proposed(given, Folder, Answers.PathAt);
            isProposed = false;
        }
        while (true)
        {
            FilesChosen chosen = Wait(owner);
            if (closed is { } result)
            {
                return result;
            }
            if (chosen.Paths.Count == 0)
            {
                return Cancelled;
            }
            // macOS names a folder with a separator at its end, which Windows has for a disk's own alone.
            Chosen = For == FilesAskedFor.Folder ? [.. chosen.Paths.Select(Path.TrimEndingDirectorySeparator)] : chosen.Paths;
            Answers.PanelUsed(For == FilesAskedFor.Folder ? Chosen[0] : Path.GetDirectoryName(Chosen[0])!);
            kind = chosen.Kind is { } at ? (uint)at + 1 : kind;
            string? unasked = For == FilesAskedFor.Save ? Named() : null;
            if ((unasked is null || Replaces(owner, unasked)) && IsTaken())
            {
                return Results.Ok;
            }
            string last = unasked ?? Chosen[0];
            (Folder, Name) = (Path.GetDirectoryName(last), Path.GetFileName(last));
            Chosen = [];
            if (closed is { } ended)
            {
                return ended;
            }
        }
    }

    /// <summary>Gives the name chosen to save as its extension; the file it is then, where one is there that the panel asked nothing about, as
    /// it asked about the name as typed.</summary>
    private string? Named()
    {
        string typed = Chosen[0];
        FileKind? of = kind >= 1 && kind <= kinds.Length ? kinds[kind - 1] : null;
        string named = SaveNames.Named(typed, extension, of), written = SaveNames.Foreseen(named, of);
        Chosen = [named];
        return HasOption(ReplacePrompt) && written != typed && File.Exists(written) ? written : null;
    }

    /// <summary>Whether the person agrees to replace a file; Enter keeps it, as in Windows' own question.</summary>
    private bool Replaces(nint owner, string file)
    {
        const uint YesNo = 4, Warning = 0x30, SecondButton = 0x100;
        const int Yes = 6;
        string name = Path.GetFileName(file);
        return MessageBox.Ask(owner, BoxWords.With(BoxWords.Replace, name), title ?? name, YesNo | Warning | SecondButton) == Yes;
    }

    /// <summary>The system's panel for one answer; none where the app's loop ends or the dialog is closed meanwhile.</summary>
    private FilesChosen Wait(nint owner)
    {
        FilesChosen none = new([], null);
        if (WindowSystem.It is not { } system)
        {
            Failures.Tell("a dialog for files is left at once, as nobody sees this program's windows");
            return none;
        }
        if (For == FilesAskedFor.Folder && Folder is not null && Name is { Length: > 0 } && Path.Combine(Folder, Name) is var whole && Directory.Exists(whole))
        {
            // The folder chosen at first is named by its parent and its name: the panel opens in it.
            (Folder, Name) = (whole, null);
        }
        Folder = Answers.PanelStart(Folder);
        return Modal.Until<FilesChosen>(owner, (over, answered) => system.Ask(new FilesAsked(For, over)
        {
            Title = title, Folder = Folder, Name = Name, TakesMany = HasOption(TakesMany), Kinds = kinds, Kind = Math.Clamp((int)kind - 1, 0, Math.Max(0, kinds.Length - 1)), Extension = extension,
            AsksToReplace = HasOption(ReplacePrompt),
        }, answered), () => closed is not null) ?? none;
    }

    /// <summary>Whether all who listen take the answer (IFileDialogEvents::OnFileOk); one that doesn't has said why itself.</summary>
    private bool IsTaken()
    {
        foreach (nint listener in listeners.Values.ToArray())
        {
            nint self = 0;
            Guid face = typeof(IFileDialog).GUID;
            ComCalls.Made(this, face, &self);
            int said = ((delegate* unmanaged<nint, nint, int>)(*(nint**)listener)[FileOkSlot])(listener, self);
            Marshal.Release(self);
            if (said != Results.Ok && said != Results.NotImplemented)
            {
                return false;
            }
        }
        return true;
    }

    public int SetFileTypes(uint count, FilterSpec* given)
    {
        FileKind[] read = new FileKind[count];
        for (int i = 0; i < read.Length; i++)
        {
            read[i] = new FileKind(new string(given[i].Name), [.. new string(given[i].Patterns).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)]);
        }
        kinds = read;
        return Results.Ok;
    }

    /// <summary>Counted from 1.</summary>
    public int SetFileTypeIndex(uint at)
    {
        kind = at;
        return Results.Ok;
    }

    public int GetFileTypeIndex(uint* at)
    {
        *at = kind;
        return Results.Ok;
    }

    public int Advise(nint events, uint* cookie)
    {
        Marshal.AddRef(events);
        listeners[nextListener] = events;
        *cookie = nextListener++;
        return Results.Ok;
    }

    public int Unadvise(uint cookie)
    {
        if (!listeners.Remove(cookie, out nint events))
        {
            return Results.InvalidArgument;
        }
        Marshal.Release(events);
        return Results.Ok;
    }

    public int SetOptions(uint asked)
    {
        options = asked;
        return Results.Ok;
    }

    public int GetOptions(uint* asked)
    {
        *asked = options;
        return Results.Ok;
    }

    /// <summary>Where it opens unless a folder is set too, or one was used before, which the system's panel remembers itself.</summary>
    public int SetDefaultFolder(nint folder) => Folder is null ? SetFolder(folder) : Results.Ok;

    public int SetFolder(nint folder)
    {
        Folder = folder != 0 && ComCalls.Held<ShellItem>(folder) is { } item ? item.Path : Folder;
        return Results.Ok;
    }

    public int GetFolder(nint* folder)
    {
        *folder = 0;
        return Folder is null ? Results.Failed : ComCalls.Made(new ShellItem(Folder), typeof(IShellItem).GUID, folder);
    }

    public int GetCurrentSelection(nint* item) => GetResult(item);

    /// <summary>A name, or a path, whose folder it opens on then; which of them is told as it is shown, by the folder it opens on else.</summary>
    public int SetFileName(char* name)
    {
        (Name, isProposed) = (new string(name), true);
        return Results.Ok;
    }

    public int GetFileName(char** name)
    {
        *name = (char*)Marshal.StringToCoTaskMemUni(Chosen.Count > 0 ? Path.GetFileName(Chosen[0]) : Name ?? string.Empty);
        return Results.Ok;
    }

    public int SetTitle(char* given)
    {
        title = new string(given) is { Length: > 0 } text ? text : null;
        return Results.Ok;
    }

    public int SetOkButtonLabel(char* text) => Results.Ok;

    public int SetFileNameLabel(char* text) => Results.Ok;

    public int GetResult(nint* item)
    {
        *item = 0;
        return Chosen.Count == 0 ? Results.Failed : ComCalls.Made(new ShellItem(Chosen[0]), typeof(IShellItem).GUID, item);
    }

    /// <summary>The system's panel has the person's own places, and takes no more.</summary>
    public int AddPlace(nint folder, int where) => Results.Ok;

    public int SetDefaultExtension(char* given)
    {
        extension = new string(given).TrimStart('.') is { Length: > 0 } text ? text : null;
        return Results.Ok;
    }

    public int Close(int result)
    {
        closed = result;
        return Results.Ok;
    }

    public int SetClientGuid(Guid* client) => Results.Ok;

    public int ClearClientData() => Results.Ok;

    public int SetFilter(nint filter) => Results.Ok;
}
