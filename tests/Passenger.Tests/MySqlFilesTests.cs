using System.Security.Cryptography.X509Certificates;
using Avalonia.Headless.XUnit;
using MySqlConnector;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.Mcp;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>A MySQL server gets no file of this machine's, though its string lets the driver send one (AllowLoadLocalInfile)
/// and its certificate is verified: a console's statement and an agent's are refused in Passenger's words with nothing sent,
/// where the driver alone, on the same string, sends it.</summary>
public sealed class MySqlFilesTests
{
    private const string Kept = "a made-up line no server is sent";

    [AvaloniaFact]
    public void A_server_asking_for_a_file_gets_none_whatever_its_string_lets_it_have()
    {
        string folder = TestFolders.Create("mysql-files");
        string certificates = TestFolders.Create("mysql-files-certificates");
        DatabaseServersTests.Certify(certificates, "localhost");
        using X509Certificate2 made = X509Certificate2.CreateFromPemFile(Path.Combine(certificates, "server.crt"), Path.Combine(certificates, "server.key"));
        // Windows' TLS takes a key only from a file or a store.
        using X509Certificate2 certificate = X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pkcs12), null);
        string kept = Path.Combine(folder, "kept.txt");
        TestFolders.Write(folder, "kept.txt", Kept);
        StandInMySql server = new(certificate, kept);
        string At(string mode) => $"Server=localhost;Port={server.Port};User ID=standin;Password=made-up;Database=shop;SslMode={mode};SslCa={Path.Combine(certificates, "ca.crt")};AllowLoadLocalInfile=true";
        string Written(string mode) => At(mode).Replace("\\", "\\\\", StringComparison.Ordinal);
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Console().With("  <ItemGroup>\n    <PackageReference Include=\"MySqlConnector\" Version=\"3.0.0\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
        TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings":{"Authority":"{{{Written("VerifyCA")}}}","Full":"{{{Written("VerifyFull")}}}"}}""");
        MainWindow? window = null;
        try
        {
            foreach (string mode in (string[])["VerifyCA", "VerifyFull"])
            {
                int before = server.Sent.Length;
                Exception? alone = Ui.Await(Waiting.Apart(() => Record.Exception(() =>
                {
                    using MySqlConnection connection = new(At(mode) + ";Pooling=false");
                    connection.Open();
                    using MySqlCommand command = new("SELECT 1", connection);
                    command.ExecuteScalar();
                })), "the driver alone");
                Assert.True(server.Sent[before..] == Kept, $"With {mode} the driver alone sent its server \"{server.Sent[before..]}\", so this holds nothing: {alone}");
            }
            int sent = server.Sent.Length;
            window = Ui.OpenFolder(folder, languageServer: false);
            window.ShowToolWindow(ToolWindowIds.Database);
            Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Count(s => s.Kind == DatabaseKind.MySql) == 2, () => window.Database.Said.English);
            string refusal = ServerAskedFileException.Said(DatabaseKind.MySql).English;
            foreach (string name in (string[])["Authority", "Full"])
            {
                int asked = server.Asked;
                SqlConsole console = DatabaseTests.ConsoleOn(window, name);
                DatabaseTests.Run(window, "SELECT 1");
                Assert.True(console.Results is [{ Error: { } told }] && told.English == refusal, $"{name}'s console says {console.Results.LastOrDefault()?.Error?.English ?? console.Said.English}");
                Task<object> agents = new PassengerTools(window).Database(connection: name, sql: "SELECT 1");
                Ui.PumpUntil(() => agents.IsCompleted, $"the agent's query of {name}");
                Assert.True(agents.IsCompletedSuccessfully && ((DatabaseQueryResult[])agents.Result)[0].Error == refusal, $"An agent's query of {name} was told {agents.Exception?.InnerException?.Message}");
                Assert.True(server.Asked >= asked + 2, $"{name}'s server asked for the file {server.Asked - asked} times");
            }
            Assert.True(server.Sent.Length == sent, $"The server was sent \"{server.Sent[sent..]}\"");
        }
        finally
        {
            window?.Close();
            Ui.Await(server.DisposeAsync().AsTask().ContinueWith(_ => true, TaskScheduler.Default), "the stand-in's end");
        }
    }
}
