using Passenger.App.Theme;
using Passenger.Core;

namespace Passenger.App;

/// <summary>A theme or code colour scheme a source lists, as read: its path in the source, whether it colours the code alone,
/// and what reading it came to, with the bytes read where it reads.</summary>
public sealed record ListedTheme(ThemeSource Source, string Path, bool Code, ThemeRead<ThemeFile> Read, byte[]? Bytes)
{
    /// <summary>The copy of its source's history it was read from, where the main branch's is one this Passenger refuses;
    /// null for the main branch's own.</summary>
    public ThemeCopy? Copy { get; init; }

    /// <summary>Its name as settings keep it, where it reads.</summary>
    public SourcedTheme? Named => Read.Read is { } file ? new SourcedTheme(Source.Name, file.Name) : null;
}

/// <summary>What reading a source came to: what it lists, or why it could not be read (its index refused or out of reach),
/// and what its index passed over.</summary>
public sealed record SourceRead(ThemeSource Source, Words? Refused, IReadOnlyList<ListedTheme> Listed, IReadOnlyList<Words> Problems)
{
    /// <summary>The files it lists that this Passenger refuses and whose earlier copies could not be looked for in the
    /// source's history, said once for all of them with one reason (no git here, or why git could not read it).</summary>
    public IReadOnlyList<Words> HeldBack { get; init; } = [];
}

/// <summary>Reads a theme source: its index, then every file it lists, each through <see cref="ThemeFiles"/> and held to the
/// most a file may be before it is read whole, from a folder or over <see cref="OutboundHttp"/> (a GitHub repository's raw
/// files at its default branch, or an address's); one this Passenger refuses, alone, taken from the newest older copy in
/// the source's git history it reads (<see cref="ThemeHistory"/>), the one read that clones. Asked only when a person looks
/// at a source's themes, picks one or asks for a refresh. Called on any thread.</summary>
public static class ThemeSourceReads
{
    /// <summary>How long a source's host is waited for, for each file.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    /// <summary>The most files of one source read at once.</summary>
    private const int AtOnce = 4;

    private static readonly HttpClient Http = OutboundHttp.Client(Limit, most: ThemeFiles.MostBytes);

    /// <summary>A source's index and every file it lists, its tokens read against <paramref name="kinds"/>.</summary>
    public static async Task<SourceRead> ReadAsync(ThemeSource source, IReadOnlyDictionary<string, ThemeTokenKind> kinds, CancellationToken cancel)
    {
        ThemeSource reached;
        try
        {
            reached = source.Reached;
        }
        catch (ThemeRefusedException error)
        {
            return new SourceRead(source, error.Why, [], []);
        }
        ThemeHistory history = new(source);
        (ThemeRead<ThemeIndex>? index, Words? why) = await IndexAsync(source, reached, history, cancel);
        if (index is null)
        {
            return new SourceRead(source, why, [], []);
        }
        if (index.Read is not { } listed)
        {
            return new SourceRead(source, index.Refused, [], index.Problems);
        }
        using SemaphoreSlim turns = new(AtOnce);
        ListedTheme[] read = await Task.WhenAll(listed.Themes.Select(p => (p, false)).Concat(listed.CodeColours.Select(p => (p, true)))
            .Select(async entry =>
            {
                await turns.WaitAsync(cancel);
                try
                {
                    return await FileAsync(source, reached, entry.p, entry.Item2, kinds, history, cancel);
                }
                finally
                {
                    turns.Release();
                }
            }));
        // Files held back for one reason are said once, their own refusals each the same.
        IReadOnlyDictionary<string, Words?> held = history.HeldBack;
        return new SourceRead(source, null, [.. read.Select(l => held.ContainsKey(l.Path) ? l with { Read = l.Read with { Refused = null } } : l)], index.Problems)
        {
            HeldBack = [.. read.Where(l => held.ContainsKey(l.Path)).GroupBy(l => held[l.Path]?.English).Select(files => held[files.First().Path] is { } unread
                ? ThemeWords.FilesHistoryUnread(files.Count(), source.Shown, unread)
                : ThemeWords.FilesNeedGit(files.Count(), source.Shown))],
        };
    }

    /// <summary>A source's index, one this Passenger refuses taken from its history as a file it lists is; null with why
    /// where it could not be read.</summary>
    public static async Task<(ThemeRead<ThemeIndex>? Index, Words? Why)> IndexAsync(ThemeSource source, ThemeSource reached, ThemeHistory history, CancellationToken cancel)
    {
        (byte[]? bytes, Words? why) = await BytesAsync(reached, ThemeFiles.IndexFile, ThemeFiles.MostBytes, cancel);
        if (bytes is null)
        {
            return (null, why);
        }
        Words named = ThemeWords.FileOf(source.Shown, ThemeFiles.IndexFile);
        ThemeRead<ThemeIndex> index = ThemeFiles.ReadIndex(named, bytes);
        if (index.Refused is not { } refused)
        {
            return (index, null);
        }
        ThemeRead<ThemeIndex> older = (await history.OlderAsync(ThemeFiles.IndexFile, refused, earlier => ThemeFiles.ReadIndex(named, earlier), cancel)).Read;
        return (history.HeldBack.TryGetValue(ThemeFiles.IndexFile, out Words? unread)
            ? older with { Refused = unread is null ? ThemeWords.IndexNeedsGit : ThemeWords.IndexHistoryUnread(unread) } : older, null);
    }

