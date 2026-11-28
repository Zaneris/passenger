using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.App.Debugging;

/// <summary>A library's code a frame is in where its document is on no disk Passenger reads (a package built elsewhere, an
/// assembly that ships no symbols, decompiled for them): written once into the state folder's MetadataAsSource/, which the
/// editor shows read-only, from the text the debugger holds (the symbols', a decompile's) or downloaded through the
/// library's Source Link, each version of a document in an entry of its own (<see cref="LibrarySources"/>). Off the
/// window's thread.</summary>
public static class LibraryCode
{
    /// <summary>The folder a decompile's documents are named under (<c>decompiled/Assembly/Mvid/…</c>).</summary>
    private const string Decompiled = "decompiled";

    /// <summary>Where a frame's document is kept once written: its entry's folder and its path there; null for a document
    /// the debugger can give no text of and no Source Link maps.</summary>
    private static (string Kind, string Name, string Stamp, string Relative)? PlaceOf(DapSource source)
    {
        if (source.Path is not { Length: > 0 } document || (source.SourceReference is not > 0 && source.SourceLink is null))
        {
            return null;
        }
        string[] parts = document.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        string version = source.Checksums is [var sum, ..] ? sum.Checksum : document + "\n" + source.SourceLink;
        string stamp = FileNames.Hash(version, 16);
        if (source.SourceReference is > 0 && parts is [Decompiled, var assembly, _, _, ..])
        {
            return ("Decompiled", FileNames.Safe(assembly), stamp, string.Join('/', parts[3..].Select(FileNames.Safe)));
        }
        string folder = parts.Length > 1 ? FileNames.Safe(parts[^2]) : "Library";
        return (source.SourceReference is > 0 ? "Embedded" : "SourceLink", folder, stamp, FileNames.Safe(parts[^1]));
    }

    /// <summary>A frame's document's file where it was written already, marked used, else null.</summary>
    public static string? Kept(DapSource source)
    {
        if (PlaceOf(source) is not { } place
            || LibrarySources.Inside(Path.Combine(LibrarySources.Folder, place.Kind, place.Name, place.Stamp), place.Relative) is not { } path || !File.Exists(path))
        {
            return null;
        }
        LibrarySources.StampedEntry(place.Kind, place.Name, place.Stamp);
        return path;
    }

    /// <summary>A frame's document's file, written from the text the debugger holds of it where it was not yet; null where
    /// the debugger holds none, or it could not be written.</summary>
    public static async Task<string?> FromDebuggerAsync(DebugSession session, DapSource source)
    {
        if (source.SourceReference is not int reference || reference <= 0 || PlaceOf(source) is not { } place
            || LibrarySources.StampedEntry(place.Kind, place.Name, place.Stamp) is not { } entry || LibrarySources.Inside(entry, place.Relative) is not { } path)
        {
            return null;
        }
        if (File.Exists(path))
        {
            return path;
        }
        try
        {
            string text = await session.DocumentTextAsync(reference).ConfigureAwait(false);
            LibrarySources.WriteWhole(path, System.Text.Encoding.UTF8.GetBytes(text));
            return path;
        }
        catch (Exception error) when (error is DapException or IOException or UnauthorizedAccessException)
        {
            IdeLog.Write(IdeLog.Debugger, $"{source.Path} was not written from the debugger's text: {error.Message}");
            return null;
        }
    }

    /// <summary>A frame's document's file, downloaded through its Source Link where it was not yet; its path, else why not.</summary>
    public static async Task<(string? Path, Words? Why)> FromSourceLinkAsync(DapSource source, CancellationToken cancel)
    {
        if (source.SourceLink is not { } url || PlaceOf(source with { SourceReference = null }) is not { } place)
        {
            return (null, null);
        }
        (string? entry, string? path) = await BackgroundWork.Run(() => LibrarySources.StampedEntry(place.Kind, place.Name, place.Stamp) is { } made
            ? (made, LibrarySources.Inside(made, place.Relative)) : (null, null));
        if (entry is null || path is null)
        {
            return (null, null);
        }
        if (await BackgroundWork.Run(() => File.Exists(path)))
        {
            return (path, null);
        }
        Words? why = await SourceLink.DownloadAsync(url, path, Path.GetFileName(path), cancel);
        return why is null ? (path, null) : (null, why);
    }
}
