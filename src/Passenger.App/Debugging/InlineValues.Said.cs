using Passenger.Core;

namespace Passenger.App.Debugging;

/// <summary>How a value is said with its name, one way wherever it is shown so: beside the code, in Variables and Watch,
/// in a card and in what an agent reads.</summary>
public static partial class InlineValues
{
    /// <summary>What stands between a name and its value: "total: 10", in every language, as the name and value are code.</summary>
    public const string Between = ": ";

    /// <summary>The longest value shown in full; a longer one is cut.</summary>
    private const int Longest = 60;

    /// <summary>A value as it is shown after a line, cut past <see cref="Longest"/>.</summary>
    public static string Cut(string value) => TextCuts.To(value, Longest);

    /// <summary>A name's value as every value drawn after a line says it (a stop's locals and those ahead of it, a running
    /// game's members, a pin, a snapshot's reads): "total: 10", the value cut (<see cref="Cut"/>).</summary>
    public static string Said(string name, string value) => Whole(name, Cut(value));

    /// <summary>A name's value as <see cref="Said(string, string)"/> says it, or why it has none, in the person's language.</summary>
    public static Words Said(string name, Words value) => value.IsVerbatim ? Words.Verbatim(Said(name, value.English)) : Words.Joined(Between, Words.Verbatim(name), value);

    /// <summary>A name's value said as <see cref="Said(string, string)"/> says it, the value whole (a pin's card, a Variables row's words).</summary>
    public static string Whole(string name, string value) => $"{name}{Between}{value}";
}
