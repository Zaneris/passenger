namespace Passenger.Core;

/// <summary>Marks a member of a document a folder's .passenger keeps whose texts are paths, or keys that begin with one: written from
/// the folder's top, so the folder can move and a clone can read it. A text's own, a list's each, a dictionary's names. What is
/// not marked is kept as it was typed, whatever it begins with.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class KeptPathAttribute : Attribute
{
    /// <summary>Whether a dictionary's values are paths too, as its names are.</summary>
    public bool Values { get; init; }

    /// <summary>What a member's entries are kept as, by whose own marks, where they are bare JSON or of a type that bears none; null for
    /// what the member says itself.</summary>
    public Type? As { get; init; }
}
