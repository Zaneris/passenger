using Passenger.App.Debugging;
using Passenger.Dap;

namespace Passenger.UnitTests.Debugger;

/// <summary>ASP.NET Core's own exception as it takes an edit is known by the two frames that threw it, and nothing near it is taken for
/// it: a person told that an exception isn't theirs looks no further.</summary>
public sealed class HotReloadRaceTests
{
    private const string Looks = "   at Microsoft.AspNetCore.Components.RenderTree.Renderer.GetRequiredComponentState(Int32 componentId)";
    private const string Redraws = "   at Microsoft.AspNetCore.Components.RenderTree.Renderer.<RenderRootComponentsOnHotReload>b__64_0()";
    private const string Rest = "   at Microsoft.AspNetCore.Components.Rendering.RendererSynchronizationContext.<InvokeAsync>g__Execute|8_0(ValueTuple`3 state)\n"
        + "--- End of stack trace from previous location ---\n   at Microsoft.AspNetCore.Components.RenderTree.Renderer.RenderRootComponentsOnHotReload()\n"
        + "   at System.Threading.Tasks.Task.<>c.<ThrowAsync>b__124_1(Object state)";

    private static bool Is(string? stack, string type = "System.ArgumentException") =>
        HotReloadRace.Is(new ExceptionInfoResponse { ExceptionId = $"CLR/{type}", Details = new DapExceptionDetails { FullTypeName = type, StackTrace = stack } });

    [Fact]
    public void An_exception_of_the_renderers_own_redrawing_is_told_and_no_other() => Cases.All(
        ("as .NET throws it", () => Assert.True(Is($"{Looks}\n{Redraws}\n{Rest}"))),
        ("with another number of the compiler's, its lines ended as Windows ends them", () => Assert.True(Is($"{Looks}\r\n{Redraws.Replace("64_0", "71_2", StringComparison.Ordinal)}\r\n{Rest}"))),
        ("with its files and lines, where its symbols are loaded", () => Assert.True(Is($"{Looks} in /_/src/Components/Components/src/RenderTree/Renderer.cs:line 808\n{Redraws} in /_/src/Components/Components/src/RenderTree/Renderer.cs:line 237\n{Rest}"))),
        ("a component of the person's that throws as it is drawn again", () => Assert.False(Is($"   at Shop.Pages.Counter.OnParametersSet()\n{Redraws}\n{Rest}"))),
        ("the person's code between the two", () => Assert.False(Is($"{Looks}\n   at Shop.Pages.Counter.OnParametersSet()\n{Redraws}\n{Rest}"))),
        ("the renderer's look asked by another of its methods", () => Assert.False(Is($"{Looks}\n   at Microsoft.AspNetCore.Components.RenderTree.Renderer.DispatchEventAsync(UInt64 eventHandlerId)\n{Rest}"))),
        ("the two frames under others", () => Assert.False(Is($"   at System.ThrowHelper.ThrowArgumentException()\n{Looks}\n{Redraws}\n{Rest}"))),
        ("a renderer of the person's own", () => Assert.False(Is($"{Looks}\n{Redraws}".Replace("Microsoft.AspNetCore.Components.RenderTree", "Shop.Drawing", StringComparison.Ordinal)))),
        ("a namespace that only ends as its does", () => Assert.False(Is($"{Looks}\n{Redraws}".Replace("at Microsoft", "at Shop.Microsoft", StringComparison.Ordinal)))),
        ("an exception of another type, one that derives from its among them", () => Assert.False(Is($"{Looks}\n{Redraws}", "System.ArgumentNullException") || Is($"{Looks}\n{Redraws}", "System.InvalidOperationException"))),
        ("the look alone", () => Assert.False(Is(Looks))),
        ("no stack, or none read", () => Assert.False(Is(null) || Is(string.Empty) || HotReloadRace.Is(new ExceptionInfoResponse()))));
}
