#nullable enable

using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Debugger.Interop;

/// <summary>
/// <para>Represents a process that is executing managed code. This interface is a subclass of ICorDebugController.</para>
/// </summary>
/// <remarks>
/// <para><b>Note:</b> This interface does not support being called remotely, either cross-machine or cross-process.</para>
/// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-interface">Microsoft Learn</see>.</para>
/// </remarks>
[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[NativeMarshalling(typeof(InterfacePointers<ICorDebugProcess>))]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("3D6F5F64-7538-11D3-8D5B-00104B35E7EF")]
public partial interface ICorDebugProcess : ICorDebugController
{
    /// <summary>
    /// <para>Gets the operating system (OS) ID of the process.</para>
    /// </summary>
    /// <param name="pdwProcessId">
    /// <para>The unique ID of the process.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-getid-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetID(out uint pdwProcessId);

    /// <summary>
    /// <para>Gets a handle to the process.</para>
    /// </summary>
    /// <param name="phProcessHandle">
    /// <para>A pointer to an <c>HPROCESS</c> that is the handle to the process.</para>
    /// </param>
    /// <remarks>
    /// <para>The retrieved handle is owned by the debugging interface. The debugger should duplicate the handle before using it.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-gethandle-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetHandle(out nint phProcessHandle);

    /// <summary>
    /// <para>Gets this process's thread that has the specified operating system (OS) thread ID.</para>
    /// </summary>
    /// <param name="dwThreadId">
    /// <para>The OS thread ID of the thread to be retrieved.</para>
    /// </param>
    /// <param name="ppThread">
    /// <para>A pointer to the address of an ICorDebugThread object that represents the thread.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-getthread-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetThread(uint dwThreadId, out ICorDebugThread ppThread);

    /// <summary>
    /// <para>This method has not been implemented.</para>
    /// </summary>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-enumerateobjects-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryEnumerateObjects(out ICorDebugObjectEnum ppObjects);

    /// <summary>
    /// <para>Gets a value that indicates whether an address is inside a stub that will cause a transition to managed code.</para>
    /// </summary>
    /// <param name="address">
    /// <para>A <c>CORDB_ADDRESS</c> value that specifies the address in question.</para>
    /// </param>
    /// <param name="pbTransitionStub">
    /// <para>A pointer to a Boolean value that is <c>true</c> if the specified address is inside a stub that will cause a transition to managed code; otherwise *<c>pbTransitionStub</c> is <c>false</c>.</para>
    /// </param>
    /// <remarks>
    /// <para>The <c>IsTransitionStub</c> method can be used by unmanaged stepping code to decide when to return stepping control to the managed stepper.</para>
    /// <para>You can also identity transition stubs by looking at information in the portable executable (PE) file.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-istransitionstub-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryIsTransitionStub(CORDB_ADDRESS address, [MarshalAs(UnmanagedType.Bool)] out bool pbTransitionStub);

    /// <summary>
    /// <para>Gets a value that indicates whether the specified thread has been suspended as a result of the debugger stopping this process.</para>
    /// </summary>
    /// <param name="threadID">
    /// <para>The ID of thread in question.</para>
    /// </param>
    /// <param name="pbSuspended">
    /// <para>A pointer to a Boolean value that is <c>true</c> if the specified thread has been suspended; otherwise *<c>pbSuspended</c> is <c>false</c>.</para>
    /// </param>
    /// <remarks>
    /// <para>When the specified thread has been suspended as a result of the debugger stopping this process, the specified thread's Win32 suspend count is incremented by one. The debugger user interface (UI) may want to take this information into account if it displays the operating system (OS) suspend count of the thread to the user.</para>
    /// <para>The <c>IsOSSuspended</c> method makes sense only in the context of unmanaged debugging. During managed debugging, threads are cooperatively suspended rather than OS-suspended.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-isossuspended-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryIsOSSuspended(uint threadID, [MarshalAs(UnmanagedType.Bool)] out bool pbSuspended);

    /// <summary>
    /// <para>Gets the context for the given thread in this process.</para>
    /// </summary>
    /// <param name="threadID">
    /// <para>The ID of the thread for which to retrieve the context.</para>
    /// </param>
    /// <param name="contextSize">
    /// <para>The size of the <c>context</c> array.</para>
    /// </param>
    /// <param name="context">
    /// <para>An array of bytes that describe the thread's context.</para>
    /// <para>The context specifies the architecture of the processor on which the thread is executing.</para>
    /// </param>
    /// <remarks>
    /// <para>The debugger should call this method rather than the Win32 <c>GetThreadContext</c> method, because the thread may actually be in a "hijacked" state, in which its context has been temporarily changed. This method should be used only when a thread is in native code. Use <see cref="T:Passenger.Debugger.Interop.ICorDebugRegisterSet">ICorDebugRegisterSet</see> for threads in managed code.</para>
    /// <para>The data returned is a context structure for the current platform. Just as with the Win32 <c>GetThreadContext</c> method, the caller should initialize the <c>context</c> parameter before calling this method.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-getthreadcontext-method">Microsoft Learn</see>.</para>
    /// </remarks>
    /// <para>The context is passed as memory the caller aligns as the platform's CONTEXT is (16 bytes on x64), which a
    /// managed array is not.</para>
    [PreserveSig]
    int TryGetThreadContext(uint threadID, uint contextSize, nint context);

