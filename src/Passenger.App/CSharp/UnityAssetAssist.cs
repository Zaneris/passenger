using Passenger.App.Editors;
using Passenger.App.Unity;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.CSharp;

/// <summary>A Unity project's text-serialized assets, as Unity reads them (<see cref="UnityAssetFile"/>): Go to Declaration
/// from a reference's guid goes to the file its .meta gives it (a script's class, a fetched package's too, a prefab), from a
/// UnityEvent call's method (or a prefab instance's change of one) and an animation event's function to the method the
/// script of the object it calls declares or inherits, and from a field an object stores, nested ones too (or a prefab
/// instance's change of one) to the field its script's class reaches by that path.</summary>
internal sealed class UnityAssetAssist(AssistContext context, CodeNavigation navigation) : LanguageAssist
{
    public override Task<Action?> DefinitionAsync(int offset) =>
        GoToDeclarationAsync(context, navigation, offset, shown => UnityAssetFile.IsAsset(shown.Path) && context.UnityOf(shown.Path) is not null);

    public override async Task<Declared?> DeclaredAsync(OpenDocument document, int offset)
    {
        if (!UnityAssetFile.IsAsset(document.Path) || context.UnityOf(document.Path) is not ({ } index, { } folder))
        {
            return null;
        }
        // The index reads an open asset as the editor has it, so its reading is of the text the offset is in.
        UnityAssets assets = await index.AssetsAsync(folder);
        if (!assets.Files.TryGetValue(document.Path, out UnityAssetFile? file) || offset > file.Text.Length)
        {
            return null;
        }
        return await BackgroundWork.Run(() => Target(assets, document.Path, file, offset)) is { } target ? await ScriptDeclaredAsync(target) : null;
    }

    /// <summary>What an offset of an asset leads to: the file a guid there is of, or a member (a method a call or an
    /// animation event names, a field stored, by its property path) with the scripts whose class may declare it, the first
    /// that does the one; null for anything else.</summary>
    internal static UnityTarget? Target(UnityAssets assets, string path, UnityAssetFile file, int offset)
    {
        int at = Sorted.FirstAfter(file.Objects, o => o.Start, offset) - 1;
        if (at < 0 || file.Objects[at] is not { } read || offset > read.End)
        {
            return null;
        }
        int lineStart = TextNavigation.LineStart(file.Text, offset);
        int lineEnd = TextNavigation.LineEnd(file.Text, offset);
        ReadOnlySpan<char> line = file.Text.AsSpan(lineStart, lineEnd - lineStart);
        int guid = line.IndexOf("guid: ", StringComparison.Ordinal);
        if (guid >= 0 && line[..guid].LastIndexOf('{') is >= 0 and int open && lineStart + open <= offset && offset <= lineStart + guid + line[guid..].IndexOf('}')
            && UnityAssetFile.ReferenceIn(line[open..], lineStart + open) is { Guid: { } named } && assets.PathOf(named) is { } found)
        {
            return new UnityTarget([found], null, false);
        }
        if (read.Calls.FirstOrDefault(c => c.MethodStart <= offset && offset <= c.MethodStart + c.Method.Length) is { } call
            && file.Find(call.Target) is { } target && ScriptPath(assets, path, target) is { } called)
        {
            return new UnityTarget([called], call.Method, true);
        }
        if (read.Events.FirstOrDefault(e => e.Start <= offset && offset <= e.Start + e.Name.Length) is { Name: { } function })
        {
            IReadOnlyList<string> players = [.. assets.PlayingScripts(path).Select(assets.PathOf).OfType<string>().Where(IsScript).Order(StringComparer.Ordinal)];
            return players.Count > 0 ? new UnityTarget(players, function, true) : null;
        }
        if (read.Modifications.FirstOrDefault(m => m.ValueStart >= 0 && m.Value is not null && m.ValueStart <= offset && offset <= m.ValueStart + m.Value.Length
                && m.Path.EndsWith(".m_MethodName", StringComparison.Ordinal)) is { Value: { } method } methodChange
            && assets.CallTargetOf(path, read, methodChange) is ({ } into, { } targeted) && ScriptPath(assets, into, targeted) is { } script)
        {
            return new UnityTarget([script], method, true);
        }
        if (read.Fields.FirstOrDefault(f => f.Start <= offset && offset <= f.Start + f.Name.Length) is { Name: { } field } && ScriptPath(assets, path, read) is { } holder)
        {
            return new UnityTarget([holder], field, false);
        }
        if (read.Fields.Count > 0 && read.Script is not null && file.Properties(read).FirstOrDefault(p => p.Start <= offset && offset <= p.Start + p.Length) is { Path: { } nested }
            && ScriptPath(assets, path, read) is { } nester)
        {
            return new UnityTarget([nester], nested, false);
        }
        if (read.Modifications.FirstOrDefault(m => m.PathStart <= offset && offset <= m.PathStart + m.Path.Length) is { } change
            && assets.Resolve(path, change.Target) is ({ } changedIn, { } changed) && ScriptPath(assets, changedIn, changed) is { } changer)
        {
            int end = change.Path.IndexOf('.', offset - change.PathStart) is >= 0 and int dot ? dot : change.Path.Length;
            return new UnityTarget([changer], change.Path[..end], false);
        }
        return null;
    }

