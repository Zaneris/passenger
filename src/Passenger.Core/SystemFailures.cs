using System.ComponentModel;
using System.Net.Http;
using System.Net.Sockets;

namespace Passenger.Core;

/// <summary>What the failures .NET raises that a person commonly meets say, in Passenger's words with the path or address
/// they name: a file or folder not found, access denied, a file in use, a folder not empty, a disk full or read-only, a name
/// taken, a path too long, a connection refused. Their English is .NET's own message, as a log and an agent read it; any
/// other failure is said as its message is written.</summary>
public static partial class SystemFailures
{
    /// <summary>What a failure says to the person: a worded failure's own words (<see cref="IWordedFailure"/>), a common
    /// failure of .NET's in Passenger's words, else its message as written.</summary>
    public static Words Of(Exception failure) => failure is IWordedFailure worded ? worded.Why
        : Worded(failure) is { } said ? said.InEnglishAs(failure.Message) : AsWritten(failure);

    /// <summary>Why the system did not start a program, with the path it was started by, asked of the disk: the folder it was
    /// to work in is gone; it is a link that leads nowhere; it is not there; this user may not run it; else the system's
    /// reason. Passenger's in English too, where .NET's message names the folder before the reason.</summary>
    internal static Words NotStarted(Win32Exception failed, string program, string folder)
    {
        Words named = Words.Verbatim(program);
        int code = failed.NativeErrorCode;
        if (folder.Length > 0 && !Directory.Exists(folder))
        {
            return FolderToWorkInGone(named, Words.Verbatim(folder));
        }
        bool placed = Path.IsPathRooted(program);
        if (placed && File.Exists(program) && !FileLinks.LeadsToFile(program) && FileLinks.End(program) is { } end)
        {
            return LinkLeadsNowhere(named, Words.Verbatim(end));
        }
        if ((code == NoSuchFile || (OperatingSystem.IsWindows() && code == NoSuchPath)) && !(placed && File.Exists(program)))
        {
            return NotFound(named);
        }
        return code == (OperatingSystem.IsWindows() ? WindowsAccessDenied : MayNotAccess) ? MayNotRun(named) : CouldNotRun(named, AsWritten(new Win32Exception(code)));
    }

    /// <summary>ENOENT, and Windows' ERROR_FILE_NOT_FOUND.</summary>
    private const int NoSuchFile = 2;

    /// <summary>Windows' ERROR_PATH_NOT_FOUND.</summary>
    private const int NoSuchPath = 3;

    /// <summary>Windows' ERROR_ACCESS_DENIED.</summary>
    private const int WindowsAccessDenied = 5;

    /// <summary>EACCES on macOS and Linux.</summary>
    private const int MayNotAccess = 13;

    /// <summary>A failure's message as .NET or the program that failed wrote it, said so where Passenger has no words of
    /// its own for the failure.</summary>
    [VerbatimWords("a failure's own message, .NET's or a program's, said as written where Passenger has none of its own")]
    private static Words AsWritten(Exception failure) => Words.Verbatim(failure.Message);

    /// <summary>Passenger's words for a common failure of .NET's, or null for one it has none for.</summary>
    private static Words? Worded(Exception failure)
    {
        if (failure is HttpRequestException { InnerException: SocketException inner })
        {
            return Refused(inner, Address(failure.Message));
        }
        if (failure is SocketException socket)
        {
            return Refused(socket, null);
        }
        if (failure is FileNotFoundException { FileName: { Length: > 0 } file })
        {
            return NotFound(Words.Verbatim(file));
        }
        if (Quoted(failure.Message) is not { } path)
        {
            return null;
        }
        Words named = Words.Verbatim(path);
        return failure switch
        {
            FileNotFoundException => NotFound(named),
            DirectoryNotFoundException => FolderOnTheWayNotFound(named),
            UnauthorizedAccessException => AccessDenied(named),
            PathTooLongException => TooLong(named),
            IOException io => Code(io.HResult) switch
            {
                Kind.InUse => InUse(named),
                Kind.NotEmpty => FolderNotEmpty(named),
                Kind.DiskFull => DiskFull(named),
                Kind.ReadOnly => ReadOnlyDisk(named),
                Kind.Exists => Exists(named),
                _ => null,
            },
            _ => null,
        };
    }

    private static Words? Refused(SocketException socket, Words? address) => socket.SocketErrorCode == SocketError.ConnectionRefused
        ? address is null ? ConnectionRefused : ConnectionRefusedBy(address)
        : null;

    /// <summary>The address an HTTP request's failure names after its reason, "(localhost:5000)".</summary>
    private static Words? Address(string message) =>
        message.EndsWith(')') && message.LastIndexOf(" (", StringComparison.Ordinal) is var open and >= 0 && message.Length - open > 3
            ? Words.Verbatim(message[(open + 2)..^1]) : null;

    /// <summary>The path a message of .NET's names between its quotes ("Access to the path '/a/b' is denied."), the first
    /// to the last, so a path holding one is whole.</summary>
    private static string? Quoted(string message)
    {
        int first = message.IndexOf('\'', StringComparison.Ordinal);
        int last = message.LastIndexOf('\'');
        return first >= 0 && last > first + 1 ? message[(first + 1)..last] : null;
    }

    private enum Kind
    {
        Other,
        InUse,
        NotEmpty,
        DiskFull,
        ReadOnly,
        Exists,
    }

    /// <summary>What an IOException's HResult says: Windows' error in an HRESULT, the system's errno elsewhere, whose
    /// numbers differ between macOS and Linux.</summary>
    private static Kind Code(int result)
    {
        if (OperatingSystem.IsWindows())
        {
            return (result & 0xFFFF0000) == 0x80070000 ? (result & 0xFFFF) switch
            {
                32 or 33 => Kind.InUse,
                145 => Kind.NotEmpty,
                39 or 112 => Kind.DiskFull,
                19 => Kind.ReadOnly,
                80 or 183 => Kind.Exists,
                _ => Kind.Other,
            } : Kind.Other;
        }
        bool mac = OperatingSystem.IsMacOS() || OperatingSystem.IsIOS();
        return result switch
        {
            16 or 26 => Kind.InUse,
            28 => Kind.DiskFull,
            30 => Kind.ReadOnly,
            17 => Kind.Exists,
            35 when mac => Kind.InUse,
            11 when !mac => Kind.InUse,
            66 when mac => Kind.NotEmpty,
            39 when !mac => Kind.NotEmpty,
            _ => Kind.Other,
        };
    }
}
