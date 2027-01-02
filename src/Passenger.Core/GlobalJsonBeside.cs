using System.Text.Json;
using System.Text.Json.Nodes;

namespace Passenger.Core;

/// <summary>A folder's global.json beside a file of Passenger's own that stands for its solution or projects: the dotnet that
/// Roslyn's server restores one with works in that file's folder, where the SDK the person's folder asks for is not said.</summary>
public static class GlobalJsonBeside
{
    private const string Name = "global.json";

    /// <summary>Writes into <paramref name="beside"/> the global.json that stands over <paramref name="folder"/>, by
    /// <paramref name="write"/> where it isn't there as it has to be; one from before goes where none does. Off the window's thread.</summary>
    public static void Bring(string folder, string beside, Action<string, string> write)
    {
        string there = Path.Combine(beside, Name);
        string? over = FoldersUp.From(folder).Select(at => FoldersUp.Found(at, Name)).FirstOrDefault(found => found is not null && File.Exists(found));
        if (over is null)
        {
            File.Delete(there);
            return;
        }
        string text = From(File.ReadAllText(over), Path.GetDirectoryName(over)!);
        if (!File.Exists(there) || File.ReadAllText(there) != text)
        {
            write(there, text);
        }
    }

    /// <summary>A global.json's text with the installations it names by where it lies (sdk.paths) named whole; one that doesn't read
    /// stays as it is, for dotnet to say so.</summary>
    internal static string From(string text, string folder)
    {
        try
        {
            if (JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }) is not JsonObject read
                || read["sdk"] is not JsonObject sdk || sdk["paths"] is not JsonArray paths)
            {
                return text;
            }
            for (int i = 0; i < paths.Count; i++)
            {
                if (paths[i] is JsonValue value && value.TryGetValue(out string? path) && path != "$host$")
                {
                    paths[i] = Path.GetFullPath(path, folder);
                }
            }
            return read.ToJsonString();
        }
        catch (JsonException)
        {
            return text;
        }
    }
}
