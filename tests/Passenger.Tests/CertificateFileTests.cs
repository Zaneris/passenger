using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Passenger.App.Run;

namespace Passenger.Tests;

/// <summary>A certificate's file read for its private key (<see cref="CertificateFile"/>): opened by its password alone, on every
/// system, and its RSA key written as Windows itself writes one.</summary>
[Collection(Beside.Name)]
public sealed class CertificateFileTests
{
    private readonly string folder = TestFolders.Create("certificate-file-");

    [Fact]
    public void A_file_opens_with_its_own_password_alone() => Cases.All(
        ("the password", () => Assert.Equal((true, false, false), Opening(Rsa("Grüße 1|2"), "Grüße 1|2"))),
        ("none", () => Assert.True(CertificateFile.Opens(Rsa(null), null), "A file made with no password asks for one")),
        ("no certificate's file", () => Assert.False(CertificateFile.Opens(Written([1, 2, 3]), null))));

    [Fact]
    public void Its_rsa_key_is_written_as_windows_writes_one_for_signing()
    {
        using RSA pair = RSA.Create(1024);
        using RSACryptoServiceProvider windows = new();
        windows.ImportParameters(pair.ExportParameters(includePrivateParameters: true));
        byte[] expected = windows.ExportCspBlob(includePrivateParameters: true);
        BitConverter.GetBytes(0x2400).CopyTo(expected, 4);
        string file = Written(Certified(new CertificateRequest("CN=Tests", pair, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1), "secret"));
        Assert.Equal(expected, CertificateFile.StrongNameKey(file, "secret"));
        Assert.Null(CertificateFile.StrongNameKey(file, "wrong"));
    }

    [Fact]
    public void A_key_of_another_kind_signs_no_assembly()
    {
        using ECDsa pair = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        string file = Written(Certified(new CertificateRequest("CN=Tests", pair, HashAlgorithmName.SHA256), "secret"));
        Assert.True(CertificateFile.Opens(file, "secret"));
        Assert.Null(CertificateFile.StrongNameKey(file, "secret"));
    }

    /// <summary>Whether a file opens with a password, with none, and with the password in another case.</summary>
    private static (bool With, bool Without, bool Cased) Opening(string file, string password) =>
        (CertificateFile.Opens(file, password), CertificateFile.Opens(file, null), CertificateFile.Opens(file, password.ToUpperInvariant()));

    private string Rsa(string? password)
    {
        using RSA pair = RSA.Create(1024);
        return Written(Certified(new CertificateRequest("CN=Tests", pair, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1), password));
    }

    private static byte[] Certified(CertificateRequest asked, string? password)
    {
        using X509Certificate2 made = asked.CreateSelfSigned(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddYears(100));
        return made.Export(X509ContentType.Pfx, password);
    }

    private string Written(byte[] bytes)
    {
        string file = Path.Combine(folder, $"{Guid.NewGuid():N}.pfx");
        File.WriteAllBytes(file, bytes);
        return file;
    }
}
