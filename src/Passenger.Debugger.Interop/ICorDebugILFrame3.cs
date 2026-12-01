#nullable enable

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Debugger.Interop;

/// <summary>
/// <para>Provides a method that encapsulates the return value of a function. <c>ICorDebugILFrame3</c> is a logical extension of the ICorDebugILFrame and ICorDebugILFrame2 interfaces.</para>
/// </summary>
/// <remarks>
/// <para><b>Note:</b> This interface does not support being called remotely, either cross-machine or cross-process.</para>
/// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugilframe3-interface">Microsoft Learn</see>.</para>
/// </remarks>
[GeneratedComInterface]
[NativeMarshalling(typeof(InterfacePointers<ICorDebugILFrame3>))]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("9A9E2ED6-04DF-4FE0-BB50-CAB64126AD24")]
public partial interface ICorDebugILFrame3
{
    /// <summary>
    /// <para>Gets an "ICorDebugValue" object that encapsulates the return value of a function.</para>
    /// </summary>
    /// <param name="ILoffset">
    /// <para>The IL offset. See the Remarks section.</para>
    /// </param>
    /// <param name="ppReturnValue">
    /// <para>A pointer to the address of an "ICorDebugValue" interface object that provides information about the return value of a function call.</para>
    /// </param>
    /// <remarks>
    /// <para>This method is used along with the <see cref="M:Passenger.Debugger.Interop.ICorDebugCode3.TryGetReturnValueLiveOffset(System.UInt32,System.UInt32,System.UInt32@,System.UInt32[])">ICorDebugCode3::GetReturnValueLiveOffset</see> method to get the return value of a method. It is particularly useful in the case of methods whose return values are ignored, as in the following two code examples. The first example calls the  method, but ignores the method's return value.</para>
    /// <para>[!code-csharp<see href="https://learn.microsoft.com/samples/snippets/csharp/VS_Snippets_CLR/unmanaged.debugging.mrv/cs/mrv1.cs#1">Unmanaged.Debugging.MRV#1</see>]<br />[!code-vb<see href="https://learn.microsoft.com/samples/snippets/visualbasic/VS_Snippets_CLR/unmanaged.debugging.mrv/vb/mrv1.vb#1">Unmanaged.Debugging.MRV#1</see>]</para>
    /// <para>The second example illustrates a much more common problem in debugging. Because a method is used as an argument in a method call, its return value is accessible only when the debugger steps through the called method. In many cases, particularly when the called method is defined in an external library, that is not possible.</para>
    /// <para>[!code-csharp<see href="https://learn.microsoft.com/samples/snippets/csharp/VS_Snippets_CLR/unmanaged.debugging.mrv/cs/mrv2.cs#2">Unmanaged.Debugging.MRV#2</see>]<br />[!code-vb<see href="https://learn.microsoft.com/samples/snippets/visualbasic/VS_Snippets_CLR/unmanaged.debugging.mrv/vb/mrv2.vb#2">Unmanaged.Debugging.MRV#2</see>]</para>
    /// <para>If you pass the <see cref="M:Passenger.Debugger.Interop.ICorDebugCode3.TryGetReturnValueLiveOffset(System.UInt32,System.UInt32,System.UInt32@,System.UInt32[])">ICorDebugCode3::GetReturnValueLiveOffset</see> method an IL offset to a function call site, it returns one or more native offsets. The debugger can then set breakpoints on these native offsets in the function. When the debugger hits one of the breakpoints, you can then pass the same IL offset that you passed to this method to get the return value. The debugger should then clear all the breakpoints that it set.</para>
    /// <para><b>Note:</b> The  ICorDebugCode3 :: GetReturnValueLiveOffset Method  and  ICorDebugILFrame3::GetReturnValueForILOffset  methods allow you to get return value information for reference types only. Retrieving return value information from value types (that is, all types that derive from  ) is not supported.</para>
    /// <para>The IL offset specified by the <c>ILOffset</c> parameter should be at a function call site, and the debuggee should be stopped at a breakpoint set at the native offset returned by the <see cref="M:Passenger.Debugger.Interop.ICorDebugCode3.TryGetReturnValueLiveOffset(System.UInt32,System.UInt32,System.UInt32@,System.UInt32[])">ICorDebugCode3::GetReturnValueLiveOffset</see> method for the same IL offset. If the debuggee is not stopped at the correct location for the specified IL offset, the API will fail.</para>
    /// <para>If the function call doesn't return a value, the API will fail.</para>
    /// <para>The <c>ICorDebugILFrame3::GetReturnValueForILOffset</c> method is available only on x86-based and AMD64 systems.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugilframe3-getreturnvalueforiloffset-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetReturnValueForILOffset(uint ILoffset, out ICorDebugValue ppReturnValue);
}
