using System.Globalization;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Database;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>What a cloud sign-in gives a database's server, and over what: driven through the connection dialog against servers
/// that keep every byte they are sent (<see cref="StandInSignIn"/>), Microsoft Entra ID and AWS stand-ins, this machine's
/// loopback host standing for a cloud's own where a row says so (<see cref="CloudHosts.Variable"/>), else for any other.</summary>
public sealed class CloudSignInSslTests
{
    private const string Secret = "from-secrets-manager";

    /// <summary>What marks an IAM token, the same in each.</summary>
    private const string Signature = "X-Amz-Signature";

    /// <summary>A server's certificate in a row: none (it takes no SSL), one the test's authority signed for localhost, one an
    /// authority under it signed, sent with that one's own as RDS's servers do, one for another host, one past its time, one
    /// that names its signer falsely, one for another host sent with a false authority of its signer's name, or a client's.</summary>
    private enum Serves
    {
        NoSsl,
        Signed,
        SignedUnder,
        ForAnother,
        Expired,
        Forged,
        AnotherFalsely,
        ForClients,
    }

    private sealed record Row(string Holds, DatabaseKind Kind, CloudSignInKind SignIn, string Cloud, SslChoice Ssl, Serves Server, bool Authority, bool Given)
    {
        public override string ToString() => $"{Holds} ({Kind}, {SignIn}, {(Cloud.Length > 0 ? Cloud + "'s host" : "another host")}, SSL {Ssl}, a server of {Server}{(Authority ? ", its authority given" : string.Empty)})";
    }

