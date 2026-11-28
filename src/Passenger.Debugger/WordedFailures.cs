using Passenger.Core;

namespace Passenger.Debugger;

/// <summary>A want the interpreter or the runtime cannot meet (an instruction, a type, a value it cannot make or store), its
/// words kept as a <see cref="Dap.DebuggerException"/>'s are, and still a NotSupportedException, which the catches that
/// pass over what the debugger cannot do tell apart.</summary>
internal sealed class UnsupportedException(Words why) : NotSupportedException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A type an evaluation names that the program has not loaded, or that names no type of the program's, its words
/// kept, and still a TypeLoadException, which the catches of a type the debugger cannot resolve tell apart.</summary>
internal sealed class TypeNotLoadedException(Words why) : TypeLoadException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A cast or unbox the program's value refuses, its words kept, and still an InvalidCastException.</summary>
internal sealed class CastRefusedException(Words why) : InvalidCastException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>Metadata or an image the debugger cannot read as what it should be (a signature, an attribute's blob, an
/// assembly), its words kept, and still a BadImageFormatException, which the catches of what cannot be read tell apart.</summary>
internal sealed class MetadataUnreadException(Words why) : BadImageFormatException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A refusal the debugger makes as the runtime's own would be made, with its HRESULT, its words kept: still a
/// COMException, which the catches of the runtime's refusals tell apart by that HRESULT.</summary>
internal sealed class RuntimeRefusedException(Words why, int hresult) : System.Runtime.InteropServices.COMException(why.English, hresult), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A link to a program the debugger reads through (the app's relay, a started program's pipes) that failed, its
/// words kept, and still an IOException, which the catches of a broken link tell apart.</summary>
internal sealed class LinkBrokenException(Words why) : IOException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}
