namespace Passenger.App;

/// <summary>A scope that does one thing as it ends: gives back what stood in for the system's own word before
/// (<see cref="SystemMotion"/>, <see cref="SystemTheme"/>).</summary>
internal sealed class Ending(Action end) : IDisposable
{
    public void Dispose() => end();
}
