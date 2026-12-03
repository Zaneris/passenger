using System.Collections.Concurrent;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.App.Debugging;

/// <summary>A library's code a frame is in where its document is on no disk Passenger reads (a package built elsewhere, an
/// assembly that ships no symbols, decompiled for them): written once into the state folder's MetadataAsSource/, which the
/// editor shows read-only, from the text the debugger holds (the symbols', a decompile's) or downloaded through the
/// library's Source Link, each version of a document in an entry of its own (<see cref="LibrarySources"/>), with the
/// document's name as the symbols give it beside it, which a breakpoint set in the file is asked for at. Off the window's
/// thread, but <see cref="DocumentOf"/>.</summary>
public static class LibraryCode
{
    /// <summary>What the file beside a document's file is named after it, which holds the document's name.</summary>
    private const string NamedBeside = ".document";

    /// <summary>The document each file kept is of, by the file's path, as read or written this run.</summary>
    private static readonly ConcurrentDictionary<string, string> documents = new(PathNames.Comparer);

    /// <summary>Where a frame's document is kept once written: its entry's folder and its path there, the entry named after
    /// the assembly the document is code of (its folder's name where the debugger names none), as a library's code is read for
    /// the project referencing that assembly; null for a document the debugger can give no text of and no Source Link maps.</summary>
    private static (string Kind, string Name, string Stamp, string Relative)? PlaceOf(DapSource source)
    {
        if (source.Path is not { Length: > 0 } document || (source.SourceReference is not > 0 && source.SourceLink is null))
        {
            return null;
        }
        string[] parts = document.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        string version = source.Checksums is [var sum, ..] ? sum.Checksum : document + "\n" + source.SourceLink;
        string stamp = FileNames.Hash(version, 16);
        if (source.SourceReference is > 0 && DecompiledDocuments.Of(document) is { } decompiled)
        {
            return ("Decompiled", FileNames.Safe(decompiled.Assembly), stamp, string.Join('/', decompiled.Below.Select(FileNames.Safe)));
        }
        string folder = source.Assembly is { Length: > 0 } assembly ? FileNames.Safe(assembly) : parts.Length > 1 ? FileNames.Safe(parts[^2]) : "Library";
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
        return Named(path, source);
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
            return Named(path, source);
        }
        try
        {
            string text = await session.DocumentTextAsync(reference).ConfigureAwait(false);
            LibrarySources.WriteWhole(path, System.Text.Encoding.UTF8.GetBytes(text));
            return Named(path, source);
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
            return (await BackgroundWork.Run(() => Named(path, source)), null);
        }
        Words? why = await SourceLink.DownloadAsync(url, path, Path.GetFileName(path), cancel);
        return why is null ? (await BackgroundWork.Run(() => Named(path, source)), null) : (null, why);
    }

    /// <summary>A document's file, with the document's name as its frame's source gives it kept beside it.</summary>
    private static string Named(string path, DapSource source)
    {
        string document = source.Path!;
        if (documents.TryGetValue(path, out string? known) && known == document)
        {
            return path;
        }
        documents[path] = document;
        try
        {
            string beside = path + NamedBeside;
            if (!File.Exists(beside) || File.ReadAllText(beside) != document)
            {
                LibrarySources.WriteWhole(beside, System.Text.Encoding.UTF8.GetBytes(document));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            IdeLog.Write(IdeLog.Debugger, $"{document}'s name was not kept beside {path}: {error.Message}");
        }
        return path;
    }

    /// <summary>The document a library's file kept here is of, as the library's symbols name it, which a breakpoint set in
    /// the file is asked for at, so it binds where the library's code is; null for any other file. Read once a run.</summary>
    public static string? DocumentOf(string path)
    {
        if (documents.TryGetValue(path, out string? known))
        {
            return known;
        }
        if (!Workspace.OpenDocument.Decompiled(path))
        {
            return null;
        }
        try
        {
            string beside = path + NamedBeside;
            return File.Exists(beside) && File.ReadAllText(beside) is { Length: > 0 } document ? documents[path] = document : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
