using Passenger.WindowsForms.Build;

namespace Passenger.WinFormsPatch;

/// <summary>What the build of Passenger's forms host (src/Passenger.FormsHost) needs of Windows Forms and of Passenger's Win32:
/// <c>assemblies INTO HELPERS FILE...</c> writes Microsoft's assemblies again to run where there is no Windows (<see cref="Assemblies"/>);
/// <c>changes ORIGINAL WRITTEN</c> lists what one of them has otherwise than Microsoft's (<see cref="Changes"/>); <c>entries ANSWERS FILE ASSEMBLY...</c> writes the names of the functions answered, for the native library that exports them
/// (<see cref="EntryNames"/>), once each is found to take what the assemblies give it (<see cref="Signatures"/>); <c>calls ANSWERS ASSEMBLY...</c> holds
/// another release's assemblies to the same answers and names; <c>dependencies DEPS FOLDER (ID/VERSION FILE...)...</c> names the assemblies written in the host's .deps.json
/// (<see cref="Dependencies"/>).</summary>
public static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            switch (args)
            {
                case ["assemblies", { } into, { } helpers, .. { Length: > 0 } files]:
                    Assemblies.Write(into, helpers, files);
                    return 0;
                case ["changes", { } original, { } written]:
                    foreach (string line in Changes.Of(original, written))
                    {
                        Console.WriteLine(line);
                    }
                    return 0;
                case ["entries", { } answers, { } file, .. { Length: > 0 } callers]:
                    Signatures.Check(answers, callers);
                    EntryNames.Write(answers, file, callers);
                    return 0;
                case ["calls", { } answers, .. { Length: > 0 } callers]:
                    Signatures.Check(answers, callers);
                    EntryNames.HoldAnother(answers, callers);
                    return 0;
                case ["dependencies", { } deps, { } folder, .. { Length: > 0 } packages]:
                    Dependencies.Write(deps, folder, packages);
                    return 0;
                default:
                    Console.Error.WriteLine("Passenger.WinFormsPatch : error PWP0001: takes assemblies INTO HELPERS FILE..., changes ORIGINAL WRITTEN, entries ANSWERS FILE ASSEMBLY..., calls ANSWERS ASSEMBLY..., or dependencies DEPS FOLDER (ID/VERSION FILE...)...");
                    return 1;
            }
        }
        catch (Exception e) when (e is PatchException or EditException)
        {
            // MSBuild's own form, so the build fails with the line as an error.
            foreach (string line in e.Message.Split('\n'))
            {
                Console.Error.WriteLine($"Passenger.WinFormsPatch : error PWP0002: {line}");
            }
            return 1;
        }
    }

    /// <summary>Writes a file whole beside where it goes, then puts it there, and only where it says something else: what is built
    /// from it is not built again for nothing.</summary>
    internal static void Put(string path, string text)
    {
        if (File.Exists(path) && File.ReadAllText(path) == text)
        {
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string written = $"{path}.{Guid.NewGuid():N}.tmp";
        File.WriteAllText(written, text);
        File.Move(written, path, overwrite: true);
    }
}

/// <summary>Why Windows Forms could not be made to run over Passenger's Win32.</summary>
public sealed class PatchException(string message) : Exception(message);
