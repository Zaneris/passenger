using Passenger.Core;

namespace Passenger.App.Showing;

/// <summary>A change an agent asks of a form's design (<see cref="ShownForm.ChangeAsync"/>): the controls it is of, by their
/// fields (the form's empty), and what is done to them, in the order of its members.</summary>
internal sealed record FormChange(IReadOnlyList<string> Controls)
{
    /// <summary>The kind of a control to add, by its name in the Toolbox, which the rest is then done to.</summary>
    public string? Add { get; init; }

    /// <summary>What an added control is called; none for the designer's own name for it.</summary>
    public string? Name { get; init; }

    /// <summary>The control to add into, or to move those named into.</summary>
    public string? To { get; init; }

    /// <summary>Properties' values as the Properties window takes them; null for a property's default.</summary>
    public IReadOnlyList<(string Property, string? Text)> Set { get; init; } = [];

    /// <summary>The place in its holder and the size it is given, in the code's units.</summary>
    public (int X, int Y)? At { get; init; }

    public (int Width, int Height)? Size { get; init; }

    /// <summary>How far it is moved from where it stands.</summary>
    public (int X, int Y)? Move { get; init; }

    public FormArrangement? Arrange { get; init; }

    /// <summary>To the front, or to the back.</summary>
    public bool? Front { get; init; }

    /// <summary>Events' handlers by their names, each declared in the form's code where it is not there; null unhooks.</summary>
    public IReadOnlyList<(string Event, string? Handler)> On { get; init; } = [];

    public bool Remove { get; init; }
}