    /// <summary>One file a source lists, as <see cref="ReadAsync"/> reads it, one refused looked for in its history.</summary>
    public static async Task<ListedTheme> FileAsync(ThemeSource source, ThemeSource reached, string path, bool code,
        IReadOnlyDictionary<string, ThemeTokenKind> kinds, ThemeHistory history, CancellationToken cancel)
    {
        (byte[]? bytes, Words? why) = await BytesAsync(reached, path, ThemeFiles.MostBytes, cancel);
        Words named = ThemeWords.FileOf(source.Shown, path);
        ThemeRead<ThemeFile> Read(byte[] given) => code ? ThemeFiles.ReadCodeColours(named, given, kinds) : ThemeFiles.ReadTheme(named, given, kinds);
        ThemeRead<ThemeFile> read = bytes is null ? new ThemeRead<ThemeFile>(null, why, []) : Read(bytes);
        ThemeCopy? copy = null;
        if (bytes is not null && read.Refused is { } refused)
        {
            (read, bytes, copy) = await history.OlderAsync(path, refused, Read, cancel);
        }
        return new ListedTheme(source, path, code, read, read.Read is null ? null : bytes) { Copy = copy };
    }

    /// <summary>A file of a source by its path there, at most <paramref name="most"/> bytes (a theme file's, or later an
    /// image's own limit), or why not, naming it.</summary>
    public static async Task<(byte[]? Bytes, Words? Why)> BytesAsync(ThemeSource source, string path, long most, CancellationToken cancel)
    {
        if (source.Kind == ThemeSourceKind.Folder)
        {
            return await BackgroundWork.Run(() => FromFolder(source.Name, path, most), cancel);
        }
        if (source.Place is not { } place)
        {
            return (null, ThemeWords.KeptWhere(source.Shown));
        }
        Uri address = new(new Uri(place), path);
        Words missing = source.Kind == ThemeSourceKind.GitHub ? ThemeWords.RepositoryLacks(source.Shown, path, address.ToString())
            : ThemeWords.AddressLacks(source.Shown, path, address.ToString());
        return await OutboundHttp.ReadAsync(Http, address, most, ThemeWords.FileOf(source.Shown, path), missing, cancel);
    }

    private static (byte[]? Bytes, Words? Why) FromFolder(string folder, string path, long most)
    {
        string file = System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, path.Replace('/', System.IO.Path.DirectorySeparatorChar)));
        if (!PathNames.IsUnder(file, folder))
        {
            return (null, ThemeWords.NotInside(path, folder));
        }
        try
        {
            FileInfo info = new(file);
            if (!Directory.Exists(folder))
            {
                return (null, ThemeWords.NoFolderHere(folder));
            }
            if (!info.Exists)
            {
                return (null, ThemeWords.FolderLacks(folder, path));
            }
            if (info.Length > most)
            {
                return (null, ThemeWords.FileTooLargeToRead(file, Sizes.Words(info.Length), Sizes.Words(most)));
            }
            using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Streams.Bounded(stream, most) is { } bytes ? (bytes, null) : (null, ThemeWords.FilePastMost(file, Sizes.Words(most)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (null, ThemeWords.Unread(file, RefusedException.Of(error)));
        }
    }

    /// <summary>Every picture a theme a source lists names, each read beside its file there and checked, and the VS Code theme
    /// it names as a file beside it with the files that includes, or why not.</summary>
    public static async Task<(Dictionary<string, byte[]> Images, Words? Why)> ImagesAsync(ListedTheme listed, ThemeSource reached, CancellationToken cancel)
    {
        if (listed.Read.Read is not { } theme)
        {
            return ([], null);
        }
        // An older copy's files beside it as they stood with it.
        Task<(byte[]? Bytes, Words? Why)> Beside(string file, long most) => listed.Copy is { } copy
            ? copy.BytesAsync(ThemeImages.Beside(listed.Path, file), most, cancel)
            : BytesAsync(reached, ThemeImages.Beside(listed.Path, file), most, cancel);
        (Dictionary<string, byte[]> images, Words? why) = await ThemeImages.ReadAsync(theme, image => Beside(image, ThemeFiles.MostImageBytes));
        // A VS Code theme or file icon theme named as a file beside the theme's comes with it, as its pictures do.
        (Dictionary<string, byte[]> beside, Words? unread) = await VsCodeBases.BesideAsync(theme, file => Beside(file, ThemeFiles.MostBytes));
        (Dictionary<string, byte[]> icons, Words? undrawn) = await VsCodeIconSets.BesideAsync(theme, file => Beside(file, ThemeFiles.MostBytes));
        foreach ((string path, byte[] bytes) in beside.Concat(icons))
        {
            images[path] = bytes;
        }
        return (images, why ?? unread ?? undrawn);
    }

    /// <summary>A picture beside a file named by the person, by its path there.</summary>
    public static (byte[]? Bytes, Words? Why) BesideFile(string file, string image) =>
        System.IO.Path.GetDirectoryName(file) is { } folder ? FromFolder(folder, image, ThemeFiles.MostImageBytes) : (null, ThemeWords.NoFile(file));

    /// <summary>A file named by the person, as <see cref="FromFolder"/> reads one a source lists: at most a theme file's
    /// bytes, or <paramref name="most"/>.</summary>
    public static (byte[]? Bytes, Words? Why) FromFile(string file, long most = ThemeFiles.MostBytes) =>
        System.IO.Path.GetDirectoryName(file) is { } folder ? FromFolder(folder, System.IO.Path.GetFileName(file), most) : (null, ThemeWords.NoFile(file));
}
