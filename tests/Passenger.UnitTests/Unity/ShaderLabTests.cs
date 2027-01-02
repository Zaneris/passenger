using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.UnitTests.Unity;

/// <summary>A Unity shader's ShaderLab read as Unity's ShaderLab reference writes it: a URP shader's blocks, properties and tags
/// read with nothing marked, each kind of mistake marked where it stands in words that say what is wrong, and what completion
/// offers at each place: a block's commands, a command's values, a property's types and a Tags block's keys and values.</summary>
public sealed class ShaderLabTests
{
    /// <summary>A URP shader of the forms Unity's own shaders write: attributes, every kind of default, several commands on a
    /// line, a Blend with an alpha pair, a Stencil block, a program with HLSL braces and strings, and Fallback Off.</summary>
    private const string Glow = """
        Shader "Custom/Glow"
        {
            Properties
            {
                [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
                [HDR] _GlowColor ("Glow", Color) = (1, .5, 0)
                _Strength ("Strength", Range(-.5, 4)) = 1.5
                [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
                [HideInInspector]
                _Offset ("Offset", Vector) = (0, 0, 0, 0)
            }

            SubShader
            {
                Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+1" }
                LOD 100

                Pass
                {
                    Name "ForwardGlow"
                    Tags { "LightMode" = "UniversalForward" }
                    Cull [_Cull] ZWrite On ZTest LEqual
                    Blend SrcAlpha OneMinusSrcAlpha, One Zero
                    ColorMask RGB
                    Stencil
                    {
                        Ref 2
                        Comp Always
                        Pass Replace
                    }

                    HLSLPROGRAM
                    #pragma vertex vert
                    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
                    struct Attributes { float4 positionOS : POSITION; };
                    float4 frag() : SV_Target { return _GlowColor; }
                    ENDHLSL
                }
            }
            Fallback Off
        }

        """;

    [Fact]
    public void ShaderLab_is_read_as_Unity_reads_it() => Cases.All(
        ("a URP shader is read whole with nothing marked", A_URP_shader_is_read_whole_with_nothing_marked),
        ("each kind of mistake is marked where it stands", Each_kind_of_mistake_is_marked_where_it_stands),
        ("a property is told from every place that names it and nothing else is", A_property_is_told_from_every_place_that_names_it_and_nothing_else_is),
        ("a surface shader is told and only a Unity that compiles none refuses it", A_surface_shader_is_told_and_only_a_Unity_that_compiles_none_refuses_it),
        ("one mistake is marked once where it stands and the reading goes on past its line", One_mistake_is_marked_once_where_it_stands_and_the_reading_goes_on_past_its_line),
        ("completion offers what each place takes", Completion_offers_what_each_place_takes));

    private static void One_mistake_is_marked_once_where_it_stands_and_the_reading_goes_on_past_its_line()
    {
        (string Right, string Wrong, string Marked, string Said)[] mistakes =
        [
            ("\"RenderType\" = \"Opaque\"", "\"RenderType = \"Opaque\"", "\"RenderType = \"", "A tag is written \"Key\" = \"Value\""),
            ("Name \"ForwardGlow\"", "Name \"ForwardGlow", "\"ForwardGlow", "This string is never closed"),
            ("Tags { \"LightMode\" = \"UniversalForward\" }", "Tags { \"LightMode\" = \"UniversalForward\"", "Tags", "This Tags block is never closed"),
        ];
        foreach ((string right, string wrong, string marked, string said) in mistakes)
        {
            string text = Glow.Replace(right, wrong, StringComparison.Ordinal);
            ShaderLabFile file = ShaderLabFile.Read(text);
            Assert.True(file.Problems is [{ } problem] && text[problem.Start..problem.End] == marked && problem.Said.English == said,
                $"{wrong} was to be marked once, at {marked}, as {said}, the lines after it read as written: {string.Join("; ", file.Problems.Select(p => $"{text[p.Start..p.End]}: {p.Said.English}"))}");
        }
    }

    private static void A_URP_shader_is_read_whole_with_nothing_marked()
    {
        ShaderLabFile file = ShaderLabFile.Read(Glow);
        Assert.True(file.Problems.Count == 0, $"A shader Unity compiles was marked: {string.Join("; ", file.Problems.Select(p => $"{Glow[p.Start..p.End]}: {p.Said.English}"))}");
        ShaderLabBlock shader = Assert.Single(file.Root.Blocks);
        Assert.True(shader is { Kind: "Shader", Title: "Custom/Glow", Blocks: [{ Kind: "Properties" }, { Kind: "SubShader" } sub] }
            && sub.Blocks is [{ Kind: "Pass", Title: "ForwardGlow" } pass] && pass.Tags is [("LightMode", "UniversalForward")]
            && sub.Tags.Select(t => $"{t.Key}={t.Value}").SequenceEqual(["RenderType=Opaque", "RenderPipeline=UniversalPipeline", "Queue=Geometry+1"]),
            "The shader's blocks, its Pass's name or the tags were misread, so Structure shows them wrongly");
        ShaderLabBlock properties = shader.Blocks[0];
        Assert.True(properties.Properties.Select(p => $"{p.Name}:{p.Type}").SequenceEqual(["_BaseMap:2D", "_GlowColor:Color", "_Strength:Range(-.5, 4)", "_Cull:Float", "_Offset:Vector"]),
            $"The properties were misread, so Structure lists them wrongly: {string.Join(", ", properties.Properties.Select(p => $"{p.Name}:{p.Type}"))}");
        Assert.True(file.Programs is [{ Begun: "HLSLPROGRAM", Ended: true } program] && Glow[program.Start..program.End].EndsWith("ENDHLSL", StringComparison.Ordinal),
            "The HLSL program was not read to its ENDHLSL, so its code would be read as ShaderLab");
    }

