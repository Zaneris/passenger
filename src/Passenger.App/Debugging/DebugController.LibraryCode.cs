using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.App.Debugging;

/// <summary>Just My Code, the setting's, which each program debugged takes as it runs, and a frame in a library's code shown
/// as its source can be had (<see cref="LibraryCode"/>), with what the debugger is busy with meanwhile said in the window.</summary>
public sealed partial class DebugController
{
    /// <summary>The id the debugger's long work is said under in the window's work, as the status bar shows it.</summary>
    public const string EngineWorking = "debug.engineWork";

    /// <summary>Whether steps and stops keep to the user's own code (Just My Code), the setting's: a session starts with it,
    /// and each live one of Passenger's .NET debugger is told as it changes.</summary>
    public bool JustMyCode
    {
        get;
        set
        {
            UiThread.Check();
            if (field == value)
            {
                return;
            }
            field = value;
            foreach (DebugTab tab in view.Sessions)
            {
                if (tab.Session is { State: not DebugState.Ended } live)
                {
                    Send(live.JustMyCodeAsync(value));
                }
            }
            view.ShowJustMyCode(value);
        }
    } = true;

    /// <summary>The symbol servers, by their addresses, a library with no symbols of its own has its PDB fetched from before
    /// it is decompiled, the settings' as each session starts: none while the person has them off (they are on at first).</summary>
    public Func<IReadOnlyList<string>> SymbolServers { get; init; } = () => [];

    /// <summary>Just My Code asked turned on or off from the window (its toggle, Find Action), for the window to put in
    /// the settings, which every window's debugger then follows.</summary>
    public event EventHandler<bool>? JustMyCodeAsked;

    /// <summary>A library's file downloaded for a frame chosen, said while it lasts.</summary>
    private Words? libraryWork;

    /// <summary>What the debugger is busy with that holds what was asked (a stop waiting for a decompile, a library's file
    /// downloaded), the chosen program's first; null with nothing.</summary>
    public Words? EngineWork => libraryWork ?? chosen?.Session?.Progress ?? view.Sessions.Select(t => t.Session?.Progress).FirstOrDefault(p => p is not null);

    /// <summary><see cref="EngineWork"/> began, changed or ended.</summary>
    public event EventHandler? EngineWorkChanged;

    /// <summary>A session's debugger began or ended long work: the Debug window, the status bar and an agent's state say it.</summary>
    private void OnEngineWork(DebugTab tab)
    {
        if (disposed)
        {
            return;
        }
        view.ShowEngineWork(EngineWork is { } busy ? DebuggingWords.DebuggerBusyBanner(busy) : null);
        EngineWorkChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A frame as it can be shown: one in a library's document on no disk read here downloaded through its Source
    /// Link, one the debugger gave no source given its assembly's decompiled one where <paramref name="resolve"/> (a frame
    /// the person chose), said while each lasts and why where it could not be; else as it is.</summary>
    private async Task<DapStackFrame> LibraryFrameAsync(DebugSession session, DapStackFrame chosen, bool resolve)
    {
        if (chosen.Source is { SourceLink: not null, Path: { } document } source && !(FoundPaths.Askable(document) && File.Exists(document)))
        {
            string file = Path.GetFileName(document);
            (string? path, Words? why) = await Busy(DebuggingWords.DownloadingLibraryFile(file), () => LibraryCode.FromSourceLinkAsync(source, CancellationToken.None));
            if (path is not null)
            {
                return chosen with { Source = source with { Path = path, Name = Path.GetFileName(path) } };
            }
            if (why is not null)
            {
                Message?.Invoke(this, DebuggingWords.LibraryFileUnshown(file, why));
            }
            return chosen;
        }
        if (resolve && chosen is { Source: null or { Path: null }, IsResolved: false } && session.Engine == DebugEngine.Managed)
        {
            try
            {
                return await session.ResolveStackFrameAsync(chosen.Id);
            }
            catch (DapException error)
            {
                Message?.Invoke(this, DebuggingWords.FrameUnresolved(chosen.Name, error.Why));
            }
        }
        return chosen;
    }

    /// <summary>Work of the window's own for a frame, said as <see cref="EngineWork"/> while it lasts.</summary>
    private async Task<T> Busy<T>(Words said, Func<Task<T>> work)
    {
        libraryWork = said;
        EngineWorkChanged?.Invoke(this, EventArgs.Empty);
        try
        {
            return await work();
        }
        finally
        {
            libraryWork = null;
            EngineWorkChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
