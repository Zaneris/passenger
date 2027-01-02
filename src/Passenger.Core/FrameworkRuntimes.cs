using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>.NET Framework's runtimes, as the metahost Windows carries (mscoree) tells of them: the one a program asks for,
/// those a process runs, and an interface of one's. Each is named by the version of its runtime, v4.0.30319 for every
/// .NET Framework from 4 on.</summary>
[SupportedOSPlatform("windows")]
public static partial class FrameworkRuntimes
{
    /// <summary>CLSID_CLRMetaHost.</summary>
    private static readonly Guid MetaHostClass = new("9280188D-0E8E-4867-B30C-7FA83884E8DE");

    /// <summary>The runtime every .NET Framework from 4 on runs as.</summary>
    public const string Version4 = "v4.0.30319";

    /// <summary>The longest version a runtime is asked for at first; a longer one is asked again at its length.</summary>
    private const int VersionLength = 64;

    /// <summary>The version of the runtime a program asks for by its own header; null for one that is none of .NET
    /// Framework's (a native one, an apphost of .NET's among them), or cannot be read.</summary>
    public static string? Of(string program) => Text((char[]? into, ref uint length) => MetaHost().TryGetVersionFromFile(program, into, ref length));

    /// <summary>The version of .NET Framework's runtime a process runs, its newest where it runs several; null for none, or
    /// a process Windows does not let be read. The metahost of a 64-bit process lists none of a 32-bit one's, whose loaded
    /// libraries say it instead (<see cref="Loaded"/>).</summary>
    public static string? In(Process process)
    {
        using SafeProcessHandle opened = Kernel32.OpenProcess(Kernel32.ProcessQueryInformation | Kernel32.ProcessVmRead, false, (uint)process.Id);
        if (opened.IsInvalid)
        {
            return null;
        }
        if (Environment.Is64BitProcess && Kernel32.ProcessorOf(opened) is Architecture.X86)
        {
            return Loaded(process);
        }
        if (MetaHost().TryEnumerateLoadedRuntimes(opened.DangerousGetHandle(), out IEnumUnknown? loaded) < 0 || loaded is null)
        {
            return null;
        }
        string? newest = null;
        while (loaded.TryNext(1, out nint each, out uint fetched) == 0 && fetched == 1)
        {
            ICLRRuntimeInfo runtime = Owned<ICLRRuntimeInfo>(each);
            if (Text(runtime.TryGetVersionString) is { } version && string.CompareOrdinal(version, newest) > 0)
            {
                newest = version;
            }
        }
        return newest;
    }

    /// <summary>The version of .NET Framework's runtime among a process's libraries, by the folder Windows keeps it in
    /// (<c>Microsoft.NET\Framework\v4.0.30319\clr.dll</c>); null where it has none, or has gone.</summary>
    private static string? Loaded(Process process)
    {
        try
        {
            return process.Modules.Cast<ProcessModule>().Select(m => VersionOf(m.FileName)).OfType<string>().Max(StringComparer.Ordinal);
        }
        catch (Exception gone) when (gone is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The runtime's version a library's path names, where it is the runtime's own (clr.dll, mscorwks.dll before
    /// 4); null for any other's.</summary>
    internal static string? VersionOf(string library)
    {
        string[] parts = library.Split('\\');
        return parts is [.., { } named, _, { } version, { } file] && named.Equals("Microsoft.NET", StringComparison.OrdinalIgnoreCase) && version.StartsWith('v')
            && (file.Equals("clr.dll", StringComparison.OrdinalIgnoreCase) || file.Equals("mscorwks.dll", StringComparison.OrdinalIgnoreCase)) ? version : null;
    }

    /// <summary>An interface of a runtime's own, by the class and interface asked of it, its one reference the caller's.</summary>
    public static nint Interface(string version, Guid type, Guid wanted)
    {
        Marshal.ThrowExceptionForHR(MetaHost().TryGetRuntime(version, typeof(ICLRRuntimeInfo).GUID, out nint found));
        Marshal.ThrowExceptionForHR(Owned<ICLRRuntimeInfo>(found).TryGetInterface(type, wanted, out nint made));
        return made;
    }

    private delegate int Asked(char[]? into, ref uint length);

    /// <summary>A text the metahost writes into a buffer of ours, its end's NUL counted in its length; null where it has none.</summary>
    private static string? Text(Asked ask)
    {
        char[] text = new char[VersionLength];
        uint length = VersionLength;
        int answered = ask(text, ref length);
        if (answered < 0 && length > text.Length)
        {
            text = new char[length];
            answered = ask(text, ref length);
        }
        return answered >= 0 && length > 1 && length <= text.Length ? new string(text, 0, (int)length - 1) : null;
    }

    private static ICLRMetaHost MetaHost()
    {
        Marshal.ThrowExceptionForHR(CLRCreateInstance(MetaHostClass, typeof(ICLRMetaHost).GUID, out nint made));
        return Owned<ICLRMetaHost>(made);
    }

    /// <summary>An interface answered by its address, whose one reference goes to the object made of it.</summary>
    private static unsafe T Owned<T>(nint address)
    {
        try
        {
            return ComInterfaceMarshaller<T>.ConvertToManaged((void*)address)!;
        }
        finally
        {
            Marshal.Release(address);
        }
    }

    [LibraryImport("mscoree.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int CLRCreateInstance(in Guid type, in Guid wanted, out nint made);
}

/// <summary>The runtimes of .NET Framework installed on the machine, and those loaded into a process.</summary>
[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("D332DB9E-B9B3-4125-8207-A14884F53216")]
internal partial interface ICLRMetaHost
{
    [PreserveSig]
    int TryGetRuntime(string version, in Guid riid, out nint runtime);

    [PreserveSig]
    int TryGetVersionFromFile(string path, [Out][MarshalUsing(CountElementName = "length")] char[]? buffer, ref uint length);

    [PreserveSig]
    int TryEnumerateInstalledRuntimes(out nint enumerator);

    [PreserveSig]
    int TryEnumerateLoadedRuntimes(nint process, out IEnumUnknown? enumerator);
}

/// <summary>COM's enumeration of any objects.</summary>
[GeneratedComInterface]
[Guid("00000100-0000-0000-C000-000000000046")]
internal partial interface IEnumUnknown
{
    [PreserveSig]
    int TryNext(uint count, out nint each, out uint fetched);
}

/// <summary>One runtime of .NET Framework.</summary>
[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("BD39D1D2-BA2F-486A-89B0-B4B0CB466891")]
internal partial interface ICLRRuntimeInfo
{
    [PreserveSig]
    int TryGetVersionString([Out][MarshalUsing(CountElementName = "length")] char[]? buffer, ref uint length);

    [PreserveSig]
    int TryGetRuntimeDirectory([Out][MarshalUsing(CountElementName = "length")] char[]? buffer, ref uint length);

    [PreserveSig]
    int TryIsLoaded(nint process, [MarshalAs(UnmanagedType.Bool)] out bool loaded);

    [PreserveSig]
    int TryLoadErrorString(uint resource, [Out][MarshalUsing(CountElementName = "length")] char[]? buffer, ref uint length, int locale);

    [PreserveSig]
    int TryLoadLibrary(string name, out nint module);

    [PreserveSig]
    int TryGetProcAddress([MarshalAs(UnmanagedType.LPStr)] string name, out nint address);

    [PreserveSig]
    int TryGetInterface(in Guid clsid, in Guid riid, out nint made);
}
