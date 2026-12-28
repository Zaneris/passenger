using System.ComponentModel;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using Microsoft.Build.Tasks;
using Microsoft.Build.Tasks.Deployment.ManifestUtilities;

namespace Passenger.NetFramework;

/// <summary>What signs ClickOnce's manifests: the project's own certificate file, else the certificate of that thumbprint among the
/// person's own in Windows; and the server that says when, where the project names one.</summary>
internal sealed class Signer(string keyFile, string thumbprint, string timestamp)
{
    public string KeyFile { get; } = keyFile;

    public string Thumbprint { get; } = thumbprint;

    public string Timestamp { get; } = timestamp;
}

/// <summary>An application published by ClickOnce, completed as .NET Framework's own MSBuild does it and by its own types, which
/// .NET's MSBuild lacks: the application's manifest signed, the deployment's told of it as it was published, and signed too. The
/// certificate is only read: none goes into a store, and none is made.</summary>
internal static class ClickOnce
{
    /// <summary>The variable naming the pipe Passenger gives the certificate file's password on, which no command line, log or file
    /// ever holds; absent where it has none to give.</summary>
    public const string PasswordPipe = "PASSENGER_SIGNING_PIPE";

    public static bool Complete(string deployment, string folder, string application, string framework, string project, Signer signer)
    {
        try
        {
            using X509Certificate2 certificate = File.Exists(signer.KeyFile) ? OfFile(signer.KeyFile) : OfPerson(signer);
            if (!certificate.HasPrivateKey)
            {
                throw new CryptographicException($"The certificate of {certificate.Subject} has no private key here, so it signs nothing");
            }
            if (certificate.NotAfter < DateTime.Now)
            {
                Console.WriteLine($"{project}: warning PNF0015: The certificate of {certificate.Subject} that signs its ClickOnce manifests ended on {certificate.NotAfter.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
            }
            Uri? timestamp = signer.Timestamp.Length > 0 ? new Uri(signer.Timestamp) : null;
            string manifest = Path.Combine(folder, application);
            // Made and signed apart, so what people install from stays as it was where either fails.
            string made = deployment + ".signed";
            SecurityUtilities.SignFile(certificate, timestamp, manifest);
            UpdateManifest update = new()
            {
                ApplicationManifest = new Microsoft.Build.Utilities.TaskItem(manifest),
                ApplicationPath = application,
                InputManifest = new Microsoft.Build.Utilities.TaskItem(deployment),
                OutputManifest = new Microsoft.Build.Utilities.TaskItem(made),
                TargetFrameworkVersion = framework,
            };
            update.Execute();
            SecurityUtilities.SignFile(certificate, timestamp, made);
            File.Copy(made, Path.Combine(folder, Path.GetFileName(deployment)), overwrite: true);
            File.Delete(made);
            return true;
        }
        catch (Exception error) when (error is CryptographicException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or UriFormatException
            or XmlException or COMException or Win32Exception or SecurityException or TimeoutException or ApplicationException)
        {
            Console.WriteLine($"{project}: error PNF0014: Its ClickOnce manifests are not signed: {Program.Reason(error)}");
            Console.WriteLine($"{project}: warning PNF0016: What it published is left in {Path.GetDirectoryName(Path.Combine(folder, application))}, unsigned: publish it again before anyone installs this version");
            return false;
        }
    }

    /// <summary>The certificate a file holds: opened with no password, else with the one Passenger was given for it. Windows refuses
    /// one that needs a password by several codes, so any refusal without one asks for it.</summary>
    private static X509Certificate2 OfFile(string file)
    {
        byte[] held = File.ReadAllBytes(file);
        try
        {
            return new X509Certificate2(held);
        }
        catch (CryptographicException)
        {
            using SecureString password = Asked() ?? throw new InvalidOperationException($"{Path.GetFileName(file)} opens with a password alone, which Passenger asks for as you publish from it");
            try
            {
                return new X509Certificate2(held, password);
            }
            catch (CryptographicException refused)
            {
                throw new InvalidOperationException($"{Path.GetFileName(file)} does not open with the password given: {refused.Message}", refused);
            }
        }
    }

    private static X509Certificate2 OfPerson(Signer signer)
    {
        using X509Store store = new(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        X509Certificate2Collection found = store.Certificates.Find(X509FindType.FindByThumbprint, signer.Thumbprint, validOnly: false);
        return found.Count > 0 ? found[0] : throw new InvalidOperationException(
            (signer.KeyFile.Length > 0 ? $"{signer.KeyFile} is not there" : string.Empty) + (signer.KeyFile.Length > 0 && signer.Thumbprint.Length > 0 ? ", and " : string.Empty)
            + (signer.Thumbprint.Length > 0 ? $"none of your certificates in Windows has the thumbprint {signer.Thumbprint}" : string.Empty));
    }

    /// <summary>The password Passenger gives on its pipe; null where it gives none.</summary>
    private static SecureString? Asked()
    {
        if (Environment.GetEnvironmentVariable(PasswordPipe) is not { Length: > 0 } named)
        {
            return null;
        }
        using NamedPipeClientStream pipe = new(".", named, PipeDirection.In);
        pipe.Connect(30_000);
        using StreamReader read = new(pipe, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        SecureString password = new();
        while (read.Read() is >= 0 and int each)
        {
            password.AppendChar((char)each);
        }
        password.MakeReadOnly();
        return password;
    }
}
