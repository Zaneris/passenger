using Passenger.Core;

namespace Passenger.Vcs;

/// <summary>A binary file's change since the last commit: its sizes there and now (null where it is not), and whether
/// its bytes are the same.</summary>
public sealed record BinaryChange(long? Before, long? After, bool Same)
{
    /// <summary>The change as git's diff says it, of a file by its name from the tree's top, and where it was for one renamed.</summary>
    public string Unified(string name, string? from = null) => Same ? "No changes"
        : $"Binary files {(Before is null ? "/dev/null" : $"a/{from ?? name}")} and {(After is null ? "/dev/null" : $"b/{name}")} differ";

    /// <summary>The change in a person's words, of a file by its name.</summary>
    public Words Said(string name) => (Before, After) switch
    {
        _ when Same => GitWords.BinarySame(Words.Verbatim(name)),
        (null, { } after) => GitWords.BinaryNew(Words.Verbatim(name), after),
        ({ } before, null) => GitWords.BinaryDeleted(Words.Verbatim(name), before),
        _ => GitWords.BinaryDiffers(Words.Verbatim(name), After ?? 0, Before ?? 0),
    };
}
