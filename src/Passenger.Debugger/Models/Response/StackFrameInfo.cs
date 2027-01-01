namespace Passenger.Debugger.Models.Response;

/// <summary>A place in a method's code (<see cref="Code"/>, its token) at a version, a statement by its IL offset, and how many updates
/// the lines read of it have been through.</summary>
internal sealed record CodePlace(ModuleInfo Module, int Code, int Version, int Offset, int Generations);

public class StackFrameInfo
{
    public required int Id { get; set; }
    public required string Name { get; set; }

    /// <summary>Its method's words where they say more than its code as written (a program's top-level statements), its
    /// module left out; null where <see cref="Name"/> says it as written.</summary>
    public Core.Words? NameWords { get; set; }

    /// <summary>Its method as a list of frames names it: by its type and name, without its namespace or parameters; null for a
    /// frame of no managed method.</summary>
    public Core.Words? ShortName { get; set; }

    /// <summary>For a recorded frame, where it stands in its method's code, by which its lines follow those Hot Reload moves; null for any other.</summary>
    internal CodePlace? At { get; set; }
    public required int Line { get; set; }
    public required int? EndLine { get; set; }
    public required int Column { get; set; }
    public required int? EndColumn { get; set; }
    public required string? Source { get; set; }

    /// <summary>The stretches of its source's lines its method's code reaches (<see cref="ModuleMetadataReader.MethodLines"/>); null
    /// where its symbols do not say.</summary>
    public IReadOnlyList<MethodStretch>? MethodLines { get; set; }

    /// <summary>Whether it is the person's own code (its module's <see cref="ModuleInfo.IsOwn"/>, its method none its code
    /// says is not theirs under Just My Code), which a client shows as theirs.</summary>
    public required bool IsOwn { get; set; }

    public required bool IsResolved { get; set; }
    public required DecompiledSourceInfo? DecompiledSourceInfo { get; set; }

    /// <summary>What its document offers a client that cannot read its file (<see cref="LibrarySource"/>).</summary>
    public LibrarySource? Library { get; set; }
}
