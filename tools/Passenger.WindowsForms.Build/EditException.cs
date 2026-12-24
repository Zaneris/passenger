namespace Passenger.WindowsForms.Build;

/// <summary>Why an assembly, or an edit to one, could not be changed.</summary>
public sealed class EditException(string message) : Exception(message);
