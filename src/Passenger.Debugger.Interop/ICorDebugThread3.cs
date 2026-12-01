#nullable enable

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Debugger.Interop;

/// <summary>
/// <para>A thread's stack walked a frame at a time from its leaf, as far as the reader goes, where its chains
/// (<see cref="ICorDebugThread.TryEnumerateChains"/>) and a frame's caller (<see cref="ICorDebugFrame.TryGetCaller"/>)
/// walk all of it first, native frames too.</para>
/// </summary>
[GeneratedComInterface]
[NativeMarshalling(typeof(InterfacePointers<ICorDebugThread3>))]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("F8544EC3-5E4E-46C7-8D3E-A52B8405B1F5")]
public partial interface ICorDebugThread3
{
    /// <summary>A walk of the thread's frames, standing at its leaf frame.</summary>
    [PreserveSig]
    int TryCreateStackWalk(out ICorDebugStackWalk? ppStackWalk);
}
