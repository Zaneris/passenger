using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>The folders OpenSSL reads certificates from on Linux as SSL_CERT_DIR names them, and the folder dev-certs trusts
/// the development certificate in for OpenSSL, which counts only where they name it (<see cref="Naming"/>).</summary>
public static class OpenSslFolders
{
    /// <summary>The folders OpenSSL reads certificates from, ':' between, in place of its own folder.</summary>
    public const string Variable = "SSL_CERT_DIR";

    /// <summary>The folder dev-certs trusts the certificate in for OpenSSL, where set, in place of ~/.aspnet/dev-certs/trust.</summary>
    public const string TrustFolderVariable = "DOTNET_DEV_CERTS_OPENSSL_CERTIFICATE_DIRECTORY";

    /// <summary>What SSL_CERT_DIR has OpenSSL read so it finds the certificate dev-certs trusted in <paramref name="trustFolder"/>:
    /// that folder before those <paramref name="named"/> names now, else before OpenSSL's own (<paramref name="ownFolder"/>);
    /// null where it names the folder already, or OpenSSL's own is unknown, since a folder named alone takes OpenSSL's away.</summary>
    public static string? Naming(string? named, string trustFolder, string? ownFolder)
    {
        string[] folders = named?.Split(':', StringSplitOptions.RemoveEmptyEntries) ?? [];
        if (folders.Any(folder => folder.StartsWith('/') && PathNames.SameFile(Path.TrimEndingDirectorySeparator(folder), trustFolder)))
        {
            return null;
        }
        return folders.Length > 0 ? $"{trustFolder}:{string.Join(':', folders)}" : ownFolder is null ? null : $"{trustFolder}:{ownFolder}";
    }
}