    private static readonly Row[] Rows =
    [
        new("a token goes encrypted to a server that takes SSL, whatever the dialog says", DatabaseKind.Postgres, CloudSignInKind.AzureEntra, "", SslChoice.Off, Serves.Signed, false, true),
        new("a token goes to no server without SSL", DatabaseKind.Postgres, CloudSignInKind.AzureEntra, "", SslChoice.Driver, Serves.NoSsl, false, false),
        new("a token goes to Azure's own host verified alone", DatabaseKind.Postgres, CloudSignInKind.AzureEntra, "azure", SslChoice.Required, Serves.Signed, false, false),
        new("a token goes to Azure's own host verified", DatabaseKind.Postgres, CloudSignInKind.AzureEntra, "azure", SslChoice.VerifyAuthority, Serves.Signed, true, true),
        new("a token goes to the host its certificate names alone", DatabaseKind.Postgres, CloudSignInKind.AzureEntra, "azure", SslChoice.VerifyAuthority, Serves.ForAnother, true, false),
        new("a token goes to no server without SSL", DatabaseKind.MySql, CloudSignInKind.AzureEntra, "", SslChoice.Off, Serves.NoSsl, false, false),
        new("a token goes to Azure's own host verified alone", DatabaseKind.MySql, CloudSignInKind.AzureEntra, "azure", SslChoice.Required, Serves.Signed, false, false),
        new("a token goes to Azure's own host verified", DatabaseKind.MySql, CloudSignInKind.AzureEntra, "azure", SslChoice.VerifyAuthority, Serves.Signed, true, true),
        new("a token goes to no server without SSL", DatabaseKind.SqlServer, CloudSignInKind.AzureEntra, "", SslChoice.Off, Serves.NoSsl, false, false),
        new("a token goes encrypted to a server the person trusts", DatabaseKind.SqlServer, CloudSignInKind.AzureEntra, "", SslChoice.Required, Serves.Signed, false, true),
        new("a token goes to Azure's own host verified alone", DatabaseKind.SqlServer, CloudSignInKind.AzureEntra, "azure", SslChoice.Required, Serves.Signed, false, false),
        new("a token goes to Azure's own host verified", DatabaseKind.SqlServer, CloudSignInKind.AzureEntra, "azure", SslChoice.VerifyAuthority, Serves.Signed, true, true),
        new("a token goes to the server its certificate is given for alone", DatabaseKind.SqlServer, CloudSignInKind.AzureEntra, "azure", SslChoice.VerifyAuthority, Serves.ForAnother, true, false),
        new("an IAM token goes to no server without SSL", DatabaseKind.Postgres, CloudSignInKind.AwsIam, "", SslChoice.Off, Serves.NoSsl, false, false),
        new("an IAM token goes encrypted to RDS", DatabaseKind.Postgres, CloudSignInKind.AwsIam, "rds", SslChoice.Off, Serves.Signed, false, true),
        new("an IAM token goes to RDS verified where its authority is given", DatabaseKind.Postgres, CloudSignInKind.AwsIam, "rds", SslChoice.Required, Serves.ForAnother, true, false),
        new("an IAM token goes encrypted to RDS", DatabaseKind.MySql, CloudSignInKind.AwsIam, "rds", SslChoice.Driver, Serves.Signed, false, true),
        new("an IAM token goes to RDS verified where its authority is given", DatabaseKind.Postgres, CloudSignInKind.AwsIam, "rds", SslChoice.Driver, Serves.SignedUnder, true, true),
        new("an IAM token goes to RDS verified where its authority is given", DatabaseKind.MySql, CloudSignInKind.AwsIam, "rds", SslChoice.Driver, Serves.SignedUnder, true, true),
        new("an IAM token goes to RDS verified where its authority is given", DatabaseKind.MySql, CloudSignInKind.AwsIam, "rds", SslChoice.Driver, Serves.ForAnother, true, false),
        new("an IAM token goes to no server whose certificate is past its time", DatabaseKind.Postgres, CloudSignInKind.AwsIam, "rds", SslChoice.Driver, Serves.Expired, true, false),
        new("an IAM token goes to no server whose certificate is past its time", DatabaseKind.MySql, CloudSignInKind.AwsIam, "rds", SslChoice.Driver, Serves.Expired, true, false),
        new("an IAM token goes to no server whose certificate names its signer falsely", DatabaseKind.Postgres, CloudSignInKind.AwsIam, "rds", SslChoice.Driver, Serves.Forged, true, false),
        new("an IAM token goes to no server whose certificate names its signer falsely", DatabaseKind.MySql, CloudSignInKind.AwsIam, "rds", SslChoice.Driver, Serves.Forged, true, false),
        new("an IAM token goes to no server whose certificate is another host's, whoever it says signed it", DatabaseKind.Postgres, CloudSignInKind.AwsIam, "rds", SslChoice.Driver, Serves.AnotherFalsely, true, false),
        new("an IAM token goes to no server whose certificate is another host's, whoever it says signed it", DatabaseKind.MySql, CloudSignInKind.AwsIam, "rds", SslChoice.Driver, Serves.AnotherFalsely, true, false),
        new("an IAM token goes to no server whose certificate is a client's", DatabaseKind.MySql, CloudSignInKind.AwsIam, "rds", SslChoice.Driver, Serves.ForClients, true, false),
        new("an IAM token goes to Amazon's publicly signed hosts verified alone", DatabaseKind.Postgres, CloudSignInKind.AwsIam, "aws", SslChoice.Required, Serves.Signed, false, false),
        new("a secret's password goes to RDS over SSL alone", DatabaseKind.Postgres, CloudSignInKind.AwsSecret, "rds", SslChoice.Off, Serves.NoSsl, false, false),
        new("a secret's password goes encrypted to RDS", DatabaseKind.SqlServer, CloudSignInKind.AwsSecret, "rds", SslChoice.Off, Serves.Signed, false, true),
    ];

