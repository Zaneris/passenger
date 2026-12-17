using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Passenger.Core;
using Passenger.Packages;
using SkiaSharp;

namespace Passenger.App.ToolWindows;

/// <summary>Icons for one NuGet window. Each icon is asked once, when a row first shows its package. The bytes come from the
/// package cache when a project has the package, or from a feed that listed the package. Reads run off the window's thread,
/// at most <see cref="AtOnce"/> at a time. The last row asked is read first. The file is untrusted. Only a PNG or a JPEG
/// inside the <see cref="PackageIconFiles"/> limits is decoded. A failure or a rejected file does not replace the window's package icon.</summary>
public sealed class PackageIcons
{
    /// <summary>The most icons read at once. A list of feed packages opens no more connections than this.</summary>
    public const int AtOnce = 4;

    private readonly Func<IPackageFeed?> feed;
    private readonly Func<string?> folder;
    private readonly PackagePlaces places = new();

    /// <summary>The answers that are read. The value is null when the package has no icon.</summary>
    private readonly Dictionary<Key, Bitmap?> known = new(new Keys());

    /// <summary>The rows whose icons wait for a read. The last row is read first.</summary>
    private readonly List<PackageRow> wanted = [];

    /// <summary>The packages asked and not yet answered. Each one has a row in <see cref="wanted"/> or a read that runs.</summary>
    private readonly HashSet<Key> reading = new(new Keys());

    /// <summary>The packages whose icon the package cache did not have, with no feed to ask. A restore can add the file, so
    /// they are asked again after <see cref="Listed"/>.</summary>
    private readonly HashSet<Key> unrestored = new(new Keys());

    private CancellationTokenSource leaving = new();
    private (string Folder, Task<string?> Cache)? cache;

    /// <param name="feed">The feed where packages are searched. It is read when an icon is read.</param>
    /// <param name="folder">The folder NuGet's configuration is read from. Its package cache holds the projects' packages.</param>
    public PackageIcons(Func<IPackageFeed?> feed, Func<string?> folder)
    {
        this.feed = feed;
        this.folder = folder;
    }

    /// <summary>Raised on the window's thread when a package icon arrives. The argument is the package id.</summary>
    public event EventHandler<string>? Landed;

    /// <summary>The icon for a package a row lists, after the icon arrives. Null until then, and null when the package has no icon.
    /// The first call for a package asks for the icon. Later calls only look.</summary>
    public Bitmap? Of(PackageRow row)
    {
        UiThread.Check();
        Key key = new(row.Id, row.Version);
        if (known.TryGetValue(key, out Bitmap? picture))
        {
            return picture;
        }
        if (!unrestored.Contains(key) && reading.Add(key))
        {
            wanted.Add(row);
            Begin();
        }
        return null;
    }

    /// <summary>The icon for a package a row lists, when that icon is already stored. This call does not ask for the icon.
    /// <see cref="Landed"/> listeners use it, including a row that is no longer on screen.</summary>
    public Bitmap? Known(PackageRow row) => known.GetValueOrDefault(new Key(row.Id, row.Version));

    /// <summary>The packages are listed again. An icon the package cache did not have is asked again the next time its row is shown,
    /// because a restore can add the file. The cache path is read again, because a nuget.config can name another cache.</summary>
    public void Listed()
    {
        UiThread.Check();
        cache = null;
        unrestored.Clear();
    }

    /// <summary>The window leaves its folder. Every stored icon is released. A read that is still running is discarded when it finishes.</summary>
    public void Forget()
    {
        UiThread.Check();
        leaving.Cancel();
        leaving = new CancellationTokenSource();
        known.Clear();
        wanted.Clear();
        reading.Clear();
        unrestored.Clear();
        cache = null;
    }

    private void Begin()
    {
        // Each row that waits has its package in reading, so the difference is the count of reads that run.
        while (wanted.Count > 0 && reading.Count - wanted.Count < AtOnce)
        {
            PackageRow row = wanted[^1];
            wanted.RemoveAt(wanted.Count - 1);
            IdeErrors.Observe(TakeAsync(row, leaving.Token));
        }
    }

