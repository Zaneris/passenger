using Passenger.Lsp;

namespace Passenger.App.Web;

/// <summary>The settings a project's TypeScript 7 runs its own server by (<see cref="ProjectTypeScript.Native"/>), the
/// <c>js/ts</c> section it reads for scripts of either language: a name renamed where it is declared and everywhere it is
/// used, an import's never aliased; completion offering what other modules export, writing their imports; no type package
/// fetched from npm behind the person's back; and what it writes (a quick fix's members) indented as the file it writes in.
/// Its server keeps one layout for every file, so the file a request may write in tells its own first
/// (<see cref="LspDocument.Laying"/>), the settings sent whole, as the server takes them in place of those before. Any thread.</summary>
internal sealed class NativeTypeScriptSettings
{
    /// <summary>The section TypeScript 7's server reads for TypeScript's and JavaScript's files alike.</summary>
    private const string Section = "js/ts";

    private readonly SemaphoreSlim telling = new(1, 1);

    /// <summary>A file's layout as the server is told it: its indent's width, and whether it is spaces.</summary>
    private sealed record Layout(int Size, bool Spaces);

    /// <summary>The layout the server was last told; null before any file told it.</summary>
    private Layout? told;

    /// <summary>What the server's <c>workspace/configuration</c> is answered for a section: <c>js/ts</c>'s settings with the
    /// layout last told; the rest it asks (typescript, javascript, editor) left to their defaults.</summary>
    public object? Answer(string? section) => section == Section ? Settings(Volatile.Read(ref told)) : null;

    /// <summary>Tells the server a file's layout, unless it is the one it was last told, before what follows asks it anything.</summary>
    public async Task TellAsync(LanguageServer server, FormattingOptions laid, CancellationToken cancel)
    {
        Layout layout = new(laid.TabSize, laid.InsertSpaces);
        await telling.WaitAsync(cancel);
        try
        {
            if (layout == told)
            {
                return;
            }
            // Kept first, so an answer to the server's own asking made meanwhile is what it is told.
            Volatile.Write(ref told, layout);
            await server.NotifyAsync(LspMethods.DidChangeConfiguration, new { settings = new Dictionary<string, object> { [Section] = Settings(layout) } });
        }
        finally
        {
            telling.Release();
        }
    }

    private static Dictionary<string, object> Settings(Layout? layout)
    {
        Dictionary<string, object> settings = new()
        {
            ["preferences"] = new { useAliasesForRenames = false },
            ["suggest"] = new { autoImports = true, includeCompletionsForImportStatements = true },
            ["tsserver"] = new { automaticTypeAcquisition = new { enabled = false } },
        };
        if (layout is not null)
        {
            settings["format"] = new { tabSize = layout.Size, indentSize = layout.Size, convertTabsToSpaces = layout.Spaces };
        }
        return settings;
    }
}
