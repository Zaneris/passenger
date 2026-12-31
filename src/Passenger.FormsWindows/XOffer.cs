using System.Runtime.InteropServices;
using System.Text;
using Passenger.Win32;
using SkiaSharp;

namespace Passenger.FormsWindows;

/// <summary>What an X server's other programs may have of something dragged to them, by the names they ask for it by, those that say more first.</summary>
internal sealed class XOffer
{
    private static readonly string[] AsText = ["UTF8_STRING", "text/plain;charset=utf-8", "text/plain", "TEXT", "STRING"];

    /// <summary>Each made only once it is asked for, as a picture takes a while.</summary>
    private readonly List<(string Name, Lazy<byte[]> Bytes)> all = [];

    public XOffer(Clipped given)
    {
        if (given.Files is { Count: > 0 } files)
        {
            Add("text/uri-list", () => Encoding.ASCII.GetBytes(string.Concat(files.Select(file => $"{AddressOf(file)}\r\n"))));
        }
        foreach ((string name, byte[] bytes) in SystemFormats.OnX(given.Formats ?? []))
        {
            Add(name, () => bytes);
        }
        if (given.Text is { } text)
        {
            Array.ForEach(AsText, name => Add(name, () => (name == "STRING" ? Encoding.Latin1 : Encoding.UTF8).GetBytes(SystemClipboard.Outwards(text))));
        }
        if (given.Picture?.Copy() is { } picture)
        {
            Add("image/png", () =>
            {
                using SKData written = picture.Encode(SKEncodedImageFormat.Png, 100);
                return written.ToArray();
            });
        }

        void Add(string name, Func<byte[]> makes) => all.Add((name, new Lazy<byte[]>(makes)));
    }

    public IEnumerable<string> Names => all.Select(each => each.Name);

    public byte[]? Of(string name) => all.FirstOrDefault(each => each.Name == name).Bytes?.Value;

    /// <summary>A file's address, each part of its path as an address writes it.</summary>
    internal static string AddressOf(string path) => $"file://{string.Join('/', path.Split('/').Select(Uri.EscapeDataString))}";
}
