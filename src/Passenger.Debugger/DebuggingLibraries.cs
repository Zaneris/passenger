using System.Runtime.InteropServices;
using System.Text;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.Debugger;

/// <summary>The runtime's own debugging libraries beside its CoreCLR, the DBI dbgshim loads and the DAC the DBI loads, and
/// why the system's loader refuses one: a .NET packaged with one that cannot load (linked against symbols it lacks, cut
/// short) debugs nothing, which dbgshim says only as a debug component missing.</summary>
public static class DebuggingLibraries
{
    /// <summary>The DBI's and the DAC's file names on this system, in the order they load.</summary>
    public static IReadOnlyList<string> Names { get; } = OperatingSystem.IsWindows() ? ["mscordbi.dll", "mscordaccore.dll"]
        : OperatingSystem.IsMacOS() ? ["libmscordbi.dylib", "libmscordaccore.dylib"]
        : ["libmscordbi.so", "libmscordaccore.so"];

    /// <summary>dbgshim's CORDBG_E_DEBUG_COMPONENT_MISSING: the runtime's debugging library did not load.</summary>
    public const int ComponentMissing = unchecked((int)0x80131C3C);

    private const int LoadNow = 2;

    /// <summary>Why the first of the runtime's debugging libraries in <paramref name="folder"/> that the loader refuses won't
    /// load, with the loader's reason; null where each there loads, or none is there.</summary>
    public static Words? Refused(string folder)
    {
        foreach (string name in Names)
        {
            string path = Path.Combine(folder, name);
            if (File.Exists(path) && WhyNotLoaded(path) is { } why)
            {
                return DebuggerWords.DebuggingLibraryRefused(path, why);
            }
        }
        return null;
    }

    /// <summary>The loader's reason for refusing the library at <paramref name="path"/>, as the system words it; null where
    /// it loads, let go of again at once.</summary>
    private static unsafe Words? WhyNotLoaded(string path)
    {
        nint program = NativeLibrary.GetMainProgramHandle();
        if (!OperatingSystem.IsWindows() && NativeLibrary.TryGetExport(program, "dlopen", out nint open) && NativeLibrary.TryGetExport(program, "dlerror", out nint error)
            && NativeLibrary.TryGetExport(program, "dlclose", out nint close))
        {
            byte[] named = Encoding.UTF8.GetBytes(path + "\0");
            nint loaded;
            nint said;
            fixed (byte* at = named)
            {
                // Called directly, nothing between: dlerror keeps only the thread's last loader call, as .NET's own may be.
                _ = ((delegate* unmanaged<nint>)error)();
                loaded = ((delegate* unmanaged<byte*, int, nint>)open)(at, LoadNow);
                said = loaded == 0 ? ((delegate* unmanaged<nint>)error)() : 0;
            }
            if (loaded != 0)
            {
                _ = ((delegate* unmanaged<nint, int>)close)(loaded);
                return null;
            }
            if (LoaderSaid(Marshal.PtrToStringUTF8(said), path) is { } words)
            {
                return words;
            }
        }
        try
        {
            NativeLibrary.Free(NativeLibrary.Load(path));
            return null;
        }
        catch (Exception refused) when (refused is DllNotFoundException or BadImageFormatException)
        {
            return SystemFailures.Of(refused);
        }
    }

    /// <summary>The loader's own reason, dlerror's, as the system writes it ("undefined symbol: _Uaarch64_get_reg"), the
    /// library's path it begins with left out, as the words name it.</summary>
    [VerbatimWords("the system loader's own reason for refusing a library, as dlerror writes it")]
    private static Words? LoaderSaid(string? said, string path) => said is not { Length: > 0 } ? null
        : Words.Verbatim(said.StartsWith(path + ": ", StringComparison.Ordinal) ? said[(path.Length + 2)..] : said);
}
