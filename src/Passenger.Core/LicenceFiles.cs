namespace Passenger.Core;

/// <summary>The licence files (.lic) of libraries whose controls are designed, which lie beside each library where the project
/// references it and are copied by no build, put beside the designer's own copy of the build.</summary>
public static class LicenceFiles
{
    /// <summary>The folder a provider of .NET's is told of off Windows, where it finds a licence by this name, a backslash and the
    /// file's, which there is one file's name.</summary>
    public const string Folder = "licences";

    /// <summary>What begins the name of a licence off Windows.</summary>
    public const string Elsewhere = Folder + "\\";

    /// <summary>Copies the licences in <paramref name="folders"/>, and those the build had, to where the designer's providers look in
    /// <paramref name="copy"/>; one that can't be read is left out, its control then saying that it has none. Off the window's thread.</summary>
    public static void Bring(IReadOnlyList<string> folders, string copy)
    {
        foreach (string folder in OperatingSystem.IsWindows() ? folders : [.. folders, copy])
        {
            try
            {
                foreach (string licence in Directory.GetFiles(folder, "*.lic").Where(l => !Path.GetFileName(l).StartsWith(Elsewhere, StringComparison.Ordinal)))
                {
                    string placed = Path.Combine(copy, (OperatingSystem.IsWindows() ? string.Empty : Elsewhere) + Path.GetFileName(licence));
                    if (!File.Exists(placed))
                    {
                        File.Copy(licence, placed);
                    }
                }
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                // Its controls say that they lack a licence.
            }
        }
    }
}
