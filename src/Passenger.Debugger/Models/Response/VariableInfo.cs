using Passenger.Debugger.PresentationHintModels;

namespace Passenger.Debugger.Models.Response;

public class VariableInfo
{
    /// <summary>The row's name, in English where <see cref="NameWords"/> gives it.</summary>
    public required string Name { get; set; }

    /// <summary>The debugger's words in the name's place (what a call returned), said in the person's language; null for a
    /// name the program's code gives.</summary>
    public Core.Words? NameWords { get; set; }

    /// <summary>The C# that reaches the value from the frame (a return value's $ReturnValue, a member's after its owner's);
    /// null for a row no expression reaches (a scope, a range of elements, a raw view).</summary>
    public string? EvaluateName { get; set; }

    /// <summary>The type declaring a member that a type derived from it hides by its name: C# reaches it through a cast to
    /// this type. Null for any other row.</summary>
    public string? DeclaringType { get; set; }
    /// <summary>The value as shown, or, for a row whose value could not be read, why in English: <see cref="Failure"/>'s.</summary>
    public required string Value { get; set; }

    /// <summary>Why the row's value could not be read, or what a row standing for others says of them, as words; null for a
    /// value read.</summary>
    public Core.Words? Failure { get; set; }
    public required string? Type { get; set; }
    public required int VariablesReference { get; set; }
    public string? MemoryReference { get; set; }
    public VariablePresentationHint? PresentationHint { get; set; }

    /// <summary>What other threads met and passed over while the evaluation that read this value ran with every thread let
    /// go; null where they met none, or the others were held.</summary>
    public Core.Words? PassedOver { get; set; }

    /// <summary>Why implicit evaluation stays off once an evaluation with every thread let go has ended; null where it is on,
    /// or the others were held.</summary>
    public Core.Words? ImplicitOff { get; set; }

    /// <summary>The label of the marked object this value is; null for any other.</summary>
    public string? Mark { get; set; }

    /// <summary>The member this row is, by the name C# reaches it by from its owner's expression; null for a row reached
    /// otherwise.</summary>
    internal string? Member { get; set; }

    /// <summary>The interface whose explicit implementation the member is, which only a cast reaches it through.</summary>
    internal string? Interface { get; set; }
}
