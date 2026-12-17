using Passenger.App.Navigation;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Unity;

/// <summary>A Unity shader's outline from Passenger's reading of its ShaderLab (<see cref="ShaderLabFile"/>): the Shader by its
/// name, its Properties with each property's type after it, its Categories, its SubShaders with the render pipeline their
/// tags name, and their Passes by their names with the light mode their tags name. Read from the open file's text as the
/// editor has it, off the window's thread.</summary>
internal sealed class ShaderLabOutline(TextDocument document) : FileOutline
{
    public override Task<Outline<SymbolRow>> ReadAsync(string path, Outline<SymbolRow>? before, CancellationToken cancel)
    {
        TextSnapshot text = document.Snapshot;
        return BackgroundWork.Run(() => Of(text, path, before, cancel), cancel);
    }

    /// <summary>The outline of a shader's text, its rows leading to <paramref name="path"/>.</summary>
    public static Outline<SymbolRow> Of(TextSnapshot text, string path, Outline<SymbolRow>? before = null, CancellationToken cancel = default)
    {
        ShaderLabFile file = ShaderLabFile.Read(text.ToString());
        return OfParts([.. file.Root.Blocks.Select(PartOf)], text, path, before, cancel);
    }

    /// <summary>The kind a block is in the outline and in completion's list alike (a Pass a method's); null for a command
    /// the outline shows no row of.</summary>
    internal static SymbolKind? KindOf(string block) => block switch
    {
        "Shader" => SymbolKind.Class,
        "SubShader" => SymbolKind.Struct,
        "Pass" => SymbolKind.Method,
        "Properties" or "Category" => SymbolKind.Namespace,
        _ => null,
    };

    private static OutlinePart PartOf(ShaderLabBlock block)
    {
        string? TagOf(string key) => block.Tags.FirstOrDefault(t => t.Key.Equals(key, StringComparison.Ordinal)).Value;
        SymbolKind kind = KindOf(block.Kind) ?? SymbolKind.Namespace;
        OutlinePart part = block.Kind switch
        {
            "Shader" or "Pass" => new OutlinePart(block.Title ?? block.Kind, block.Kind == "Pass" ? TagOf("LightMode") : null, kind, block.Start, block.End),
            "SubShader" => new OutlinePart(block.Kind, TagOf("RenderPipeline"), kind, block.Start, block.End),
            _ => new OutlinePart(block.Kind, null, kind, block.Start, block.End),
        };
        part.Children.AddRange(block.Properties.Select(p => new OutlinePart(p.Name, p.Type, SymbolKind.Property, p.Start, p.End)));
        part.Children.AddRange(block.Blocks.Select(PartOf));
        return part;
    }
}
