using System.Text.Json.Serialization;
using Passenger.Core;

namespace Passenger.Dap;

/// <summary>The protocol's Message: what an error's answer carries (its body's <c>error</c>), and Passenger's own beside each
/// field of an event or a body whose words a person reads (<see cref="DapBreakpoint.MessageWords"/>, …). <see cref="Format"/>
/// is the English said whole, which any client shows as it is and an agent reads, and the field beside it says it; the
/// rest is what the words say as <see cref="KeptWords"/> keeps them, a key of the debugger's resources
/// (<see cref="DebuggerWords"/>) with its arguments, which the IDE says again in the person's language (<see cref="Said"/>).
/// Words become one where they are given (an implicit conversion), so a field takes Words and never a string.</summary>
public sealed record DapMessage(int Id, string Format)
{
    /// <summary>The resources the words are a key of, by name; null for words said as written (a program's, a name).</summary>
    public string? Resources { get; init; }

    /// <summary>The words' key in their resources.</summary>
    public string? Key { get; init; }

    /// <summary>The words' arguments, each as words, a number, a moment or text.</summary>
    public IReadOnlyList<KeptArgument>? Arguments { get; init; }

    /// <summary>The words again, in each reader's language: the debugger's resources' key with its arguments, or the English
    /// as written where the key is not theirs (a client's own, or one this build does not carry).</summary>
    [JsonIgnore]
    public Words Said => Words.Of(new KeptWords(Format, Resources, Key, Arguments), typeof(DapMessage).Assembly);

    /// <summary>Words as the protocol carries them, numbered by their key as the protocol's Message is.</summary>
    public static DapMessage Of(Words words)
    {
        KeptWords kept = words.Keep();
        return new DapMessage(IdOf(kept.Key), kept.English) { Resources = kept.Resources, Key = kept.Key, Arguments = kept.Arguments };
    }

    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(words))]
    public static implicit operator DapMessage?(Words? words) => words is null ? null : Of(words);

    /// <summary>The protocol's number for a message, the same for a key in every run (its FNV-1a hash), none for words said as
    /// written.</summary>
    private static int IdOf(string? key)
    {
        if (key is null)
        {
            return 0;
        }
        uint hash = 2166136261;
        foreach (char c in key)
        {
            hash = (hash ^ c) * 16777619;
        }
        return (int)(hash & 0x7FFFFFFF);
    }
}

/// <summary>An error's answer's body: why the request failed, as the protocol's Message.</summary>
public sealed record DapErrorBody(DapMessage Error);

/// <summary>A failure of the debugger's own, its words kept (<see cref="IWordedFailure"/>): its message is their English, and
/// the answer to the request it ends carries them as words, so the window says them in the person's language.</summary>
public sealed class DebuggerException(Words why, Exception? inner = null) : InvalidOperationException(why.English, inner), IWordedFailure
{
    public Words Why { get; } = why;

    /// <summary>What a failure says, as words: a worded failure's own, a common failure of .NET's in Passenger's words
    /// (<see cref="SystemFailures"/>), else its message as written (the runtime's, the system's, a program's).</summary>
    public static Words Of(Exception failure) => SystemFailures.Of(failure);
}
