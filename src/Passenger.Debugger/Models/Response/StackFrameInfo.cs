namespace Passenger.Debugger.Models.Response;

public class StackFrameInfo
{
    public required int Id { get; set; }
    public required string Name { get; set; }
    public required int Line { get; set; }
    public required int? EndLine { get; set; }
    public required int Column { get; set; }
    public required int? EndColumn { get; set; }
    public required string? Source { get; set; }
    public required bool IsUserCode { get; set; }
    public required bool IsResolved { get; set; }
    public required DecompiledSourceInfo? DecompiledSourceInfo { get; set; }

    /// <summary>What its document offers a client that cannot read its file (<see cref="LibrarySource"/>).</summary>
    public LibrarySource? Library { get; set; }
}
