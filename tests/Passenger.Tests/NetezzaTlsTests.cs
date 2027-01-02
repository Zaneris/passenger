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

/// <summary>IBM Netezza over TLS, its server's certificate verified by the file of its authority, through the driver and through
/// the connection dialog: on macOS above all, where the driver before 2.2.1 let go of the certificate SslStream still needed.</summary>
[AboutMacOS("macOS asks SslStream for the certificate again after the driver has checked it")]
public sealed class NetezzaTlsTests
{
    [AvaloniaFact]
    public void A_connection_verified_by_a_file_is_made()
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
            Cases.Each(["SslMode=Require", $"SslMode=VerifyCA;SslCertFilePath={file}", $"SslMode=VerifyFull;SslCertFilePath={file}"], ssl =>
            {
                Exception? failed = Ui.Await(Waiting.Apart(() => Record.ExceptionAsync(async () =>
                {
                    await using NzConnection connection = new($"Host=localhost;Port={server.Port};Database=SALES;User=standin;Password=made-up;{ssl}");
                    await connection.OpenAsync(TestContext.Current.CancellationToken);
                }).AsTask()), "the driver alone");
                Assert.True(failed is null, $"The driver failed: {failed}");
            }, ssl => ssl.Split(';')[0]);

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
            Field<TextBox>("DatabaseSslCertificate").Text = file;
            Ui.Settle();
            (answered, encrypted) = (0, 0);
            Ui.ClickButton(dialog, "Test Connection");
            Ui.WaitFor(() => Field<Button>("DatabaseConnectionTest").IsEnabled, "Test Connection's answer", TimeSpan.FromMinutes(1));
            TextBlock error = Field<TextBlock>("DatabaseConnectionError");
            Assert.False(error.IsVisible, error.Text);
            Assert.Equal(DatabaseWords.ConnectedTo("Sales").Shown, Ui.WordsOf(Field<TextBlock>("DatabaseConnectionProgress")));
            Assert.True(answered == encrypted, $"{answered - encrypted} of {answered} statements went to the server without TLS");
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
