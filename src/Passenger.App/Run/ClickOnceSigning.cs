using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>What signs an application ClickOnce installs: the project's own certificate file (.pfx), else a certificate of the
/// person's in Windows by its thumbprint, as the project or its profile names them; neither where it names none.</summary>
public sealed record ClickOnceSigning(string? KeyFile, string? Thumbprint)
{
    /// <summary>The service a certificate file's password is kept under in the system's store of secrets, where the person says
    /// to keep it; the account is the file's path.</summary>
    public const string CredentialService = "Passenger ClickOnce certificate";

    /// <summary>What a project's evaluation says signs it: nothing where its manifests aren't to be signed (SignManifests).</summary>
    public static ClickOnceSigning Of(string project, IReadOnlyDictionary<string, string> evaluated) =>
        string.Equals(evaluated.GetValueOrDefault(MSBuildNames.SignManifests), "true", StringComparison.OrdinalIgnoreCase)
            ? new ClickOnceSigning(evaluated.GetValueOrDefault(MSBuildNames.ManifestKeyFile) is { Length: > 0 } file ? PublishProfiles.Full(project, file) : null,
                evaluated.GetValueOrDefault(MSBuildNames.ManifestCertificateThumbprint) is { Length: > 0 } thumbprint ? thumbprint : null)
            : new ClickOnceSigning(null, null);

    /// <summary>Whether a certificate file opens with a password (none for null), its key held in memory alone and no store
    /// touched. Reads the disk.</summary>
    public static bool Opens(string file, string? password)
    {
        try
        {
            using X509Certificate2 opened = X509CertificateLoader.LoadPkcs12FromFile(file, password, X509KeyStorageFlags.EphemeralKeySet);
            return opened.HasPrivateKey;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}

/// <summary>A certificate file's password as the person gave it, and whether to keep it in the system's store of secrets.</summary>
public sealed record SigningPassword(string Password, bool Keeps);

/// <summary>A password given once, to the program that signs what a publish made, on a pipe this user alone opens: only the
/// pipe's name is in the publish's environment, so no build, log or command line ever holds the password.</summary>
public sealed class SigningPipe : IAsyncDisposable
{
    /// <summary>The variable naming the pipe, which src/Passenger.NetFramework's ClickOnce reads.</summary>
    [IdentifierHome]
    public const string Variable = "PASSENGER_SIGNING_PIPE";

    private readonly NamedPipeServerStream pipe;
    private readonly CancellationTokenSource over = new();
    private readonly Task given;

    public SigningPipe(string password)
    {
        Name = $"passenger-signing-{Guid.NewGuid():N}";
        pipe = new NamedPipeServerStream(Name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        given = GiveAsync(password);
    }

    public string Name { get; }

    private async Task GiveAsync(string password)
    {
        await pipe.WaitForConnectionAsync(over.Token);
        await pipe.WriteAsync(Encoding.UTF8.GetBytes(password), over.Token);
        await pipe.DisposeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await over.CancelAsync();
        await given.Ended();
        await pipe.DisposeAsync();
        over.Dispose();
    }
}
