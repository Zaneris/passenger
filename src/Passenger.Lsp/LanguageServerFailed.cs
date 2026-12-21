using Passenger.Core;

namespace Passenger.Lsp;

/// <summary>The language server could not answer: none is running (yet, or any longer), it ended or was ended while the
/// request waited, or it refused the request or cancelled it. The one failure a caller catches of what it asks the
/// server; its own cancellation stays an <see cref="OperationCanceledException"/>, and a bug of its own (a null, an
/// argument out of range, an answer that does not read) is never one of these.</summary>
public sealed class LanguageServerFailed(Words reason, string? method = null, Exception? inner = null)
    : Exception(string.Concat(reason.English[..1].ToUpperInvariant(), reason.English[1..]), inner)
{
    /// <summary>Why, as a clause to follow what failed: "the language server stopped before it answered", in English.</summary>
    public string Reason => Why.English;

    /// <summary>Why, as a clause to follow what failed, in each reader's language.</summary>
    public Words Why { get; } = reason;

    /// <summary>Why, as a sentence of its own (the message in each reader's language).</summary>
    public Words Said => Why.Capitalized();

    /// <summary>The request that failed, when one was sent.</summary>
    public string? Method { get; } = method;

    /// <summary>Whether the server had ended, or was ended, so nothing answered: not a refusal of its own. One started again
    /// may answer.</summary>
    public bool Ended { get; init; }

    /// <summary>Whether another program took the port it was started to listen on before it listened there: one started
    /// again on another port may listen.</summary>
    public bool PortTaken { get; init; }

    /// <summary>Whether the server refused it as asked of a document it has since read again (LSP's ContentModified): what
    /// it gave for the document before, asked again of what it gives now, it may answer.</summary>
    public bool Outdated { get; init; }

    /// <summary>Whether the server cancelled it itself, as a change it took in made it stale: asked again once its code rests,
    /// it may answer. It has been asked again already where the texts it was asked of stand (<see
    /// cref="LanguageServer.RequestAsync"/>).</summary>
    public bool Cancelled { get; init; }

    /// <summary>Whether nothing went wrong: the server cancelled it itself, or was let go of while it waited, as its window
    /// closed. One nobody caught is no error of the IDE's to tell a person.</summary>
    public bool LetGo { get; init; }

    /// <summary>Whether the server holds the document in none of the workspaces Passenger's extension serves (a file in no
    /// project it loaded, a library's code), so none of the extension's handlers of a document answers for it until the
    /// server's projects load again.</summary>
    public bool InNoProject { get; init; }
}
