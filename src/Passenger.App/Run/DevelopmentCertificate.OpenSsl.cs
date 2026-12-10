using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>On Linux, dev-certs trusts the certificate for OpenSSL by writing it into a folder of its own, which OpenSSL
/// (and dev-certs' own check) reads only where SSL_CERT_DIR names it, so it asks the person to set that variable to the folder
/// beside OpenSSL's own certificates. A Passenger started from the desktop has no such variable: its dev-certs, and the
/// programs of a run its certificate was found trusted for, are given that SSL_CERT_DIR (<see cref="OpenSslAsync"/>), the
/// folders it names already kept, as the person's shell would give it. Nothing is trusted and no file of the person's written.</summary>
public static partial class DevelopmentCertificate
{
    /// <summary>What dev-certs and a run's programs are given on Linux so OpenSSL reads the folder dev-certs trusts the
    /// certificate in (<see cref="OpenSslFolders.Naming"/>), OpenSSL's own folder as its command names it (<c>openssl version -d</c>,
    /// as dev-certs finds it); nothing elsewhere, or where nothing is needed or known.</summary>
    public static async Task<IReadOnlyDictionary<string, string>> OpenSslAsync(CancellationToken cancel)
    {
        if (!OperatingSystem.IsLinux())
        {
            return ImmutableDictionary<string, string>.Empty;
        }
        string trust = Environment.GetEnvironmentVariable(OpenSslFolders.TrustFolderVariable) is { Length: > 0 } moved
            ? moved : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".aspnet", "dev-certs", "trust");
        string? named = Environment.GetEnvironmentVariable(OpenSslFolders.Variable);
        string? own = named is { Length: > 0 } ? null : await OpenSslOwnFolderAsync(cancel);
        return OpenSslFolders.Naming(named, trust, own) is { } folders ? new Dictionary<string, string> { [OpenSslFolders.Variable] = folders } : ImmutableDictionary<string, string>.Empty;
    }

    /// <summary>The folder of certificates OpenSSL reads where SSL_CERT_DIR names none: its OPENSSLDIR's <c>certs</c>, as
    /// its command says it; null where there is no openssl or it says none.</summary>
    private static async Task<string?> OpenSslOwnFolderAsync(CancellationToken cancel)
    {
        if (Programs.OnPath("openssl") is not { } openssl)
        {
            return null;
        }
        try
        {
            ChildResult said = await ChildProcesses.RunAsync(ChildProcesses.Command(openssl, ["version", "-d"]), limit: CheckLimit, cancel: cancel);
            return said.Succeeded && OpenSslDirectory().Match(said.Output) is { Success: true } found && Path.IsPathFullyQualified(found.Groups[1].Value)
                ? Path.Combine(found.Groups[1].Value, "certs") : null;
        }
        catch (TimeoutException)
        {
            return null;
        }
        catch (Exception failed) when (ChildFailures.Of(failed))
        {
            return null;
        }
    }

    /// <summary>openssl's word of its folder (<c>OPENSSLDIR: "/usr/lib/ssl"</c>).</summary>
    [GeneratedRegex("""OPENSSLDIR:\s*"([^"]+)"\s*$""", RegexOptions.Multiline)]
    private static partial Regex OpenSslDirectory();

    /// <summary>The dotnet dev-certs runs through, each start given <paramref name="variables"/> over what it has.</summary>
    public static DotnetWords Giving(DotnetWords dotnet, IReadOnlyDictionary<string, string> variables) => variables.Count == 0 ? dotnet : (words, folder) =>
    {
        ProcessStartInfo start = dotnet(words, folder);
        foreach ((string name, string value) in variables)
        {
            start.Environment[name] = value;
        }
        return start;
    };
}
