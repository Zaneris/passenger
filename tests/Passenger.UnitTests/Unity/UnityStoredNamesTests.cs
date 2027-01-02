using Passenger.App.Unity;
using Passenger.Text;

namespace Passenger.UnitTests.Unity;

/// <summary>A field of a Unity script renamed with its stored values kept: the attribute saying its earlier name stands before it, and no code beside it is written again.</summary>
public sealed class UnityStoredNamesTests
{
    private const string Using = "using UnityEngine.Serialization;\n", Kept = "[FormerlySerializedAs(\"old\")]";

    /// <summary>Each code marks the field's name by a bar before it.</summary>
    [Fact]
    public void The_attribute_keeping_a_fields_values_repeats_nothing_beside_it() => Cases.Each<(string Code, string Written)>(
        [
            ($"{Using}class A\n{{\n    public int |old;\n}}\n", $"{Using}class A\n{{\n    {Kept}\n    public int old;\n}}\n"),
            ($"{Using}class A\n{{\n    public int width; public int |old;\n}}\n", $"{Using}class A\n{{\n    public int width; {Kept} public int old;\n}}\n"),
            ($"{Using}[System.Serializable] public class Stat {{ public int |old; }}\n", $"{Using}[System.Serializable] public class Stat {{ {Kept} public int old; }}\n"),
            ($"{Using}class A\n{{\n    [Range(0, 1)] public float |old;\n}}\n", $"{Using}class A\n{{\n    {Kept}\n    [Range(0, 1)] public float old;\n}}\n"),
            ($"{Using}class A\n{{\n    /* how far */ public int |old;\n}}\n", $"{Using}class A\n{{\n    /* how far */ {Kept} public int old;\n}}\n"),
            ("class A\n{\n\tint |old;\n}\n", $"{Using}\nclass A\n{{\n\t{Kept}\n\tint old;\n}}\n"),
            ("using UnityEngine; // ours\nclass A\n{\n    int |old;\n}\n", $"using UnityEngine; // ours\n{Using}class A\n{{\n    {Kept}\n    int old;\n}}\n"),
            ("using UnityEngine; class A { int |old; }\n", $"using UnityEngine; using UnityEngine.Serialization; class A {{ {Kept} int old; }}\n"),
            ("class A { int one, |old; }\n", "class A { int one, old; }\n"),
        ],
        row =>
        {
            string code = row.Code.Replace("|", string.Empty, StringComparison.Ordinal);
            Assert.Equal(row.Written, TextEdit.Applied(code, UnityStoredNames.KeptUnder(code, row.Code.IndexOf('|', StringComparison.Ordinal), "old")));
        },
        row => row.Code);
}
