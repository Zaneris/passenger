using Passenger.App.Run;

namespace Passenger.UnitTests.Run;

/// <summary>The folders dev-certs and a run's programs are told OpenSSL reads certificates from on Linux: the folder
/// dev-certs trusted the certificate in, first, before those the person's SSL_CERT_DIR names, else before OpenSSL's own,
/// which a folder named alone would take away; nothing where it is named already or OpenSSL's own is unknown.</summary>
public sealed class OpenSslFoldersTests
{
    private const string Trust = "/home/someone/.aspnet/dev-certs/trust";

    [Fact]
    public void The_trust_folder_is_named_before_the_folders_OpenSSL_reads_and_never_in_their_place() => Cases.Each<(string Words, string? Named, string? Own, string? Given)>(
    [
        ("no SSL_CERT_DIR: the trust folder before OpenSSL's own", null, "/usr/lib/ssl/certs", $"{Trust}:/usr/lib/ssl/certs"),
        ("an empty SSL_CERT_DIR is none", string.Empty, "/etc/pki/tls/certs", $"{Trust}:/etc/pki/tls/certs"),
        ("the person's SSL_CERT_DIR kept after it", "/etc/ssl/certs:/opt/corp/certs", null, $"{Trust}:/etc/ssl/certs:/opt/corp/certs"),
        ("an SSL_CERT_DIR naming it already is left", $"/etc/ssl/certs:{Trust}/", "/usr/lib/ssl/certs", null),
        ("OpenSSL's own folder unknown: nothing, which would take its place", null, null, null),
    ], row => Assert.True(OpenSslFolders.Naming(row.Named, Trust, row.Own) == row.Given,
        $"{row.Words}: SSL_CERT_DIR was given as {OpenSslFolders.Naming(row.Named, Trust, row.Own) ?? "nothing"}, not {row.Given ?? "nothing"}"));
}
