using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Win32;

// The shell's interfaces for choosing files (shobjidl_core.h), their calls in their tables' order.

/// <summary>IShellItem: a file or a folder.</summary>
[GeneratedComInterface, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
internal unsafe partial interface IShellItem
{
    [PreserveSig]
    int BindToHandler(nint context, Guid* handler, Guid* face, nint* made);

    [PreserveSig]
    int GetParent(nint* parent);

    [PreserveSig]
    int GetDisplayName(int form, char** name);

    [PreserveSig]
    int GetAttributes(uint asked, uint* attributes);

    [PreserveSig]
    int Compare(nint other, uint how, int* order);
}

/// <summary>IShellItemArray.</summary>
[GeneratedComInterface, Guid("B63EA76D-1F85-456F-A19C-48159EFA858B")]
internal unsafe partial interface IShellItemArray
{
    [PreserveSig]
    int BindToHandler(nint context, Guid* handler, Guid* face, nint* made);

    [PreserveSig]
    int GetPropertyStore(int flags, Guid* face, nint* made);

    [PreserveSig]
    int GetPropertyDescriptionList(nint key, Guid* face, nint* made);

    [PreserveSig]
    int GetAttributes(int how, uint asked, uint* attributes);

    [PreserveSig]
    int GetCount(uint* count);

    [PreserveSig]
    int GetItemAt(uint at, nint* item);

    [PreserveSig]
    int EnumItems(nint* items);
}

/// <summary>IModalWindow.</summary>
[GeneratedComInterface, Guid("B4DB1657-70D7-485E-8E3E-6FCB5A5C1802")]
internal unsafe partial interface IModalWindow
{
    [PreserveSig]
    int Show(nint owner);
}

/// <summary>IFileDialog.</summary>
[GeneratedComInterface, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8")]
internal unsafe partial interface IFileDialog : IModalWindow
{
    [PreserveSig]
    int SetFileTypes(uint count, FilterSpec* kinds);

    [PreserveSig]
    int SetFileTypeIndex(uint at);

    [PreserveSig]
    int GetFileTypeIndex(uint* at);

    [PreserveSig]
    int Advise(nint events, uint* cookie);

    [PreserveSig]
    int Unadvise(uint cookie);

    [PreserveSig]
    int SetOptions(uint options);

    [PreserveSig]
    int GetOptions(uint* options);

    [PreserveSig]
    int SetDefaultFolder(nint folder);

    [PreserveSig]
    int SetFolder(nint folder);

    [PreserveSig]
    int GetFolder(nint* folder);

    [PreserveSig]
    int GetCurrentSelection(nint* item);

    [PreserveSig]
    int SetFileName(char* name);

    [PreserveSig]
    int GetFileName(char** name);

    [PreserveSig]
    int SetTitle(char* title);

    [PreserveSig]
    int SetOkButtonLabel(char* text);

    [PreserveSig]
    int SetFileNameLabel(char* text);

    [PreserveSig]
    int GetResult(nint* item);

    [PreserveSig]
    int AddPlace(nint folder, int where);

    [PreserveSig]
    int SetDefaultExtension(char* extension);

    [PreserveSig]
    int Close(int result);

    [PreserveSig]
    int SetClientGuid(Guid* client);

    [PreserveSig]
    int ClearClientData();

    [PreserveSig]
    int SetFilter(nint filter);
}

/// <summary>IFileOpenDialog.</summary>
[GeneratedComInterface, Guid("D57C7288-D4AD-4768-BE02-9D969532D960")]
internal unsafe partial interface IFileOpenDialog : IFileDialog
{
    [PreserveSig]
    int GetResults(nint* items);

    [PreserveSig]
    int GetSelectedItems(nint* items);
}

/// <summary>IFileSaveDialog.</summary>
[GeneratedComInterface, Guid("84BCCD23-5FDE-4CDB-AEA4-AF64B83D78AB")]
internal unsafe partial interface IFileSaveDialog : IFileDialog
{
    [PreserveSig]
    int SetSaveAsItem(nint item);

    [PreserveSig]
    int SetProperties(nint store);

    [PreserveSig]
    int SetCollectedProperties(nint list, int appendsDefault);

    [PreserveSig]
    int GetProperties(nint* store);

    [PreserveSig]
    int ApplyProperties(nint item, nint store, nint window, nint sink);
}

/// <summary>COMDLG_FILTERSPEC: a kind of files, its patterns apart by semicolons.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct FilterSpec
{
    public char* Name;
    public char* Patterns;
}
