using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>Where a ShaderLab command stands: the file's top, a block of one of its kinds, or a block whose inside Passenger
/// leaves unread (a Material's, a Fog's, a GrabPass's).</summary>
[Flags]
public enum ShaderLabPlace
{
    None = 0,
    Top = 1,
    Shader = 2,
    SubShader = 4,
    Pass = 8,
    Category = 16,
    Stencil = 32,
    Properties = 64,
    Tags = 128,
    Unread = 256,
}

/// <summary>How a command's values are read after its word: its block, a name in quotes and a block (Shader), so many of its
/// values, as many as fit on its line (Blend), so many strings, a number, Dependency's two names, Fallback's name or Off,
/// an HLSL, CG or GLSL program, or whatever stands on its line and in a block after it, unread.</summary>
public enum ShaderLabShape
{
    Block,
    Named,
    Values,
    Fitting,
    Strings,
    Number,
    Dependency,
    Fallback,
    Program,
    Unread,
}

/// <summary>A command of ShaderLab as Unity's documentation and shaders write it: its word, which Unity reads in any letter
/// case, the blocks it stands in, how its values are read, how it is written, the values offered for it, those taken
/// beside them, how many it takes, and the place inside its block.</summary>
public sealed record ShaderLabCommand(string Name, ShaderLabPlace Places, ShaderLabShape Shape, string Form)
{
    public IReadOnlyList<string> Values { get; init; } = [];

    /// <summary>Values Unity takes that completion leaves out, as another value says the same.</summary>
    public IReadOnlyList<string> AlsoTaken { get; init; } = [];

    public int Count { get; init; } = 1;

    public ShaderLabPlace Inner { get; init; }

    /// <summary>Whether only the Built-in Render Pipeline or its fixed-function drawing went by it, neither of which Unity 7
    /// has: Unity still reads it, and completion leaves it out.</summary>
    public bool Legacy { get; init; }

    /// <summary>How many values each group between its commas holds, where that is checked (Blend's two factors); 0 for none.</summary>
    public int PerGroup { get; init; }

    public int LeastGroups { get; init; } = 1;

    public int MostGroups { get; init; } = 1;

    /// <summary>Whether its values may begin with a render target's number (Blend 1 One Zero).</summary>
    public bool Targeted { get; init; }

    /// <summary>The one value it takes alone in place of its groups (Blend Off); null for none.</summary>
    public string? Alone { get; init; }

    /// <summary>What a mark says of values that make no groups it takes, given its name; null where groups go unchecked.</summary>
    public Func<Words, Words>? GroupsSaid { get; init; }

    /// <summary>Whether a value stands among those it takes, in any letter case.</summary>
    public bool Takes(string value) =>
        Values.Contains(value, StringComparer.OrdinalIgnoreCase) || AlsoTaken.Contains(value, StringComparer.OrdinalIgnoreCase)
        || Name.Equals("ColorMask", StringComparison.OrdinalIgnoreCase) && IsChannels(value);

    /// <summary>A colour mask's channels: R, G, B and A, each once, in that order.</summary>
    private static bool IsChannels(string value)
    {
        int next = 0;
        foreach (char c in value)
        {
            int at = "RGBA".IndexOf(char.ToUpperInvariant(c), StringComparison.Ordinal);
            if (at < next)
            {
                return false;
            }
            next = at + 1;
        }
        return value.Length > 0;
    }
}

/// <summary>A tag Unity or its render pipelines read, the blocks it is written in and the values offered for it.</summary>
public sealed record ShaderLabTag(string Key, ShaderLabPlace Places, IReadOnlyList<string> Values);

/// <summary>ShaderLab's commands, property types and tags, written from Unity's ShaderLab reference and the shaders Unity
/// carries in its packages.</summary>
public static class ShaderLabCommands
{
    private const ShaderLabPlace Passes = ShaderLabPlace.SubShader | ShaderLabPlace.Pass | ShaderLabPlace.Category;

    private static readonly string[] OnOff = ["On", "Off"];

    private static readonly string[] Comparisons = ["Less", "Greater", "LEqual", "GEqual", "Equal", "NotEqual", "Always", "Never"];

    private static readonly string[] StencilOperations = ["Keep", "Zero", "Replace", "IncrSat", "DecrSat", "Invert", "IncrWrap", "DecrWrap"];

    private static readonly string[] BlendFactors = ["One", "Zero", "SrcColor", "SrcAlpha", "SrcAlphaSaturate", "DstColor", "DstAlpha", "OneMinusSrcColor",
        "OneMinusSrcAlpha", "OneMinusDstColor", "OneMinusDstAlpha", "Off"];

