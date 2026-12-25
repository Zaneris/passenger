using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Passenger.WindowsForms;

/// <summary>Texts an app reads and writes at an address in the system's own letters (Marshal's calls that end in Auto): of two bytes, as Windows' functions hand them over here
/// too.</summary>
[DebuggerNonUserCode]
public static class Letters
{
    [InsteadOf(typeof(Marshal), "PtrToStringAuto")]
    public static string? PtrToStringAuto(IntPtr ptr) => Marshal.PtrToStringUni(ptr);

    [InsteadOf(typeof(Marshal), "PtrToStringAuto")]
    public static string? PtrToStringAuto(IntPtr ptr, int len) => Marshal.PtrToStringUni(ptr, len);

    [InsteadOf(typeof(Marshal), "StringToHGlobalAuto")]
    public static IntPtr StringToHGlobalAuto(string? s) => Marshal.StringToHGlobalUni(s);

    [InsteadOf(typeof(Marshal), "StringToCoTaskMemAuto")]
    public static IntPtr StringToCoTaskMemAuto(string? s) => Marshal.StringToCoTaskMemUni(s);
}
