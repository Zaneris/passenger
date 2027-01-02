using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Passenger.WindowsForms;

/// <summary>Texts an app reads and writes at an address in the system's own letters (Marshal's calls that end in Auto): of two bytes, as Windows' functions hand them over here
/// too. Those it reads as letters of one byte are of the page the functions of that kind give them in, which .NET off Windows takes for UTF-8.</summary>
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

    private const int Western = 1252;

    private static readonly Encoding Strict = new UTF8Encoding(false, throwOnInvalidBytes: true);

    [InsteadOf(typeof(Marshal), "PtrToStringAnsi")]
    public static unsafe string? PtrToStringAnsi(IntPtr ptr) => ptr == IntPtr.Zero ? null : Read(MemoryMarshal.CreateReadOnlySpanFromNullTerminated((byte*)ptr));

    [InsteadOf(typeof(Marshal), "PtrToStringAnsi")]
    public static unsafe string PtrToStringAnsi(IntPtr ptr, int len)
    {
        ArgumentNullException.ThrowIfNull((void*)ptr, nameof(ptr));
        ArgumentOutOfRangeException.ThrowIfNegative(len);
        return Read(new ReadOnlySpan<byte>((byte*)ptr, len));
    }

    /// <summary>What another library gives off Windows is UTF-8 still, which a text of the page's letters beyond ASCII as good as never is. The functions answered read so too; their
    /// assembly isn't this one's to call.</summary>
    private static string Read(ReadOnlySpan<byte> text)
    {
        try
        {
            return Strict.GetString(text);
        }
        catch (DecoderFallbackException)
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(Western)!.GetString(text);
        }
    }
}
