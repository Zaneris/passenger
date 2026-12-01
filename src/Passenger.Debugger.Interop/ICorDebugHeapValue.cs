#nullable enable

using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Debugger.Interop;

/// <summary>
/// <para>A subclass of "ICorDebugValue" that represents an object that has been collected by the common language runtime (CLR) garbage collector.</para>
/// </summary>
/// <remarks>
/// <para><b>Note:</b> This interface does not support being called remotely, either cross-machine or cross-process.</para>
/// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugheapvalue-interface">Microsoft Learn</see>.</para>
/// </remarks>
[GeneratedComInterface]
[NativeMarshalling(typeof(InterfacePointers<ICorDebugHeapValue>))]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("CC7BCAFA-8A68-11D2-983C-0000F808342D")]
public partial interface ICorDebugHeapValue : ICorDebugValue
{
    /// <summary>
    /// <para><b>Deprecated</b> Gets a value that indicates whether the object represented by this ICorDebugHeapValue is valid.</para>
    /// </summary>
    /// <param name="pbValid">
    /// <para>A pointer to a Boolean value that indicates whether this value on the heap is valid.</para>
    /// </param>
    /// <remarks>
    /// <para>The value is invalid if it has been reclaimed by the garbage collector.</para>
    /// <para>This method has been deprecated. All values are valid until <see cref="M:Passenger.Debugger.Interop.ICorDebugController.TryContinue(System.Boolean)">ICorDebugController::Continue</see> is called, at which time the values are invalidated.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugheapvalue-isvalid-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryIsValid([MarshalAs(UnmanagedType.Bool)] out bool pbValid);

    /// <summary>
    /// <para>This method is not implemented.</para>
    /// </summary>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugheapvalue-createrelocbreakpoint-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryCreateRelocBreakpoint(out ICorDebugValueBreakpoint ppBreakpoint);

}
