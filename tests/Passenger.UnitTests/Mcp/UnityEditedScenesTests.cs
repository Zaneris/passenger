using System.Text.Json;
using Passenger.App.Mcp;

namespace Passenger.UnitTests.Mcp;

/// <summary>What engine_editor's read tells an agent of the scene the Unity Editor edits: whether it is saved, its GameObjects
/// held to what an answer holds, saying how many it left out, and one GameObject's properties with Unity's types and their
/// values as JSON, a struct's none.</summary>
public class UnityEditedScenesTests
{
    /// <summary>An answer written as an agent reads it: its members' names in camel case, none with no value.</summary>
    private static readonly JsonSerializerOptions Written = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    private static EngineEditorAnswer Read(string json)
    {
        using JsonDocument read = JsonDocument.Parse(json);
        return UnityEditedScenes.Of(read.RootElement.Clone());
    }

    [Fact]
    public void The_Unity_Editors_scene_is_read_held_to_an_answers_room_and_a_GameObjects_properties_typed() => Cases.All(
        ("a scene too large for one answer keeps its first GameObjects and says how many it left out", A_scene_too_large_for_one_answer_keeps_its_first_GameObjects_and_says_how_many_it_left_out),
        ("a GameObjects properties keep their types and values as JSON", A_GameObjects_properties_keep_their_types_and_values_as_JSON));

    private void A_scene_too_large_for_one_answer_keeps_its_first_GameObjects_and_says_how_many_it_left_out()
    {
        string objects = string.Join(", ", Enumerable.Range(0, 3000).Select(i => $$"""{ "path": "Level/Enemy[{{i}}]", "components": ["Transform", "Enemy"] }"""));
        EngineEditorAnswer read = Read($$"""{ "scene": "Assets/Main.unity", "unsaved": true, "objects": [{{objects}}], "beyond": 2000 }""");
        int kept = read.Objects!.Count;
        Assert.True(kept is > 100 and < 3000 && read.Objects[0].Path == "Level/Enemy[0]" && JsonSerializer.Serialize(read, Written).Length < AgentAnswers.MostCharacters,
            $"A read of 5,000 GameObjects kept {kept}, its first {read.Objects[0].Path}, past an answer's room or none of it");
        Assert.Equal($"Assets/Main.unity as the Unity Editor holds it, with changes not yet saved; {Passenger.Core.Numbers.Said(5000 - kept)} more GameObjects left out: read one by its object for its components", read.Said);
    }

    private void A_GameObjects_properties_keep_their_types_and_values_as_JSON()
    {
        EngineEditorAnswer read = Read("""
            { "scene": "Assets/Main.unity", "unsaved": false, "object": "Wheel", "components": [
              { "type": "Spinner", "properties": [{ "path": "Speed", "type": "float", "value": 1.5 }, { "path": "Axis", "type": "Vector3", "value": [0, 1, 0] },
                                                  { "path": "Settings", "type": "SpinSettings" }] },
              { "type": "Missing" }] }
            """);
        Assert.Equal("Wheel in Assets/Main.unity as the Unity Editor holds it, saved", read.Said);
        UnityProperty[] spinner = [.. read.Components![0].Properties!];
        Assert.Equal(["1.5", "[0, 1, 0]", null], spinner.Select(p => p.Value?.GetRawText()));
        Assert.Equal(["float", "Vector3", "SpinSettings"], spinner.Select(p => p.Type));
        Assert.Null(read.Components[1].Properties);
    }
}
