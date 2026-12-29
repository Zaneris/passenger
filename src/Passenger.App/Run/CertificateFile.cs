using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;

namespace Passenger.App.Run;

/// <summary>The private key in a certificate's file (.pfx), read in memory alone on every system: no store of the system's, nor a
/// keychain, ever holds it.</summary>
public static class CertificateFile
{
    /// <summary>Whether a file opens with a password (none for null) and holds a private key. Reads the disk.</summary>
    public static bool Opens(string file, string? password) => Read(file, password, _ => true);

    /// <summary>The file's RSA key as a .snk holds one, which signs an assembly with its strong name; null where it doesn't open
    /// with the password (none for null) or its key is of another kind. Its caller clears it once used. Reads the disk.</summary>
    public static byte[]? StrongNameKey(string file, string? password) => Read(file, password, key => key(RSA.Create()) is { } opened ? Blob(opened) : null);

    /// <summary>What <paramref name="take"/> makes of the first private key the file holds: it is given what imports that key into an
    /// algorithm, null where the key is none of its kind.</summary>
    private static T? Read<T>(string file, string? password, Func<Func<RSA, RSA?>, T> take)
    {
        byte[] held = File.ReadAllBytes(file);
        // One made with no password is sealed with none or with an empty one, by its maker.
        foreach (string? tried in password is null ? new[] { null, string.Empty } : [password])
        {
            try
            {
                Pkcs12Info opened = Pkcs12Info.Decode(held, out _, skipCopy: true);
                if (opened.IntegrityMode == Pkcs12IntegrityMode.Password && !opened.VerifyMac(tried))
                {
                    continue;
                }
                foreach (Pkcs12SafeBag bag in opened.AuthenticatedSafe.SelectMany(safe => Bags(safe, tried)))
                {
                    if (bag is Pkcs12ShroudedKeyBag shrouded)
                    {
                        return take(into => Imported(into, () => into.ImportEncryptedPkcs8PrivateKey(tried, shrouded.EncryptedPkcs8PrivateKey.Span, out _)));
                    }
                    if (bag is Pkcs12KeyBag plain)
                    {
                        return take(into => Imported(into, () => into.ImportPkcs8PrivateKey(plain.Pkcs8PrivateKey.Span, out _)));
                    }
                }
            }
            catch (CryptographicException)
            {
                // No certificate's file, or one this password doesn't open.
            }
        }
        return default;
    }

    /// <summary>The bags of one part of the file; none of one that doesn't open here, as the certificates' own part may be sealed by a
    /// cipher the system has no more, the key's beside it readable.</summary>
    private static IEnumerable<Pkcs12SafeBag> Bags(Pkcs12SafeContents safe, string? password)
    {
        try
        {
            if (safe.ConfidentialityMode == Pkcs12ConfidentialityMode.Password)
            {
                safe.Decrypt(password);
            }
            return safe.ConfidentialityMode == Pkcs12ConfidentialityMode.None ? [.. safe.GetBags()] : [];
        }
        catch (Exception sealedBy) when (sealedBy is CryptographicException or PlatformNotSupportedException)
        {
            return [];
        }
    }

    private static RSA? Imported(RSA into, Action import)
    {
        try
        {
            import();
            return into;
        }
        catch (CryptographicException)
        {
            into.Dispose();
            return null;
        }
    }

    /// <summary>An RSA key in the form of Windows' own PRIVATEKEYBLOB, for signing (CALG_RSA_SIGN), as sn.exe writes a .snk; let go of
    /// then.</summary>
    private static byte[] Blob(RSA key)
    {
        using (key)
        {
            RSAParameters parts = key.ExportParameters(includePrivateParameters: true);
            int length = parts.Modulus!.Length;
            byte[] blob = new byte[20 + (length * 9 / 2)];
            blob[0] = 7;
            blob[1] = 2;
            BinaryPrimitives.WriteInt32LittleEndian(blob.AsSpan(4), 0x2400);
            "RSA2"u8.CopyTo(blob.AsSpan(8));
            BinaryPrimitives.WriteInt32LittleEndian(blob.AsSpan(12), length * 8);
            int at = 16;
            // Each number with its least byte first, in as many bytes as the form gives it.
            foreach ((byte[] number, int bytes) in ((byte[], int)[])[(parts.Exponent!, 4), (parts.Modulus, length), (parts.P!, length / 2), (parts.Q!, length / 2), (parts.DP!, length / 2),
                (parts.DQ!, length / 2), (parts.InverseQ!, length / 2), (parts.D!, length)])
            {
                Span<byte> place = blob.AsSpan(at, bytes);
                number.CopyTo(place);
                place[..number.Length].Reverse();
                at += bytes;
                CryptographicOperations.ZeroMemory(number);
            }
            return blob;
        }
    }
}
