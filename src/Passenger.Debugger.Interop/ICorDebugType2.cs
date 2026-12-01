#nullable enable

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Debugger.Interop;

/// <summary>
/// <para>Extends the ICorDebugType interface to retrieve the type identifier  of a base type or complex (user-defined) type.</para>
/// </summary>
/// <remarks>
/// <para>This interface is a logical extension of the ICorDebugType interface.</para>
/// <para><b>Note:</b> This interface does not support being called remotely, either cross-machine or cross-process.</para>
/// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugtype2-interface">Microsoft Learn</see>.</para>
/// </remarks>
[GeneratedComInterface]
[NativeMarshalling(typeof(InterfacePointers<ICorDebugType2>))]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("E6E91D79-693D-48BC-B417-8284B4F10FB5")]
public partial interface ICorDebugType2
{
    /// <summary>
    /// <para>Gets a <see cref="T:Passenger.Debugger.Interop.COR_TYPEID">COR_TYPEID</see> for this type.</para>
    /// </summary>
    /// <param name="id">
    /// <para>A pointer to the <see cref="T:Passenger.Debugger.Interop.COR_TYPEID">COR_TYPEID</see> for this ICorDebugType.</para>
    /// </param>
    /// <returns>
    /// <para>The return value is <c>S_OK</c> on success, or a failure <c>HRESULT</c> code on failure. The <c>HRESULT</c> codes include the following:</para>
    /// <list type="table">
    /// <listheader><term>Return code</term><description>Description</description></listheader>
    /// <item><term><c>S_OK</c></term><description>Method succeeded. The method has retrieved a valid <see cref="T:Passenger.Debugger.Interop.COR_TYPEID">COR_TYPEID</see>.</description></item>
    /// <item><term><c>CORDBG_E_CLASS_NOT_LOADED</c></term><description>The type has not been loaded.</description></item>
    /// <item><term><c>CORDBG_E_UNSUPPORTED</c></term><description>The type is not supported.</description></item>
    /// </list>
    /// </returns>
    /// <remarks>
    /// <para>This method provides a mapping from the ICorDebugType, which represents a type that may or may not have been loaded into the runtime, to a <see cref="T:Passenger.Debugger.Interop.COR_TYPEID">COR_TYPEID</see>, which serves as an opaque handle that identifies a type loaded into the runtime.</para>
    /// <para>When the type that the ICorDebugType represents has not yet been loaded, this method returns <c>CORDBG_E_CLASS_NOT_LOADED</c>.  If the type is not supported, it returns <c>CORDBG_E_UNSUPPORTED</c>.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugtype2-gettypeid-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetTypeID(out COR_TYPEID id);
}
