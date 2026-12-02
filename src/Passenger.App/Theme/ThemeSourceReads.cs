using Passenger.App.Theme;
using Passenger.Core;

namespace Passenger.App;

/// <summary>A theme or code colour scheme a source lists, as read: its path in the source, whether it colours the code alone,
/// and what reading it came to, with the bytes read where it reads.</summary>
public sealed record ListedTheme(ThemeSource Source, string Path, bool Code, ThemeRead<ThemeFile> Read, byte[]? Bytes)
{
    /// <summary>Its name as settings keep it, where it reads.</summary>
    public SourcedTheme? Named => Read.Read is { } file ? new SourcedTheme(Source.Name, file.Name) : null;
}

/// <summary>What reading a source came to: what it lists, or why it could not be read (its index refused or out of reach),
/// and what its index passed over.</summary>
public sealed record SourceRead(ThemeSource Source, Words? Refused, IReadOnlyList<ListedTheme> Listed, IReadOnlyList<Words> Problems);

/// <summary>Reads a theme source: its index, then every file it lists, each through <see cref="ThemeFiles"/> and held to the
/// most a file may be before it is read whole, from a folder or over <see cref="OutboundHttp"/> (a GitHub repository's raw
/// files at its default branch, or an address's), never a clone. Asked only when a person looks at a source's themes, picks
/// one or asks for a refresh. Called on any thread.</summary>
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
        (byte[]? bytes, Words? why) = await BytesAsync(reached, ThemeFiles.IndexFile, ThemeFiles.MostBytes, cancel);
        if (bytes is null)
        {
            return new SourceRead(source, why, [], []);
        }
        ThemeRead<ThemeIndex> index = ThemeFiles.ReadIndex(ThemeWords.FileOf(source.Shown, ThemeFiles.IndexFile), bytes);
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
                    return await FileAsync(source, reached, entry.p, entry.Item2, kinds, cancel);
                }
                finally
                {
                    turns.Release();
                }
            }));
        return new SourceRead(source, null, read, index.Problems);
    }

    /// <summary>One file a source lists, as <see cref="ReadAsync"/> reads it.</summary>
    public static async Task<ListedTheme> FileAsync(ThemeSource source, ThemeSource reached, string path, bool code,
        IReadOnlyDictionary<string, ThemeTokenKind> kinds, CancellationToken cancel)
    {
        (byte[]? bytes, Words? why) = await BytesAsync(reached, path, ThemeFiles.MostBytes, cancel);
        Words named = ThemeWords.FileOf(source.Shown, path);
        ThemeRead<ThemeFile> read = bytes is null ? new ThemeRead<ThemeFile>(null, why, [])
            : code ? ThemeFiles.ReadCodeColours(named, bytes, kinds) : ThemeFiles.ReadTheme(named, bytes, kinds);
        return new ListedTheme(source, path, code, read, read.Read is null ? null : bytes);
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
        (Dictionary<string, byte[]> images, Words? why) = await ThemeImages.ReadAsync(theme, image => BytesAsync(reached, ThemeImages.Beside(listed.Path, image), ThemeFiles.MostImageBytes, cancel));
        // A VS Code theme or file icon theme named as a file beside the theme's comes with it, as its pictures do.
        (Dictionary<string, byte[]> beside, Words? unread) = await VsCodeBases.BesideAsync(theme, file => BytesAsync(reached, ThemeImages.Beside(listed.Path, file), ThemeFiles.MostBytes, cancel));
        (Dictionary<string, byte[]> icons, Words? undrawn) = await VsCodeIconSets.BesideAsync(theme, file => BytesAsync(reached, ThemeImages.Beside(listed.Path, file), ThemeFiles.MostBytes, cancel));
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