    private static readonly string[] BlendOperations = ["Add", "Sub", "RevSub", "Min", "Max", "LogicalClear", "LogicalSet", "LogicalCopy",
        "LogicalCopyInverted", "LogicalNoop", "LogicalInvert", "LogicalAnd", "LogicalNand", "LogicalOr", "LogicalNor", "LogicalXor", "LogicalEquiv",
        "LogicalAndReverse", "LogicalAndInverted", "LogicalOrReverse", "LogicalOrInverted", "Multiply", "Screen", "Overlay", "Darken", "Lighten",
        "ColorDodge", "ColorBurn", "HardLight", "SoftLight", "Difference", "Exclusion", "HSLHue", "HSLSaturation", "HSLColor", "HSLLuminosity"];

    /// <summary>Every command, a word Unity reads in two places (a Stencil's Pass, a SubShader's) once for each.</summary>
    public static readonly IReadOnlyList<ShaderLabCommand> All =
    [
        new("Shader", ShaderLabPlace.Top, ShaderLabShape.Named, "Shader \"Name\" { … }") { Inner = ShaderLabPlace.Shader },
        new("Properties", ShaderLabPlace.Shader, ShaderLabShape.Block, "Properties { _Name (\"Shown name\", Type) = default … }") { Inner = ShaderLabPlace.Properties },
        new("SubShader", ShaderLabPlace.Shader | ShaderLabPlace.Category, ShaderLabShape.Block, "SubShader { Tags { … } Pass { … } }") { Inner = ShaderLabPlace.SubShader },
        new("Category", ShaderLabPlace.Shader, ShaderLabShape.Block, "Category { … SubShader { … } }") { Inner = ShaderLabPlace.Category },
        new("Fallback", ShaderLabPlace.Shader | ShaderLabPlace.Category, ShaderLabShape.Fallback, "Fallback \"Shader name\" | Off"),
        new("CustomEditor", ShaderLabPlace.Shader, ShaderLabShape.Strings, "CustomEditor \"Class name\""),
        new("CustomEditorForRenderPipeline", ShaderLabPlace.Shader, ShaderLabShape.Strings, "CustomEditorForRenderPipeline \"Class name\" \"Pipeline asset type\"") { Count = 2 },
        new("Dependency", ShaderLabPlace.Shader, ShaderLabShape.Dependency, "Dependency \"Name\" = \"Shader name\""),
        new("Pass", ShaderLabPlace.SubShader, ShaderLabShape.Block, "Pass { Name \"…\" Tags { … } … }") { Inner = ShaderLabPlace.Pass },
        new("UsePass", ShaderLabPlace.SubShader | ShaderLabPlace.Category, ShaderLabShape.Strings, "UsePass \"Shader name/PASS NAME\""),
        new("GrabPass", ShaderLabPlace.SubShader | ShaderLabPlace.Category, ShaderLabShape.Unread, "GrabPass { \"_TextureName\" }") { Legacy = true },
        new("Tags", Passes, ShaderLabShape.Block, "Tags { \"Key\" = \"Value\" … }") { Inner = ShaderLabPlace.Tags },
        new("LOD", Passes, ShaderLabShape.Number, "LOD 300"),
        new("Name", ShaderLabPlace.SubShader | ShaderLabPlace.Pass, ShaderLabShape.Strings, "Name \"Pass name\""),
        new("PackageRequirements", ShaderLabPlace.SubShader | ShaderLabPlace.Pass, ShaderLabShape.Unread, "PackageRequirements { \"package\" : \"version\" … }"),
        new("Cull", Passes, ShaderLabShape.Values, "Cull Back | Front | Off") { Values = ["Back", "Front", "Off"] },
        new("ZWrite", Passes, ShaderLabShape.Values, "ZWrite On | Off") { Values = OnOff },
        new("ZTest", Passes, ShaderLabShape.Values, "ZTest Less | Greater | LEqual | GEqual | Equal | NotEqual | Always") { Values = Comparisons, AlsoTaken = ["Off", "Disabled"] },
        new("ZClip", Passes, ShaderLabShape.Values, "ZClip True | False") { Values = ["True", "False"], AlsoTaken = OnOff },
        new("Conservative", Passes, ShaderLabShape.Values, "Conservative True | False") { Values = ["True", "False"], AlsoTaken = OnOff },
        new("AlphaToMask", Passes, ShaderLabShape.Values, "AlphaToMask On | Off") { Values = OnOff },
        new("Blend", Passes, ShaderLabShape.Fitting, "Blend [target] Source Destination [, SourceAlpha DestinationAlpha] | Off")
        {
            Values = BlendFactors, PerGroup = 2, MostGroups = 2, Targeted = true, Alone = "Off", GroupsSaid = ShaderLabWords.TakesFactors,
        },
        new("BlendOp", Passes, ShaderLabShape.Fitting, "BlendOp [target] Operation [, AlphaOperation]")
        {
            Values = BlendOperations, PerGroup = 1, MostGroups = 2, Targeted = true, GroupsSaid = ShaderLabWords.TakesOperations,
        },
        new("ColorMask", Passes, ShaderLabShape.Fitting, "ColorMask RGBA | RGB | A | 0 [target]") { Values = ["RGBA", "RGB", "R", "G", "B", "A", "0"] },
        new("Offset", Passes, ShaderLabShape.Fitting, "Offset factor, units") { PerGroup = 1, LeastGroups = 2, MostGroups = 2, GroupsSaid = ShaderLabWords.TakesNumbers },
        new("Stencil", Passes, ShaderLabShape.Block, "Stencil { Ref 1 Comp Always Pass Replace }") { Inner = ShaderLabPlace.Stencil },
        new("Lighting", Passes, ShaderLabShape.Values, "Lighting On | Off") { Values = OnOff, Legacy = true },
        new("SeparateSpecular", Passes, ShaderLabShape.Values, "SeparateSpecular On | Off") { Values = OnOff, Legacy = true },
        new("ColorMaterial", Passes, ShaderLabShape.Values, "ColorMaterial AmbientAndDiffuse | Emission") { Values = ["AmbientAndDiffuse", "Emission"], Legacy = true },
        new("AlphaTest", Passes, ShaderLabShape.Fitting, "AlphaTest Off | Comparison value") { Values = [.. Comparisons, "Off"], Legacy = true },
        new("Material", Passes, ShaderLabShape.Unread, "Material { Diffuse [_Color] … }") { Legacy = true },
        new("Fog", Passes, ShaderLabShape.Unread, "Fog { Mode Off }") { Legacy = true },
        new("SetTexture", ShaderLabPlace.Pass, ShaderLabShape.Unread, "SetTexture [_MainTex] { combine texture * primary }") { Legacy = true },
        new("BindChannels", Passes, ShaderLabShape.Unread, "BindChannels { Bind \"vertex\", vertex … }") { Legacy = true },
        new("Color", Passes, ShaderLabShape.Unread, "Color (r, g, b, a) | [_Color]") { Legacy = true },
        new("Ref", ShaderLabPlace.Stencil, ShaderLabShape.Number, "Ref 0…255"),
        new("ReadMask", ShaderLabPlace.Stencil, ShaderLabShape.Number, "ReadMask 0…255"),
        new("WriteMask", ShaderLabPlace.Stencil, ShaderLabShape.Number, "WriteMask 0…255"),
        Compare("Comp"), Compare("CompFront"), Compare("CompBack"),
        Operation("Pass"), Operation("Fail"), Operation("ZFail"), Operation("PassFront"), Operation("PassBack"), Operation("FailFront"),
        Operation("FailBack"), Operation("ZFailFront"), Operation("ZFailBack"),
        Program("HLSLPROGRAM", "ENDHLSL", included: false), Program("HLSLINCLUDE", "ENDHLSL", included: true),
        Program("CGPROGRAM", "ENDCG", included: false), Program("CGINCLUDE", "ENDCG", included: true),
        Program("GLSLPROGRAM", "ENDGLSL", included: false), Program("GLSLINCLUDE", "ENDGLSL", included: true),
    ];