    /// <summary>Whether a file is a script, the C# Unity runs a class of.</summary>
    private static bool IsScript(string path) => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);

    /// <summary>The .cs file of the script an object runs; null for one running none the project holds.</summary>
    private static string? ScriptPath(UnityAssets assets, string path, UnityObject read) =>
        assets.ScriptOf(path, read) is { } guid && assets.PathOf(guid) is { } script && IsScript(script) ? script : null;

    /// <summary>Where what an asset leads to is declared: a script's class as the server finds it in its file, else as the
    /// file's own text declares it (a fetched package's script the solution has no project of), else the file's start;
    /// another asset's start; a member as the extension reaches it on the first script's class that has it
    /// (<see cref="Handlers.UnityMember"/>).</summary>
    private async Task<Declared> ScriptDeclaredAsync(UnityTarget target)
    {
        string path = target.Files[0];
        LspLocation start = new(DocumentUris.FromPath(path), new LspRange(new LspPosition(0, 0), new LspPosition(0, 0)));
        if (!IsScript(path))
        {
            return new Declared(target.Member is null && File.Exists(path) ? [start] : [], Refusals.NoDeclaration);
        }
        if (target.Member is null)
        {
            return new Declared([await ClassDeclaredAsync(path) ?? start], Refusals.NoDeclaration);
        }
        if (context.CSharp?.Session is not { } session)
        {
            return new Declared([], Refusals.NoDeclaration);
        }
        foreach (string script in target.Files)
        {
            try
            {
                SymbolsFound found = await session.ExtensionAsync<SymbolsFound>(Handlers.UnityMember,
                    new UnityMemberAsked(script, Path.GetFileNameWithoutExtension(script), target.Member, target.Method), CancellationToken.None);
                if (found.Symbols.FirstOrDefault(s => s.Path is not null && s.At is not null) is { } member)
                {
                    return new Declared([new LspLocation(DocumentUris.FromPath(member.Path!), new LspRange(new LspPosition(member.At!.Line, member.At.Character), new LspPosition(member.At.Line, member.At.Character)))], Refusals.NoDeclaration);
                }
            }
            catch (LanguageServerFailed)
            {
                break;
            }
        }
        return new Declared([], Refusals.NoDeclaration);
    }

    /// <summary>Where a script's class is declared: as the server finds it in its file, else as the file's own text declares a
    /// class of the file's name; null where neither says.</summary>
    private async Task<LspLocation?> ClassDeclaredAsync(string path)
    {
        string type = Path.GetFileNameWithoutExtension(path);
        if (context.CSharp?.Session is { } session)
        {
            try
            {
                SymbolsFound found = await session.SymbolsNamedAsync(type, 20);
                if (found.Symbols.FirstOrDefault(s => s.Path is { } declared && s.At is not null && PathNames.Same(PathNames.Canonical(declared), path)) is { } named)
                {
                    return new LspLocation(DocumentUris.FromPath(named.Path!), new LspRange(new LspPosition(named.At!.Line, named.At.Character), new LspPosition(named.At.Line, named.At.Character)));
                }
            }
            catch (LanguageServerFailed)
            {
                // The file's own text says where, below.
            }
        }
        return await BackgroundWork.Run(() => EditorArea.ReadText(path) is { } code
            && Passenger.Languages.CSharp.CSharpParsing.Parse(code).GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax>()
                .FirstOrDefault(t => t.Identifier.ValueText == type) is { } declaration
            ? new LspLocation(DocumentUris.FromPath(path), ServerLines.Of(TextSnapshot.From(code)).RangeOf(new TextRange(declaration.Identifier.SpanStart, 0)))
            : null);
    }
}

/// <summary>What a place in an asset leads to: a file (the first of those given), or a member of the first of the scripts
/// given whose class has it, a method or a field by its property path.</summary>
internal sealed record UnityTarget(IReadOnlyList<string> Files, string? Member, bool Method);
