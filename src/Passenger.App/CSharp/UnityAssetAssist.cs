using Passenger.App.Unity;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.CSharp;

/// <summary>A Unity project's text-serialized assets, as Unity reads them (<see cref="UnityAssetFile"/>): Go to Declaration
/// from a reference's guid goes to the file its .meta gives it (a script's class, a prefab), from a UnityEvent call's method
/// to the method the script of the object it calls declares, and from a field an object stores (or a prefab instance's
/// change of one) to the field its script declares.</summary>
internal sealed class UnityAssetAssist(AssistContext context, CodeNavigation navigation) : LanguageAssist
{
    public override Task<bool> DefinitionAsync(int offset) =>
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
        return await BackgroundWork.Run(() => Target(assets, document.Path, file, offset)) switch
        {
            (string path, null) => await ScriptDeclaredAsync(path, null),
            (string path, string member) => await ScriptDeclaredAsync(path, member),
            _ => null,
        };
    }

    /// <summary>What an offset of an asset leads to: the file a guid there is of, or a member (a method a call names, a field
    /// stored) with the script declaring it; null for anything else.</summary>
    internal static (string Path, string? Member)? Target(UnityAssets assets, string path, UnityAssetFile file, int offset)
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
            return (found, null);
        }
        if (read.Calls.FirstOrDefault(c => c.MethodStart <= offset && offset <= c.MethodStart + c.Method.Length) is { } call
            && file.Find(call.Target) is { } target && ScriptPath(assets, path, target) is { } called)
        {
            return (called, call.Method);
        }
        if (read.Fields.FirstOrDefault(f => f.Start <= offset && offset <= f.Start + f.Name.Length) is { Name: { } field } && ScriptPath(assets, path, read) is { } holder)
        {
            return (holder, field);
        }
        if (read.Modifications.FirstOrDefault(m => m.PathStart <= offset && offset <= m.PathStart + m.Path.Length) is { } change
            && assets.Resolve(path, change.Target) is ({ } into, { } changed) && ScriptPath(assets, into, changed) is { } script)
        {
            return (script, change.Path.Split('.')[0]);
        }
        return null;
    }

    /// <summary>The .cs file of the script an object runs; null for one running none the project holds.</summary>
    private static string? ScriptPath(UnityAssets assets, string path, UnityObject read) =>
        assets.ScriptOf(path, read) is { } guid && assets.PathOf(guid) is { } script && script.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ? script : null;

    /// <summary>Where a file a guid leads to is declared: a script's class (or its member) as the server finds it in that
    /// file, else the file's start; another asset's start.</summary>
    private async Task<Declared> ScriptDeclaredAsync(string path, string? member)
    {
        LspLocation start = new(DocumentUris.FromPath(path), new LspRange(new LspPosition(0, 0), new LspPosition(0, 0)));
        if (!path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || context.CSharp?.Session is not { } session)
        {
            return new Declared(member is null && File.Exists(path) ? [start] : [], Refusals.NoDeclaration);
        }
        string type = Path.GetFileNameWithoutExtension(path);
        string asked = member is null ? type : $"{type}.{(member.StartsWith('<') && member.IndexOf('>') is > 1 and int end ? member[1..end] : member)}";
        SymbolsFound found;
        try
        {
            found = await session.SymbolsNamedAsync(asked, 20);
        }
        catch (LanguageServerFailed)
        {
            return new Declared(member is null ? [start] : [], Refusals.NoDeclaration);
        }
        IReadOnlyList<LspLocation> places = [.. found.Symbols.Where(s => s.Path is { } declared && s.At is not null && PathNames.Same(PathNames.Canonical(declared), path)).Take(1)
            .Select(s => new LspLocation(DocumentUris.FromPath(s.Path!), new LspRange(new LspPosition(s.At!.Line, s.At.Character), new LspPosition(s.At.Line, s.At.Character))))];
        return new Declared(places.Count > 0 || member is not null ? places : [start], Refusals.NoDeclaration);
    }
}
