using System.Diagnostics;
using Microsoft.VisualBasic.FileIO;
using Folder = System.Environment.SpecialFolder;

namespace Passenger.WindowsForms;

/// <summary>Where a person's own folders are, as an app asks: on Windows they are there from the start, while here .NET answers nothing for one that isn't,
/// and a file saved "in Documents" would go beside the app. Each is told where it is to be, and made once something is written there (<see cref="Here.Into(string, FileMode)"/>).</summary>
[DebuggerNonUserCode]
public static class PersonFolders
{
    [InsteadOf(typeof(Environment), "GetFolderPath")]
    public static string GetFolderPath(Folder folder) => Environment.GetFolderPath(folder) is { Length: 0 } && Here.PersonsKinds.Contains(folder) ? Here.Folder(folder) : Environment.GetFolderPath(folder);

    [InsteadOf(typeof(Environment), "GetFolderPath")]
    public static string GetFolderPath(Folder folder, Environment.SpecialFolderOption option) => option == Environment.SpecialFolderOption.None ? GetFolderPath(folder) : Environment.GetFolderPath(folder, option);

    // Visual Basic refuses one that isn't there.
    [InsteadOf(typeof(SpecialDirectories), "get_Desktop")]
    public static string Desktop() => Of(Folder.Desktop, () => SpecialDirectories.Desktop);

    [InsteadOf(typeof(SpecialDirectories), "get_MyDocuments")]
    public static string MyDocuments() => Of(Folder.Personal, () => SpecialDirectories.MyDocuments);

    [InsteadOf(typeof(SpecialDirectories), "get_MyMusic")]
    public static string MyMusic() => Of(Folder.MyMusic, () => SpecialDirectories.MyMusic);

    [InsteadOf(typeof(SpecialDirectories), "get_MyPictures")]
    public static string MyPictures() => Of(Folder.MyPictures, () => SpecialDirectories.MyPictures);

    private static string Of(Folder folder, Func<string> theirs) => Here.Folder(folder) is { Length: > 0 } there && Here.IsToBeMade(there) ? there : theirs();
}
