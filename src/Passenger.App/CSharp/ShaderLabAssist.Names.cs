using Passenger.App.Editors;
using Passenger.App.Unity;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.CSharp;

/// <summary>A Unity shader's properties by name (<see cref="UnityShaderNames"/>): Go to Declaration from a command's brackets
/// or the HLSL of the shader or of a file it includes to the property's line, and from an <c>#include</c> to its file; Find
/// Usages to every place the shader and its files name it; and a block's word completed with its braces.</summary>
internal sealed partial class ShaderLabAssist
{
    /// <summary>Whether a file is one whose names are a Unity shader's: a shader, or an HLSL file of a Unity project.</summary>
    internal static bool NamesProperties(AssistContext context, OpenDocument? document) =>
        IsShaderLab(document) || document is not null && document.Language == Language.Hlsl && context.UnityOf(document.Path) is not null;

    public override Task<Action?> DefinitionAsync(int offset) => GoToDeclarationAsync(context, navigation, offset, shown => NamesProperties(context, shown));

    public override async Task<Declared?> DeclaredAsync(OpenDocument document, int offset)
    {
        if (!NamesProperties(context, document))
        {
            return null;
        }
        OpenTexts texts = context.Editors.Texts();
        string? project = context.UnityOf(document.Path)?.Folder;
        (string Path, TextPosition Position, Words? Named)[] places = await BackgroundWork.Run(() =>
        {
            UnityShaderNames names = new(project, texts.Text);
            return names.IncludedAt(document.Path, offset) is { } included ? [(included, default(TextPosition), (Words?)null)]
                : (((string, TextPosition, Words?)[])[.. names.DeclaredAt(document.Path, offset)
                    .Select(d => (d.Shader, texts.TextOf(d.Shader)!.GetPosition(d.Property.Start), Titled(d)))]);
        });
        return places.Length == 0 ? null : new Declared(Declared.Served(places.Select(p => (p.Path, p.Position)), ServerPlaces.Texts(context.Editors)), Refusals.NoDeclaration)
        {
            Names = [.. places.Select(p => p.Named)],
        };

        static Words? Titled(UnityShaderNames.Declaration declared) =>
            AssistWords.NameIn(Words.Verbatim(declared.Property.Name), Words.Verbatim(Path.GetFileName(declared.Shader)));
    }

    public override async Task<bool> UsagesAsync(int offset, bool inPopup)
    {
        if (context.Editors.Active is not { } shown || !NamesProperties(context, shown))
        {
            return false;
        }
        using ChangeTracker asked = new(shown.Text);
        if (await UsesAsync(shown, offset) is not ({ } name, { } places))
        {
            context.Say(AssistWords.NoUsagesFound);
            return true;
        }
        context.ShowUsages(AssistWords.UsagesOf(Words.Verbatim(name)), places, inPopup ? asked.MapOffset(offset) : null, of: context.Listed(asked.MapOffset(offset)));
        return true;
    }

    /// <summary>The property named at an offset of a shader or an HLSL file, with every place its shaders and the files they
    /// include name it, the window's and an agent's alike; null for a name of none.</summary>
    public async Task<(string Name, IReadOnlyList<LspLocation> Places)?> UsesAsync(OpenDocument document, int offset)
    {
        OpenTexts texts = context.Editors.Texts();
        string? project = context.UnityOf(document.Path)?.Folder;
        return await BackgroundWork.Run<(string, IReadOnlyList<LspLocation>)?>(() =>
        {
            UnityShaderNames names = new(project, texts.Text);
            IReadOnlyList<UnityShaderNames.Declaration> declared = names.DeclaredAt(document.Path, offset);
            if (declared.Count == 0)
            {
                return null;
            }
            Dictionary<string, ServerLines> lines = new(PathNames.Comparer);
            return (declared[0].Property.Name, [.. declared.SelectMany(names.UsesOf).Distinct().Select(use =>
            {
                if (!lines.TryGetValue(use.Path, out ServerLines? at))
                {
                    lines[use.Path] = at = ServerLines.Of(texts.TextOf(use.Path)!);
                }
                return new LspLocation(DocumentUris.FromPath(use.Path), at.RangeOf(new TextRange(use.Start, use.End - use.Start)));
            })]);
        });
    }

    /// <summary>A block's or a program's word written with what closes it, laid out as the file's other blocks are, the caret
    /// inside; the word alone where its brace, or its program's last word, follows already. False for any other command.</summary>
    private bool WriteBlock(ShaderLabCommand command, int start, int end)
    {
        CodeEditor editor = context.Editor;
        TextSnapshot text = editor.Document.Snapshot;
        string after = text.GetText(end, text.Length - end);
        string indent = TextNavigation.IndentOf(text.ToString(), start);
        string inside = $"\n{indent}{editor.Indent.Unit}$0\n{indent}}}";
        string opens = ShaderLabFile.Read(text.ToString()).BracesBelow ? $"\n{indent}{{" : " {";
        string? written = command.Shape switch
        {
            ShaderLabShape.Named when !Follows('"') && !Follows('{') => $"{command.Name} \"${{1:Custom/Name}}\"{opens}{inside}",
            ShaderLabShape.Block when Follows('{') => null,
            ShaderLabShape.Block when command.Inner == ShaderLabPlace.Tags => $"{command.Name} {{ $0 }}",
            ShaderLabShape.Block => $"{command.Name}{opens}{inside}",
            ShaderLabShape.Program when !Ended() => $"{command.Name}\n{indent}$0\n{indent}{ShaderLabCommands.EndOf(command.Name)}",
            _ => null,
        };
        if (written is null)
        {
            return false;
        }
        editor.InsertSnippet(TextRange.FromBounds(start, end), Snippet.FromProtocol(written));
        return true;

        bool Follows(char opening) => after.AsSpan().TrimStart() is [var first, ..] && first == opening;

        // Ended by the first of its last words after it, unless another program begins before that.
        bool Ended()
        {
            int ends = after.IndexOf(ShaderLabCommands.EndOf(command.Name)!, StringComparison.Ordinal);
            int begins = ShaderLabCommands.All.Where(c => c.Shape == ShaderLabShape.Program).Select(c => after.IndexOf(c.Name, StringComparison.Ordinal)).Where(at => at >= 0).DefaultIfEmpty(int.MaxValue).Min();
            return ends >= 0 && ends < begins;
        }
    }
}
