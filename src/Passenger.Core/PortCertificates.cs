using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Passenger.Core;

/// <summary>Whether Windows' HTTP service has a certificate for a port, without which it closes each connection there as TLS
/// begins, whichever program (IIS Express, IIS) serves HTTPS on it: asked as netsh http show sslcert asks, which needs no
/// administrator.</summary>
public static partial class PortCertificates
{
    private const uint ForConfiguration = 2, Certificates = 1, InsufficientBuffer = 122, NotFound = 2;

    /// <summary>The addresses a certificate that answers for localhost may be bound at: every one of the machine's, or loopback.</summary>
    private static readonly IPAddress[] Addresses = [IPAddress.Any, IPAddress.IPv6Any, IPAddress.Loopback, IPAddress.IPv6Loopback];

    /// <summary>Whether a port has a certificate for localhost; null where Windows won't say, and off Windows.</summary>
    public static bool? BoundTo(int port)
    {
        if (!OperatingSystem.IsWindows() || HttpInitialize(1, ForConfiguration, 0) != 0)
        {
            return null;
        }
        try
        {
            uint[] answers = [.. Addresses.Select(address => Ask(new IPEndPoint(address, port)))];
            return answers.Any(a => a is 0 or InsufficientBuffer) ? true : answers.All(a => a == NotFound) ? false : null;
        }
        finally
        {
            _ = HttpTerminate(ForConfiguration, 0);
        }
    }

    /// <summary>What Windows answers of the one certificate bound to an address and port, given no room to tell it in.</summary>
    private static unsafe uint Ask(IPEndPoint place)
    {
        SocketAddress address = place.Serialize();
        fixed (byte* at = address.Buffer.Span)
        {
            Query exact = new() { Address = at };
            uint needed = 0;
            return HttpQueryServiceConfiguration(0, Certificates, &exact, (uint)sizeof(Query), null, 0, &needed, null);
        }
    }

    /// <summary>HTTP_SERVICE_CONFIG_SSL_QUERY, its kind 0 asking of the one at an address exactly.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct Query
    {
        public int Kind;
        public byte* Address;
        public uint Token;
    }

    /// <summary>HTTPAPI_VERSION 1.0 is its major number in the low word.</summary>
    [LibraryImport("httpapi.dll")]
    private static partial uint HttpInitialize(uint version, uint flags, nint reserved);

    [LibraryImport("httpapi.dll")]
    private static partial uint HttpTerminate(uint flags, nint reserved);

    [LibraryImport("httpapi.dll")]
    private static unsafe partial uint HttpQueryServiceConfiguration(nint service, uint kind, Query* asked, uint askedLength, void* answer, uint answerLength, uint* needed, void* overlapped);
}
