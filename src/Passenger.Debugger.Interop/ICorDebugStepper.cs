#nullable enable

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Debugger.Interop;

/// <summary>
/// <para>Represents a step in code execution that is performed by a debugger, serves as an identifier between the issuance and completion of a command, and provides a way to cancel a step.</para>
/// </summary>
/// <remarks>
/// <para>The <c>ICorDebugStepper</c> interface serves the following purposes:</para>
/// <list type="bullet">
/// <item><description><para>It acts as an identifier between a step command that is issued and the completion of that command.</para>
/// </description></item>
/// <item><description><para>It provides a central interface to encapsulate all the stepping that can be performed.</para>
/// </description></item>
/// <item><description><para>It provides a way to prematurely cancel a stepping operation.</para>
/// </description></item>
/// </list>
/// <para>There can be more than one stepper per thread. For example, a breakpoint may be hit while stepping over a function, and the user may wish to start a new stepping operation inside that function. It is up to the debugger to determine how to handle this situation. The debugger may want to cancel the original stepping operation or nest the two operations. The <c>ICorDebugStepper</c> interface supports both choices.</para>
/// <para>A stepper may migrate between threads if the common language runtime (CLR) makes a cross-threaded, marshalled call.</para>
/// <para><b>Note:</b> This interface does not support being called remotely, either cross-machine or cross-process.</para>
/// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugstepper-interface">Microsoft Learn</see>.</para>
/// </remarks>
[GeneratedComInterface]
[NativeMarshalling(typeof(InterfacePointers<ICorDebugStepper>))]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("CC7BCAEC-8A68-11D2-983C-0000F808342D")]
public partial interface ICorDebugStepper
{
    /// <summary>
    /// <para>Gets a value that indicates whether this ICorDebugStepper is currently executing a step.</para>
    /// </summary>
    /// <param name="pbActive">
    /// <para>Returns <c>true</c> if the stepper is currently executing a step; otherwise, returns <c>false</c>.</para>
    /// </param>
    /// <remarks>
    /// <para>Any step action remains active until the debugger receives a <see cref="M:Passenger.Debugger.Interop.ICorDebugManagedCallback.TryStepComplete(Passenger.Debugger.Interop.ICorDebugAppDomain,Passenger.Debugger.Interop.ICorDebugThread,Passenger.Debugger.Interop.ICorDebugStepper,Passenger.Debugger.Interop.CorDebugStepReason)">ICorDebugManagedCallback::StepComplete</see> call, which automatically deactivates the stepper. A stepper may also be deactivated prematurely by calling <see cref="M:Passenger.Debugger.Interop.ICorDebugStepper.TryDeactivate">ICorDebugStepper::Deactivate</see> before the callback condition is reached.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugstepper-isactive-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryIsActive([MarshalAs(UnmanagedType.Bool)] out bool pbActive);

    /// <summary>
    /// <para>Causes this ICorDebugStepper to cancel the last step command that it received.</para>
    /// </summary>
    /// <remarks>
    /// <para>A new stepping command may be issued after the most recently received step command has been canceled.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugstepper-deactivate-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryDeactivate();

    /// <summary>
    /// <para>Sets a value that specifies the types of code that are stepped into.</para>
    /// </summary>
    /// <param name="mask">
    /// <para>A combination of values of the CorDebugIntercept enumeration that specifies the types of code.</para>
    /// </param>
    /// <remarks>
    /// <para>If the bit for an interceptor is set, the stepper will complete when the given type of intercepting code is encountered. If the bit is cleared, the intercepting code will be skipped.</para>
    /// <para>The <c>SetInterceptMask</c> method may have unforeseen interactions with <see cref="M:Passenger.Debugger.Interop.ICorDebugStepper.TrySetUnmappedStopMask(Passenger.Debugger.Interop.CorDebugUnmappedStop)">ICorDebugStepper::SetUnmappedStopMask</see> (from the user's point of view). For example, if the only visible (that is, non-internal) portion of class initialization code lacks mapping information and STOP_NO_MAPPING_INFO isn't set (see the <see cref="M:Passenger.Debugger.Interop.ICorDebugStepper.TrySetUnmappedStopMask(Passenger.Debugger.Interop.CorDebugUnmappedStop)">ICorDebugStepper::SetUnmappedStopMask</see> method and the CorDebugUnmappedStop enumeration), the stepper will step over the class initialization. By default, only the INTERCEPT_NONE value of the <c>CorDebugIntercept</c> enumeration will be used.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugstepper-setinterceptmask-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TrySetInterceptMask(CorDebugIntercept mask);

