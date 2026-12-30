using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Database;
using Passenger.TestTables;

namespace Passenger.Tests;

/// <summary>A console on a MySQL server opens where the server's certificate is what the connection asks for, and is refused
/// before any login is sent where it isn't: one past its time, of another authority, its own signer, one that names its
/// signer falsely, or for another host. The certificate is checked by the driver alone, as no tunnel or cloud sign-in is there.</summary>
public sealed class MySqlCertificatesTests
{
    [AvaloniaFact]
    public void A_server_is_sent_a_login_only_where_its_certificate_is_what_the_connection_asks_for()
    {
        string folder = TestFolders.Create("mysql-certificates");
        using X509Certificate2 authority = StandInSignIn.Certificate(StandInSignIn.Authority, null), under = StandInSignIn.Certificate(StandInSignIn.Authority + " Under It", null, authority);
        using X509Certificate2 other = StandInSignIn.Certificate("Another " + StandInSignIn.Authority, null);
        // Windows sends a certificate's authority only from its own store, which no run writes to (Presented).
        X509Certificate2 signer = OperatingSystem.IsWindows() ? authority : under;
        string file = Path.Combine(folder, "authority.pem");
        TestFolders.Write(folder, "authority.pem", authority.ExportCertificatePem());
        // Each server's certificate, and whether Verify CA and Verify Full take it where the authority's file is given.
        (string Named, X509Certificate2 Certificate, X509Certificate2[] Signers, bool Ca, bool Full)[] servers =
        [
            ("Own", StandInSignIn.Certificate("localhost", "localhost", signer), [signer], true, true),
            ("Expired", StandInSignIn.Certificate("localhost", "localhost", signer, expired: true), [signer], false, false),
            ("Forged", StandInSignIn.Certificate("localhost", "localhost", signer, forged: true), [signer], false, false),
            ("Another", StandInSignIn.Certificate("localhost", "localhost", other), [other], false, false),
            ("Itself", StandInSignIn.Certificate("localhost", "localhost"), [], false, false),
            ("Elsewhere", StandInSignIn.Certificate("db.example.com", "db.example.com", signer), [signer], true, false),
        ];
        List<StandInMySql> made = [];
        List<(string Name, StandInMySql Server, bool Opens)> rows = [];
        JsonObject strings = [];
        foreach ((string named, X509Certificate2 certificate, X509Certificate2[] signers, bool ca, bool full) in servers)
        {
            StandInMySql server = new(certificate, asks: null, signers);
            made.Add(server);
            foreach ((string mode, bool given, bool opens) in new[] { ("Required", false, true), ("VerifyCA", true, ca), ("VerifyFull", true, full), ("VerifyCA", false, false), ("VerifyFull", false, false) })
            {
                string name = $"{named}{mode}{(given ? "Given" : string.Empty)}";
                strings[name] = $"Server=localhost;Port={server.Port};User ID=standin;Password=made-up;Database=shop;SslMode={mode}{(given ? $";SslCa={file}" : string.Empty)}";
                rows.Add((name, server, opens));
            }
        }
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Console().With("  <ItemGroup>\n    <PackageReference Include=\"MySqlConnector\" Version=\"3.0.0\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
        TestFolders.Write(folder, "appsettings.json", new JsonObject { ["ConnectionStrings"] = strings }.ToJsonString());
        MainWindow? window = null;
        try
        {
            window = Ui.OpenFolder(folder, languageServer: false);
            window.ShowToolWindow(ToolWindowIds.Database);
            Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Count(s => s.Kind == DatabaseKind.MySql) == rows.Count, () => window.Database.Said.English);
            Cases.Each(rows, row =>
            {
                int before = row.Server.SignIns;
                SqlConsole console = DatabaseTests.ConsoleOn(window, row.Name);
                DatabaseTests.Run(window, "SELECT 1");
                string said = console.Results.LastOrDefault()?.Error?.English ?? console.Said.English;
                Assert.True(row.Opens == console.Results is [{ Error: null }], $"The console was {(row.Opens ? "refused" : "answered")}: {said}");
                Assert.True(row.Opens == row.Server.SignIns > before, $"The server was sent {row.Server.SignIns - before} logins, and the console says {said}");
            }, row => row.Name);
        }
        finally
        {
            window?.Close();
            foreach (StandInMySql server in made)
            {
                Ui.Await(server.DisposeAsync().AsTask().ContinueWith(_ => true, TaskScheduler.Default), "the stand-in's end");
            }
            foreach ((_, X509Certificate2 certificate, _, _, _) in servers)
            {
                certificate.Dispose();
            }
            StandInSignIn.LeavesNoCertificate();
        }
    }
}