    /// <summary>
    /// <para>Sets the context for the given thread in this process.</para>
    /// </summary>
    /// <param name="threadID">
    /// <para>The ID of the thread for which to set the context.</para>
    /// </param>
    /// <param name="contextSize">
    /// <para>The size of the <c>context</c> array.</para>
    /// </param>
    /// <param name="context">
    /// <para>An array of bytes that describe the thread's context.</para>
    /// <para>The context specifies the architecture of the processor on which the thread is executing.</para>
    /// </param>
    /// <remarks>
    /// <para>The debugger should call this method rather than the Win32 <c>SetThreadContext</c> function, because the thread may actually be in a "hijacked" state, in which its context has been temporarily changed. This method should be used only when a thread is in native code. Use <see cref="T:Passenger.Debugger.Interop.ICorDebugRegisterSet">ICorDebugRegisterSet</see> for threads in managed code. You should never need to modify the context of a thread during an out-of-band (OOB) debug event.</para>
    /// <para>The data passed must be a context structure for the current platform.</para>
    /// <para>This method can corrupt the runtime if used improperly.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-setthreadcontext-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TrySetThreadContext(uint threadID, uint contextSize, nint context);

    /// <summary>
    /// <para>Reads a specified area of memory for this process.</para>
    /// </summary>
    /// <param name="address">
    /// <para>A <c>CORDB_ADDRESS</c> value that specifies the base address of the memory to be read.</para>
    /// </param>
    /// <param name="size">
    /// <para>The number of bytes to be read from memory.</para>
    /// </param>
    /// <param name="buffer">
    /// <para>A buffer that receives the contents of the memory.</para>
    /// </param>
    /// <param name="read">
    /// <para>A pointer to the number of bytes transferred into the specified buffer.</para>
    /// </param>
    /// <remarks>
    /// <para>The <c>ReadMemory</c> method is primarily intended to be used by interop debugging to inspect memory regions that are being used by the unmanaged portion of the debuggee. This method can also be used to read common intermediate language (CIL) code and native JIT-compiled code.</para>
    /// <para>Any managed breakpoints will be removed from the data that is returned in the <c>buffer</c> parameter. No adjustments will be made for native breakpoints set by ICorDebugProcess2::SetUnmanagedBreakpoint.</para>
    /// <para>No caching of process memory is performed.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-readmemory-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryReadMemory(CORDB_ADDRESS address, uint size, [Out][MarshalUsing(CountElementName = "size")] byte[] buffer, out nuint read);

    /// <summary>
    /// <para>Writes data to an area of memory in this process.</para>
    /// </summary>
    /// <param name="address">
    /// <para>A <c>CORDB_ADDRESS</c> value that is the base address of the memory area to which data is written. Before data transfer occurs, the system verifies that the memory area of the specified size, beginning at the base address, is accessible for writing. If it is not accessible, the method fails.</para>
    /// </param>
    /// <param name="size">
    /// <para>The number of bytes to be written to the memory area.</para>
    /// </param>
    /// <param name="buffer">
    /// <para>A buffer that contains data to be written.</para>
    /// </param>
    /// <param name="written">
    /// <para>A pointer to a variable that receives the number of bytes written to the memory area in this process. If <c>written</c> is NULL, this parameter is ignored.</para>
    /// </param>
    /// <remarks>
    /// <para>Data is automatically written behind any breakpoints. Native debuggers should not use this method to inject breakpoints into the instruction stream. Use ICorDebugProcess2::SetUnmanagedBreakpoint instead.</para>
    /// <para>The <c>WriteMemory</c> method should be used only outside of managed code. This method can corrupt the runtime if used improperly.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-writememory-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryWriteMemory(CORDB_ADDRESS address, uint size, [In][MarshalUsing(CountElementName = "size")] byte[] buffer, out nuint written);