    [AvaloniaFact]
    public void A_cloud_sign_in_goes_encrypted_to_a_server_and_verified_to_a_clouds_own()
    {
        string folder = TestFolders.Create("cloud-sign-in");
        using X509Certificate2 authority = StandInSignIn.Certificate(StandInSignIn.Authority, null);
        using X509Certificate2 signed = StandInSignIn.Certificate("localhost", "localhost", authority);
        using X509Certificate2 under = StandInSignIn.Certificate(StandInSignIn.Authority + " Under It", null, authority);
        using X509Certificate2 signedUnder = StandInSignIn.Certificate("localhost", "localhost", under);
        using X509Certificate2 another = StandInSignIn.Certificate("other.example", "other.example", authority);
        // Windows sends a certificate's authority only from its own store, which no run writes to (Presented).
        X509Certificate2 signer = OperatingSystem.IsWindows() ? authority : under;
        using X509Certificate2 expired = StandInSignIn.Certificate("localhost", "localhost", signer, expired: true);
        using X509Certificate2 forged = StandInSignIn.Certificate("localhost", "localhost", signer, forged: true);
        using X509Certificate2 falseSigner = StandInSignIn.Certificate(signer.GetNameInfo(X509NameType.SimpleName, false), null, authority, forged: true);
        using X509Certificate2 falsely = StandInSignIn.Certificate("other.example", "other.example", signer);
        using X509Certificate2 forClients = StandInSignIn.Certificate("localhost", "localhost", signer, forClients: true);
        TestFolders.Write(folder, "authority.pem", authority.ExportCertificatePem());
        TestFolders.Write(folder, "server.pem", signed.ExportCertificatePem());
        SignedIn(folder, window =>
        {
            int made = 0;
            Cases.Each([.. Rows.Where(r => r.Server != Serves.SignedUnder || !OperatingSystem.IsWindows())], row =>
            {
                using StandInSignIn server = new(row.Kind, row.Server switch { Serves.NoSsl => [], Serves.Signed => [signed], Serves.SignedUnder => [signedUnder, under], Serves.Expired => [expired, signer],
                    Serves.Forged => [forged, signer], Serves.AnotherFalsely => [falsely, falseSigner], Serves.ForClients => [forClients, signer], _ => [another] })
                {
                    AsksForToken = row.SignIn == CloudSignInKind.AzureEntra && row.Kind == DatabaseKind.SqlServer,
                };
                Environment.SetEnvironmentVariable(CloudHosts.Variable, row.Cloud.Length > 0 ? row.Cloud : null);
                string name = $"Row {(++made).ToString(CultureInfo.InvariantCulture)}";
                // Windows' SQL Server client takes localhost for this machine's own name, at which no stand-in listens.
                string host = row.Cloud.Length > 0 && row.Kind != DatabaseKind.SqlServer ? "localhost" : "127.0.0.1";
                DatabaseConnectionDialog dialog = Ask(window, row.Kind, row.SignIn, name, host, server.Port);
                Field<ComboBox>(dialog, "DatabaseSsl").SelectedIndex = (int)row.Ssl;
                if (row.Authority)
                {
                    // SQL Server's is the server's own certificate.
                    Field<TextBox>(dialog, "DatabaseSslCertificate").Text = Path.Combine(folder, row.Kind == DatabaseKind.SqlServer ? "server.pem" : "authority.pem");
                }
                Ui.Settle();
                Assert.True(!row.Authority || Field<TextBox>(dialog, "DatabaseSslCertificate").IsEffectivelyVisible || !Field<ComboBox>(dialog, "DatabaseSsl").IsEffectivelyVisible,
                    "The certificate's file is asked for nowhere");
                SslChoice shown = (SslChoice)Field<ComboBox>(dialog, "DatabaseSsl").SelectedIndex;
                Assert.True(shown >= SslChoice.Required, $"The dialog says SSL is {shown} for a sign-in that goes over SSL alone");
                Words now = Words.Verbatim($"{host}:{server.Port.ToString(CultureInfo.InvariantCulture)}");
                Assert.Equal((row.Cloud switch
                {
                    // A server none of the cloud's is never said verified beside the warning that it isn't the cloud's.
                    "" => DatabaseWords.SignInSentElsewhere(DatabaseWords.SignInSentEncrypted(now), row.SignIn == CloudSignInKind.AzureEntra ? "Azure" : "AWS"),
                    "rds" when !row.Authority => DatabaseWords.SignInSentUnverified(DatabaseWords.SignInSentEncrypted(now)),
                    _ => DatabaseWords.SignInSentVerified(now),
                }).English, Ui.WordsOf(Field<TextBlock>(dialog, "DatabaseSignInSaid")));
                Ui.ClickButton(dialog, "Connect");
                Ui.WaitFor(() => !dialog.IsVisible && !window.Database.Busy, () => window.Database.Said.English);
                string secret = row.SignIn switch
                {
                    CloudSignInKind.AwsIam => Signature,
                    CloudSignInKind.AwsSecret => Secret,
                    _ => StandInEntra.TokenOf("ann", row.Kind == DatabaseKind.SqlServer ? "sql" : "ossrdbms"),
                };
                Assert.False(server.Crossed(secret), "The sign-in crossed the network as it is");
                Assert.True(server.Given(secret) == row.Given, $"The server was {(row.Given ? "not " : string.Empty)}given the sign-in: {window.Database.Said.English}");
                if (!row.Given)
                {
                    Assert.Equal((row.Server == Serves.NoSsl ? Refusals.ServerNotEncrypted(host) : Refusals.ServerNotVerified(host)).English, window.Database.Said.English);
                }
            });

            // A secret's password for the person's own server is an ordinary password, sent as its connection says.
            using StandInSignIn own = new(DatabaseKind.Postgres);
            Environment.SetEnvironmentVariable(CloudHosts.Variable, null);
            DatabaseConnectionDialog ordinary = Ask(window, DatabaseKind.Postgres, CloudSignInKind.AwsSecret, "Own", "127.0.0.1", own.Port);
            Assert.Equal(0, Field<ComboBox>(ordinary, "DatabaseSsl").SelectedIndex);
            Words there = Words.Verbatim($"127.0.0.1:{own.Port.ToString(CultureInfo.InvariantCulture)}");
            Assert.Equal(DatabaseWords.SignInSentElsewhere(DatabaseWords.SignInSentTo(there), "AWS").English, Ui.WordsOf(Field<TextBlock>(ordinary, "DatabaseSignInSaid")));
            Ui.ClickButton(ordinary, "Connect");
            Ui.WaitFor(() => !ordinary.IsVisible && !window.Database.Busy, () => window.Database.Said.English);
            Assert.True(own.Given(Secret), window.Database.Said.English);

            // The SSL the person chose is there again once no cloud sign-in is.
            DatabaseConnectionDialog changed = Ask(window, DatabaseKind.Postgres, CloudSignInKind.AzureEntra, "Changed", "127.0.0.1", own.Port);
            Field<ComboBox>(changed, "DatabaseSsl").SelectedIndex = (int)SslChoice.Off;
            Ui.Settle();
            Assert.Equal(DatabaseWords.SignInSentElsewhere(DatabaseWords.SignInSentEncrypted(there), "Azure").English, Ui.WordsOf(Field<TextBlock>(changed, "DatabaseSignInSaid")));
            Field<TextBox>(changed, "DatabaseHost").Text = "shop.postgres.database.azure.com";
            Ui.Settle();
            Assert.Equal((int)SslChoice.VerifyHost, Field<ComboBox>(changed, "DatabaseSsl").SelectedIndex);
            Assert.Equal(DatabaseWords.SignInSentVerified(Words.Verbatim($"shop.postgres.database.azure.com:{own.Port.ToString(CultureInfo.InvariantCulture)}")).English,
                Ui.WordsOf(Field<TextBlock>(changed, "DatabaseSignInSaid")));
            // A list holding the cloud's server and another is warned of, and not said verified beside the warning.
            Field<TextBox>(changed, "DatabaseHost").Text = "shop.postgres.database.azure.com,127.0.0.1";
            Ui.Settle();
            string port = own.Port.ToString(CultureInfo.InvariantCulture);
            Assert.Equal(DatabaseWords.SignInSentElsewhere(DatabaseWords.SignInSentEncrypted(Words.Verbatim($"shop.postgres.database.azure.com:{port}, 127.0.0.1:{port}")), "Azure").English,
                Ui.WordsOf(Field<TextBlock>(changed, "DatabaseSignInSaid")));
            Field<ComboBox>(changed, "DatabaseSignIn").SelectedIndex = 0;
            Ui.Settle();
            Assert.Equal((int)SslChoice.Off, Field<ComboBox>(changed, "DatabaseSsl").SelectedIndex);
            Ui.ClickButton(changed, "Cancel");

            // A connection with a sign-in keeps the person's own SSL, which its settings show again without one.
            DatabaseConnectionDialog off = Ask(window, DatabaseKind.Postgres, CloudSignInKind.AwsSecret, "Off", "127.0.0.1", own.Port);
            Field<ComboBox>(off, "DatabaseSsl").SelectedIndex = (int)SslChoice.Off;
            Field<ComboBox>(off, "DatabaseSignIn").SelectedIndex = (int)CloudSignInKind.AzureEntra + 1;
            Ui.Settle();
            Assert.Equal((int)SslChoice.Required, Field<ComboBox>(off, "DatabaseSsl").SelectedIndex);
            Ui.ClickButton(off, "Connect");
            Ui.WaitFor(() => !off.IsVisible && !window.Database.Busy, () => window.Database.Said.English);
            window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Title == "Off"));
            Assert.True(window.Perform(AppActions.DatabaseConnectionEdit), "The connection's settings did not open");
            Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), "the connection's settings");
            DatabaseConnectionDialog again = window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
            Assert.Equal((int)SslChoice.Required, Field<ComboBox>(again, "DatabaseSsl").SelectedIndex);
            Field<ComboBox>(again, "DatabaseSignIn").SelectedIndex = 0;
            Ui.Settle();
            Assert.Equal((int)SslChoice.Off, Field<ComboBox>(again, "DatabaseSsl").SelectedIndex);
            Ui.ClickButton(again, "Cancel");
        });
    }

    /// <summary>A certificate is one for the host a connection asked for only where it names that host itself, whatever the system
    /// said of it, and one the connection's authority signed for a server.</summary>
    [Fact]
    public void A_servers_name_is_read_from_its_certificate()
    {
        using X509Certificate2 authority = StandInSignIn.Certificate(StandInSignIn.Authority, null), other = StandInSignIn.Certificate(StandInSignIn.Authority, null);
        using X509Certificate2 signed = StandInSignIn.Certificate("localhost", "localhost", authority), another = StandInSignIn.Certificate("other.example", "other.example", authority);
        using X509Certificate2 falsely = StandInSignIn.Certificate("localhost", "localhost", other), addressed = StandInSignIn.Certificate("db", "10.0.0.5", authority);
        using X509Certificate2 widely = StandInSignIn.Certificate("db", "*.0.0.5", authority), longer = StandInSignIn.Certificate("db", "2001:db8::5", authority);
        Cases.Each<(string Holds, X509Certificate2 Certificate, SslPolicyErrors Errors, string? Host, X509Certificate2? By, bool Taken)>(
        [
            ("its own", signed, SslPolicyErrors.RemoteCertificateChainErrors, "localhost", authority, true),
            ("another host's", another, SslPolicyErrors.RemoteCertificateChainErrors, "localhost", authority, false),
            ("another host's, where no name is asked for", another, SslPolicyErrors.RemoteCertificateChainErrors, null, authority, true),
            ("another host's, of an authority the system knows", another, SslPolicyErrors.None, "localhost", null, false),
            ("its own, of an authority the system knows", signed, SslPolicyErrors.None, "localhost", null, true),
            ("its own, where the host can't be told", signed, SslPolicyErrors.None, string.Empty, authority, false),
            ("an address among its DNS names", addressed, SslPolicyErrors.RemoteCertificateChainErrors, "10.0.0.5", authority, true),
            ("a longer address among its DNS names, written otherwise", longer, SslPolicyErrors.RemoteCertificateChainErrors, "2001:DB8:0:0::5", authority, true),
            ("an address only a wildcard would cover", widely, SslPolicyErrors.RemoteCertificateChainErrors, "10.0.0.5", authority, false),
            ("another address than the one among its DNS names", addressed, SslPolicyErrors.RemoteCertificateChainErrors, "10.0.0.6", authority, false),
            ("its own by another authority of the same name", falsely, SslPolicyErrors.RemoteCertificateChainErrors, "localhost", authority, false),
        ], row => Assert.Equal(row.Taken, DatabaseSsl.Verified(row.Certificate, null, row.Errors, row.Host, row.By is null ? null : [row.By])), row => row.Holds);
    }

    /// <summary>A sign-in through an SSH tunnel goes to the server behind it under the same rule: one at a name of Azure's own,
    /// which the SSH server alone knows as this machine, is verified by that name, not the tunnel's address.</summary>
    [AvaloniaFact]
    public void A_cloud_sign_in_through_an_SSH_tunnel_goes_verified_to_the_server_behind_it()
    {
        const string Image = SupportedVersions.Images.Databases.Ssh, Password = "Passenger-ssh-4e2a", Host = "shop.invalid.mysql.database.azure.com";
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        Assert.SkipWhen(Docker.Said("image", "inspect", Image) is null, $"The engine lacks {Image}, which this test never pulls: pull it to run the test");
        Assert.SkipWhen(OperatingSystem.IsLinux(), "A container reaches no port of this machine's loopback on Linux");
        string ssh = $"passenger-sign-in-ssh-{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}";
        string folder = TestFolders.Create("cloud-sign-in-tunnel");
        string? home = Environment.GetEnvironmentVariable(SshFiles.HomeVariable);
        Environment.SetEnvironmentVariable(SshFiles.HomeVariable, TestFolders.Create("cloud-sign-in-ssh-home"));
        using X509Certificate2 authority = StandInSignIn.Certificate(StandInSignIn.Authority, null);
        using X509Certificate2 signed = StandInSignIn.Certificate(Host, Host, authority);
        using X509Certificate2 another = StandInSignIn.Certificate("localhost", "localhost", authority);
        TestFolders.Write(folder, "authority.pem", authority.ExportCertificatePem());
        TestFolders.Write(folder, "server.pem", signed.ExportCertificatePem());
        TestFolders.Write(folder, "sshd_config.d/forward.conf", "AllowTcpForwarding yes\n");
        try
        {
            Docker.Run(["create", "--name", ssh, "--label", Docker.RunLabel, "--add-host", $"{Host}:host-gateway", "-p", "127.0.0.1::2222", "-e", "USER_NAME=passenger",
                "-e", "PASSWORD_ACCESS=true", "-e", "USER_PASSWORD=" + Password, Image]);
            Directory.CreateDirectory(Path.Combine(folder, "sshd"));
            Directory.Move(Path.Combine(folder, "sshd_config.d"), Path.Combine(folder, "sshd", "sshd_config.d"));
            Docker.Run("cp", Path.Combine(folder, "sshd"), $"{ssh}:/config/sshd");
            Docker.Run("start", ssh);
            int bastion = int.Parse(Docker.Run("port", ssh, "2222").Trim().Split(':')[^1], CultureInfo.InvariantCulture);
            Ui.WaitFor(() => Docker.Said("exec", ssh, "sh", "-c", "cat /config/ssh_host_keys/ssh_host_*_key.pub") is { Length: > 0 }, "the SSH server's host keys");
            SignedIn(folder, window =>
            {
                int made = 0;
                Cases.Each<(DatabaseKind Kind, bool Named, bool Authority, bool Given)>([
                    (DatabaseKind.Postgres, true, true, true), (DatabaseKind.Postgres, false, true, false), (DatabaseKind.Postgres, true, false, false),
                    (DatabaseKind.MySql, true, true, true), (DatabaseKind.MySql, false, true, false), (DatabaseKind.MySql, true, false, false),
                    (DatabaseKind.SqlServer, true, true, true), (DatabaseKind.SqlServer, false, true, false), (DatabaseKind.SqlServer, true, false, false),
                ], row =>
                {
                    using StandInSignIn server = new(row.Kind, row.Named ? signed : another) { AsksForToken = row.Kind == DatabaseKind.SqlServer };
                    DatabaseConnectionDialog dialog = Ask(window, row.Kind, CloudSignInKind.AzureEntra, $"Far {(++made).ToString(CultureInfo.InvariantCulture)}", Host, server.Port);
                    if (row.Authority)
                    {
                        Field<ComboBox>(dialog, "DatabaseSsl").SelectedIndex = (int)SslChoice.VerifyAuthority;
                        Field<TextBox>(dialog, "DatabaseSslCertificate").Text = Path.Combine(folder, row.Kind == DatabaseKind.SqlServer ? "server.pem" : "authority.pem");
                    }
                    Field<CheckBox>(dialog, "DatabaseSshTunnel").IsChecked = true;
                    Field<TextBox>(dialog, "DatabaseSshHost").Text = "127.0.0.1";
                    Field<NumericUpDown>(dialog, "DatabaseSshPort").Value = bastion;
                    Field<TextBox>(dialog, "DatabaseSshUser").Text = "passenger";
                    Field<TextBox>(dialog, "DatabaseSshPassword").Text = Password;
                    Ui.Settle();
                    Ui.ClickButton(dialog, "Connect");
                    Ui.WaitFor(() => dialog.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible), () => Field<TextBlock>(dialog, "DatabaseConnectionError").Text ?? "the host key's question");
                    Ui.ClickButton(dialog.OwnedWindows.OfType<ConfirmDialog>().Single(d => d.IsVisible), "Trust");
                    Ui.WaitFor(() => !dialog.IsVisible && !window.Database.Busy, () => window.Database.Said.English);
                    string token = StandInEntra.TokenOf("ann", row.Kind == DatabaseKind.SqlServer ? "sql" : "ossrdbms");
                    Assert.False(server.Crossed(token), "The sign-in crossed the tunnel as it is");
                    Assert.True(server.Given(token) == row.Given, $"The server was {(row.Given ? "not " : string.Empty)}given the sign-in: {window.Database.Said.English}");
                    Assert.True(row.Given || window.Database.Said.English == Refusals.ServerNotVerified(Host).English, window.Database.Said.English);
                });
            });
        }
        finally
        {
            Docker.Said("rm", "-f", "-v", ssh);
            Environment.SetEnvironmentVariable(SshFiles.HomeVariable, home);
        }
    }

    /// <summary>Runs <paramref name="steps"/> in a window on a folder with DB Deck shown, ann signed in to Entra's stand-in, AWS's
    /// holding the profile "keys" and the secret "shop".</summary>
    private static void SignedIn(string folder, Action<MainWindow> steps)
    {
        using StandInEntra entra = new();
        using StandInAws aws = new();
        aws.Secrets["shop"] = new JsonObject { ["username"] = "reader", ["password"] = Secret }.ToJsonString();
        string home = Path.Combine(AwsProfiles.Home, ".aws");
        Directory.CreateDirectory(home);
        TestFolders.Write(home, "config", "[profile keys]\nregion = us-east-1\naws_access_key_id = AKIDSTANDINKEYS\naws_secret_access_key = stand-in-keys-secret\n");
        (string? azureAsked, string? awsAsked) = (Environment.GetEnvironmentVariable(AzureSignIn.EndpointVariable), Environment.GetEnvironmentVariable(AwsProfiles.EndpointVariable));
        Environment.SetEnvironmentVariable(AzureSignIn.EndpointVariable, entra.Root);
        Environment.SetEnvironmentVariable(AwsProfiles.EndpointVariable, aws.Root);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.Await(Waiting.Apart(() => AzureSignIn.SignInAsync(null, null, AzureSignIn.AzureSql, page => IdeErrors.Observe(Waiting.Apart(() => StandInEntra.ApproveAsync(page, "ann"))), _ => { },
                TestContext.Current.CancellationToken)), "ann signed in");
            window.ShowToolWindow(ToolWindowIds.Database);
            steps(window);
        }
        finally
        {
            window.Close();
            Environment.SetEnvironmentVariable(CloudHosts.Variable, null);
            Ui.Await(Waiting.Apart(() => AzureSignIn.SignOutAsync(null)), "ann signed out");
            Environment.SetEnvironmentVariable(AzureSignIn.EndpointVariable, azureAsked);
            Environment.SetEnvironmentVariable(AwsProfiles.EndpointVariable, awsAsked);
            File.Delete(Path.Combine(home, "config"));
        }
    }

    /// <summary>The connection dialog asked for a connection to a server of this machine's, signed in to through a cloud.</summary>
    private static DatabaseConnectionDialog Ask(MainWindow window, DatabaseKind kind, CloudSignInKind signIn, string name, string host, int port)
    {
        Assert.True(window.Perform(AppActions.DatabaseAdd), "New Database Connection did not run");
        Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), "the connection dialog");
        DatabaseConnectionDialog dialog = window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
        Field<ComboBox>(dialog, "DatabaseProvider").SelectedIndex = (int)kind;
        Field<TextBox>(dialog, "DatabaseConnectionName").Text = name;
        Field<TextBox>(dialog, "DatabaseHost").Text = host;
        Field<NumericUpDown>(dialog, "DatabasePort").Value = port;
        Field<TextBox>(dialog, "DatabaseName").Text = "shop";
        Field<TextBox>(dialog, "DatabaseUser").Text = "ann";
        Field<ComboBox>(dialog, "DatabaseSignIn").SelectedIndex = (int)signIn + 1;
        Field<TextBox>(dialog, "DatabaseAwsRegion").Text = "us-east-1";
        Field<TextBox>(dialog, "DatabaseAwsSecret").Text = "shop";
        ComboBox profiles = Field<ComboBox>(dialog, "DatabaseAwsProfile");
        Ui.WaitFor(() => profiles.Items.Contains("keys"), "the AWS profiles listed");
        profiles.SelectedItem = "keys";
        Ui.Settle();
        return dialog;
    }

    private static T Field<T>(Window dialog, string name) where T : Control => dialog.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
}
