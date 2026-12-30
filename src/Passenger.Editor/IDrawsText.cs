namespace Passenger.Editor;

/// <summary>A control that draws its text itself, so no text block of it says what is on screen: its
/// <see cref="AccessibleText"/> does, and where each line is drawn.</summary>
public interface IDrawsText
{
    AccessibleText AccessibleText { get; }
}
