using System.ComponentModel;
using System.Runtime.InteropServices;
using Passenger.Core;

namespace Passenger.App.Updates;

/// <summary>An update by a patch: what changed since this copy's version, where the release carries that, in place of the whole
/// package. Everything that doesn't come, doesn't fit or doesn't give exactly the release ends in the whole download, nothing
/// of it left and why in the log, never asked of the person. docs/updates.md says how it works and what is trusted.</summary>
public abstract partial class Updater
{
    /// <summary>The system whose patch this copy takes; null where the release downloaded is for another processor than this copy is,
    /// as a Mac with Apple Silicon is given its own app in place of an Intel one.</summary>
    protected virtual string? PatchedSystem => RuntimeInformation.ProcessArchitecture == RuntimeInformation.OSArchitecture ? Releases.ThisSystem : null;

    /// <summary>Whether the release is made ready from a patch: its list of files and its patch from this copy's version, each
    /// checked against the release's SHA256SUMS before a byte of it is read, given to <paramref name="make"/>, which makes the
    /// release in <paramref name="folder"/>, checked, ready in one step. False where <paramref name="whole"/> is to be downloaded.</summary>
    protected async Task<bool> PatchedAsync(LatestRelease release, ReleaseFile whole, string folder, Action<int> progress, Func<ReleasedFiles, string, Task> make, CancellationToken cancel)
    {
        string from = Running;
        if (PatchedSystem is not { } system || release.File(ReleasedFiles.NameFor(system)) is not { } listed || release.File(ReleasePatch.NameFor(system, from)) is not { } patch || release.File(ReleaseSums.Name) is not { } sums
            || VersionOrder.Instance.Compare(release.Version, from) <= 0)
        {
            IdeErrors.Write($"Updates: Passenger {release.Version} carries no patch from {from} for {PatchedSystem ?? "a copy for another processor"}, so it is downloaded whole");
            return false;
        }
        if (Unpatched == release.Version)
        {
            IdeErrors.Write($"Updates: Passenger {release.Version} is downloaded whole, as its patch from {from} failed here before");
            return false;
        }
        if (Altered == from)
        {
            IdeErrors.Write($"Updates: Passenger {release.Version} is downloaded whole, as this copy's files aren't all as {from} was released");
            return false;
        }
        string saved = Path.Combine(folder, patch.Name);
        try
        {
            if (patch.Size <= 0 || whole.Size > 0 && patch.Size >= whole.Size)
            {
                throw new ReleaseRefusedException($"the patch is {Sizes.Said(patch.Size)} where the whole is {Sizes.Said(whole.Size)}");
            }
            string given = await SumsAsync(sums, cancel).ConfigureAwait(false);
            (byte[] json, string listSum) = await Releases.ReadBytesAsync(listed, ReleasedFiles.MostList, cancel).ConfigureAwait(false);
            Given(given, listed, listSum);
            ReleasedFiles files = ReleasedFiles.Read(json, release.Version, system);
            Room(folder, files.Bytes + patch.Size);
            Downloading = patch.Size;
            Given(given, patch, await Releases.DownloadAsync(patch, saved, progress, cancel, patch.Size).ConfigureAwait(false));
            // Not held: reading and writing some hundred megabytes is the disk's work, which nothing drawn waits for.
            await BackgroundWork.Unheld(() => make(files, saved), cancel).ConfigureAwait(false);
            IdeErrors.Write($"Updates: Passenger {release.Version} made of {from} and its patch of {Sizes.Said(patch.Size)}, where the whole is {Sizes.Said(whole.Size)}: each of its {Plural.Of(files.Files.Count, "file")} is the release's");
            return true;
        }
        catch (Exception error) when (error is ReleaseRefusedException or UpdateRefusedException or UpdateFailedException or IOException or UnauthorizedAccessException or InvalidDataException
            or TimeoutException or Win32Exception or OutOfMemoryException)
        {
            if (error is ReleaseRefusedException { OfInstall: true })
            {
                Altered = from;
            }
            // A patch that never came, or that the disk had no room for or didn't let be made, says nothing of whether it would do.
            else if (error is not (UpdateFailedException or IOException or UnauthorizedAccessException))
            {
                Unpatched = release.Version;
            }
            IdeErrors.Write($"Updates: Passenger {release.Version} is downloaded whole, as its patch from {from} came to nothing: {error.Message}{(error is UpdateRefusedException { Detail: { } detail } ? $" ({detail})" : string.Empty)}");
            return false;
        }
        finally
        {
            Drop(saved);
        }
    }

    private static void Given(string sums, ReleaseFile file, string sha256)
    {
        if (ReleaseSums.Of(sums, file.Name) is not { } expected || expected != sha256)
        {
            throw new ReleaseRefusedException($"{file.Name} has SHA-256 {sha256}, which {ReleaseSums.Name} doesn't give it");
        }
    }

    /// <summary>Throws where the disk has no room for the release, rather than fill it half-way; a disk that doesn't say is tried.</summary>
    [VerbatimWords("for the log alone: the whole download follows, whose own failure the person is told")]
    private static void Room(string folder, long needed)
    {
        long free;
        try
        {
            free = new DriveInfo(folder).AvailableFreeSpace;
        }
        catch (Exception unsaid) when (unsaid is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return;
        }
        if (free < needed)
        {
            throw new IOException($"{folder} has {Sizes.Said(free)} free, where making it takes {Sizes.Said(needed)}");
        }
    }

    /// <summary>A file of the update's own removed, a failure logged.</summary>
    protected static void Drop(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"Updates: {file} could not be removed: {error.Message}");
        }
    }
}
