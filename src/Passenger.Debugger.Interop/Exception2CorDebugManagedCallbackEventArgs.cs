#nullable enable

namespace Passenger.Debugger.Interop;

public sealed class Exception2CorDebugManagedCallbackEventArgs : CorDebugManagedCallbackEventArgs
{
    public ICorDebugAppDomain AppDomain { get; }

    public ICorDebugThread Thread { get; }

    /// <summary>The frame the event names, as its kind says; null where the runtime places it in none it can give: an
    /// unhandled exception's, and at times a first chance in the user's code or a catch found.</summary>
    public ICorDebugFrame? Frame { get; }

    public uint NOffset { get; }

    public CorDebugExceptionCallbackType DwEventType { get; }

    public uint DwFlags { get; }

    public Exception2CorDebugManagedCallbackEventArgs(ICorDebugAppDomain pAppDomain, ICorDebugThread pThread, ICorDebugFrame? pFrame, uint nOffset, CorDebugExceptionCallbackType dwEventType, uint dwFlags)
    {
        AppDomain = pAppDomain;
        Thread = pThread;
        Frame = pFrame;
        NOffset = nOffset;
        DwEventType = dwEventType;
        DwFlags = dwFlags;
    }
}
