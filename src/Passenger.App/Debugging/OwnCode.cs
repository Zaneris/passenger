using Passenger.Core;

namespace Passenger.App.Debugging;

/// <summary>What a debugged program's user code is: the folders whose source the user writes, a module naming a file under
/// one of them the user's however it was built; with <see cref="Alone"/> no other module is, however it was built (a host
/// that runs its own code unoptimized), nor a method placed only in files outside them; <see cref="OptimizedAdvice"/>, where
/// given, says how that host compiles the user's code for debugging, where it was compiled optimized before the debugger
/// came; no file under one of <see cref="Apart"/>, folders under them, is the user's (a game engine's cache, where its build
/// writes the code it generates); <see cref="PathsFrom"/>, where given, is the folder the program's builds name relative
/// paths from (an engine's editor compiling its project's code there).</summary>
public sealed record OwnCode(IReadOnlyList<string> Folders, bool Alone = false, Words? OptimizedAdvice = null, IReadOnlyList<string>? Apart = null,
    string? PathsFrom = null)
{
    /// <summary>Whether a source file (a canonical path) is the user's: under one of <see cref="Folders"/>, none of <see cref="Apart"/>.</summary>
    public bool Holds(string file) => Folders.Any(folder => folder.Length > 0 && PathNames.IsUnder(file, folder))
        && !(Apart ?? []).Any(apart => apart.Length > 0 && PathNames.IsUnder(file, apart));

    /// <summary>Whether a module is the user's code, as a debugger judges one: its symbols name a file of the user's
    /// (<see cref="Holds"/>), or, unless <see cref="Alone"/>, it was built unoptimized, as Debug builds it.</summary>
    public bool HoldsModule(bool namesOwnFile, bool builtUnoptimized) => namesOwnFile || (builtUnoptimized && !Alone);
}
