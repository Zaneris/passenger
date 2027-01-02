using Passenger.Core;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>The properties a shader declares and where its ShaderLab and its programs name them, and how its blocks' braces
/// stand.</summary>
public sealed partial class ShaderLabFile
{
    /// <summary>What Unity adds to a texture property's name for what goes with it: its tiling and offset, its size, how its
    /// colours are decoded.</summary>
    private static readonly string[] Alongside = ["_ST", "_TexelSize", "_HDR"];

    /// <summary>What an HLSL name of a texture property's sampler begins with, before the property's name.</summary>
    private const string Sampler = "sampler";

    private IReadOnlyList<HlslText>? hlsl;

    /// <summary>The properties its Properties blocks declare, in order.</summary>
    public IReadOnlyList<ShaderLabProperty> Properties => properties ??= [.. Within(Root).SelectMany(b => b.Properties)];

    private IReadOnlyList<ShaderLabProperty>? properties;

    /// <summary>What each of its programs writes, in order.</summary>
    public IReadOnlyList<HlslText> Hlsl => hlsl ??= [.. programs.Select(p => HlslText.Read(text, p.Start + p.Begun.Length,
        Math.Max(p.Start + p.Begun.Length, p.Ended ? p.End - ShaderLabCommands.EndOf(p.Begun)!.Length : p.End)))];

    /// <summary>The surface shaders its programs declare (<c>#pragma surface</c>), each where that word stands: Unity compiles
    /// none from 7.0's beta on (<see cref="UnityEditors.LacksSurfaceShaders"/>), and says so of the shader.</summary>
    public IReadOnlyList<ShaderLabProblem> SurfaceShaders =>
        [.. Hlsl.SelectMany(h => h.Pragmas).Where(p => p.Word == "surface").Select(p => new ShaderLabProblem(p.Start, p.End, ShaderLabWords.SurfaceShader))];

    /// <summary>The property a name is of, among those declared: its own, else a texture's that Unity names something alongside
    /// for (_BaseMap_ST, sampler_BaseMap); null for a name of none.</summary>
    public static ShaderLabProperty? PropertyOf(string name, IReadOnlyList<ShaderLabProperty> declared) =>
        declared.FirstOrDefault(p => p.Name == name)
            ?? declared.FirstOrDefault(p => name.StartsWith(p.Name, StringComparison.Ordinal) && Alongside.Contains(name[p.Name.Length..])
                || name.StartsWith(Sampler, StringComparison.Ordinal) && name.AsSpan(Sampler.Length).SequenceEqual(p.Name));

    /// <summary>The property named at an offset: where it is declared, in a command's brackets (Cull [_Cull]) or in a program;
    /// null anywhere else, a comment's and a string's words among it.</summary>
    public ShaderLabProperty? PropertyAt(int offset) =>
        Named().FirstOrDefault(n => n.Start <= offset && offset <= n.End) is { End: > 0 } at ? PropertyOf(text[at.Start..at.End], Properties) : null;

    /// <summary>Everywhere the file names a property, its declaration first where it stands first.</summary>
    public IReadOnlyList<(int Start, int End)> UsesOf(ShaderLabProperty property) =>
        [.. Named().Where(n => PropertyOf(text[n.Start..n.End], Properties)?.Name == property.Name).OrderBy(n => n.Start)];

    /// <summary>Whether a block's opening brace stands on a line of its own under its word, as the file's first block has it;
    /// so where it has none.</summary>
    public bool BracesBelow => bodies.Where(b => b.Place is ShaderLabPlace.Shader or ShaderLabPlace.Properties or ShaderLabPlace.SubShader or ShaderLabPlace.Pass or ShaderLabPlace.Category)
        .Select(b => text.AsSpan(lineStarts[LineOf(b.Open - 1)], b.Open - 1 - lineStarts[LineOf(b.Open - 1)]).IsWhiteSpace()).FirstOrDefault(true);

    /// <summary>The names that may be a property's: each declaration's, each alone in a command's brackets, and each a program writes.</summary>
    private IEnumerable<(int Start, int End)> Named()
    {
        foreach (ShaderLabProperty property in Properties)
        {
            yield return (property.Start, property.Start + property.Name.Length);
        }
        for (int i = 0; i + 2 < tokens.Count; i++)
        {
            if (tokens[i].Kind == Kind.LeftBracket && tokens[i + 1].Kind == Kind.Word && tokens[i + 2].Kind == Kind.RightBracket
                && !bodies.Any(b => b.Place == ShaderLabPlace.Properties && b.Open <= tokens[i].Start && tokens[i].Start < b.Close))
            {
                yield return (tokens[i + 1].Start, tokens[i + 1].End);
            }
        }
        foreach ((int, int) name in Hlsl.SelectMany(h => h.Names))
        {
            yield return name;
        }
    }

    private static IEnumerable<ShaderLabBlock> Within(ShaderLabBlock block) => block.Blocks.SelectMany(b => Within(b).Prepend(b));
}
