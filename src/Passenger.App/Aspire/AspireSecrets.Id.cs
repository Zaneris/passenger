using System.Security.Cryptography;
using System.Text;

namespace Passenger.App.Aspire;

/// <summary>The id the aspire CLI keeps an AppHost of another language's secrets under, from its path alone.</summary>
public static partial class AspireSecrets
{
    /// <summary>The id of an AppHost of another language, by its path as Passenger runs it (<c>aspire run --apphost</c>):
    /// <c>aspire-</c> and the first 32 hexadecimal digits of the SHA-256 of its full path as the CLI takes it (on Windows
    /// each separator a backslash) in lower case, as <c>aspire secret path</c> names its folder.</summary>
    public static string IdOf(string appHost) =>
        "aspire-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(appHost).ToLowerInvariant())))[..32];
}
