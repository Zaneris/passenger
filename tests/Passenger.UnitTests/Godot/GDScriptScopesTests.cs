using Passenger.Workspace.GDScript;

namespace Passenger.UnitTests.Godot;

/// <summary>Whether a name written in one place of a script is what a frame stopped in another reads by it.</summary>
public class GDScriptScopesTests
{
    private const string Script = """
        extends Node

        var speed := 3

        func walk(steps: int) -> void:
        	var total := steps * speed
        	var each := func(step): return step + total
        	var run := func(step):
        		var total_run = step
        		return total_run
        	print(total)

        func jump(speed: int) -> void:
        	var total := speed
        	print(total, "jumped")

        """;

    [Fact]
    public void A_name_is_read_in_the_frame_of_the_function_it_is_written_in() => Cases.All(
        ("in its own function", () => Assert.True(Reads("total", "var total := steps", "print(total)", "walk"))),
        ("not in another's of the same name", () => Assert.False(Reads("total", "print(total)", "print(total, ", "jump"))),
        ("a lambda's in the lambda alone", () =>
        {
            Assert.True(Reads("total_run", "return total_run", "var total_run", "<anonymous lambda>"));
            Assert.False(Reads("total_run", "return total_run", "print(total)", "walk"));
            Assert.False(Reads("total", "print(total)", "var total_run", "<anonymous lambda>"));
        }),
        ("not in a lambda on a line of its function", () => Assert.False(Reads("total", "print(total)", "var each", "<anonymous lambda>"))),
        ("the script's own wherever no local hides it", () =>
        {
            Assert.True(Reads("speed", "var speed", "print(total)", "walk"));
            Assert.False(Reads("speed", "var speed", "print(total, ", "jump"));
        }));

    private static bool Reads(string expression, string written, string stop, string function) =>
        GDScriptScopes.Reads(GDScriptTree.Parse(Script), expression, At(written), At(stop), function);

    private static int At(string code) => Script.IndexOf(code, StringComparison.Ordinal) is >= 0 and var at ? at : throw new InvalidOperationException($"The script has no {code}");
}
