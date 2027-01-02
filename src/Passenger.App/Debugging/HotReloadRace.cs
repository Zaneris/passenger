using System.Text.RegularExpressions;
using Passenger.Dap;

namespace Passenger.App.Debugging;

/// <summary>An exception ASP.NET Core throws by itself as it takes an edit: its renderer draws every live page's root components again and
/// doesn't ask whether one has ended meanwhile (dotnet/aspnetcore#71412). Told by the two frames that threw it,
/// between which no code but ASP.NET Core's can stand.</summary>
public static partial class HotReloadRace
{
    public static bool Is(ExceptionInfoResponse thrown) => thrown.Details is { FullTypeName: "System.ArgumentException", StackTrace: { } stack } && Thrown().IsMatch(stack);

    /// <summary>The renderer's look for a component, called by the callback of its own redrawing, as the first two frames of a stack.</summary>
    [GeneratedRegex(@"\A\s*at Microsoft\.AspNetCore\.Components\.RenderTree\.Renderer\.GetRequiredComponentState\([^\n]*\n\s*at Microsoft\.AspNetCore\.Components\.RenderTree\.Renderer\.<RenderRootComponentsOnHotReload>b__")]
    private static partial Regex Thrown();
}
