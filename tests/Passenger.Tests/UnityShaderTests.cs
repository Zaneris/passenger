using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>A Unity shader as a person writes one, no Unity needed: a URP shader's ShaderLab and HLSL and an HLSL include open in
/// their colours with the shader's blocks and program folding, a ShaderLab mistake is marked in words that say what is
/// wrong, completion, typed or asked by its keys, offers a Pass's commands, a command's values and a property's types, a
/// hover card says what the list's card does, and Structure shows the Shader's properties, SubShader and Pass.</summary>
public sealed class UnityShaderTests : FileColoursFolder
{
    private const string Shader = """
        Shader "Custom/Ripple"
        {
            Properties
            {
                [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
                [HDR] _Tint ("Tint", Color) = (1, 1, 1, 1)
                _Speed ("Speed", Range(0, 8)) = 2
            }

            SubShader
            {
                Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

                Pass
                {
                    Name "Ripple"
                    Tags { "LightMode" = "UniversalForward" }
                    Cull Back
                    Blend SrcAlpha OneMinusSrcAlpha

                    HLSLPROGRAM
                    #pragma vertex vert
                    #pragma fragment frag
                    #include "Ripple.hlsl"

                    half4 frag(Varyings input) : SV_Target
                    {
                        return Ripple(input.uv) * _Tint;
                    }
                    ENDHLSL
                }
            }
            Fallback Off
        }

        """;

    private const string Include = """
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

        Texture2D _BaseMap;
        SamplerState sampler_BaseMap;
        float _Speed;

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
        };

        half4 Ripple(float2 uv)
        {
            return _BaseMap.Sample(sampler_BaseMap, uv + sin(_Speed));
        }

        """;

    [AvaloniaFact]
    public void A_Unity_shader_is_coloured_checked_completed_and_outlined()
    {
        MainWindow window = Window();
        try
        {
            Flow.Step("A URP shader and its HLSL include open in their colours, the shader folding by its blocks and program",
                () => A_URP_shader_and_its_HLSL_include_open_in_their_colours_the_shader_folding_by_its_blocks_and_program(window));
            Flow.Step("A ShaderLab mistake is marked in words that say what is wrong", () => A_ShaderLab_mistake_is_marked_in_words_that_say_what_is_wrong(window));
            Flow.Step("Completion offers a Passs commands a commands values and a propertys types", () => Completion_offers_a_Passs_commands_a_commands_values_and_a_propertys_types(window));
            Flow.Step("A blocks word is completed with its braces as the files blocks stand", () => A_blocks_word_is_completed_with_its_braces_as_the_files_blocks_stand(window));
            Flow.Step("A commands a tags and a property types hover card says what their list card says",
                () => A_commands_a_tags_and_a_property_types_hover_card_says_what_their_list_card_says(window));
            Flow.Step("Structure shows the Shaders properties SubShader and Pass", () => Structure_shows_the_Shaders_properties_SubShader_and_Pass(window));
        }
        finally
        {
            window.Close();
        }
    }

