using Passenger.Core;

namespace Passenger.App.Debugging;

/// <summary>How a value is said where it is drawn beside the code, one way for each that draws one.</summary>
public static partial class InlineValues
{
    /// <summary>The longest value shown in full; a longer one is cut.</summary>
    private const int Longest = 60;

    /// <summary>A value as it is shown after a line, cut past <see cref="Longest"/>.</summary>
    public static string Cut(string value) => TextCuts.To(value, Longest);

    /// <summary>A name's value as every value drawn after a line says it (a stop's locals and those ahead of it, a running
    /// game's members): "total: 10", the value cut (<see cref="Cut"/>).</summary>
    public static string Said(string name, string value) => $"{name}: {Cut(value)}";
}
