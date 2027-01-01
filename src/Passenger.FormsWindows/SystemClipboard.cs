using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Passenger.Win32;
using SkiaSharp;

namespace Passenger.FormsWindows;

/// <summary>What was read from the clipboard, once it is. Another program that has it and doesn't answer is waited for a moment, and what it says after that
/// is nobody's.</summary>
internal sealed class ClipRead
{
    private static readonly TimeSpan AMoment = TimeSpan.FromSeconds(2);

    private readonly ManualResetEventSlim done = new();
    private (bool IsOurs, Clipped? Now) read;

    public void Is(bool isOurs, Clipped? now)
    {
        read = (isOurs, now);
        done.Set();
    }

    public (bool IsOurs, Clipped? Now) Wait() => done.Wait(AMoment) ? read : (false, null);
}

/// <summary>The system's clipboard for a program's windows: its text, a picture, files and other formats, both ways. All of it belongs to the windows' thread; what is asked
/// is done one after the other.</summary>
internal sealed class SystemClipboard
{
    private Task last = Task.CompletedTask;

    /// <summary>What stands there for a copy that holds nothing for others, by a name that says nothing to them.</summary>
    private static readonly DataFormat<byte[]> Ours = DataFormat.CreateBytesApplicationFormat("windows-forms-own");

    /// <summary>What the program put there last.</summary>
    private DataTransfer? put;

    public void Put(TopLevel? owner, Clipped? given) => Unawaited.Observe(last = PutAsync(last, owner, given));

    public void Read(TopLevel? owner, ClipRead into, bool textAlone) => Unawaited.Observe(ReadAsync(owner, into, textAlone));

    private async Task PutAsync(Task before, TopLevel? owner, Clipped? given)
    {
        await before.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        if (owner?.Clipboard is not { } clipboard)
        {
            return;
        }
        put = null;
        if (given is not null)
        {
            DataTransfer made = await MadeAsync(owner, given);
            if (made.Items.Count == 0)
            {
                // Nothing another program could take, as an app's own objects: what the system has is still the app's own until something else is put there.
                DataTransferItem mark = new();
                mark.Set(Ours, [1]);
                made.Add(mark);
            }
            await clipboard.SetDataAsync(made);
            put = made;
            return;
        }
        await clipboard.ClearAsync();
    }

    /// <summary>A program's text for others here, whose lines end in a line feed alone, and theirs for the program, whose own end as Windows' do.</summary>
    internal static string Outwards(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string? Inwards(string? text) => text is null ? null : Outwards(text).Replace("\n", "\r\n", StringComparison.Ordinal);

    /// <summary>Text, a picture and the other formats are ways to have one thing; each file is a thing of its own.</summary>
    internal static async Task<DataTransfer> MadeAsync(TopLevel owner, Clipped given)
    {
        DataTransfer made = new();
        if (given.Text is not null || given.Picture is not null || given.Formats is not null)
        {
            DataTransferItem one = new();
            // Those that say more come first, as some programs take the first they know.
            SystemFormats.Give(one, given.Formats ?? []);
            if (given.Text is { } text)
            {
                one.SetText(Outwards(text));
            }
            if (given.Picture is { } picture)
            {
                using SKData written = picture.Encode(SKEncodedImageFormat.Png, 100);
                using Stream stream = written.AsStream();
                one.SetBitmap(new Bitmap(stream));
            }
            made.Add(one);
        }
        foreach (string file in given.Files ?? [])
        {
            IStorageItem? found = Directory.Exists(file) ? await owner.StorageProvider.TryGetFolderFromPathAsync(file) : await owner.StorageProvider.TryGetFileFromPathAsync(file);
            if (found is not null)
            {
                made.Add(DataTransferItem.CreateFile(found));
            }
        }
        return made;
    }

    /// <summary>What is dragged from another program: files or text with its other formats, and a picture where there is neither.</summary>
    internal static Clipped Of(IDataTransfer given)
    {
        (string? text, IReadOnlyList<string>? files) = (given.TryGetText(), PathsOf(given.TryGetFiles()));
        ClippedFormat[] formats = [.. SystemFormats.Among(given.Formats).Select(each => SystemFormats.Read(each.Name, each.IsKnown, given.TryGetValue(each.Here))).OfType<ClippedFormat>()];
        return new Clipped(Inwards(text), text is null && files is null ? Drawn(given.TryGetBitmap()) : null, files, formats.Length > 0 ? formats : null);
    }

    private static async Task<IReadOnlyList<ClippedFormat>?> FormatsAsync(IClipboard clipboard)
    {
        List<ClippedFormat> all = [];
        foreach ((string name, DataFormat<byte[]> here, bool isKnown) in SystemFormats.Among(await clipboard.GetDataFormatsAsync()))
        {
            if (SystemFormats.Read(name, isKnown, await clipboard.TryGetValueAsync(here)) is { } read)
            {
                all.Add(read);
            }
        }
        return all.Count > 0 ? all : null;
    }

    private async Task ReadAsync(TopLevel? owner, ClipRead into, bool textAlone)
    {
        (bool isOurs, Clipped? now) = (false, null);
        try
        {
            await last.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
            if (owner?.Clipboard is not { } clipboard)
            {
                return;
            }
            isOurs = put is not null && ReferenceEquals(await clipboard.TryGetInProcessDataAsync(), put);
            if (!isOurs)
            {
                string? text = Inwards(await clipboard.TryGetTextAsync());
                now = textAlone ? new Clipped(text) : new Clipped(text, await PictureAsync(clipboard), await FilesAsync(clipboard), await FormatsAsync(clipboard));
            }
        }
        finally
        {
            into.Is(isOurs, now);
        }
    }

    private static async Task<SKBitmap?> PictureAsync(IClipboard clipboard)
    {
        // It may be the very one the clipboard has, so it is not let go of here.
        return Drawn(await clipboard.TryGetBitmapAsync());
    }

    private static SKBitmap? Drawn(Bitmap? picture)
    {
        if (picture is null)
        {
            return null;
        }
        using MemoryStream written = new();
        picture.Save(written, new PngBitmapEncoderOptions());
        return SKBitmap.Decode(written.ToArray());
    }

    private static async Task<IReadOnlyList<string>?> FilesAsync(IClipboard clipboard)
    {
        return PathsOf(await clipboard.TryGetFilesAsync());
    }

    private static IReadOnlyList<string>? PathsOf(IStorageItem[]? files)
    {
        string[] paths = [.. (files ?? []).Select(file => file.TryGetLocalPath()).OfType<string>()];
        return paths.Length == 0 ? null : paths;
    }
}