    private void A_URP_shader_and_its_HLSL_include_open_in_their_colours_the_shader_folding_by_its_blocks_and_program(MainWindow window)
    {
        CodeEditor include = Open(window, "Ripple.hlsl", Include);
        Assert.True(window.EditorArea.Active!.Language == Passenger.Languages.Language.Hlsl, $"An .hlsl file opened as {window.EditorArea.Active.Language}");
        (string Stretch, TokenKind Kind)[] hlsl = [("#include", TokenKind.Keyword), ("struct", TokenKind.Keyword), ("float4", TokenKind.Keyword), ("Texture2D", TokenKind.Class),
            ("sin", TokenKind.Method), ("return", TokenKind.Keyword)];
        foreach ((string stretch, TokenKind kind) in hlsl)
        {
            Assert.True(KindOf(include, stretch) == kind, $"The include's {stretch} was coloured as {KindOf(include, stretch, settle: false)}, not as {kind}");
        }
        CodeEditor shader = Open(window, "Ripple.shader", Shader);
        Assert.True(window.EditorArea.Active!.Language == Passenger.Languages.Language.ShaderLab, $"A .shader file opened as {window.EditorArea.Active.Language}");
        (string Stretch, TokenKind Kind)[] shaderLab = [("MainTexture", TokenKind.Class), ("SubShader", TokenKind.Keyword), ("Cull", TokenKind.Keyword), ("_Tint", TokenKind.Field), ("Range", TokenKind.Class),
            ("SrcAlpha", TokenKind.EnumMember), ("HLSLPROGRAM", TokenKind.Keyword), ("half4", TokenKind.Keyword), ("\"Custom/Ripple\"", TokenKind.String)];
        foreach ((string stretch, TokenKind kind) in shaderLab)
        {
            Assert.True(KindOf(shader, stretch) == kind, $"The shader's {stretch} was coloured as {KindOf(shader, stretch, settle: false)}, not as {kind}");
        }
        TextSnapshot text = shader.Document.Snapshot;
        int pass = text.GetLineFromOffset(Shader.IndexOf("Pass\n", StringComparison.Ordinal));
        int program = text.GetLineFromOffset(Shader.IndexOf("HLSLPROGRAM", StringComparison.Ordinal));
        Ui.WaitFor(() => shader.FoldRegions.Any(r => text.GetLineFromOffset(r.Start) == program && r.Placeholder.EndsWith("ENDHLSL", StringComparison.Ordinal))
            && shader.FoldRegions.Any(r => text.GetLineFromOffset(r.Start) == pass && r.Placeholder == FoldPlaceholder.InBraces),
            () => $"the shader to fold its Pass onto its line, as C# folds a brace alone, and its program: {string.Join(", ", shader.FoldRegions.Select(r => $"{text.GetLineFromOffset(r.Start) + 1}:{r.Placeholder}"))}");
    }

    private void A_ShaderLab_mistake_is_marked_in_words_that_say_what_is_wrong(MainWindow window)
    {
        CodeEditor shader = Open(window, "Ripple.shader", Shader);
        Assert.True(window.EditorArea.Active!.Markers.Count == 0, $"The shader Unity compiles was marked: {Said(window)}");
        Ui.PlaceAfter(shader, "Cull");
        shader.Focus();
        Ui.Press(window, "BACK_SPACE");
        Ui.WaitFor(() => window.EditorArea.Active!.Markers.Any(m => m.Message == "ShaderLab has no command Cul"), () => $"the misspelt Cull to be marked: {Said(window)}");
        Marker marked = window.EditorArea.Active!.Markers.First(m => m.Message == "ShaderLab has no command Cul");
        Assert.True(marked.Kind == MarkerKind.Error && shader.Document.Snapshot.GetText(marked.Range.Start, marked.Range.Length) == "Cul",
            $"The mark was a {marked.Kind} on '{shader.Document.Snapshot.GetText(marked.Range.Start, marked.Range.Length)}', not an error on the word");
        window.KeyTextInput("l");
        Ui.WaitFor(() => window.EditorArea.Active!.Markers.Count == 0, () => $"the mark to go once mended: {Said(window)}");
    }

