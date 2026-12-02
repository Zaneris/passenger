using System.Text.Json;
using Passenger.App.Theme;
using Passenger.Core;

namespace Passenger.App;

/// <summary>A theme file refused while it is read, its words kept (<see cref="IWordedFailure"/>): what the file does wrong,
/// said after its name, in the person's language where the window says it and in English to an agent and a log.</summary>
public sealed class ThemeRefusedException(Words why) : FormatException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A theme file's JSON read one way, Passenger's format (<see cref="ThemeFiles"/>) or VS Code's
/// (<see cref="VsCodeThemes"/>): held to <see cref="ThemeFiles.MostBytes"/>, a byte order mark passed over, read with its
/// reader's options, its root an object, then what the reader makes of it; else why it is refused whole, naming the file.
/// Pure.</summary>
public static class ThemeJson
{
    /// <summary>A file read: <paramref name="readAs"/> names the reader in what a refusal says ("format 1"), and
    /// <paramref name="shape"/> says what a file of it is, where it is no object; <paramref name="read"/> may refuse the file
    /// by throwing a <see cref="ThemeRefusedException"/> whose words follow its name.</summary>
    public static ThemeRead<T> Read<T>(Words file, ReadOnlyMemory<byte> bytes, JsonDocumentOptions options, Words readAs, Words? shape,
        Func<JsonElement, List<Words>, T> read) where T : class
    {
        if (bytes.Length > ThemeFiles.MostBytes)
        {
            return new ThemeRead<T>(null, ThemeWords.FileTooLarge(file, Sizes.Words(bytes.Length), Sizes.Words(ThemeFiles.MostBytes)), []);
        }
        List<Words> problems = [];
        try
        {
            // A byte order mark, as Windows' editors may save one, is no JSON of its own.
            ReadOnlyMemory<byte> text = bytes.Span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? bytes[3..] : bytes;
            using JsonDocument document = JsonDocument.Parse(text, options);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new ThemeRefusedException(shape is null ? ThemeWords.NoJsonObject : ThemeWords.NoJsonObjectShaped(shape));
            }
            return new ThemeRead<T>(read(document.RootElement, problems), null, problems);
        }
        catch (JsonException e)
        {
            return new ThemeRead<T>(null, ThemeWords.NotJson(file, readAs, SystemFailures.Of(e)), []);
        }
        catch (FormatException e)
        {
            return new ThemeRead<T>(null, ThemeWords.FileRefused(file, e is IWordedFailure worded ? worded.Why : Words.Verbatim(e.Message)), []);
        }
    }

    /// <summary>A value as the file writes it, cut short past 40 characters.</summary>
    public static string Shown(JsonElement value)
    {
        string raw = value.GetRawText();
        return raw.Length <= 40 ? raw : string.Concat(raw.AsSpan(0, 39), "…");
    }
}
