#nullable enable

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Debugger.Interop;

/// <summary>
/// <para>Provides a callback method that indicates that an enabled custom debugger notification has been raised.</para>
/// </summary>
/// <remarks>
/// <para>This interface is a logical extension of the <see cref="T:Passenger.Debugger.Interop.ICorDebugManagedCallback">ICorDebugManagedCallback</see> and <see cref="T:Passenger.Debugger.Interop.ICorDebugManagedCallback2">ICorDebugManagedCallback2</see> interfaces.</para>
/// <para><b>Note:</b> This interface does not support being called remotely, either cross-machine or cross-process.</para>
/// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugmanagedcallback3-interface">Microsoft Learn</see>.</para>
/// </remarks>
[GeneratedComInterface]
[NativeMarshalling(typeof(InterfacePointers<ICorDebugManagedCallback3>))]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("264EA0FC-2591-49AA-868E-835E6515323F")]
public partial interface ICorDebugManagedCallback3
{
    /// <summary>
    /// <para>Indicates that a custom debugger notification has been raised.</para>
    /// </summary>
    /// <param name="pThread">
    /// <para>A pointer to the thread that raised the notification.</para>
    /// </param>
    /// <param name="pAppDomain">
    /// <para>A pointer to the application domain that contains the thread that raised the notification.</para>
    /// </param>
    /// <returns>
    /// <para>This method returns the following specific HRESULTs as well as HRESULT errors that indicate method failure.</para>
    /// <list type="table">
    /// <listheader><term>HRESULT</term><description>Description</description></listheader>
    /// <item><term>S_OK</term><description>The method completed successfully.</description></item>
    /// </list>
    /// </returns>
    /// <remarks>
    /// <para>A subsequent call to the ICorDebugThread4::GetCurrentCustomDebuggerNotification method retrieves the thread object that was passed to the  method. The thread object's type must have been previously enabled by calling the ICorDebugProcess3::SetEnableCustomNotification method. The debugger can read type-specific parameters from the fields of the thread object, and can store responses into fields.</para>
    /// <para>The <see cref="T:Passenger.Debugger.Interop.ICorDebug">ICorDebug</see> interface imposes no policy on the types of notifications or their contents, and the semantics of the notifications are strictly a contract between debuggers, applications, and .NET.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugmanagedcallback3-customnotification-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryCustomNotification(ICorDebugThread pThread, ICorDebugAppDomain pAppDomain);
}
