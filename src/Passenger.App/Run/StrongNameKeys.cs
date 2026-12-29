using System.Security.Cryptography;
using System.Text;
using Passenger.App.Containers;
using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>The keys of the certificates' files (.pfx) that give a build's assemblies their strong names, which .NET's build reads from
/// a .snk alone: each in a file only the person can read, in this process's own temporary folder, for one build and gone as it ends.
/// The build's environment names their list, so no command line, log or folder of the project's ever holds a key. A file keeps its
/// name from build to build and the certificate's own time, so nothing is compiled again for its sake.</summary>
public sealed class StrongNameKeys : IDisposable
{
    /// <summary>The variable naming the list, a line a certificate's file: its path, '|' and its key's, which Passenger.Signed.targets reads.</summary>
    [IdentifierHome]
    public const string Variable = "PASSENGER_SIGNING_KEYS";

    private readonly string folder;

    private StrongNameKeys(string folder) => this.folder = folder;

    /// <summary>The list's path.</summary>
    public string List => Path.Combine(folder, "keys.txt");

    /// <summary>Writes the keys of these files for a build of a folder, each opened with its password (none for null). One that holds no
    /// such key is left out, which the build then says of the project it signs. Reads and writes the disk.</summary>
    public static StrongNameKeys Write(string state, string of, IEnumerable<(string File, string? Password)> files)
    {
        string kept = UserTemporary.OfThisProcess(UserTemporary.Own(UserTemporary.Of(state, UserTemporary.SigningKeys)));
        StrongNameKeys made = new(Path.Combine(kept, FileNames.Hash(of, 16)));
        OwnFiles.Folder(made.folder);
        // A build that shows the compiler's command line shows where its key is: no agent's answer says it.
        ContainerSecrets.Mark(made.folder);
        StringBuilder list = new();
        foreach ((string file, string? password) in files)
        {
            if (CertificateFile.StrongNameKey(file, password) is not { } key)
            {
                continue;
            }
            string path = Path.Combine(made.folder, $"{FileNames.Hash(file, 16)}.snk");
            OwnFiles.Write(path, key);
            CryptographicOperations.ZeroMemory(key);
            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(file));
            list.Append(file).Append('|').Append(path).Append('\n');
        }
        OwnFiles.Write(made.List, list.ToString());
        return made;
    }

    /// <summary>Deletes them; one another program holds goes with this process's folder (<see cref="UserTemporary.OfThisProcess"/>).</summary>
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception held) when (held is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"A build's signing keys stay until Passenger ends: {held.Message}");
        }
    }
}