    /// <summary>Every type a property is declared as, Range written with its least and most.</summary>
    public static readonly IReadOnlyList<string> PropertyTypes = ["Float", "Int", "Integer", "Range", "Color", "Vector", "2D", "2DArray", "3D", "Cube", "CubeArray", "Any"];

    /// <summary>How a property of a type writes its default: a number, a colour's or vector's numbers, or a texture's name.</summary>
    public static string DefaultOf(string type) =>
        type.Equals("Range", StringComparison.OrdinalIgnoreCase) || type.Equals("Float", StringComparison.OrdinalIgnoreCase) ? "1.0"
        : type.Equals("Int", StringComparison.OrdinalIgnoreCase) || type.Equals("Integer", StringComparison.OrdinalIgnoreCase) ? "1"
        : type.Equals("Color", StringComparison.OrdinalIgnoreCase) || type.Equals("Vector", StringComparison.OrdinalIgnoreCase) ? "(1, 1, 1, 1)"
        : "\"white\" {}";

    /// <summary>The tags Unity, URP and HDRP read, with the values each takes.</summary>
    public static readonly IReadOnlyList<ShaderLabTag> Tags =
    [
        new("RenderPipeline", ShaderLabPlace.SubShader | ShaderLabPlace.Pass, ["UniversalPipeline", "HDRenderPipeline"]),
        new("Queue", ShaderLabPlace.SubShader, ["Background", "Geometry", "AlphaTest", "Transparent", "Overlay"]),
        new("RenderType", ShaderLabPlace.SubShader, ["Opaque", "Transparent", "TransparentCutout", "Background", "Overlay", "TreeOpaque",
            "TreeTransparentCutout", "TreeBillboard", "Grass", "GrassBillboard"]),
        new("DisableBatching", ShaderLabPlace.SubShader, ["True", "False", "LODFading"]),
        new("ForceNoShadowCasting", ShaderLabPlace.SubShader, ["True", "False"]),
        new("IgnoreProjector", ShaderLabPlace.SubShader, ["True", "False"]),
        new("CanUseSpriteAtlas", ShaderLabPlace.SubShader, ["True", "False"]),
        new("PreviewType", ShaderLabPlace.SubShader, ["Sphere", "Plane", "Skybox"]),
        new("UniversalMaterialType", ShaderLabPlace.SubShader | ShaderLabPlace.Pass, ["Lit", "SimpleLit", "ComplexLit", "Unlit"]),
        new("LightMode", ShaderLabPlace.Pass, ["UniversalForward", "UniversalForwardOnly", "UniversalGBuffer", "Universal2D", "ShadowCaster", "DepthOnly",
            "DepthNormals", "DepthNormalsOnly", "Meta", "SRPDefaultUnlit", "MotionVectors", "XRMotionVectors", "Always", "ForwardBase", "ForwardAdd",
            "Deferred", "Vertex", "VertexLMRGBM", "VertexLM"]),
        new("PassFlags", ShaderLabPlace.Pass, ["OnlyDirectional"]),
        new("RequireOptions", ShaderLabPlace.Pass, ["SoftVegetation"]),
    ];