    private static void Each_kind_of_mistake_is_marked_where_it_stands()
    {
        (string Right, string Wrong, string Marked, string Said)[] mistakes =
        [
            ("Cull [_Cull]", "Cul [_Cull]", "Cul", "ShaderLab has no command Cul"),
            ("Cull [_Cull]", "Cull Bak", "Bak", "Cull takes Back"),
            ("LOD 100", "Properties { }", "Properties", "Properties goes in Shader, not in SubShader"),
            ("Range(-.5, 4)", "Ranj", "Ranj", "ShaderLab has no property type Ranj"),
            ("\"Strength\", Range", "\"Strength\" Range", "_Strength (\"Strength\" Range", "A property is written _Name (\"Shown name\", Type) = default"),
            ("(1, .5, 0)", "\"red\"", "\"red\"", "A Color property's default is written (1, 1, 1, 1)"),
            ("\"LightMode\" = \"UniversalForward\"", "\"LightMode\" \"UniversalForward\"", "\"LightMode\"", "A tag is written \"Key\" = \"Value\""),
            ("ENDHLSL", "END", "HLSLPROGRAM", "HLSLPROGRAM is never ended by ENDHLSL"),
            ("Blend SrcAlpha OneMinusSrcAlpha, One Zero", "Blend SrcAlpha", "Blend SrcAlpha", "Blend takes two factors, then two more for alpha after a comma, or Off"),
            ("(1, .5, 0)", "(1, .5, 0, 1, 1)", "(1, .5, 0, 1, 1)", "A Color property's default is written (1, 1, 1, 1)"),
        ];
        foreach ((string right, string wrong, string marked, string said) in mistakes)
        {
            string text = Glow.Replace(right, wrong, StringComparison.Ordinal);
            ShaderLabFile file = ShaderLabFile.Read(text);
            Assert.True(file.Problems.Any(p => text[p.Start..p.End] == marked && p.Said.English.StartsWith(said, StringComparison.Ordinal)),
                $"{wrong} was not marked at {marked} as {said}: {string.Join("; ", file.Problems.Select(p => $"{text[p.Start..p.End]}: {p.Said.English}"))}");
        }
        string unclosed = Glow[..Glow.LastIndexOf('}')];
        Assert.True(ShaderLabFile.Read(unclosed).Problems is [{ } never] && unclosed[never.Start..never.End] == "Shader" && never.Said.English == "This Shader block is never closed",
            "A shader whose closing brace is missing was not marked at its Shader");
    }

    private static void Completion_offers_what_each_place_takes()
    {
        string text = Glow.Replace("        ColorMask RGB", "        ColorMask RGB\n        Z", StringComparison.Ordinal)
            .Replace("LOD 100", "LOD 100\n        Cull ", StringComparison.Ordinal)
            .Replace("[HideInInspector]", "_Spin (\"Spin\", Fl)", StringComparison.Ordinal);
        ShaderLabFile file = ShaderLabFile.Read(text);
        int command = text.IndexOf("RGB\n", StringComparison.Ordinal) + "RGB\n        Z".Length;
        Assert.True(file.SpotAt(command) is { Kind: ShaderLabSpotKind.Command, Place: ShaderLabPlace.Pass } spot && text[spot.Start..command] == "Z",
            "A word begun in a Pass was not offered the Pass's commands");
        int value = text.IndexOf("Cull \n", StringComparison.Ordinal) + "Cull ".Length;
        Assert.True(file.SpotAt(value) is { Kind: ShaderLabSpotKind.Value, Command.Name: "Cull" }, "The place after Cull was not offered Cull's values");
        int filled = text.IndexOf("ZWrite On", StringComparison.Ordinal) + "ZWrite On ".Length;
        Assert.True(file.SpotAt(filled) is { Kind: ShaderLabSpotKind.Command }, "The place after a command's one value was offered its values, not the next command");
        int type = text.IndexOf("Fl)", StringComparison.Ordinal) + 2;
        Assert.True(file.SpotAt(type) is { Kind: ShaderLabSpotKind.PropertyType } typed && text[typed.Start..type] == "Fl", "A property's type was not offered the property types");
        int key = text.IndexOf("\"Queue\"", StringComparison.Ordinal) + 3;
        Assert.True(file.SpotAt(key) is { Kind: ShaderLabSpotKind.TagKey }, "A Tags block's key was not offered the tags");
        int tagValue = text.IndexOf("\"Geometry+1\"", StringComparison.Ordinal) + 3;
        Assert.True(file.SpotAt(tagValue) is { Kind: ShaderLabSpotKind.TagValue, Tag: "Queue" }, "A tag's value was not offered the values of its key");
        int code = text.IndexOf("float4 frag", StringComparison.Ordinal) + 3;
        Assert.True(file.SpotAt(code) is { Kind: ShaderLabSpotKind.None }, "HLSL inside a program was offered ShaderLab's commands");
    }

