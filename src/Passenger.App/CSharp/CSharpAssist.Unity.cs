using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.App.Editors;
using Passenger.App.Unity;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Languages.CSharp;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.CSharp;

/// <summary>A Unity project's C# symbols as its text-serialized assets name them: a script's class by its .meta's guid
/// (each object running it), a field each object of its script, or of a script deriving from its class, stores under its
/// name, nested under the fields holding it where its class is <c>[Serializable]</c> data (and each prefab instance's change
/// of it), and a method each UnityEvent call on such an object names, a prefab instance's change of a call's method too, and
/// each event of an animation clip such an object plays (<see cref="UnityAssets"/>). Find Usages lists those places beside
/// the code's, and a rename of a field or method follows into them in the one command of Undo the code's rename is; a
/// field may keep its stored values under its old name instead (<c>[FormerlySerializedAs]</c>).</summary>
internal sealed partial class CSharpAssist
{
    internal enum UnityKind
    {
        Script,
        Field,
        Method,
    }

    /// <summary>A symbol a Unity project's assets name: the assets read, what it is, its name as the assets write it (an
    /// auto-property's backing field's) and the scripts that may store or call it (its own class's alone for a script).</summary>
    internal sealed record UnityNamed(UnityAssets Assets, UnityKind Kind, string Name, IReadOnlyList<UnityScript> Scripts);

    /// <summary>Whether a C# file is a script of the folder's Unity project, whose symbols its assets may name.</summary>
    internal bool InUnityProject(OpenDocument document) => document.Language == Languages.Language.CSharp && context.UnityOf(document.Path) is not null;

    /// <summary>What a symbol the server named is to a Unity project's assets: a script's class (one whose file is named
    /// after it), or a field or method with the scripts that may store or call it, as the extension reads the solution's
    /// types (<see cref="Handlers.UnityStored"/>), else its own class's script alone; null for anything else.</summary>
    internal async Task<UnityNamed?> UnityNamedAsync(NamedSymbol? named)
    {
        if (named is not { Id: { Length: > 2 } id, Path: { } declared } || context.UnityOf(PathNames.Canonical(declared)) is not ({ } index, { } folder))
        {
            return null;
        }
        string member = id[2..].Split('(')[0];
        bool type = id.StartsWith("T:", StringComparison.Ordinal);
        string fullType = type ? member : member[..Math.Max(0, member.LastIndexOf('.'))];
        string simple = fullType[(fullType.LastIndexOf('.') + 1)..];
        if (simple.Length == 0 || simple.Contains('`', StringComparison.Ordinal))
        {
            return null;
        }
        UnityAssets assets = await index.AssetsAsync(folder);
        string? own = assets.GuidOf(Path.Combine(Path.GetDirectoryName(PathNames.Canonical(declared)) ?? string.Empty, simple + ".cs"));
        string name = member[(member.LastIndexOf('.') + 1)..];
        (UnityKind Kind, string Name)? read = id[0] switch
        {
            'T' => (UnityKind.Script, simple),
            'F' => (UnityKind.Field, name),
            'P' => (UnityKind.Field, $"<{name}>k__BackingField"),
            'M' when name is not ".ctor" and not ".cctor" => (UnityKind.Method, name),
            _ => null,
        };
        if (read is not { } what || what.Kind == UnityKind.Script && own is null)
        {
            return null;
        }
        if (what.Kind == UnityKind.Script)
        {
            return new UnityNamed(assets, what.Kind, what.Name, [new UnityScript(own!, fullType, what.Name)]);
        }
        IReadOnlyList<UnityScript> scripts = await UnityScriptsAsync(assets, declared, id) ?? (own is null ? [] : [new UnityScript(own, fullType, what.Name)]);
        return scripts.Count == 0 ? null : new UnityNamed(assets, what.Kind, what.Name, scripts);
    }