    /// <summary>
    /// <para>Clears the current unmanaged exception on the given thread.</para>
    /// </summary>
    /// <param name="threadID">
    /// <para>The ID of the thread on which the current unmanaged exception will be cleared.</para>
    /// </param>
    /// <remarks>
    /// <para>Call this method before calling <see cref="M:Passenger.Debugger.Interop.ICorDebugController.TryContinue(System.Boolean)">ICorDebugController::Continue</see> when a thread has reported an unmanaged exception that should be ignored by the debuggee. This will clear both the outstanding in-band (IB) and out-of-band (OOB) events on the given thread. All OOB breakpoints and single-step exceptions are automatically cleared.</para>
    /// <para>Use ICorDebugThread2::InterceptCurrentException to intercept the current managed exception on a thread.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-clearcurrentexception-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryClearCurrentException(uint threadID);

    /// <summary>
    /// <para>Enables and disables the transmission of log messages to the debugger.</para>
    /// </summary>
    /// <param name="fOnOff">
    /// <para><c>true</c> enables the transmission of log messages; <c>false</c> disables the transmission.</para>
    /// </param>
    /// <remarks>
    /// <para>This method is valid only after the <see cref="M:Passenger.Debugger.Interop.ICorDebugManagedCallback.TryCreateProcess(Passenger.Debugger.Interop.ICorDebugProcess)">ICorDebugManagedCallback::CreateProcess</see> callback occurs.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-enablelogmessages-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryEnableLogMessages([MarshalAs(UnmanagedType.Bool)] bool fOnOff);

    /// <summary>
    /// <para>Sets the severity level of the specified log switch.</para>
    /// </summary>
    /// <param name="pLogSwitchName">
    /// <para>A pointer to a string that specifies the name of the log switch.</para>
    /// </param>
    /// <param name="lLevel">
    /// <para>The severity level to be set for the specified log switch.</para>
    /// </param>
    /// <remarks>
    /// <para>This method is valid only after the <see cref="M:Passenger.Debugger.Interop.ICorDebugManagedCallback.TryCreateProcess(Passenger.Debugger.Interop.ICorDebugProcess)">ICorDebugManagedCallback::CreateProcess</see> callback has occurred.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-modifylogswitch-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryModifyLogSwitch(string pLogSwitchName, int lLevel);

    /// <summary>
    /// <para>Enumerates all the application domains in this process.</para>
    /// </summary>
    /// <param name="ppAppDomains">
    /// <para>A pointer to the address of an <see cref="T:Passenger.Debugger.Interop.ICorDebugAppDomainEnum">ICorDebugAppDomainEnum</see> that is an enumerator for the application domains in this process.</para>
    /// </param>
    /// <remarks>
    /// <para>This method can be used before the <see cref="M:Passenger.Debugger.Interop.ICorDebugManagedCallback.TryCreateProcess(Passenger.Debugger.Interop.ICorDebugProcess)">ICorDebugManagedCallback::CreateProcess</see> callback.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-enumerateappdomains-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryEnumerateAppDomains(out ICorDebugAppDomainEnum ppAppDomains);

    /// <summary>
    /// <para>This method has not been implemented.</para>
    /// </summary>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-getobject-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetObject(out ICorDebugValue ppObject);

    /// <summary>
    /// <para>This method is not implemented.</para>
    /// </summary>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-threadforfibercookie-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryThreadForFiberCookie(uint fiberCookie, out ICorDebugThread ppThread);

    /// <summary>
    /// <para>Gets the operating system (OS) thread ID of the debugger's internal helper thread.</para>
    /// </summary>
    /// <param name="pThreadID">
    /// <para>A pointer to the OS thread ID of the debugger's internal helper thread.</para>
    /// </param>
    /// <remarks>
    /// <para>During managed and unmanaged debugging, it is the debugger's responsibility to ensure that the thread with the specified ID remains running if it hits a breakpoint placed by the debugger. A debugger may also wish to hide this thread from the user. If no helper thread exists in the process yet, the <c>GetHelperThreadID</c> method returns zero in *<c>pThreadID</c>.</para>
    /// <para>You cannot cache the thread ID of the helper thread, because it might change over time. You must re-query the thread ID at every stopping event.</para>
    /// <para>The thread ID of the debugger's helper thread will be correct on every unmanaged <see cref="M:Passenger.Debugger.Interop.ICorDebugManagedCallback.TryCreateThread(Passenger.Debugger.Interop.ICorDebugAppDomain,Passenger.Debugger.Interop.ICorDebugThread)">ICorDebugManagedCallback::CreateThread</see> event, thus allowing a debugger to determine the thread ID of its helper thread and hide it from the user. A thread that is identified as a helper thread during an unmanaged <c>ICorDebugManagedCallback::CreateThread</c> event will never run managed user code.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess-gethelperthreadid-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetHelperThreadID(out uint pThreadID);

}
