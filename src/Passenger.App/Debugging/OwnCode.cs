using Passenger.Core;

namespace Passenger.App.Debugging;

/// <summary>What a debugged program's user code is: the folders whose source the user writes, a module naming a file under
/// one of them the user's however it was built; with <see cref="Alone"/> no other module is, however it was built (a host
/// that runs its own code unoptimized), nor a method placed only in files outside them; <see cref="OptimizedAdvice"/>, where
/// given, says how that host compiles the user's code for debugging, where it was compiled optimized before the debugger
/// came; no file under one of <see cref="Apart"/>, folders under them, is the user's (a game engine's cache, where its build
/// writes the code it generates).</summary>
public sealed record OwnCode(IReadOnlyList<string> Folders, bool Alone = false, Words? OptimizedAdvice = null, IReadOnlyList<string>? Apart = null);
