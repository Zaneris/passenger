using System.Text.Json;
using Passenger.Core;
using Passenger.Roslyn.Extension;

namespace Passenger.Lsp;

/// <summary>Passenger's own extension to Roslyn's server (Passenger.Roslyn.Extension, carried under roslyn-extension/
/// beside the app): the server loads it as it starts (its <c>--extension</c>), Passenger activates its message handlers
/// once the server has answered (<c>server/_vs_activateExtension</c>), and each question is a message to one of them about
/// a document (<c>textDocument/_vs_dispatchExtensionMessage</c>) or the solution
/// (<c>workspace/_vs_dispatchExtensionMessage</c>), answered with what it found or would change.</summary>
public static class RoslynExtension
{
    /// <summary>Where the app carries the extension.</summary>
    public static string Assembly => Path.Combine(AppContext.BaseDirectory, "roslyn-extension", "Passenger.Roslyn.Extension.dll");

    /// <summary>Activates the extension's handlers in a server that loaded it; null once every one Passenger sends to is
    /// there, else why not.</summary>
    internal static async Task<Words?> ActivateAsync(LanguageServer server, CancellationToken cancel)
    {
        if (!File.Exists(Assembly))
        {
            return LspWords.ExtensionMissing;
        }
        JsonElement answer = await server.RequestAsync<JsonElement>("server/_vs_activateExtension", new ActivateExtensionParams(Assembly), cancel).ConfigureAwait(false);
        if (Thrown(answer) is { } thrown)
        {
            return LspWords.ExtensionUnloaded(thrown);
        }
        HashSet<string> active = [.. Named(answer, "documentMessageHandlers"), .. Named(answer, "workspaceMessageHandlers")];
        string[] missing = [.. Handlers.All.Concat(HotReloadHandlers.All).Where(h => !active.Contains(h))];
        return missing.Length == 0 ? null : LspWords.HandlersMissing(string.Join(", ", missing.Select(m => m[(m.LastIndexOf('.') + 1)..])));

        static IEnumerable<string> Named(JsonElement answer, string kind) => JsonMembers.Texts(answer, kind);
    }

    /// <summary>A message to one of the extension's workspace handlers, about the solution the server has open, and its
    /// answer; a <see cref="LanguageServerFailed"/> when the server has no extension to ask, refuses, or the handler throws.</summary>
    internal static async Task<T> AskWorkspaceAsync<T>(LanguageServer server, string handler, object message, CancellationToken cancel)
    {
        if (server.ExtensionProblem is { } problem)
        {
            throw new LanguageServerFailed(problem, handler);
        }
        string text = JsonSerializer.Serialize(message, message.GetType());
        JsonElement answer = await server.RequestAsync<JsonElement>(LspMethods.DispatchExtensionMessage,
            new DispatchWorkspaceMessageParams(handler, text), cancel, about: handler).ConfigureAwait(false);
        return Answer<T>(answer, handler);
    }

    /// <summary>Texts a server gave in the language it speaks said in English (<see cref="Roslyn.Extension.Handlers.EnglishWords"/>),
    /// as Passenger's words reach an agent; as given from a server speaking English, or one that cannot say (no extension).</summary>
    public static async Task<IReadOnlyList<string>> EnglishAsync(LanguageServer server, IReadOnlyList<string> texts, CancellationToken cancel = default)
    {
        if (texts.Count == 0 || server.Locale == ServerLocales.English)
        {
            return texts;
        }
        try
        {
            return (await AskWorkspaceAsync<Roslyn.Extension.EnglishFound>(server, Roslyn.Extension.Handlers.EnglishWords, new Roslyn.Extension.EnglishAsked(texts), cancel)
                .ConfigureAwait(false)).Texts;
        }
        catch (LanguageServerFailed)
        {
            // A server without Passenger's extension, or one gone: its words as it gave them.
            return texts;
        }
    }

