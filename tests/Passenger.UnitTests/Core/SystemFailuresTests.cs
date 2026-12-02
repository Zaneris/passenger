using System.Net.Http;
using System.Net.Sockets;
using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>The failures .NET raises that a person commonly meets, said in Passenger's words with the path or address they
/// name in a carried language, their English .NET's own message for a log and an agent; any other said as written.</summary>
public sealed class SystemFailuresTests
{
    [Fact]
    public void Common_failures_of_dotNET_are_said_in_the_persons_language_with_their_path_and_their_English_kept()
    {
        string folder = Directory.CreateTempSubdirectory("system-failures-").FullName;
        try
        {
            string missing = Path.Combine(folder, "missing.txt");
            string under = Path.Combine(folder, "gone", "file.txt");
            Directory.CreateDirectory(Path.Combine(folder, "full"));
            File.WriteAllText(Path.Combine(folder, "full", "kept.txt"), "kept");
            UiLanguage german = UiLanguage.Of("de", [new System.Globalization.CultureInfo("de")])!;
            Cases.Each(
            [
                ("a file not found", Thrown(() => File.ReadAllText(missing)), SystemFailures.NotFound(missing)),
                ("a folder on the way not found", Thrown(() => File.WriteAllText(under, "x")), SystemFailures.FolderOnTheWayNotFound(under)),
                ("a folder not empty", Thrown(() => Directory.Delete(Path.Combine(folder, "full"))), SystemFailures.FolderNotEmpty(Path.Combine(folder, "full"))),
                ("access denied", new UnauthorizedAccessException($"Access to the path '{missing}' is denied."), SystemFailures.AccessDenied(missing)),
                ("a connection refused", new HttpRequestException(HttpRequestError.ConnectionError, "Connection refused (localhost:5000)",
                    new SocketException((int)SocketError.ConnectionRefused)), SystemFailures.ConnectionRefusedBy("localhost:5000")),
                ("another failure", new InvalidOperationException("The thing is not ready."), Words.Verbatim("The thing is not ready.")),
            ], row =>
            {
                Words said = SystemFailures.Of(row.Item2);
                Assert.True(said.English == row.Item2.Message && said.In(german) == row.Item3.In(german),
                    $"{row.Item1} was said \"{said.In(german)}\" in German and \"{said.English}\" in English, where its words are \"{row.Item3.In(german)}\" and .NET's \"{row.Item2.Message}\"");
            }, row => row.Item1);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static Exception Thrown(Action failing)
    {
        try
        {
            failing();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return failure;
        }
        throw new InvalidOperationException("It did not fail");
    }
}