    /// <summary>A shader naming its properties in a command's brackets and in HLSL, a texture's tiling, size and sampler by the
    /// names Unity gives them, beside a comment, a string and an attribute saying the same words.</summary>
    private static void A_property_is_told_from_every_place_that_names_it_and_nothing_else_is()
    {
        const string Named = """
            Shader "Custom/_Cull"
            {
                Properties
                {
                    [_Cull] _BaseMap ("_Cull", 2D) = "white" {}
                    _Cull ("Cull", Float) = 2 // _Cull again
                }
                SubShader
                {
                    Pass
                    {
                        Cull [_Cull]
                        HLSLPROGRAM
                        #include "Tint.hlsl"
                        float4 _BaseMap_ST; // _BaseMap
                        SamplerState sampler_BaseMap;
                        #define NAME "_BaseMap"
                        float4 frag() : SV_Target { return _BaseMap.Sample(sampler_BaseMap, _BaseMap_ST.xy * 1.0f) * _BaseMapTwo; }
                        ENDHLSL
                    }
                }
            }
            """;
        ShaderLabFile file = ShaderLabFile.Read(Named);
        Assert.Empty(file.Problems);
        Cases.Each<(string Property, string[] Uses)>(
        [
            ("_Cull", ["_Cull", "_Cull"]),
            ("_BaseMap", ["_BaseMap", "_BaseMap_ST", "sampler_BaseMap", "_BaseMap", "sampler_BaseMap", "_BaseMap_ST"]),
        ], row =>
        {
            ShaderLabProperty property = file.Properties.Single(p => p.Name == row.Property);
            string[] uses = [.. file.UsesOf(property).Select(u => Named[u.Start..u.End])];
            Assert.True(uses.SequenceEqual(row.Uses) && file.UsesOf(property)[0].Start == property.Start, $"{row.Property} is named at {string.Join(", ", uses)}");
            Assert.All(file.UsesOf(property), use => Assert.Equal(row.Property, file.PropertyAt(use.Start + 1)?.Name));
        }, row => row.Property);
        Cases.Each<string>(["\"Custom/_Cull", "[_Cull] _BaseMap", "(\"_Cull\"", "// _Cull again", "NAME \"_BaseMap", "_BaseMapTwo", "HLSLPROGRAM"], place =>
            Assert.True(file.PropertyAt(Named.IndexOf(place, StringComparison.Ordinal) + place.Length - 2) is not { } told || told.Name == "_BaseMap" && place == "[_Cull] _BaseMap",
                $"The word at {place} was told as a property"));
        Assert.True(file.Hlsl.Single().Includes.Single().Path == "Tint.hlsl", "The shader's include was not read");
        Assert.True(file.BracesBelow && !ShaderLabFile.Read("Shader \"A\" {\n  SubShader {\n  }\n}\n").BracesBelow && ShaderLabFile.Read(string.Empty).BracesBelow,
            "Where a file's blocks have their braces was read wrongly, so completion writes a block unlike its others");
    }

    /// <summary>A surface shader told by its pragma alone, never by the word elsewhere; what else Unity 7 only passes over
    /// (its fixed-function commands) marked no more than before, but SetTexture outside a Pass, which it takes in none.</summary>
    private static void A_surface_shader_is_told_and_only_a_Unity_that_compiles_none_refuses_it()
    {
        const string Surface = "Shader \"A\"\n{\n  SubShader\n  {\n    Lighting Off\n    CGPROGRAM\n    // #pragma surface surf\n    #pragma surface surf Lambert\n    float surface;\n    ENDCG\n  }\n}\n";
        ShaderLabFile file = ShaderLabFile.Read(Surface);
        ShaderLabProblem told = Assert.Single(file.SurfaceShaders);
        Assert.True(told.Start == Surface.LastIndexOf("#pragma ", StringComparison.Ordinal) + 8 && Surface[told.Start..told.End] == "surface" && file.Problems.Count == 0,
            $"The surface shader was told at {told.Start} with {file.Problems.Count} problems beside it");
        Assert.True(UnityEditors.LacksSurfaceShaders(SupportedVersions.Unity.Tested) && !UnityEditors.LacksSurfaceShaders(SupportedVersions.Unity.Least) && !UnityEditors.LacksSurfaceShaders("Hub"),
            "A surface shader is refused in a Unity that compiles it, or taken in one that doesn't");
        Assert.Single(ShaderLabFile.Read("Shader \"A\"\n{\n  SubShader\n  {\n    SetTexture [_MainTex] { combine texture }\n    Pass { SetTexture [_MainTex] { combine texture } }\n  }\n}\n").Problems);
    }
}
