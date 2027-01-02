using System.Text.Json;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Xaml.Metadata;

namespace Passenger.App.CSharp;

/// <summary>The C# that stands within a page's or a view's markup as it was read, asked of the language server as a XAML page's x:Code is
/// (<see cref="Roslyn.Extension.XamlCode"/>): each question null or empty where the server hasn't loaded, or names nothing.</summary>
internal sealed record ServedCode(string Path, string Text, Roslyn.Extension.XamlCode Code)
{
    /// <summary>Whether a place is in the C# the server is asked of.</summary>
    public bool Holds(int offset) => Code.Blocks.Any(b => b.WrittenOf[0] <= offset && offset <= b.WrittenOf[^1]);

    private static RoslynSession? Server(AssistContext context) => context.CSharp?.Session is { IsLoaded: true } session ? session : null;

    private static async Task<T?> AskedAsync<T>(Func<Task<T?>> ask) where T : class
    {
        try
        {
            return await ask();
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    /// <summary>What the server completes at a place, as a list of the language's own.</summary>
    public async Task<CodeCompletion.Completion?> CompleteAsync(AssistContext context, LanguageAssist owner, int caret, CancellationToken cancel) =>
        Holds(caret) && Server(context) is { } server && await AskedAsync(() => server.XamlCodeCompletionAsync(Path, Text, Code, caret, cancel)) is { Items.Count: > 0 } found
            ? new CodeCompletion.Completion([.. found.Items.Select(i => new CompletionItem { Label = i.Label, Kind = XamlAssist.KindOfTag(i.Kind), Said = i.Detail, SortText = i.Sort, InsertText = i.Insert })],
                found.Start, [], false) { Own = owner } : null;

    public async Task<SignatureHelp?> SignaturesAsync(AssistContext context, int offset, bool asked, CancellationToken cancel) =>
        Holds(offset) && Server(context) is { } server ? await AskedAsync(() => server.XamlCodeSignaturesAsync(Path, Text, Code, offset, asked, cancel)) : null;

    public async Task<Hover?> CardAsync(AssistContext context, int offset) =>
        Holds(offset) && Server(context) is { } server && await AskedAsync(() => server.XamlCodeHoverAsync(Path, Text, Code, offset)) is { } card
            ? new Hover { Contents = JsonSerializer.SerializeToElement(new { kind = "markdown", value = card }) } : null;

    /// <summary>The symbol a place names, and where its name starts there.</summary>
    public async Task<(Roslyn.Extension.NamedSymbol Named, int Start)?> SymbolAsync(AssistContext context, int offset) =>
        Holds(offset) && Server(context) is { } server && await AskedAsync(() => server.XamlCodeSymbolAsync(Path, Text, Code, offset)) is { } named
            ? (named, TextNavigation.WordAt(TextSnapshot.From(Text), offset).Start) : null;

    /// <summary>What a place names of the folder's C# or of the file's own, where its name starts and where it is declared; null for what it
    /// doesn't.</summary>
    public async Task<(string Name, int Start, SourcePlace Declared)?> NamedAsync(AssistContext context, int offset) =>
        await SymbolAsync(context, offset) is ({ Path: { } path, At: { } at } named, int start) && (PathNames.Same(path, Path) || Languages.Language.ForPath(path) == Languages.Language.CSharp)
            ? (named.Name, start, new SourcePlace(PathNames.Canonical(path), at.Line, at.Character)) : null;

    /// <summary>Where a symbol is declared: in the folder's C#, or a library's type or member; else why nowhere.</summary>
    /// <param name="library">Where a library's type or member the project knows is; null where that isn't known.</param>
    public static async Task<Declared> DeclaredAsync(AssistContext context, Roslyn.Extension.NamedSymbol named, Func<Task<((string Path, TextPosition Position)? Place, Words? Said)>>? library)
    {
        (string Path, TextPosition Position)? place = null;
        Words? said = AssistWords.DeclaredOutsideCode(Words.Verbatim(named.Shown));
        if (named is { Path: { } path, At: { } at })
        {
            string canonical = PathNames.Canonical(path);
            place = (canonical, ServerPlaces.PositionOf(context.Editors, canonical, new LspPosition(at.Line, at.Character)));
        }
        else if (library is not null)
        {
            (place, said) = await library();
        }
        return place is { } reached ? new Declared(Declared.Served([reached], ServerPlaces.Texts(context.Editors)), Refusals.NoDeclaration) : new Declared([], said ?? Refusals.NoDeclaration);
    }

    /// <summary>Where the code names a symbol, by its documentation id.</summary>
    public async Task<IReadOnlyList<TextRange>> UsesAsync(RoslynSession? server, string id) =>
        server is { IsLoaded: true } && await AskedAsync(() => server.XamlCodeUsesAsync(Path, Code, id)) is { } found ? [.. found.Uses.Select(u => TextRange.FromBounds(u.Start, u.End))] : [];

    /// <summary>Where the code names what it names at a place, a variable of its own too.</summary>
    public async Task<IReadOnlyList<TextRange>> UsesAtAsync(AssistContext context, int offset) =>
        Server(context) is { } server && await AskedAsync(() => server.XamlCodeUsesAsync(Path, Code, string.Empty, at: offset)) is { } found ? [.. found.Uses.Select(u => TextRange.FromBounds(u.Start, u.End))] : [];

    /// <summary>The fixes of the problems on the line of a place, by the server.</summary>
    public async Task<IReadOnlyList<Roslyn.Extension.XamlCodeFix>> FixesAsync(AssistContext context, int offset) =>
        Server(context) is { } server && await AskedAsync(() => server.XamlCodeFixesAsync(Path, Text, Code, offset)) is { } found ? found.Fixes : [];

    /// <summary>What C# finds in the code, and its colours; null before the server has loaded.</summary>
    public async Task<Roslyn.Extension.XamlCodeChecksFound?> ChecksAsync(RoslynSession? server) =>
        server is { IsLoaded: true } ? await AskedAsync(() => server.XamlCodeChecksAsync(Path, Code)) : null;

    /// <summary>The marks of what C# found, each where the text still has its place.</summary>
    public static IReadOnlyList<Editor.Marker> Marks(Roslyn.Extension.XamlCodeChecksFound? found, int length) => [.. (found?.Checks ?? []).Where(c => c.Start >= 0 && c.End <= length).Select(c =>
        Editor.Marker.Coded(TextRange.FromBounds(c.Start, Math.Max(c.End, Math.Min(c.Start + 1, length))), c.Error ? Editor.MarkerKind.Error : Editor.MarkerKind.Warning, c.Code, c.Message))];
}
