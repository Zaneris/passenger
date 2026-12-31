using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using JustyBase.NetezzaDriver;
using Passenger.App;
using Passenger.App.Database;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>IBM Netezza over TLS, its server's certificate verified by the file of its authority: the connection dialog tests it on
/// Windows and Linux, and on a Mac, where the driver can't connect so, says why and what to do before the server is reached.</summary>
[AboutMacOS]
public sealed class NetezzaTlsTests
{
    [AvaloniaFact]
    public void A_connection_verified_by_a_file_is_made_or_said_why_not()
    {
        string folder = TestFolders.Create("netezza-tls");
        using X509Certificate2 authority = StandInSignIn.Certificate(StandInSignIn.Authority, null), own = StandInSignIn.Certificate("localhost", "localhost", authority);
        string file = Path.Combine(folder, "authority.pem");
        TestFolders.Write(folder, "authority.pem", authority.ExportCertificatePem());
        int answered = 0, encrypted = 0;
        StandInNetezza server = new((client, _) =>
        {
            Interlocked.Increment(ref answered);
            Interlocked.Add(ref encrypted, client.Encrypted ? 1 : 0);
            return client.WriteRowsAsync("CITY", "Oslo");
        }, certificate: own);
        MainWindow? window = null;
        try
        {
            Cases.Each<(string Ssl, bool File)>([("SslMode=Require", false), ($"SslMode=VerifyCA;SslCertFilePath={file}", true), ($"SslMode=VerifyFull;SslCertFilePath={file}", true)], row =>
            {
                Exception? failed = Ui.Await(Waiting.Apart(() => Record.ExceptionAsync(async () =>
                {
                    await using NzConnection connection = new($"Host=localhost;Port={server.Port};Database=SALES;User=standin;Password=made-up;{row.Ssl}");
                    await connection.OpenAsync(TestContext.Current.CancellationToken);
                }).AsTask()), "the driver alone");
                bool expected = row.File && OperatingSystem.IsMacOS();
                Assert.True(expected ? failed is CryptographicException : failed is null,
                    expected ? $"The driver connects on a Mac with a certificate file now ({failed?.Message ?? "no failure"}): take NetezzaEngine.WhyNotSsl out" : $"The driver failed: {failed}");
            }, row => row.Ssl.Split(';')[0]);

            window = Ui.OpenFolder(folder, languageServer: false);
            Assert.True(window.Perform(AppActions.DatabaseAdd), "New Database Connection did not run");
            Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), "the connection dialog");
            DatabaseConnectionDialog dialog = window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
            T Field<T>(string name) where T : Control => dialog.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
            Field<ComboBox>("DatabaseProvider").SelectedIndex = (int)DatabaseKind.Netezza;
            Field<TextBox>("DatabaseConnectionName").Text = "Sales";
            Field<TextBox>("DatabaseHost").Text = "localhost";
            Field<NumericUpDown>("DatabasePort").Value = server.Port;
            Field<TextBox>("DatabaseName").Text = "SALES";
            Field<TextBox>("DatabaseUser").Text = "standin";
            Field<TextBox>("DatabasePassword").Text = "made-up";
            Field<ComboBox>("DatabaseSsl").SelectedIndex = (int)SslChoice.VerifyHost;
            Ui.Settle();
            Assert.False(Field<TextBlock>("DatabaseSslNote").IsVisible, "The settings warn of a file where none is named");
            Field<TextBox>("DatabaseSslCertificate").Text = file;
            Ui.Settle();
            Assert.Equal(OperatingSystem.IsMacOS() ? DatabaseWords.NetezzaFileOnMac.Shown : null, Field<TextBlock>("DatabaseSslNote") is { IsVisible: true } note ? Ui.WordsOf(note) : null);

            (answered, encrypted) = (0, 0);
            Ui.ClickButton(dialog, "Test Connection");
            Ui.WaitFor(() => Field<Button>("DatabaseConnectionTest").IsEnabled, "Test Connection's answer", TimeSpan.FromMinutes(1));
            TextBlock error = Field<TextBlock>("DatabaseConnectionError");
            if (OperatingSystem.IsMacOS())
            {
                Assert.Equal((DatabaseWords.NetezzaFileOnMac.Shown, 0), (Ui.WordsOf(error), answered));
            }
            else
            {
                Assert.False(error.IsVisible, error.Text);
                Assert.Equal(DatabaseWords.ConnectedTo("Sales").Shown, Ui.WordsOf(Field<TextBlock>("DatabaseConnectionProgress")));
                Assert.True(answered == encrypted, $"{answered - encrypted} of {answered} statements went to the server without TLS");
            }
            Ui.ClickButton(dialog, "Cancel");
        }
        finally
        {
            window?.Close();
            Ui.Await(server.DisposeAsync().AsTask().ContinueWith(_ => true, TaskScheduler.Default), "the stand-in's end");
            StandInSignIn.LeavesNoCertificate();
        }
    }
}