    /// <summary>Reads one row's icon and stores the result. The result is discarded when the folder was left during the read.
    /// A read that fails also gives its place to the next row.</summary>
    private async Task TakeAsync(PackageRow row, CancellationToken cancel)
    {
        Key key = new(row.Id, row.Version);
        IPackageFeed? asked = null;
        Bitmap? read = null;
        try
        {
            asked = row.Feeds.Count > 0 ? feed() : null;
            Task<string?> packages = CacheOf(folder());
            read = await BackgroundWork.Run(() => ReadAsync(row, packages, asked, cancel), cancel);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            return;
        }
        finally
        {
            if (!cancel.IsCancellationRequested)
            {
                reading.Remove(key);
                if (read is null && asked is null)
                {
                    unrestored.Add(key);
                }
                else
                {
                    known[key] = read;
                }
                Begin();
            }
        }
        if (read is not null && !cancel.IsCancellationRequested)
        {
            Landed?.Invoke(this, row.Id);
        }
    }

    /// <summary>The package cache of a folder's restores. It is found once and kept until the packages are listed again.</summary>
    private Task<string?> CacheOf(string? folder)
    {
        if (folder is not { Length: > 0 })
        {
            return Task.FromResult<string?>(null);
        }
        if (cache is not { } found || found.Folder != folder)
        {
            cache = found = (folder, BackgroundWork.Run(() => places.CacheOf(folder)));
        }
        return found.Cache;
    }

    /// <summary>A row's icon. The file comes from the package cache when a project has that version, or from a feed that listed
    /// the package. The file is then decoded. Null when there is no file, when the feed does not answer, or when the file is not a picture.</summary>
    private static async Task<Bitmap?> ReadAsync(PackageRow row, Task<string?> packages, IPackageFeed? feed, CancellationToken cancel)
    {
        try
        {
            byte[]? file = row.AuditedVersions.FirstOrDefault() is { } first && await packages is { } cache ? PackageIconFiles.InCache(cache, row.Id, first) : null;
            if (file is null && feed is not null)
            {
                file = feed is FeedSet set ? await set.IconAsync(row.Id, row.Version, row.Feeds, cancel) : await feed.IconAsync(row.Id, row.Version, cancel);
            }
            return file is null ? null : Decoded(file);
        }
        catch (Exception failed) when (FeedSet.IsFeedFailure(failed))
        {
            return null;
        }
    }

    /// <summary>The picture the window draws for an icon file, at the size <see cref="PackageIconFiles.Kept"/> returns. Null when
    /// the file is not a PNG or a JPEG, when a side is too large, or when the decode does not finish.</summary>
    private static Bitmap? Decoded(byte[] file)
    {
        if (!PackageIconFiles.IsPicture(file))
        {
            return null;
        }
        try
        {
            using MemoryStream stream = new(file, writable: false);
            using SKCodec? codec = SKCodec.Create(stream);
            if (codec is null || PackageIconFiles.Kept(codec.Info.Width, codec.Info.Height) is not { } kept)
            {
                return null;
            }
            SKImageInfo info = new(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using SKBitmap read = new(info);
            return codec.GetPixels(info, read.GetPixels()) == SKCodecResult.Success ? Scaled(read, kept.Width, kept.Height) : null;
        }
        catch (Exception unread) when (unread is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Decoded pixels in a bitmap of the kept size. Null when Skia does not scale them.</summary>
    private static Bitmap? Scaled(SKBitmap read, int width, int height)
    {
        WriteableBitmap picture = new(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (ILockedFramebuffer frame = picture.Lock())
        {
            using SKPixmap kept = new(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul), frame.Address, frame.RowBytes);
            if (read.ScalePixels(kept, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)))
            {
                return picture;
            }
        }
        picture.Dispose();
        return null;
    }

    /// <summary>A package as a row lists it. The key is the id and the version the row shows. NuGet's comparison is used for both.</summary>
    private readonly record struct Key(string Id, string Version);

    private sealed class Keys : IEqualityComparer<Key>
    {
        public bool Equals(Key one, Key other) =>
            StringComparer.OrdinalIgnoreCase.Equals(one.Id, other.Id) && StringComparer.OrdinalIgnoreCase.Equals(one.Version, other.Version);

        public int GetHashCode(Key key) => HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(key.Id), StringComparer.OrdinalIgnoreCase.GetHashCode(key.Version));
    }
}