    /// <summary>The scripts whose objects may store or call a member, as the extension reads the solution's types: each type
    /// it names whose file is named after it and has a .meta's guid; null where the server can't say.</summary>
    private async Task<IReadOnlyList<UnityScript>?> UnityScriptsAsync(UnityAssets assets, string declared, string id)
    {
        if (context.CSharp?.Session is not { } roslyn)
        {
            return null;
        }
        UnityStoredFound found;
        try
        {
            found = await roslyn.ExtensionAsync<UnityStoredFound>(Handlers.UnityStored, new UnityStoredAsked(declared, id), CancellationToken.None);
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
        return [.. found.Stores.Select(store => (Store: store, Guid: store.Files.Select(PathNames.Canonical)
                .FirstOrDefault(f => Path.GetFileNameWithoutExtension(f) == store.Name) is { } script ? assets.GuidOf(script) : null))
            .Where(s => s.Guid is not null).Select(s => new UnityScript(s.Guid!, s.Store.Type, s.Store.Path)).Distinct()];
    }

    /// <summary>Where the assets name a symbol (<see cref="UnityNamed"/>), off the window's thread.</summary>
    internal static IReadOnlyList<UnityUse> UnityUses(UnityNamed named) => named.Kind switch
    {
        UnityKind.Script => [.. named.Assets.ScriptUses(named.Scripts[0].Guid)],
        UnityKind.Field => [.. named.Assets.FieldUses(named.Scripts)],
        _ => [.. named.Assets.MethodUses(named.Scripts, named.Name)],
    };

    /// <summary>Where the assets name the C# symbol at an offset, as places for the Find window; none for a symbol they never
    /// name, or a file of no Unity project.</summary>
    internal async Task<IReadOnlyList<LspLocation>> UnityUsesAsync(OpenDocument document, LspDocument lsp, int offset)
    {
        if (!InUnityProject(document) || await UnityNamedAsync(await lsp.SymbolAtAsync(offset)) is not { } named)
        {
            return [];
        }
        return await BackgroundWork.Run(() => UnityLocations(named));
    }

    /// <summary>The places the assets name a symbol, in the server's lines of each asset's text.</summary>
    private static IReadOnlyList<LspLocation> UnityLocations(UnityNamed named) => [.. UnityUses(named).GroupBy(u => u.Path, PathNames.Comparer).SelectMany(file =>
    {
        ServerLines lines = ServerLines.Of(TextSnapshot.From(named.Assets.Files[file.Key].Text));
        string uri = DocumentUris.FromPath(file.Key);
        return file.Select(use => new LspLocation(uri, lines.RangeOf(new TextRange(use.Start, use.Length))));
    })];

    /// <summary>The edits a C# symbol the assets name takes beyond the code's as it is renamed to <paramref name="name"/>: each
    /// UnityEvent call naming a method; each key storing a field and each prefab instance's change of it, or, where
    /// <paramref name="keepStored"/>, <c>[FormerlySerializedAs]</c> naming its old name on the field, so Unity reads its stored
    /// values under the new one (with the namespace's using, where the file has none). None for a script's class, whose
    /// assets follow its .meta's guid wherever its file moves.</summary>
    internal async Task<IReadOnlyList<PlacedEdits>> UnityRenameAsync(NamedSymbol? symbol, string name, bool keepStored)
    {
        if (await UnityNamedAsync(symbol) is not { Kind: not UnityKind.Script } named)
        {
            return [];
        }
        if (named.Kind == UnityKind.Field && keepStored && symbol is { Path: { } declared, At: { } at } && !named.Name.StartsWith('<')
            && context.Editors.Texts().Text(PathNames.Canonical(declared)) is { } code)
        {
            string path = PathNames.Canonical(declared);
            if (await BackgroundWork.Run(() => KeptUnder(code, at, named.Name)) is { Count: > 0 } kept)
            {
                return [new PlacedEdits(path, kept, code)];
            }
        }
        string written = named.Name.StartsWith('<') ? $"<{name}>k__BackingField" : name;
        return await BackgroundWork.Run(() => (IReadOnlyList<PlacedEdits>)[.. UnityUses(named).GroupBy(u => u.Path, PathNames.Comparer).Select(file =>
        {
            string text = named.Assets.Files[file.Key].Text;
            ServerLines lines = ServerLines.Of(TextSnapshot.From(text));
            return new PlacedEdits(file.Key, [.. file.Select(use => new LspTextEdit(lines.RangeOf(new TextRange(use.Start, use.Length)), written))], text);
        })]);
    }

    /// <summary>The namespace Unity's attribute keeping a field's stored values under an old name is in.</summary>
    private const string SerializationNamespace = "UnityEngine.Serialization";

    /// <summary>The edits giving a field declared at a place of a C# text <c>[FormerlySerializedAs("old")]</c>, a line above
    /// its declaration at its indent, and the namespace's using after the file's last where it has none; none where the
    /// declaration declares more than one field, which the attribute would name for each.</summary>
    internal static IReadOnlyList<LspTextEdit> KeptUnder(string code, Place at, string old)
    {
        TextSnapshot snapshot = TextSnapshot.From(code);
        ServerLines lines = ServerLines.Of(snapshot);
        SyntaxTree tree = CSharpParsing.Parse(code);
        int offset = lines.OffsetOf(new LspPosition(at.Line, at.Character));
        if (tree.GetRoot().FindToken(offset).Parent?.FirstAncestorOrSelf<FieldDeclarationSyntax>() is not { Declaration.Variables.Count: 1 } field)
        {
            return [];
        }
        string ending = code.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        int lineStart = TextNavigation.LineStart(code, field.SpanStart);
        string indent = code[lineStart..field.SpanStart];
        List<LspTextEdit> edits = [new LspTextEdit(lines.RangeOf(new TextRange(field.SpanStart, 0)), $"[FormerlySerializedAs({SymbolDisplay.FormatLiteral(old, quote: true)})]{ending}{indent}")];
        CompilationUnitSyntax root = (CompilationUnitSyntax)tree.GetRoot();
        bool imported = root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<UsingDirectiveSyntax>()
            .Any(u => u.Alias is null && u.StaticKeyword.IsKind(SyntaxKind.None) && u.Name?.ToString() == SerializationNamespace);
        if (!imported)
        {
            int place = root.Usings.LastOrDefault() is { } last ? TextNavigation.NextLineStart(code, last.Span.End) : 0;
            string separated = root.Usings.Count == 0 ? ending : string.Empty;
            edits.Insert(0, new LspTextEdit(lines.RangeOf(new TextRange(place, 0)), $"using {SerializationNamespace};{ending}{separated}"));
        }
        return edits;
    }

    /// <summary>A line up to the caret that ends inside a string given to one of Unity's calls taking a tag, layer, scene,
    /// input or action's name, or set as a tag, so a quote typed there opens the list.</summary>
    private static readonly Regex UnityNameString = new(
        @"(\b(CompareTag|FindWithTag|FindGameObjectWithTag|FindGameObjectsWithTag|NameToLayer|GetMask|LoadScene|LoadSceneAsync|GetSceneByName|UnloadSceneAsync"
        + @"|GetButton|GetButtonDown|GetButtonUp|GetAxis|GetAxisRaw|FindAction)\s*\(([^""()]|""[^""]*"")*|\btag\s*=\s*)""[^""]*$",
        RegexOptions.CultureInvariant);

    /// <summary>The characters a name of a Unity project holds beyond a word's (a layer's space, a scene's path, an action's
    /// map), which narrow its list rather than close it.</summary>
    private const string UnityNameCharacters = " /.-";

    /// <summary>Whether the caret is where a Unity script types a name its project defines, so a quote typed there opens the list.</summary>
    private bool InUnityName(int caret)
    {
        if (context.Editors.Active is not { } shown || !InUnityProject(shown))
        {
            return false;
        }
        TextSnapshot text = context.Editor.Document.Snapshot;
        int line = text.GetLineFromOffset(Math.Min(caret, text.Length));
        return UnityNameString.IsMatch(text.GetText(text.GetLineStart(line), Math.Min(caret, text.Length) - text.GetLineStart(line)));
    }

    /// <summary>What completion offers in a Unity script's string naming one of its project's names (the extension's
    /// <see cref="Handlers.UnityNames"/>): every name of its kind the project defines, with the file defining it, replacing
    /// the string's characters; null anywhere else.</summary>
    private async Task<CodeCompletion.OwnItems?> UnityCompletionAsync(LspDocument lsp, TextSnapshot asked, int caret, CancellationToken cancel)
    {
        if (!InString(asked, caret) || context.Editors.Active is not { } document || !InUnityProject(document) || context.UnityOf(document.Path) is not ({ } index, { } folder)
            || context.CSharp?.Session is not { } roslyn)
        {
            return null;
        }
        UnityNamesFound found;
        try
        {
            found = await roslyn.ExtensionAsync<UnityNamesFound>(Handlers.UnityNames, new UnityNamesAsked(document.Path), cancel);
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
        (int start, int end) = StringAround(asked, caret);
        if (lsp.Text.Snapshot != asked
            || found.Names.FirstOrDefault(n => OffsetOf(lsp, n.At) <= caret && caret <= OffsetOf(lsp, n.End) || OffsetOf(lsp, n.At) == start - 1) is not { } read)
        {
            return null;
        }
        UnityAssets assets = await index.AssetsAsync(folder);
        UnityProjectNames names = await BackgroundWork.Run(() => assets.Names, cancel);
        string defining = Path.GetFileName(read.Kind switch
        {
            UnityNameKind.Tag or UnityNameKind.Layer => UnityProjectNames.TagManager,
            UnityNameKind.Scene => UnityProjectNames.BuildSettings,
            UnityNameKind.Input => UnityProjectNames.InputManager,
            _ => UnityProjectNames.ActionsExtension,
        });
        IReadOnlyList<CompletionItem> items = [.. (CSharpDocument.NamesOf(names, read.Kind) ?? (read.Kind == UnityNameKind.Tag ? UnityProjectNames.BuiltInTags : []))
            .Where(n => read.Kind != UnityNameKind.Scene || !n.Contains('/', StringComparison.Ordinal))
            .Select(n => new CompletionItem { Label = n, Kind = CompletionItemKind.Constant, Said = Words.Verbatim(defining), FilterText = n, SortText = " " + n })];
        string tail = caret < end ? asked.GetText(caret, end - caret) : string.Empty;
        return items.Count == 0 ? null : new CodeCompletion.OwnItems(start, items, tail) { WordCharacters = UnityNameCharacters };
    }

    /// <summary>Whether a symbol the server named is a field a Unity project's assets store under its name, which a rename
    /// may keep there (<see cref="UnityRenameAsync"/>).</summary>
    internal async Task<bool> UnityStoresAsync(NamedSymbol? symbol) =>
        await UnityNamedAsync(symbol) is { Kind: UnityKind.Field } named && !named.Name.StartsWith('<') && await BackgroundWork.Run(() => UnityUses(named).Count > 0);
}