    private void Completion_offers_a_Passs_commands_a_commands_values_and_a_propertys_types(MainWindow window)
    {
        CodeEditor shader = Open(window, "Ripple.shader", Shader);
        Ui.PlaceAfter(shader, "Cull Back");
        shader.Focus();
        Ui.Press(window, "ENTER");
        Ui.Press(window, Ui.Shortcut(AppActions.Complete));
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("ZWrite") && window.Assist.CompletionLabels.Contains("Name"),
            () => $"a Pass's commands to be offered, asked with nothing typed: {string.Join(", ", window.Assist.CompletionLabels.Take(12))}");
        Assert.DoesNotContain("SubShader", window.Assist.CompletionLabels);
        Ui.Press(window, "ESCAPE");
        window.KeyTextInput("ZWrite ");
        Ui.Press(window, Ui.Shortcut(AppActions.Complete));
        Ui.WaitFor(() => window.Assist.CompletionLabels.SequenceEqual(["On", "Off"]), () => $"ZWrite's values to be offered after its space: {string.Join(", ", window.Assist.CompletionLabels)}");
        (string value, string valueCard) = Ui.FirstItemsCard(window);
        Assert.True(valueCard.Contains("ZWrite On | Off", StringComparison.Ordinal) && valueCard.Contains("Goes in", StringComparison.Ordinal),
            $"{value}'s card was to say how ZWrite is written and the blocks it goes in; it says {valueCard}");
        Ui.Press(window, "ESCAPE");
        Ui.PlaceAfter(shader, "= (1, 1, 1, 1)");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("_Glow (\"Glow\", ");
        window.KeyTextInput("C");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Color") && window.Assist.CompletionLabels.Contains("Cube"),
            () => $"the property types to be offered: {string.Join(", ", window.Assist.CompletionLabels)}");
        (string first, string card) = Ui.FirstItemsCard(window);
        Assert.True(card.Contains($"_Name (\"Shown name\", {first}) = ", StringComparison.Ordinal), $"{first}'s card was to say how a property of it is written; it says {card}");
        Ui.Press(window, "ESCAPE");
    }

    /// <summary>In a Unity project: Go to Declaration from a property's use in the shader's HLSL to its line in Properties,
    /// from an include's line to its file, and from the include's HLSL to the shader's line; Find Usages from that line
    /// lists both files' uses; and a surface shader, which the project's Unity compiles none of, is marked.</summary>
    [AvaloniaFact]
    public void A_propertys_uses_in_a_shader_and_its_include_lead_to_its_line_and_are_listed_from_it()
    {
        string project = PathNames.Canonical(folder);
        TestFolders.Write(project, UnityProject.VersionFile, $"m_EditorVersion: {SupportedVersions.Unity.Tested}\n");
        string shader = TestFolders.Write(project, "Assets/Shaders/Ripple.shader", Shader);
        string include = TestFolders.Write(project, "Assets/Shaders/Ripple.hlsl", Include);
        string surface = TestFolders.Write(project, "Assets/Shaders/Old.shader", "Shader \"Old\"\n{\n    SubShader\n    {\n        CGPROGRAM\n        #pragma surface surf Lambert\n        ENDCG\n    }\n}\n");
        MainWindow window = Ui.OpenFolder(project, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Session.Workspace?.Unity is not null, () => $"the folder to be read as a Unity project: {Ui.Said(window)}");
            GoesTo(shader, "Ripple(input.uv) * _Ti", shader, "_Tint (\"Tint\"");
            GoesTo(shader, "#include \"Rip", include, "#include \"Packages");
            GoesTo(include, "sin(_Sp", shader, "_Speed (\"Speed\"");
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "[MainTexture] _Base");
            Ui.Run(window, AppActions.FindUsages);
            string[] expected = ["Ripple.hlsl:15", "Ripple.hlsl:3", "Ripple.hlsl:4", "Ripple.shader:5"];
            string[] Listed() => [.. window.Find.Rows.Select(r => r.Usage).OfType<Usage>().Select(u => $"{Path.GetFileName(u.Path)}:{u.Line + 1}").Distinct().Order(StringComparer.Ordinal)];
            Ui.WaitFor(() => Listed().SequenceEqual(expected),
                () => $"Find Usages of _BaseMap to list its uses, its sampler's among them: {string.Join(", ", Listed())}; {Ui.Said(window)}");
            window.OpenFile(surface);
            Ui.WaitFor(() => window.EditorArea.Active?.Path == surface && window.EditorArea.Active.Markers.Any(m => m.Message == ShaderLabWords.SurfaceShader.English),
                () => $"the surface shader to be marked: {Said(window)}");
        }
        finally
        {
            window.Close();
        }

        void GoesTo(string from, string place, string to, string line)
        {
            window.OpenFile(from);
            Ui.WaitFor(() => window.EditorArea.ActiveFile?.Path == from, () => $"{from} to open: {Ui.Said(window)}");
            Ui.PlaceAfter(window.EditorArea.CodeEditor, place);
            window.EditorArea.CodeEditor.Focus();
            Assert.Null(window.Actions.Run(AppActions.GoToDeclaration)?.Shown);
            string text = File.ReadAllText(to);
            int declared = text[..text.IndexOf(line, StringComparison.Ordinal)].Count(c => c == '\n');
            Ui.WaitFor(() => window.EditorArea.ActiveFile?.Path == to && LineOf(window.EditorArea.CodeEditor) == declared,
                () => $"Go to Declaration to lead from {place} to {Path.GetFileName(to)}:{declared + 1}: at {window.EditorArea.ActiveFile?.Path}:{LineOf(window.EditorArea.CodeEditor) + 1}; {Ui.Said(window)}");
        }
    }

    private static int LineOf(CodeEditor editor) => editor.Document.Snapshot.GetLineFromOffset(editor.Selections.Primary.Caret);

    private void A_blocks_word_is_completed_with_its_braces_as_the_files_blocks_stand(MainWindow window)
    {
        CodeEditor shader = Open(window, "Ripple.shader", Shader);
        Ui.PlaceAfter(shader, "Cull Back");
        shader.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("S");
        window.KeyTextInput("tenci");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Stencil"), () => $"Stencil to be offered: {string.Join(", ", window.Assist.CompletionLabels)}");
        Assert.DoesNotContain("SetTexture", window.Assist.CompletionLabels);
        Ui.Press(window, "ENTER");
        const string At = "            ";
        Ui.WaitFor(() => shader.Document.Snapshot.ToString().Contains($"{At}Cull Back\n{At}Stencil\n{At}{{\n{At}    \n{At}}}\n", StringComparison.Ordinal),
            () => $"Stencil to be written with its braces on lines of their own, as the shader's blocks have them:\n{shader.Document.Snapshot}");
        window.KeyTextInput("Ref 1");
        Ui.WaitFor(() => shader.Document.Snapshot.ToString().Contains($"{At}{{\n{At}    Ref 1\n{At}}}", StringComparison.Ordinal), () => $"what is typed next to go inside them:\n{shader.Document.Snapshot}");
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "ESCAPE");
    }

    private void A_commands_a_tags_and_a_property_types_hover_card_says_what_their_list_card_says(MainWindow window)
    {
        CodeEditor shader = Open(window, "Ripple.shader", Shader);
        (string Over, string Says)[] cards = [("Cull Back", "Cull Back | Front | Off"), ("\"LightMode\"", "\"LightMode\" = \"UniversalForward |"),
            ("Color) = ", "_Name (\"Shown name\", Color) = (1, 1, 1, 1)"), ("Pass\n", "Goes in SubShader")];
        foreach ((string over, string says) in cards)
        {
            string card = Hover(window, shader, over);
            Assert.True(card.Contains(says, StringComparison.Ordinal), $"The hover card over {over} was to say {says}; it says {card}");
        }
    }

    /// <summary>The hover card's words once the pointer rests on a piece of the editor's text, just inside its start.</summary>
    private static string Hover(MainWindow window, CodeEditor editor, string text)
    {
        window.MouseMove(new Avalonia.Point(0, 0), Avalonia.Input.RawInputModifiers.None);
        Ui.WaitFor(() => window.Assist.HoverText is null, "the last card to go");
        Ui.RestOn(editor, editor.Document.Snapshot.ToString().IndexOf(text, StringComparison.Ordinal) + 1 + (text.StartsWith('"') ? 1 : 0));
        Ui.WaitFor(() => window.Assist.HoverText is not null, $"the card on {text}");
        return window.Assist.HoverText!;
    }

    private void Structure_shows_the_Shaders_properties_SubShader_and_Pass(MainWindow window)
    {
        Open(window, "Ripple.shader", Shader);
        Ui.Run(window, AppActions.ShowStructure, settle: false);
        StructureView structure = window.StructureView;
        (string, int)[] expected = [("Custom/Ripple", 0), ("Properties", 1), ("_BaseMap", 2), ("_Tint", 2), ("_Speed", 2), ("SubShader", 1), ("Ripple", 2)];
        Ui.WaitFor(() => structure.Rows.Select(r => (r.Name, r.Depth)).SequenceEqual(expected),
            () => $"Structure to show the shader's blocks: {string.Join(", ", structure.Rows.Select(r => $"{new string(' ', r.Depth)}{r.Name} {r.Detail?.English}"))} ({structure.Said})");
        Assert.True(structure.Rows[4].Detail?.English == "Range(0, 8)" && structure.Rows[5].Detail?.English == "UniversalPipeline" && structure.Rows[6].Detail?.English == "UniversalForward",
            $"Structure did not give a property's type, the SubShader's pipeline or the Pass's light mode: {string.Join(", ", structure.Rows.Select(r => r.Detail?.English))}");
    }

    private static string Said(MainWindow window) => string.Join(" | ", window.EditorArea.Active?.Markers.Select(m => m.Message) ?? []);
}
