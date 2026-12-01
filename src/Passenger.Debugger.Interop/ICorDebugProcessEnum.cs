#nullable enable

using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Debugger.Interop;

/// <summary>
/// <para>Implements ICorDebugEnum methods and enumerates ICorDebugProcess arrays.</para>
/// </summary>
/// <remarks>
/// <para><b>Note:</b> This interface does not support being called remotely, either cross-machine or cross-process.</para>
/// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocessenum-interface">Microsoft Learn</see>.</para>
/// </remarks>
[GeneratedComInterface]
[NativeMarshalling(typeof(InterfacePointers<ICorDebugProcessEnum>))]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("CC7BCB05-8A68-11D2-983C-0000F808342D")]
public partial interface ICorDebugProcessEnum : ICorDebugEnum
{
    /// <summary>
    /// <para>Gets the specified number of ICorDebugProcess instances from the enumeration, starting at the current position.</para>
    /// </summary>
    /// <param name="celt">
    /// <para>The number of <c>ICorDebugProcess</c> instances to be retrieved.</para>
    /// </param>
    /// <param name="processes">
    /// <para>An array of pointers, each of which points to an <c>ICorDebugProcess</c> object that represents a process.</para>
    /// </param>
    /// <param name="pceltFetched">
    /// <para>Pointer to the number of <c>ICorDebugProcess</c> instances actually returned. This value may be null if <c>celt</c> is one.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocessenum-next-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryNext(uint celt, [Out][MarshalUsing(CountElementName = "celt")] ICorDebugProcess[] processes, out uint pceltFetched);

}