    /// <summary>A message to one of the extension's handlers about a document, and its answer; a
    /// <see cref="LanguageServerFailed"/> when the server has no extension to ask, refuses, or the handler throws.</summary>
    internal static async Task<T> AskAsync<T>(LanguageServer server, string handler, object message, TextDocumentIdentifier document, CancellationToken cancel)
    {
        if (server.ExtensionProblem is { } problem)
        {
            throw new LanguageServerFailed(problem, handler);
        }
        // The server reads and writes the message with System.Text.Json's own defaults, so it goes as the types name it.
        string text = JsonSerializer.Serialize(message, message.GetType());
        JsonElement answer;
        try
        {
            answer = await server.RequestAsync<JsonElement>(LspMethods.DispatchDocumentExtensionMessage,
                new DispatchExtensionMessageParams(handler, text, document), cancel, about: handler).ConfigureAwait(false);
        }
        catch (LanguageServerFailed failed) when (failed.Reason.Contains("No handler found", StringComparison.Ordinal))
        {
            // The handlers are the solution's: a file in no project the server loaded is in a workspace of its own.
            throw new LanguageServerFailed(LspWords.InNoProject, handler, failed) { InNoProject = true };
        }
        return Answer<T>(answer, handler);
    }

    /// <summary>A message to one of the extension's workspace handlers that nothing waits on (one sent as a session or a
    /// window ends): sent through <see cref="LanguageServer.Tell"/>, dropped when the server is gone.</summary>
    internal static void TellWorkspace(LanguageServer server, string handler, object message)
    {
        if (server.ExtensionProblem is null)
        {
            server.Tell(LspMethods.DispatchExtensionMessage, new DispatchWorkspaceMessageParams(handler, JsonSerializer.Serialize(message, message.GetType())));
        }
    }

    /// <summary>A handler's answer read from the server's reply, or the failure it carries.</summary>
    private static T Answer<T>(JsonElement answer, string handler)
    {
        if (Thrown(answer) is { } thrown)
        {
            throw new LanguageServerFailed(LspWords.ExtensionFailed(thrown), handler);
        }
        if (JsonMembers.Text(answer, "response") is not { Length: > 0 } json)
        {
            throw new LanguageServerFailed(LspWords.ExtensionNoAnswer, handler);
        }
        return JsonSerializer.Deserialize<T>(json) ?? throw new LanguageServerFailed(LspWords.ExtensionAnsweredNothing, handler);
    }

    /// <summary>A refactoring's changes as the protocol's workspace edit: each new file created, then each file's edits, in
    /// the text the server had when it answered (no version, so an open file's are carried through what was typed since), then
    /// each file it leaves nothing in deleted.</summary>
    public static JsonElement WorkspaceEdit(Refactored refactored, IReadOnlyList<string>? emptied = null)
    {
        List<object> changes = [];
        foreach (FileChange file in refactored.Changes)
        {
            string uri = DocumentUris.FromPath(file.Path);
            if (file.Created)
            {
                changes.Add(new { kind = "create", uri });
            }
            changes.Add(new
            {
                textDocument = new { uri },
                edits = file.Edits.Select(e => new LspTextEdit(new LspRange(new LspPosition(e.Start.Line, e.Start.Character), new LspPosition(e.End.Line, e.End.Character)), e.Text)),
            });
        }
        changes.AddRange((emptied ?? []).Select(static path => new { kind = "delete", uri = DocumentUris.FromPath(path) }));
        return JsonSerializer.SerializeToElement(new { documentChanges = changes }, Json.Options);
    }

    /// <summary>The message of an exception an answer carries, whichever way the server wrote it.</summary>
    private static string? Thrown(JsonElement answer)
    {
        if (JsonMembers.Value(answer, "extensionException") is not { ValueKind: not JsonValueKind.Null } thrown)
        {
            return null;
        }
        foreach (string name in new[] { "message", "Message" })
        {
            if (JsonMembers.Text(thrown, name) is { Length: > 0 } said)
            {
                return said;
            }
        }
        return thrown.ToString();
    }

    private sealed record ActivateExtensionParams(string AssemblyFilePath);

    /// <summary>A message to one of the extension's document handlers, by the handler's name, as the server is sent it.</summary>
    public sealed record DispatchExtensionMessageParams(string MessageName, string Message, TextDocumentIdentifier TextDocument);

    /// <summary>A message to one of the extension's workspace handlers, by the handler's name, as the server is sent it.</summary>
    public sealed record DispatchWorkspaceMessageParams(string MessageName, string Message);
}