    /// <summary>
    /// <para>Sets a value that specifies the type of unmapped code in which execution will halt.</para>
    /// </summary>
    /// <param name="mask">
    /// <para>A value of the CorDebugUnmappedStop enumeration that specifies the type of unmapped code in which the debugger will halt execution.</para>
    /// <para>The default value is STOP_OTHER_UNMAPPED. The value STOP_UNMANAGED is only valid with interop debugging.</para>
    /// </param>
    /// <remarks>
    /// <para>When the debugger finds a just-in-time (JIT) compilation that has no corresponding mapping to common intermediate language (CIL), it halts execution if the flag specifying that type of unmapped code has been set; otherwise, stepping transparently continues.</para>
    /// <para>If the debugger doesn't use a stepper to enter a method, then it won't necessarily step over unmapped code.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugstepper-setunmappedstopmask-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TrySetUnmappedStopMask(CorDebugUnmappedStop mask);

    /// <summary>
    /// <para>Causes this ICorDebugStepper to single-step through its containing thread, and optionally, to continue single-stepping through functions that are called within the thread.</para>
    /// </summary>
    /// <param name="bStepIn">
    /// <para>Set to <c>true</c> to step into a function that is called within the thread. Set to <c>false</c> to step over the function.</para>
    /// </param>
    /// <remarks>
    /// <para>The step completes when the common language runtime performs the next managed instruction in this stepper's frame. If <c>Step</c> is called on a stepper, which is not in managed code, the step will complete when the next managed code instruction is executed by the thread.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugstepper-step-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryStep([MarshalAs(UnmanagedType.Bool)] bool bStepIn);

    /// <summary>
    /// <para>Causes this ICorDebugStepper to single-step through its containing thread, and to return when it reaches code beyond the last of the specified ranges.</para>
    /// </summary>
    /// <param name="bStepIn">
    /// <para>Set to <c>true</c> to step into a function that is called within the thread. Set to <c>false</c> to step over the function.</para>
    /// </param>
    /// <param name="ranges">
    /// <para>An array of COR_DEBUG_STEP_RANGE structures, each of which specifies a range.</para>
    /// </param>
    /// <param name="cRangeCount">
    /// <para>The size of the <c>ranges</c> array.</para>
    /// </param>
    /// <remarks>
    /// <para>The <c>StepRange</c> method works like the <see cref="M:Passenger.Debugger.Interop.ICorDebugStepper.TryStep(System.Boolean)">ICorDebugStepper::Step</see> method, except that it does not complete until code outside the given range is reached.</para>
    /// <para>This can be more efficient than stepping one instruction at a time. Ranges are specified as a list of offset pairs from the start of the stepper's frame.</para>
    /// <para>Ranges are relative to the common intermediate language (CIL) code of a method. Call <see cref="M:Passenger.Debugger.Interop.ICorDebugStepper.TrySetRangeIL(System.Boolean)">ICorDebugStepper::SetRangeIL</see> with <c>false</c> to make the ranges relative to the native code of a method.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugstepper-steprange-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryStepRange([MarshalAs(UnmanagedType.Bool)] bool bStepIn, [In][MarshalUsing(CountElementName = "cRangeCount")] COR_DEBUG_STEP_RANGE[] ranges, uint cRangeCount);

    /// <summary>
    /// <para>Causes this <c>ICorDebugStepper</c> to single-step through its containing thread, and to complete when the current frame returns control to the calling frame.</para>
    /// </summary>
    /// <remarks>
    /// <para>A <c>StepOut</c> operation will complete after returning normally from the current frame to the calling frame.</para>
    /// <para>If <c>StepOut</c> is called when in unmanaged code, the step will complete when the current frame returns to the managed code that called it.</para>
    /// <para>Do not use <c>StepOut</c> with the <c>STOP_UNMANAGED</c> flag set because it will fail. (Use <see cref="M:Passenger.Debugger.Interop.ICorDebugStepper.TrySetUnmappedStopMask(Passenger.Debugger.Interop.CorDebugUnmappedStop)">ICorDebugStepper::SetUnmappedStopMask</see> to set flags for stepping.) Interop debuggers must step out to native code themselves.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugstepper-stepout-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryStepOut();

    /// <summary>
    /// <para>Sets a value that specifies whether calls to <see cref="M:Passenger.Debugger.Interop.ICorDebugStepper.TryStepRange(System.Boolean,Passenger.Debugger.Interop.COR_DEBUG_STEP_RANGE[],System.UInt32)">ICorDebugStepper::StepRange</see> pass argument values that are relative to the native code or relative to common intermediate language (CIL) code of the method that is being stepped through.</para>
    /// </summary>
    /// <param name="bIL">
    /// <para>Set to <c>true</c> to specify that the ranges are relative to the CIL code. Set to <c>false</c> to specify that the ranges are relative to the native code. The default value is <c>true</c>.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugstepper-setrangeil-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TrySetRangeIL([MarshalAs(UnmanagedType.Bool)] bool bIL);
}
