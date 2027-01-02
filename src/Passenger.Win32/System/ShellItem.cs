using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Win32;

/// <summary>A file or a folder by its path, as the program is told of it (<see cref="Answers.PathShown"/>).</summary>
[GeneratedComClass]
internal sealed unsafe partial class ShellItem(string path) : IShellItem
{
    private const int InvalidOrder = 1;

    public string Path { get; } = path;

    public int BindToHandler(nint context, Guid* handler, Guid* face, nint* made)
    {
        *made = 0;
        return Results.NoInterface;
    }

    public int GetParent(nint* parent)
    {
        string? folder = System.IO.Path.GetDirectoryName(Path);
        *parent = 0;
        return folder is null ? Results.NoInterface : ComCalls.Made(new ShellItem(folder), typeof(IShellItem).GUID, parent);
    }

    /// <summary>Its whole path, or its name alone for the forms a person reads (SIGDN).</summary>
    public int GetDisplayName(int form, char** name)
    {
        const int WholePath = unchecked((int)0x80058000), Address = unchecked((int)0x80068000), Parsing = unchecked((int)0x80028000), Editing = unchecked((int)0x8004C000);
        string shown = Answers.PathShown(Path);
        *name = (char*)Marshal.StringToCoTaskMemUni(form switch
        {
            WholePath or Parsing or Editing => shown,
            Address => new Uri(Path).AbsoluteUri,
            _ => System.IO.Path.GetFileName(Path) is { Length: > 0 } last ? last : shown,
        });
        return Results.Ok;
    }

    /// <summary>Whether it is a folder, and that it is a file system's (SFGAO).</summary>
    public int GetAttributes(uint asked, uint* attributes)
    {
        const uint Folder = 0x20000000, FileSystem = 0x40000000;
        *attributes = asked & (FileSystem | (Directory.Exists(Path) ? Folder : 0));
        return *attributes == asked ? Results.Ok : Results.False;
    }

    public int Compare(nint other, uint how, int* order)
    {
        *order = other != 0 && ComCalls.Held<ShellItem>(other) is { } item && item.Path == Path ? 0 : InvalidOrder;
        return *order == 0 ? Results.Ok : Results.False;
    }
}

/// <summary>Several files or folders.</summary>
[GeneratedComClass]
internal sealed unsafe partial class ShellItems(IReadOnlyList<string> paths) : IShellItemArray
{
    public int BindToHandler(nint context, Guid* handler, Guid* face, nint* made) => Nothing(made);

    public int GetPropertyStore(int flags, Guid* face, nint* made) => Nothing(made);

    public int GetPropertyDescriptionList(nint key, Guid* face, nint* made) => Nothing(made);

    public int GetAttributes(int how, uint asked, uint* attributes)
    {
        *attributes = 0;
        return Results.NotImplemented;
    }

    public int GetCount(uint* count)
    {
        *count = (uint)paths.Count;
        return Results.Ok;
    }

    public int GetItemAt(uint at, nint* item)
    {
        *item = 0;
        return at < paths.Count ? ComCalls.Made(new ShellItem(paths[(int)at]), typeof(IShellItem).GUID, item) : Results.InvalidArgument;
    }

    public int EnumItems(nint* items) => Nothing(items);

    private static int Nothing(nint* made)
    {
        *made = 0;
        return Results.NotImplemented;
    }
}
