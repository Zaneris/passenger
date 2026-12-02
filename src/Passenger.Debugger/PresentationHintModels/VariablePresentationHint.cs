namespace Passenger.Debugger.PresentationHintModels;

public record struct VariablePresentationHint
{
    public PresentationHintKind? Kind { get; set; }
    public AttributesValue? Attributes { get; set; }

    /// <summary>For a member, whether only its own type's code reads it (a private or protected field, an internal property);
    /// null for any other row.</summary>
    public bool? NotPublic { get; set; }

    /// <summary>The protocol's lazy row: its value is read only as it is opened, its reference then naming one row, the value
    /// in its place, since reading it runs code in the program (an EF Core query's SQL).</summary>
    public bool? Lazy { get; set; }
}