    /// <summary>The command a word is in a place, in any letter case; null for one the place takes none of.</summary>
    public static ShaderLabCommand? In(string word, ShaderLabPlace place) =>
        All.FirstOrDefault(c => (c.Places & place) != 0 && c.Name.Equals(word, StringComparison.OrdinalIgnoreCase));

    /// <summary>The command a word is anywhere, in any letter case; null for one ShaderLab has none of.</summary>
    public static ShaderLabCommand? Named(string word) => All.FirstOrDefault(c => c.Name.Equals(word, StringComparison.OrdinalIgnoreCase));

    /// <summary>The blocks of places, each by the command that opens it (SubShader, Pass); none for the file's top and an unread
    /// block's inside.</summary>
    public static IReadOnlyList<string> BlocksOf(ShaderLabPlace places) =>
        [.. Enum.GetValues<ShaderLabPlace>().Where(p => p is not (ShaderLabPlace.None or ShaderLabPlace.Top) && (places & p) != 0)
            .Select(p => All.FirstOrDefault(c => c.Inner == p)?.Name).OfType<string>()];

    /// <summary>The word that ends a program begun by <paramref name="begun"/> (ENDHLSL for HLSLPROGRAM), written as Unity
    /// writes both; null for a word that begins none.</summary>
    public static string? EndOf(string begun) => All.FirstOrDefault(c => c.Shape == ShaderLabShape.Program && c.Name == begun)?.Values[0];

    private static ShaderLabCommand Compare(string name) =>
        new(name, ShaderLabPlace.Stencil, ShaderLabShape.Values, $"{name} Less | Greater | LEqual | GEqual | Equal | NotEqual | Always | Never") { Values = Comparisons };

    private static ShaderLabCommand Operation(string name) =>
        new(name, ShaderLabPlace.Stencil, ShaderLabShape.Values, $"{name} Keep | Zero | Replace | IncrSat | DecrSat | Invert | IncrWrap | DecrWrap") { Values = StencilOperations };

    /// <summary>A program's first word, its last as its one value, and the blocks it stands in: an include in the Shader's too.</summary>
    private static ShaderLabCommand Program(string name, string end, bool included) =>
        new(name, included ? Passes | ShaderLabPlace.Shader : Passes, ShaderLabShape.Program, $"{name} … {end}") { Values = [end] };
}
