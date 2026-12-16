using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using JustyBase.NetezzaDriver;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;
using Passenger.App.Containers;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Database;

/// <summary>A connection made or edited by hand: its database, server and sign-in, and its access, with its SSL
/// (<see cref="DatabaseSsl"/>), an SSH tunnel and a connection string over the fields each folded away until wanted. A
/// connection the folder's files name keeps what they say and takes only its access, SSL and tunnel here. A tunnel is
/// opened and signed in to as Connect is pressed, each host key no one trusted yet asked of the person first
/// (<see cref="SshTunnels"/>).</summary>
public sealed class DatabaseConnectionDialog : IdeWindow
{
    private readonly FormDropDown provider = new() { Name = "DatabaseProvider", ItemsSource = DatabaseKinds.Offered, SelectedIndex = 1 };
    private readonly TextBox name = new() { Name = "DatabaseConnectionName", [ShownWords.PlaceholderTextProperty] = DatabaseWords.ConnectionNamePlaceholder };
    private readonly TextBox host = new() { Name = "DatabaseHost", Text = Localhost };
    private readonly NumericUpDown port = NumberBoxes.Naming(new NumericUpDown { Name = "DatabasePort", Minimum = 1, Maximum = 65535, Value = 5432 });
    private readonly TextBox database = new() { Name = "DatabaseName" };
    private readonly TextBox user = new() { Name = "DatabaseUser" };
    private readonly TextBox password = new() { Name = "DatabasePassword", PasswordChar = '•', RevealPassword = false };
    private readonly CheckBox integrated = new() { Name = "DatabaseIntegrated", [ShownWords.ContentProperty] = DatabaseWords.WindowsAuthentication };
    private readonly FormDropDown mark = new() { Name = "DatabaseMark", ItemsSource = DropDown.Choices([DatabaseWords.ReadAndWrite, DatabaseWords.ReadOnlyAccess, DatabaseWords.ProductionAccess]), SelectedIndex = 0 };
    private readonly TextBox connection = new() { Name = "DatabaseConnectionString", PasswordChar = '•', RevealPassword = false, [ShownWords.PlaceholderTextProperty] = DatabaseWords.OptionalOverrides };
    private readonly TextBlock error = new WrappingWords { Name = "DatabaseConnectionError", VerticalAlignment = VerticalAlignment.Center, Classes = { StyleClasses.Error } };
    private readonly TextBlock progress = MutedText.Wrapped(string.Empty);
    private readonly FormDropDown ssl = new() { Name = "DatabaseSsl", ItemsSource = DropDown.Choices(DatabaseSsl.Titles), SelectedIndex = 0 };
    private readonly TextBox certificate = new() { Name = "DatabaseSslCertificate", [ShownWords.PlaceholderTextProperty] = DatabaseWords.PemToVerify };
    private readonly TextBox clientCertificate = new() { Name = "DatabaseSslClientCertificate", [ShownWords.PlaceholderTextProperty] = DatabaseWords.OptionalClientCertificate };
    private readonly TextBox clientKey = new() { Name = "DatabaseSslClientKey", [ShownWords.PlaceholderTextProperty] = DatabaseWords.KeyPemFile };
    private readonly TextBox clientKeyPassword = new() { Name = "DatabaseSslKeyPassword", PasswordChar = '•', RevealPassword = false, [ShownWords.PlaceholderTextProperty] = DatabaseWords.WhereKeyEncrypted };
    private readonly CheckBox tunnel = new() { Name = "DatabaseSshTunnel", [ShownWords.ContentProperty] = DatabaseWords.ThroughSshTunnel };
    private readonly TextBox sshHost = new() { Name = "DatabaseSshHost", [ShownWords.PlaceholderTextProperty] = DatabaseWords.SshHostPlaceholder };
    private readonly NumericUpDown sshPort = NumberBoxes.Naming(new NumericUpDown { Name = "DatabaseSshPort", Minimum = 1, Maximum = 65535, Value = null });
    private readonly TextBox sshUser = new() { Name = "DatabaseSshUser" };
    private readonly TextBox sshKey = new() { Name = "DatabaseSshKey", [ShownWords.PlaceholderTextProperty] = DatabaseWords.Optional };
    private readonly TextBox sshSecret = new() { Name = "DatabaseSshPassword", PasswordChar = '•', RevealPassword = false };
    private readonly FormFold sslFold = new() { Said = DatabaseWords.SslFold };
    private readonly FormDropDown signIn = new()
    {
        Name = "DatabaseSignIn", ItemsSource = DropDown.Choices([DatabaseWords.PasswordAbove, DatabaseWords.AwsIam, DatabaseWords.AwsSecretChoice, DatabaseWords.EntraChoice]), SelectedIndex = 0,
    };
    private readonly FormDropDown awsProfile = new() { Name = "DatabaseAwsProfile", ItemsSource = DropDown.Choices([DatabaseWords.EnvironmentProfile]), SelectedIndex = 0 };
    private readonly TextBox awsRegion = new() { Name = "DatabaseAwsRegion", [ShownWords.PlaceholderTextProperty] = DatabaseWords.ProfileRegion };
    private readonly TextBox awsSecret = new() { Name = "DatabaseAwsSecret", [ShownWords.PlaceholderTextProperty] = DatabaseWords.SecretNameOrArn };
    private readonly TextBox awsCluster = new() { Name = "DatabaseAwsCluster", [ShownWords.PlaceholderTextProperty] = DatabaseWords.ClusterPlaceholder };
    private readonly FormDropDown entraAccount = new() { Name = "DatabaseEntraAccount", ItemsSource = DropDown.Choices([DatabaseWords.OnlyAccount]), SelectedIndex = 0 };
    private readonly Button entraSignIn = new() { Name = "DatabaseEntraSignIn", [ShownWords.ContentProperty] = DatabaseWords.SignInButton };
    private readonly FormDropDown entraServer = new() { Name = "DatabaseEntraServer", ItemsSource = DropDown.Choices([DatabaseWords.ServerAbove]), SelectedIndex = 0 };
    private readonly TextBox entraTenant = new() { Name = "DatabaseEntraTenant", [ShownWords.PlaceholderTextProperty] = DatabaseWords.AccountsOwnTenant };
    private readonly TextBlock entraSaid = MutedText.Wrapped(string.Empty);
    private readonly CopyButton entraCode = new(DatabaseWords.CopyCode) { Name = "DatabaseEntraCopyCode", HorizontalAlignment = HorizontalAlignment.Left };
    private readonly FormFold signInFold = new() { Said = DatabaseWords.CloudSignInFold };
    private readonly FormFold tunnelFold = new() { Said = DatabaseWords.SshTunnelFold };
    private readonly FormFold stringFold = new() { Said = DatabaseWords.ConnectionStringFold };
    private readonly Button connect;
    private readonly Button test = new() { Name = "DatabaseConnectionTest", [ShownWords.ContentProperty] = DatabaseWords.TestConnection };
    private readonly string folder;
    private readonly CancellationTokenSource closing = new();
    private readonly DatabaseSource? initial;

    /// <summary>Whether the person chose the SSL here, which is then written over what the connection string says.</summary>
    private bool sslChosen;

    /// <summary>The SSL the person chose or the connection had, shown again once no cloud sign-in holds it to another.</summary>
    private SslChoice ownSsl;

    /// <summary>Set while the SSL a cloud sign-in holds the connection to is shown, no choice of the person's.</summary>
    private bool holdingSsl;

    /// <summary>What a cloud sign-in goes over, said under it.</summary>
    private readonly TextBlock sslSaid = MutedText.Wrapped(string.Empty);
    private readonly TextBlock serverSaid = MutedText.Wrapped(string.Empty);

    /// <summary>The Azure servers the chosen account reaches, each kind's listed for it as the provider changes.</summary>
    private IReadOnlyList<AzureServer> servers = [];

    /// <summary>Whether the accounts signed in to Entra ID have been listed yet, which they are once its sign-in is chosen.</summary>
    private bool accountsListed;

    /// <summary>Set while the accounts are listed again, whose choice then lists no servers of its own.</summary>
    private bool relisting;

    /// <summary>Whether the chosen account's servers were listed, how many of the provider's kind then said under the sign-in.</summary>
    private bool serversListed;

    /// <summary>Whether listing them asked for a sign-in of its own (a tenant's rule for Azure's management alone), which Sign
    /// In then signs in for.</summary>
    private bool listingNeedsSignIn;

    /// <summary>The check under way, which another asked for while its sign-in page waits takes the place of.</summary>
    private CancellationTokenSource? trying;

    /// <summary>The tunnel's host keys the person trusted, here and before, so none is asked about twice.</summary>
    private IReadOnlyList<TrustedHostKey> trusted;

    /// <summary>What the signed-in accounts' read waits for before it lands (<see cref="HoldAccounts"/>).</summary>
    private Task accountsHeld = Task.CompletedTask;

    /// <summary>A connection made or edited here, Entra's sign-in page opened through <paramref name="browse"/>, the window's,
    /// and tried only where the window may open it (<paramref name="whyNotOpened"/>: one the folder's files name waits for the
    /// folder's trust).</summary>
    public DatabaseConnectionDialog(string folder, DatabaseSource? initial = null, Action<Uri>? browse = null, Func<DatabaseSource, Words?>? whyNotOpened = null)
    {
        this.initial = initial;
        this.folder = folder;
        trusted = initial?.Tunnel?.HostKeys ?? [];
        progress.Name = "DatabaseConnectionProgress";
        bool foundOnly = initial?.Found is not null;
        Closed += (_, _) => closing.Cancel();
        this[ShownWords.TitleProperty] = initial is null ? DatabaseWords.AddConnectionTitle : foundOnly ? DatabaseWords.ConnectionSettingsTitle : DatabaseWords.EditConnectionTitle;
        DialogWidths.Fix(this, DialogWidths.Form);
        StackPanel fields = new() { Spacing = FormRows.Between };
        FormRows.Scope(fields);
        List<Grid> own = [];
        own.Add(Row(fields, DatabaseWords.ConnectionName, name));
        own.Add(Row(fields, DatabaseWords.ProviderLabel, provider));
        Grid databaseRow = Row(fields, DatabaseWords.DatabaseLabel, database, out TextBlock databaseLabel);
        own.Add(databaseRow);
        Grid hostRow = Row(fields, DatabaseWords.HostLabel, host, out TextBlock hostLabel);
        Grid portRow = Row(fields, DatabaseWords.PortLabel, port);
        Grid userRow = Row(fields, DatabaseWords.UserLabel, user, out TextBlock userLabel);
        Grid passwordRow = Row(fields, DatabaseWords.PasswordLabel, password, out TextBlock passwordLabel);
        Grid integratedRow = Row(fields, null, integrated);
        own.AddRange([hostRow, portRow, userRow, passwordRow, integratedRow]);
        Row(fields, DatabaseWords.AccessLabel, mark);
        Row(sslFold.Rows, DatabaseWords.ModeLabel, ssl);
        Grid certificateRow = Row(sslFold.Rows, DatabaseWords.CertificateAuthorityLabel, BrowseRow.Of(certificate, () => BrowseAsync(certificate, DatabaseWords.CertificatePicker)),
            out TextBlock certificateLabel);
        Grid[] client = [Row(sslFold.Rows, DatabaseWords.ClientCertificateLabel, BrowseRow.Of(clientCertificate, () => BrowseAsync(clientCertificate, DatabaseWords.ClientCertificatePicker))),
            Row(sslFold.Rows, DatabaseWords.ClientKeyLabel, BrowseRow.Of(clientKey, () => BrowseAsync(clientKey, DatabaseWords.ClientKeyPicker))),
            Row(sslFold.Rows, DatabaseWords.KeyPasswordLabel, clientKeyPassword)];
        Row(signInFold.Rows, DatabaseWords.SignInWithLabel, signIn);
        Grid[] awsRows = [Row(signInFold.Rows, DatabaseWords.AwsProfileLabel, awsProfile), Row(signInFold.Rows, DatabaseWords.RegionLabel, awsRegion)];
        Grid secretRow = Row(signInFold.Rows, DatabaseWords.SecretLabel, awsSecret);
        Grid clusterRow = Row(signInFold.Rows, DatabaseWords.ClusterLabel, awsCluster);
        TextBlock signInNote = MutedText.Wrapped(DatabaseWords.AwsSignInNote);
        signInFold.Rows.Children.Add(signInNote);
        Grid[] entraRows = [Row(signInFold.Rows, DatabaseWords.AccountLabel, new NarrowingField(entraAccount, entraSignIn)), Row(signInFold.Rows, DatabaseWords.ServerLabel, entraServer),
            Row(signInFold.Rows, DatabaseWords.TenantLabel, entraTenant)];
        TextBlock entraNote = MutedText.Wrapped(DatabaseWords.EntraSignInNote);
        signInFold.Rows.Children.Add(entraNote);
        signInFold.Rows.Children.Add(entraSaid);
        signInFold.Rows.Children.Add(entraCode);
        sslSaid.Name = "DatabaseSslSaid";
        serverSaid.Name = "DatabaseSignInServerSaid";
        signInFold.Rows.Children.Add(serverSaid);
        signInFold.Rows.Children.Add(sslSaid);
        entraSignIn.IsEnabled = browse is not null;
        entraSignIn.Click += (_, _) => IdeErrors.Observe(SignInToEntraAsync());
        entraAccount.SelectionChanged += (_, _) =>
        {
            if (accountsListed && !relisting)
            {
                IdeErrors.Observe(ListServersAsync());
            }
        };
        entraServer.SelectionChanged += (_, _) =>
        {
            if (entraServer.SelectedItem is AzureServer chosen)
            {
                host.Text = chosen.Host;
                port.Value = DatabaseKinds.Port(chosen.Kind);
                entraTenant.Text = chosen.Tenant;
            }
        };
        Row(tunnelFold.Rows, null, tunnel);
        Grid[] sshRows = [Row(tunnelFold.Rows, DatabaseWords.SshHostLabel, sshHost), Row(tunnelFold.Rows, DatabaseWords.SshPortLabel, sshPort),
            Row(tunnelFold.Rows, DatabaseWords.SshUserLabel, sshUser), Row(tunnelFold.Rows, DatabaseWords.SshKeyFileLabel, BrowseRow.Of(sshKey, () => BrowseAsync(sshKey, DatabaseWords.SshKeyPicker))),
            Row(tunnelFold.Rows, DatabaseWords.SshSecretLabel, sshSecret)];
        TextBlock sshNote = MutedText.Wrapped(DatabaseWords.SshNote);
        tunnelFold.Rows.Children.Add(sshNote);
        Row(stringFold.Rows, DatabaseWords.ConnectionStringFold, connection);
        sslFold.Opener.Name = "DatabaseSslSection";
        tunnelFold.Opener.Name = "DatabaseSshSection";
        signInFold.Opener.Name = "DatabaseSignInSection";
        entraSaid.Name = "DatabaseEntraSaid";
        stringFold.Opener.Name = "DatabaseConnectionStringSection";
        foreach (FormFold fold in (FormFold[])[sslFold, signInFold, tunnelFold, stringFold])
        {
            fields.Children.Add(fold.Opener);
            fields.Children.Add(fold.Rows);
        }
        provider.SelectionChanged += (_, _) => ShowProvider();
        integrated.IsCheckedChanged += (_, _) => ShowAuthentication();
        tunnel.IsCheckedChanged += (_, _) =>
        {
            ShowTunnel();
            SayServer();
        };
        TypedText.Hear(sshHost, SayServer);
        sshPort.ValueChanged += (_, _) => SayServer();
        port.ValueChanged += (_, _) => SayServer();
        signIn.SelectionChanged += (_, _) => ShowSignIn();
        IdeErrors.Observe(ListProfilesAsync());
        ssl.SelectionChanged += (_, _) =>
        {
            if (!holdingSsl)
            {
                ownSsl = (SslChoice)Math.Max(0, ssl.SelectedIndex);
                sslChosen = true;
                HoldSsl();
            }
        };
        foreach (TextBox changed in (TextBox[])[certificate, clientCertificate, clientKey, clientKeyPassword])
        {
            TypedText.Hear(changed, () => sslChosen = true);
        }
        foreach (TextBox asked in (TextBox[])[certificate, host, connection])
        {
            TypedText.Hear(asked, HoldSsl);
        }
        connect = DialogFooter.Default(initial is null ? DatabaseWords.Connect : DatabaseWords.SaveAndConnect);
        connect.Name = "DatabaseConnectionConnect";
        connect.Click += (_, _) => IdeErrors.Observe(ConnectAsync());
        test.Click += (_, _) => IdeErrors.Observe(ConnectAsync(testOnly: true));
        DatabaseSource? Made()
        {
            try
            {
                ContainerSecrets.Mark(password.Text ?? string.Empty);
                ContainerSecrets.Mark(clientKeyPassword.Text ?? string.Empty);
                MarkConnection(connection.Text ?? string.Empty);
                DatabaseKind kind = (DatabaseKind)provider.SelectedIndex;
                DatabaseMark marked = (DatabaseMark)Math.Max(0, mark.SelectedIndex);
                SslSettings chosen = new(OwnSsl(), Located(certificate), Located(clientCertificate), Located(clientKey));
                string? keyPassword = clientKeyPassword.Text is { Length: > 0 } typed ? typed : null;
                CloudSignIn? cloud = SignInOf(initial?.Found is not null ? initial.Kind : kind);
                if (initial is { Found: not null })
                {
                    return initial with { Mark = marked, Over = sslChosen ? DatabaseSsl.With(initial.Kind, initial.Over, chosen, keyPassword) : initial.Over, SignIn = cloud };
                }
                string written = Build(kind);
                MarkConnection(written);
                if (kind == DatabaseKind.Sqlite)
                {
                    SqliteConnectionStringBuilder sqlite = new(written);
                    if (string.IsNullOrWhiteSpace(sqlite.DataSource) || sqlite.DataSource == ":memory:" || sqlite.Mode == SqliteOpenMode.Memory)
                    {
                        throw new RefusedException(DatabaseWords.ChooseSqliteFile);
                    }
                    sqlite.DataSource = PathNames.Canonical(Path.GetFullPath(sqlite.DataSource, folder));
                    written = sqlite.ConnectionString;
                }
                else if (kind == DatabaseKind.DuckDb)
                {
                    // None named is a database in memory, which reads the folder's files alone.
                    string file = DatabaseKinds.FileOf(kind, written);
                    written = DatabaseKinds.With(written, "Data Source", file.Length == 0 ? ":memory:" : PathNames.Canonical(Path.GetFullPath(file, folder)));
                }
                else if (sslChosen)
                {
                    written = DatabaseSsl.With(kind, written, chosen, keyPassword);
                }
                string title = name.Text?.Trim() is { Length: > 0 } named ? named
                    : TitleOf(kind, written);
                return initial is null ? new DatabaseSource(title, kind, folder) { ConnectionString = written, Mark = marked, SignIn = cloud }
                    : initial with { Name = title, Kind = kind, ConnectionString = written, Mark = marked, SignIn = cloud };
            }
            catch (Exception failed) when (failed is RefusedException or ArgumentException or FormatException or OverflowException or IOException or UnauthorizedAccessException)
            {
                Say(RefusedException.Of(failed));
                return null;
            }
        }

        // Connect: the connection made, its tunnel opened and signed in to, each host key no one trusted yet asked first.
        async Task ConnectAsync(bool testOnly = false)
        {
            if (!connect.IsEnabled || !test.IsEnabled)
            {
                return;
            }
            if (Made() is not { } made)
            {
                return;
            }
            if (tunnel.IsChecked != true || !Tunnels(made.Kind))
            {
                await EndAsync(made with { Tunnel = null }, testOnly);
                return;
            }
            if (sshHost.Text?.Trim() is not { Length: > 0 } through)
            {
                Say(Refusals.NoSshHost);
                return;
            }
            string typed = sshSecret.Text ?? string.Empty;
            ContainerSecrets.Mark(typed);
            string? secret = typed.Length > 0 ? typed
                : initial?.Tunnel is not null ? SystemCredentials.Read(DatabaseController.CredentialService, initial.TunnelAccount) : null;
            SshTunnel given = new(through, sshPort.Value is { } number ? decimal.ToInt32(decimal.Truncate(number)) : 0, sshUser.Text?.Trim() ?? string.Empty)
            {
                KeyFile = Located(sshKey),
                HostKeys = trusted,
            };
            ToolButtons.Grey(connect, Refusals.UnderWay);
            ToolButtons.Grey(test, Refusals.UnderWay);
            try
            {
                error.IsVisible = false;
                while (true)
                {
                    Progress(DatabaseWords.OpeningTunnel(through));
                    try
                    {
                        await BackgroundWork.Run(() => SshTunnels.CheckAsync(given, secret, closing.Token), closing.Token);
                        break;
                    }
                    catch (SshHostKeyException asked)
                    {
                        Progress(null);
                        string place = asked.Port == 22 ? asked.Host : string.Create(CultureInfo.InvariantCulture, $"{asked.Host}:{asked.Port}");
                        Words question = (asked.Changed ? (Func<Words, Words, Words, Words>)DatabaseWords.HostKeyChanged : DatabaseWords.HostKeyNew)(place, asked.Kind, asked.Fingerprint);
                        ConfirmDialog trust = new(DatabaseWords.TrustHostKey, question, DatabaseWords.Trust) { EnterAgrees = false, PersonsAlone = Refusals.SshHostKeyByThePerson };
                        if (!await trust.ShowDialog<bool>(this))
                        {
                            return;
                        }
                        trusted = [.. trusted.Where(k => k.Host != asked.Host || k.Port != asked.Port), new TrustedHostKey(asked.Host, asked.Port, asked.Fingerprint)];
                        given = given with { HostKeys = trusted };
                    }
                }
            }
            catch (Exception failed) when (failed is IOException or OperationCanceledException)
            {
                Say(RefusedException.Of(failed));
                return;
            }
            finally
            {
                ToolButtons.Grey(connect, null);
                ToolButtons.Grey(test, null);
                Progress(null);
            }
            await EndAsync(made with { Tunnel = given, TunnelSecret = typed.Length > 0 ? typed : null }, testOnly);
        }

        // Where a sign-in goes is the person's alone to choose, to keep it or to try it.
        async Task EndAsync(DatabaseSource source, bool testOnly)
        {
            bool chosen = !SignInServers.Chooses(initial, source) && SignInServers.Belongs(source);
            if (source.SignIn is not null && !chosen && AgentAsks.PersonsAlone(Refusals.SignInServerByThePerson))
            {
                Say(Refusals.SignInServerByThePerson);
            }
            else if (testOnly)
            {
                await TryAsync(source);
            }
            else
            {
                Close(source);
            }
        }

        // Test Connection's check: the connection opened as the form gives it, its sign-in sent to the server the form names.
        async Task TryAsync(DatabaseSource source)
        {
            if (whyNotOpened?.Invoke(source) is { } waits)
            {
                Say(waits);
                return;
            }
            ToolButtons.Grey(connect, Refusals.UnderWay);
            ToolButtons.Grey(test, Refusals.UnderWay);
            ToolButtons.Grey(entraSignIn, Refusals.UnderWay);
            error.IsVisible = false;
            Progress(DatabaseWords.Opening(source.Named));
            trying?.Cancel();
            using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
            trying = stop;
            DatabaseSource? checking = null;
            try
            {
                using IDisposable interaction = AzureSignIn.AllowInteraction(browse is null ? null : (account, tenant, scope, cancel) =>
                    AzureSignIn.SignInTokenAsync(account, tenant, scope, page =>
                    {
                        Progress(DatabaseWords.SignInOnPage);
                        // A page closed unanswered never says so: pressed again, either button opens another.
                        ToolButtons.Grey(connect, null);
                        ToolButtons.Grey(test, null);
                        browse(page);
                    }, code => SayEntra(DatabaseWords.EnterEntraCode(code), code), cancel));
                checking = await BackgroundWork.Run(() => DatabaseController.AsGiven(source), stop.Token);
                SignInServers.Keep(checking.SettingsAccount, checking.SignIn is null ? null : SignInServers.Of(checking));
                await BackgroundWork.Run(() => DatabaseClient.CheckAsync(checking, stop.Token), stop.Token);
                stop.Token.ThrowIfCancellationRequested();
                Progress(DatabaseWords.ConnectedTo(source.Named));
            }
            catch (Exception stopped) when (stop.IsCancellationRequested && (stopped is OperationCanceledException || DatabaseController.Fails(stopped)))
            {
                // The dialog closed, or another check took this one's place and says what it comes to.
            }
            catch (OperationCanceledException)
            {
                Progress(DatabaseWords.OperationStopped);
            }
            catch (Exception failed) when (DatabaseController.Fails(failed))
            {
                Progress(null);
                Say(DatabaseController.Failure(failed, checking ?? source));
            }
            finally
            {
                if (checking is not null)
                {
                    SignInServers.Keep(checking.SettingsAccount, null);
                    HeldConnections.LetGo(this, [checking.Id]);
                }
                if (trying == stop)
                {
                    trying = null;
                    if (entraCode.Text is not null)
                    {
                        SayEntra(null);
                    }
                    ToolButtons.Grey(connect, null);
                    ToolButtons.Grey(test, null);
                    ToolButtons.Grey(entraSignIn, null);
                    entraSignIn.IsEnabled = browse is not null;
                }
            }
        }

        // Why it cannot connect, at the footer's start as every dialog's problem stands.
        void Say(Words words)
        {
            ShownWords.Set(error, TextBlock.TextProperty, ContainerSecrets.InSaid(words));
            error.IsVisible = true;
        }

        // What Connect is doing meanwhile, on the page: no problem of the dialog's.
        void Progress(Words? words)
        {
            ShownWords.Set(progress, TextBlock.TextProperty, words is null ? null : ContainerSecrets.InSaid(words));
            progress.IsVisible = words is not null;
        }
        TextBlock about = MutedText.Wrapped(foundOnly ? DatabaseWords.FoundOnlyAbout(initial!.FoundWhere!.Capitalized())
            : SystemCredentials.Kept ? DatabaseWords.KeptInStore : DatabaseWords.KeptForSession);
        Content = DialogFooter.Page(new StackPanel
        {
            [DialogFooter.InsetProperty] = true,
            Spacing = FormRows.Between,
            Children = { fields, about, progress },
        }, DialogFooter.OkCancel(connect, () => Close(null), error, test));
        error.IsVisible = false;
        progress.IsVisible = false;
        ShowProvider();
        if (initial is not null)
        {
            provider.SelectedIndex = (int)initial.Kind;
            SslSettings had = DatabaseSsl.Of(initial.Kind, initial.Found is null ? initial.ConnectionString : DatabaseKinds.LaidOver(initial.Kind, initial.ConnectionString, initial.Over));
            ssl.SelectedIndex = (int)had.Choice;
            TypedText.Set(certificate, had.Authority);
            TypedText.Set(clientCertificate, had.Certificate);
            TypedText.Set(clientKey, had.Key);
            if (had.Certificate is not null)
            {
                ShownWords.Set(clientKeyPassword, TextBox.PlaceholderTextProperty, DatabaseWords.Unchanged);
            }
            sslFold.IsOpen = had != new SslSettings(SslChoice.Driver);
            if (initial.SignIn is { } cloud)
            {
                signIn.SelectedIndex = (int)cloud.Kind + 1;
                awsRegion.Text = cloud.Region;
                awsSecret.Text = cloud.Secret;
                awsCluster.Text = cloud.Cluster;
                entraTenant.Text = cloud.Tenant;
                signInFold.IsOpen = true;
            }
            if (initial.Tunnel is { } through)
            {
                tunnel.IsChecked = true;
                sshHost.Text = through.Host;
                sshPort.Value = through.Port > 0 ? through.Port : null;
                sshUser.Text = through.User;
                sshKey.Text = through.KeyFile;
                ShownWords.Set(sshSecret, TextBox.PlaceholderTextProperty, DatabaseWords.Unchanged);
                tunnelFold.IsOpen = true;
            }
            sslChosen = false;
            name.Text = initial.Name;
            mark.SelectedIndex = (int)initial.Mark;
            ShownWords.Set(password, TextBox.PlaceholderTextProperty, initial.SecretKept ? DatabaseWords.Unchanged : null);
            switch (initial.Kind)
            {
                case DatabaseKind.Sqlite:
                    database.Text = new SqliteConnectionStringBuilder(initial.ConnectionString).DataSource;
                    break;
                case DatabaseKind.DuckDb:
                    database.Text = DatabaseKinds.FileOf(initial.Kind, initial.ConnectionString);
                    break;
                case DatabaseKind.ClickHouse:
                    (host.Text, port.Value, database.Text, user.Text, password.Text) = Endpointed(initial.Kind, initial.ConnectionString);
                    break;
                case DatabaseKind.Snowflake:
                    host.Text = DatabaseKinds.Value(initial.ConnectionString, "account"); database.Text = DatabaseKinds.Value(initial.ConnectionString, "db");
                    user.Text = DatabaseKinds.Value(initial.ConnectionString, "user"); password.Text = DatabaseKinds.Value(initial.ConnectionString, "password");
                    break;
                case DatabaseKind.Postgres or DatabaseKind.Redshift:
                    NpgsqlConnectionStringBuilder pg = new(initial.ConnectionString);
                    host.Text = pg.Host; port.Value = pg.Port; database.Text = pg.Database; user.Text = pg.Username; password.Text = pg.Password;
                    break;
                case DatabaseKind.Netezza:
                    NzConnectionStringBuilder nz = new(initial.ConnectionString);
                    host.Text = nz.Host; port.Value = nz.Port; database.Text = nz.Database; user.Text = nz.UserName; password.Text = nz.Password;
                    break;
                case DatabaseKind.SqlServer:
                    SqlConnectionStringBuilder sql = new(initial.ConnectionString);
                    string[] address = sql.DataSource.Split(',', 2);
                    host.Text = address[0];
                    port.Value = address.Length == 2 && int.TryParse(address[1], out int number) ? number : 1433;
                    database.Text = sql.InitialCatalog; user.Text = sql.UserID; password.Text = sql.Password; integrated.IsChecked = sql.IntegratedSecurity;
                    break;
                case DatabaseKind.MySql:
                    MySqlConnectionStringBuilder mysql = new(initial.ConnectionString);
                    host.Text = mysql.Server; port.Value = mysql.Port; database.Text = mysql.Database; user.Text = mysql.UserID; password.Text = mysql.Password;
                    break;
                case DatabaseKind.MongoDb when DatabaseKinds.Value(initial.ConnectionString, "Uri") is { } uri:
                    connection.Text = uri; database.Text = DatabaseKinds.Value(initial.ConnectionString, "Database");
                    break;
                case DatabaseKind.MongoDb:
                    (host.Text, port.Value, database.Text, user.Text, password.Text) = Endpointed(initial.Kind, initial.ConnectionString);
                    break;
                case DatabaseKind.CosmosDb:
                    host.Text = DatabaseKinds.Value(initial.ConnectionString, "AccountEndpoint"); database.Text = DatabaseKinds.Value(initial.ConnectionString, "Database");
                    password.Text = DatabaseKinds.Value(initial.ConnectionString, "AccountKey");
                    break;
                case DatabaseKind.DynamoDb:
                    host.Text = DatabaseKinds.Value(initial.ConnectionString, "ServiceURL", "Endpoint"); database.Text = DatabaseKinds.Value(initial.ConnectionString, "Region");
                    user.Text = DatabaseKinds.Value(initial.ConnectionString, "AccessKey", "Profile"); password.Text = DatabaseKinds.Value(initial.ConnectionString, "SecretKey");
                    break;
                case DatabaseKind.Cassandra:
                    (host.Text, port.Value, database.Text, user.Text, password.Text) = Endpointed(initial.Kind, initial.ConnectionString);
                    host.Text = DatabaseKinds.Value(initial.ConnectionString, "Contact Points", "ContactPoints") ?? host.Text;
                    database.Text = DatabaseKinds.Value(initial.ConnectionString, "Default Keyspace", "Keyspace");
                    break;
                case DatabaseKind.Redis when DatabaseKinds.Value(initial.ConnectionString, "Configuration") is { } configuration:
                    connection.Text = configuration; database.Text = DatabaseKinds.Value(initial.ConnectionString, "Database");
                    break;
                case DatabaseKind.Redis:
                    (host.Text, port.Value, database.Text, user.Text, password.Text) = Endpointed(initial.Kind, initial.ConnectionString);
                    break;
            }
            if (foundOnly)
            {
                own.ForEach(row => row.IsVisible = false);
                stringFold.Opener.IsVisible = false;
            }
        }

        // The server the sign-in chosen is for, named as the connection names it, and whether it is the cloud's own.
        void SayServer()
        {
            Words? said = null;
            DatabaseKind kind = foundOnly ? initial!.Kind : (DatabaseKind)provider.SelectedIndex;
            if (signIn.SelectedIndex > 0 && CloudSignIns.Signs((CloudSignInKind)(signIn.SelectedIndex - 1), kind) && (foundOnly || host.Text?.Trim() is { Length: > 0 } || !string.IsNullOrWhiteSpace(connection.Text)))
            {
                try
                {
                    string at = host.Text?.Trim() ?? string.Empty;
                    int number = port.Value is { } typed ? decimal.ToInt32(decimal.Truncate(typed)) : DatabaseKinds.Port(kind);
                    DatabaseSource given = (initial ?? new DatabaseSource(string.Empty, kind, folder)) with
                    {
                        Kind = kind, SignIn = new CloudSignIn((CloudSignInKind)(signIn.SelectedIndex - 1), string.Empty, string.Empty),
                        Tunnel = tunnel.IsChecked == true && sshHost.Text?.Trim() is { Length: > 0 } through ? new SshTunnel(through, decimal.ToInt32(sshPort.Value ?? 0), string.Empty) : null,
                        ConnectionString = foundOnly ? initial!.ConnectionString : !string.IsNullOrWhiteSpace(connection.Text) ? connection.Text
                            : kind == DatabaseKind.SqlServer ? DatabaseKinds.With(string.Empty, "Data Source", SqlAddress(at, number))
                            : DatabaseKinds.With(DatabaseKinds.With(string.Empty, kind == DatabaseKind.MySql ? "Server" : "Host", at), "Port", number.ToString(CultureInfo.InvariantCulture)),
                    };
                    Words now = SignInServers.Of(given).Shown;
                    said = SignInServers.IsClouds(given) ? DatabaseWords.SignInGoesTo(now)
                        : SharedWords.Sentences(DatabaseWords.SignInGoesTo(now), DatabaseWords.SignInServerNotClouds(now, SignInServers.CloudOf(given.SignIn)));
                }
                catch (Exception unfinished) when (unfinished is ArgumentException or FormatException or OverflowException)
                {
                    // A connection string being typed names no server yet.
                }
            }
            ShownWords.Set(serverSaid, TextBlock.TextProperty, said);
            serverSaid.IsVisible = said is not null;
        }

        // The SSL a cloud sign-in holds the connection to, shown in place of the person's own choice, which comes back without one.
        void HoldSsl()
        {
            (SslChoice Choice, Words Said)? held = HeldSsl();
            holdingSsl = true;
            ssl.SelectedIndex = (int)(held?.Choice ?? ownSsl);
            holdingSsl = false;
            ShownWords.Set(sslSaid, TextBlock.TextProperty, held?.Said);
            sslSaid.IsVisible = held is not null;
            ShowSsl();
            SayServer();
        }

        // The person's own choice, which the connection keeps whatever a sign-in holds it to, as far as the files given under a sign-in are kept with it.
        SslChoice OwnSsl() => signIn.SelectedIndex <= 0 ? ownSsl
            : ownSsl < SslChoice.VerifyAuthority && Located(certificate) is not null ? SslChoice.VerifyAuthority
            : ownSsl == SslChoice.Off && Located(clientCertificate) is not null ? SslChoice.Required : ownSsl;

        // What the sign-in chosen holds a connection as the form gives it to; null where it holds it to nothing, or the form gives none yet.
        (SslChoice Choice, Words Said)? HeldSsl()
        {
            DatabaseKind kind = foundOnly ? initial!.Kind : (DatabaseKind)provider.SelectedIndex;
            if (signIn.SelectedIndex <= 0 || !CloudSignIns.Signs((CloudSignInKind)(signIn.SelectedIndex - 1), kind))
            {
                return null;
            }
            try
            {
                string given = foundOnly ? DatabaseKinds.LaidOver(kind, initial!.ConnectionString, initial.Over)
                    : !string.IsNullOrWhiteSpace(connection.Text) ? connection.Text
                    : DatabaseKinds.With(string.Empty, kind is DatabaseKind.Postgres or DatabaseKind.Redshift ? "Host" : "Server", host.Text?.Trim() ?? string.Empty);
                return DatabaseSsl.HeldTo(kind, OwnSsl() is SslChoice.Driver ? given : DatabaseSsl.With(kind, given, new SslSettings(OwnSsl(), Located(certificate))),
                    (CloudSignInKind)(signIn.SelectedIndex - 1));
            }
            catch (Exception unfinished) when (unfinished is ArgumentException or FormatException or OverflowException)
            {
                return null;
            }
        }

        void ShowSsl()
        {
            bool remote = DatabaseSsl.Offered((DatabaseKind)provider.SelectedIndex);
            certificateRow.IsVisible = remote && (ssl.SelectedIndex >= (int)SslChoice.VerifyAuthority || HeldSsl()?.Said == DatabaseWords.ServerUnverified);
            foreach (Grid row in client)
            {
                row.IsVisible = remote && DatabaseSsl.TakesClientCertificate((DatabaseKind)provider.SelectedIndex) && ssl.SelectedIndex != (int)SslChoice.Off;
            }
        }

        void ShowSignIn()
        {
            DatabaseKind kind = initial?.Found is not null ? initial.Kind : (DatabaseKind)provider.SelectedIndex;
            bool entra = signIn.SelectedIndex == (int)CloudSignInKind.AzureEntra + 1;
            bool aws = signIn.SelectedIndex > 0 && !entra;
            foreach (Grid row in awsRows)
            {
                row.IsVisible = aws;
            }
            secretRow.IsVisible = signIn.SelectedIndex == (int)CloudSignInKind.AwsSecret + 1;
            clusterRow.IsVisible = signIn.SelectedIndex == (int)CloudSignInKind.AwsIam + 1 && kind == DatabaseKind.Redshift;
            signInNote.IsVisible = aws;
            foreach (Grid row in entraRows)
            {
                row.IsVisible = entra;
            }
            entraNote.IsVisible = entra;
            entraSaid.IsVisible = entra && entraSaid.Text is { Length: > 0 };
            entraCode.IsVisible = entraSaid.IsVisible && entraCode.Text is not null;
            bool remote = !DatabaseKinds.IsFile(kind);
            // Redshift's IAM sign-in, as a secret, gives the user it signs in as.
            userRow.IsVisible = remote && !foundOnly && !secretRow.IsVisible && !clusterRow.IsVisible && kind != DatabaseKind.CosmosDb;
            ShownWords.Set(user, TextBox.PlaceholderTextProperty, entra ? DatabaseWords.AccountsName : null);
            ShownWords.Set(entraTenant, TextBox.PlaceholderTextProperty, kind == DatabaseKind.SqlServer ? DatabaseWords.ServersOwnTenant : DatabaseWords.AccountsOwnTenant);
            passwordRow.IsVisible = remote && !foundOnly && signIn.SelectedIndex <= 0;
            HoldSsl();
            if (entra && !accountsListed)
            {
                IdeErrors.Observe(ListAccountsAsync(initial?.SignIn?.Account));
            }
            ShowServers();
        }

        // The accounts signed in, the one given chosen, then the servers it reaches listed, its line saying so from the start.
        async Task ListAccountsAsync(string? choose)
        {
            accountsListed = true;
            serversListed = false;
            SayEntra(DatabaseWords.ReadingAccounts);
            IReadOnlyList<string> names = await BackgroundWork.Run(AzureSignIn.AccountsAsync, closing.Token);
            await accountsHeld;
            object[] listed = [.. DropDown.Choices([DatabaseWords.OnlyAccount]), .. names, .. choose is { Length: > 0 } && !names.Contains(choose, StringComparer.OrdinalIgnoreCase) ? [choose] : (string[])[]];
            relisting = true;
            try
            {
                entraAccount.ItemsSource = listed;
                entraAccount.SelectedIndex = choose is { Length: > 0 } ? Math.Max(0, Array.FindIndex(listed, n => string.Equals(n as string, choose, StringComparison.OrdinalIgnoreCase))) : 0;
            }
            finally
            {
                relisting = false;
            }
            await ListServersAsync();
        }

        async Task ListServersAsync()
        {
            string account = entraAccount.SelectedIndex > 0 ? entraAccount.SelectedItem as string ?? string.Empty : string.Empty;
            serversListed = false;
            listingNeedsSignIn = false;
            if (entraAccount.ItemCount == 1)
            {
                servers = [];
                SayEntra(DatabaseWords.SignInToList);
                ShowServers();
                return;
            }
            SayEntra(DatabaseWords.ListingServers);
            try
            {
                servers = await BackgroundWork.Run(() => AzureServers.ListAsync(account, closing.Token), closing.Token);
                serversListed = true;
            }
            catch (IOException failed)
            {
                servers = [];
                listingNeedsSignIn = failed is AzureSignInNeededException;
                SayEntra(RefusedException.Of(failed));
            }
            catch (OperationCanceledException) when (closing.IsCancellationRequested)
            {
                return;
            }
            ShowServers();
        }

        // Sign In: an account signed in on Entra's page in the browser, a device's code said where that cannot answer here.
        async Task SignInToEntraAsync()
        {
            ToolButtons.Grey(entraSignIn, Refusals.UnderWay);
            serversListed = false;
            SayEntra(DatabaseWords.SignInOnPage);
            try
            {
                DatabaseKind kind = initial?.Found is not null ? initial.Kind : (DatabaseKind)provider.SelectedIndex;
                (string? tenant, string scope) = listingNeedsSignIn ? (null, AzureSignIn.ResourceManager) : (entraTenant.Text?.Trim(), AzureSignIn.ScopeOf(kind));
                // Not held: it waits on the person at Entra's page, for as long as they take.
                string account = await BackgroundWork.Unheld(() => AzureSignIn.SignInAsync(null, tenant, scope, browse!,
                    code => SayEntra(DatabaseWords.EnterEntraCode(code), code), closing.Token), closing.Token);
                await ListAccountsAsync(account);
            }
            catch (IOException failed)
            {
                SayEntra(RefusedException.Of(failed));
            }
            catch (OperationCanceledException)
            {
                SayEntra(DatabaseWords.StoppedEntraSignIn);
                return;
            }
            finally
            {
                ToolButtons.Grey(entraSignIn, null);
            }
        }

        // The servers of the provider's kind, after the choice of none, which keeps the host typed above, and how many once listed.
        void ShowServers()
        {
            DatabaseKind kind = (DatabaseKind)provider.SelectedIndex;
            object[] listed = [serverAbove, .. servers.Where(s => s.Kind == kind)];
            if (serversListed)
            {
                SayEntra(DatabaseWords.ServersFound(count: listed.Length - 1, kind: DatabaseKinds.Title(kind)));
            }
            if (entraServer.ItemsSource is object[] shown && shown.SequenceEqual(listed))
            {
                return;
            }
            entraServer.ItemsSource = listed;
            entraServer.SelectedIndex = 0;
        }

        // What the sign-in asks or came to, and the code Entra's page asks for, to copy, while it does.
        void SayEntra(Words? words, string? code = null)
        {
            ShownWords.Set(entraSaid, TextBlock.TextProperty, words is { IsVerbatim: true } verbatim ? Words.Verbatim(ContainerSecrets.InSaid(verbatim.English)) : words);
            entraSaid.IsVisible = words is { IsEmpty: false } && signIn.SelectedIndex == (int)CloudSignInKind.AzureEntra + 1;
            entraCode.Text = code;
            entraCode.IsVisible = entraSaid.IsVisible && code is not null;
        }

        async Task ListProfilesAsync()
        {
            IReadOnlyList<string> names = await BackgroundWork.Run(AwsProfiles.Names, closing.Token);
            string? kept = initial?.SignIn?.Profile;
            object[] listed = [.. DropDown.Choices([DatabaseWords.EnvironmentProfile]), .. names, .. kept is { Length: > 0 } && !names.Contains(kept, StringComparer.Ordinal) ? [kept] : (string[])[]];
            awsProfile.ItemsSource = listed;
            awsProfile.SelectedIndex = kept is { Length: > 0 } ? Math.Max(0, Array.IndexOf(listed, kept)) : 0;
        }

        // The sign-in chosen, null for the password; one the kind takes none of, or a secret not named, refused.
        CloudSignIn? SignInOf(DatabaseKind kind)
        {
            if (signIn.SelectedIndex <= 0)
            {
                return null;
            }
            CloudSignInKind chosen = (CloudSignInKind)(signIn.SelectedIndex - 1);
            if (!CloudSignIns.Signs(chosen, kind))
            {
                throw new RefusedException(CloudSignIns.WhyNot(chosen, kind));
            }
            if (chosen == CloudSignInKind.AzureEntra)
            {
                return new CloudSignIn(chosen, string.Empty, string.Empty)
                {
                    Account = entraAccount.SelectedIndex > 0 ? entraAccount.SelectedItem as string ?? string.Empty : string.Empty,
                    Tenant = entraTenant.Text?.Trim() ?? string.Empty,
                };
            }
            if (chosen == CloudSignInKind.AwsSecret && string.IsNullOrWhiteSpace(awsSecret.Text))
            {
                throw new RefusedException(DatabaseWords.SecretNameOrArnNeeded);
            }
            return new CloudSignIn(chosen, awsProfile.SelectedIndex > 0 ? awsProfile.SelectedItem as string ?? string.Empty : string.Empty, awsRegion.Text?.Trim() ?? string.Empty)
            {
                Secret = chosen == CloudSignInKind.AwsSecret ? awsSecret.Text!.Trim() : string.Empty,
                Cluster = chosen == CloudSignInKind.AwsIam && kind == DatabaseKind.Redshift ? awsCluster.Text?.Trim() ?? string.Empty : string.Empty,
            };
        }

        void ShowTunnel()
        {
            bool through = tunnel.IsChecked == true;
            foreach (Grid row in sshRows)
            {
                row.IsVisible = through;
            }
            sshNote.IsVisible = through;
        }

        void ShowProvider()
        {
            DatabaseKind kind = (DatabaseKind)provider.SelectedIndex;
            bool remote = !DatabaseKinds.IsFile(kind);
            sslFold.Opener.IsVisible = DatabaseSsl.Offered(kind);
            tunnelFold.Opener.IsVisible = Tunnels(kind);
            bool clouds = Enum.GetValues<CloudSignInKind>().Any(sign => CloudSignIns.Signs(sign, kind));
            signInFold.Opener.IsVisible = clouds;
            signInFold.IsOpen &= clouds;
            signIn.SelectedIndex = clouds ? signIn.SelectedIndex : 0;
            sslFold.IsOpen &= DatabaseSsl.Offered(kind);
            tunnelFold.IsOpen &= Tunnels(kind);
            ShownWords.Set(certificateLabel, TextBlock.TextProperty, kind == DatabaseKind.SqlServer ? DatabaseWords.ServerCertificateLabel : DatabaseWords.CertificateAuthorityLabel);
            ShowSsl();
            ShowTunnel();
            // Reached by an account, not a host: Cosmos DB's endpoint and key, Snowflake's name, DynamoDB's region and profile.
            bool account = kind is DatabaseKind.Snowflake or DatabaseKind.CosmosDb or DatabaseKind.DynamoDb;
            foreach (Grid row in (Grid[])[hostRow, portRow, userRow, passwordRow])
            {
                row.IsVisible = remote && !foundOnly && (row != portRow || !account) && (row != userRow || kind != DatabaseKind.CosmosDb);
            }
            ShownWords.Set(hostLabel, TextBlock.TextProperty, kind switch
            {
                DatabaseKind.Snowflake => DatabaseWords.AccountLabel,
                DatabaseKind.CosmosDb or DatabaseKind.DynamoDb => DatabaseWords.EndpointLabel,
                _ => DatabaseWords.HostLabel,
            });
            ShownWords.Set(passwordLabel, TextBlock.TextProperty, kind switch
            {
                DatabaseKind.CosmosDb => DatabaseWords.KeyLabel,
                DatabaseKind.DynamoDb => DatabaseWords.SecretKeyLabel,
                _ => DatabaseWords.PasswordLabel,
            });
            ShownWords.Set(userLabel, TextBlock.TextProperty, kind == DatabaseKind.DynamoDb ? DatabaseWords.ProfileOrAccessKeyLabel : DatabaseWords.UserLabel);
            // A server's usual host is this machine, an account never.
            host.Text = account && host.Text == Localhost ? string.Empty
                : !account && string.IsNullOrEmpty(host.Text) && initial is null ? Localhost : host.Text;
            ShownWords.Set(host, TextBox.PlaceholderTextProperty, kind switch
            {
                DatabaseKind.Snowflake => DatabaseWords.SnowflakePlaceholder,
                DatabaseKind.CosmosDb => Words.Verbatim("https://myaccount.documents.azure.com:443/"),
                DatabaseKind.DynamoDb => DatabaseWords.DynamoPlaceholder,
                _ => null,
            });
            ShownWords.Set(databaseLabel, TextBlock.TextProperty, kind switch
            {
                DatabaseKind.DynamoDb => DatabaseWords.RegionLabel,
                DatabaseKind.Cassandra => DatabaseWords.KeyspaceLabel,
                _ => remote ? DatabaseWords.DatabaseLabel : DatabaseWords.DatabaseFileLabel,
            });
            ShownWords.Set(database, TextBox.PlaceholderTextProperty, kind == DatabaseKind.Redis ? Words.Verbatim("0") : kind == DatabaseKind.DynamoDb ? Words.Verbatim("us-east-1")
                : remote ? DatabaseWords.DatabasePlaceholder : kind == DatabaseKind.DuckDb ? DatabaseWords.DuckDbFilePlaceholder : DatabaseWords.SqliteFilePlaceholder);
            port.Value = DatabaseKinds.Port(kind);
            integratedRow.IsVisible = provider.SelectedIndex == (int)DatabaseKind.SqlServer && !foundOnly;
            ShowAuthentication();
            ShowSignIn();
        }

        void ShowAuthentication()
        {
            bool credentials = provider.SelectedIndex != (int)DatabaseKind.SqlServer || integrated.IsChecked != true;
            user.IsEnabled = credentials;
            password.IsEnabled = credentials;
        }
    }

    /// <summary>This machine's host, a server's usual one.</summary>
    private const string Localhost = "localhost";

    /// <summary>The Azure server of a connection that names none listed: the host given above, one choice kept so the list
    /// listed again is the same.</summary>
    private readonly ComboBoxItem serverAbove = DropDown.Choices([DatabaseWords.ServerAbove])[0];

    /// <summary>Holds the signed-in accounts' read, once answered, from landing until <paramref name="until"/> ends, for a
    /// test of what the dialog shows meanwhile.</summary>
    public void HoldAccounts(Task until) => accountsHeld = until;

    /// <summary>Adds a labelled row to a form's panel.</summary>
    private static Grid Row(Panel panel, Words? label, Control field) => Row(panel, label, field, out _);

    private static Grid Row(Panel panel, Words? label, Control field, out TextBlock text)
    {
        Grid row = FormRows.Of(label, field, out text);
        panel.Children.Add(row);
        return row;
    }

    /// <summary>The full path a field names: relative to the open folder, or to the home folder after "~/"; null for none.</summary>
    private string? Located(TextBox field) => field.Text?.Trim() switch
    {
        null or "" => null,
        ['~', '/' or '\\', .. var rest] => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), rest),
        var written => Path.GetFullPath(written, folder),
    };

    /// <summary>A file chosen in the system's own panel for a field, from the open folder.</summary>
    private async Task BrowseAsync(TextBox field, Words title)
    {
        if (await Pickers.FileAsync(this, title, folder) is { } path)
        {
            field.Text = path;
        }
    }

    private static string TitleOf(DatabaseKind kind, string written) => kind switch
    {
        DatabaseKind.Sqlite => Path.GetFileName(new SqliteConnectionStringBuilder(written).DataSource),
        DatabaseKind.Netezza => DatabaseWords.NamedAt(new NzConnectionStringBuilder(written).Database ?? string.Empty, new NzConnectionStringBuilder(written).Host ?? string.Empty).Shown,
        DatabaseKind.Postgres or DatabaseKind.Redshift => DatabaseWords.NamedAt(new NpgsqlConnectionStringBuilder(written).Database ?? string.Empty, new NpgsqlConnectionStringBuilder(written).Host ?? string.Empty).Shown,
        DatabaseKind.SqlServer => DatabaseWords.NamedAt(new SqlConnectionStringBuilder(written).InitialCatalog ?? string.Empty, new SqlConnectionStringBuilder(written).DataSource ?? string.Empty).Shown,
        DatabaseKind.MySql => DatabaseWords.NamedAt(new MySqlConnectionStringBuilder(written).Database ?? string.Empty, new MySqlConnectionStringBuilder(written).Server ?? string.Empty).Shown,
        DatabaseKind.DuckDb => DatabaseKinds.FileOf(kind, written) is { Length: > 0 } file ? Path.GetFileName(file) : DatabaseWords.DuckDbInMemory.Shown,
        DatabaseKind.ClickHouse => DatabaseWords.NamedAt(DatabaseKinds.Value(written, "Database") ?? Words.Verbatim("default"), DatabaseKinds.Endpoint(kind, written).Host).Shown,
        DatabaseKind.DynamoDb => DatabaseWords.DynamoAt(DatabaseKinds.Value(written, "ServiceURL") is not null ? DatabaseKinds.Endpoint(kind, written).Host
            : DatabaseKinds.Value(written, "Region") ?? Words.Verbatim("us-east-1")).Shown,
        DatabaseKind.MongoDb or DatabaseKind.CosmosDb or DatabaseKind.Redis or DatabaseKind.Cassandra =>
            DatabaseWords.NamedAt(new DatabaseSource(string.Empty, kind, string.Empty) { ConnectionString = written }.Database, DatabaseKinds.Endpoint(kind, written).Host).Shown,
        _ => DatabaseWords.NamedAt(DatabaseKinds.Value(written, "db") ?? string.Empty, DatabaseKinds.Value(written, "account") ?? string.Empty).Shown,
    };

    /// <summary>A store reached at an endpoint, as its connection string names it with the keys most drivers share: its host
    /// and port, Database, Username (or User) and Password.</summary>
    private static (string Host, int Port, string? Database, string? User, string? Password) Endpointed(DatabaseKind kind, string connection)
    {
        (string host, int port) = DatabaseKinds.Endpoint(kind, connection);
        return (host, port, DatabaseKinds.Value(connection, "Database"), DatabaseKinds.Value(connection, "Username", "User"), DatabaseKinds.Value(connection, "Password"));
    }

    /// <summary>Whether the kind's connection may go through an SSH tunnel: a server reached at a host and port, but
    /// Snowflake's, whose service is reached by its account's name alone.</summary>
    private static bool Tunnels(DatabaseKind kind) => !DatabaseKinds.IsFile(kind) && kind != DatabaseKind.Snowflake && DatabaseKinds.SpeaksSql(kind);

    private string Build(DatabaseKind kind)
    {
        if (!string.IsNullOrWhiteSpace(connection.Text))
        {
            // MongoDB's URI and StackExchange.Redis's configuration (host:port,password=…) are kept whole under keys of their own.
            return kind == DatabaseKind.MongoDb && connection.Text.TrimStart().StartsWith("mongodb", StringComparison.OrdinalIgnoreCase)
                ? Written(string.Empty, ("Uri", connection.Text.Trim()), ("Database", database.Text?.Trim() ?? string.Empty))
                : kind == DatabaseKind.Redis && !connection.Text.Contains("Configuration=", StringComparison.OrdinalIgnoreCase)
                    ? Written(string.Empty, ("Configuration", connection.Text.Trim()), ("Database", RedisNames.Database(RedisNames.Number(database.Text?.Trim() ?? string.Empty))))
                : DatabaseKinds.Builder(kind, connection.Text).ConnectionString;
        }
        if (kind == DatabaseKind.Snowflake && string.IsNullOrWhiteSpace(host.Text))
        {
            throw new RefusedException(DatabaseWords.EnterAccount);
        }
        if (kind == DatabaseKind.CosmosDb && !Uri.TryCreate(host.Text?.Trim(), UriKind.Absolute, out _))
        {
            throw new RefusedException(DatabaseWords.EnterEndpoint);
        }
        if (!DatabaseKinds.SpeaksSql(kind) && kind != DatabaseKind.DynamoDb && string.IsNullOrWhiteSpace(host.Text))
        {
            throw new RefusedException(DatabaseWords.EnterHost);
        }
        if (!DatabaseKinds.IsFile(kind) && kind != DatabaseKind.Snowflake && DatabaseKinds.SpeaksSql(kind)
            && (string.IsNullOrWhiteSpace(host.Text) || string.IsNullOrWhiteSpace(database.Text)))
        {
            throw new RefusedException(DatabaseWords.EnterHostAndDatabase);
        }
        if (port.Value is not { } value || value != decimal.Truncate(value) || value is < 1 or > 65535)
        {
            throw new RefusedException(DatabaseWords.EnterPort);
        }
        int number = decimal.ToInt32(value);
        string baseline = initial?.Kind == kind ? initial.ConnectionString : string.Empty;
        return kind switch
        {
            DatabaseKind.Sqlite => new SqliteConnectionStringBuilder(baseline) { DataSource = database.Text ?? string.Empty }.ConnectionString,
            DatabaseKind.Netezza => new NzConnectionStringBuilder(baseline) { Host = host.Text!.Trim(), Port = number, Database = database.Text!.Trim(), UserName = user.Text ?? string.Empty, Password = password.Text ?? string.Empty }.ConnectionString,
            DatabaseKind.Postgres or DatabaseKind.Redshift => new NpgsqlConnectionStringBuilder(baseline) { Host = host.Text!.Trim(), Port = number, Database = database.Text!.Trim(), Username = user.Text ?? string.Empty, Password = password.Text ?? string.Empty }.ConnectionString,
            DatabaseKind.SqlServer => new SqlConnectionStringBuilder(baseline)
            {
                DataSource = SqlAddress(host.Text!.Trim(), number), InitialCatalog = database.Text!.Trim(), IntegratedSecurity = integrated.IsChecked == true,
                UserID = integrated.IsChecked == true ? string.Empty : user.Text ?? string.Empty, Password = integrated.IsChecked == true ? string.Empty : password.Text ?? string.Empty,
            }.ConnectionString,
            DatabaseKind.MySql => new MySqlConnectionStringBuilder(baseline) { Server = host.Text!.Trim(), Port = (uint)number, Database = database.Text!.Trim(), UserID = user.Text ?? string.Empty, Password = password.Text ?? string.Empty }.ConnectionString,
            DatabaseKind.DuckDb => DatabaseKinds.With(baseline, "Data Source", database.Text?.Trim() ?? string.Empty),
            DatabaseKind.ClickHouse => Written(baseline, ("Host", host.Text!.Trim()), ("Port", number.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                ("Database", database.Text!.Trim()), ("Username", user.Text ?? string.Empty), ("Password", password.Text ?? string.Empty)),
            DatabaseKind.MongoDb => Written(baseline, ("Host", host.Text!.Trim()), ("Port", number.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                ("Database", database.Text?.Trim() ?? string.Empty), ("Username", user.Text ?? string.Empty), ("Password", password.Text ?? string.Empty)),
            DatabaseKind.CosmosDb => Written(baseline, ("AccountEndpoint", host.Text!.Trim()), ("AccountKey", password.Text ?? string.Empty),
                ("Database", database.Text?.Trim() ?? string.Empty)),
            // A user with no secret is an AWS profile's name, with one an access key's.
            DatabaseKind.DynamoDb => Written(baseline, ("ServiceURL", host.Text?.Trim() ?? string.Empty),
                ("Region", database.Text?.Trim() is { Length: > 0 } region ? region : "us-east-1"),
                (string.IsNullOrEmpty(password.Text) ? "Profile" : "AccessKey", user.Text?.Trim() ?? string.Empty),
                (string.IsNullOrEmpty(password.Text) ? "AccessKey" : "Profile", string.Empty), ("SecretKey", password.Text ?? string.Empty)),
            // Cassandra's contact points are its nodes' hosts, any of which tells the driver of the rest.
            DatabaseKind.Cassandra => Written(baseline, ("Contact Points", host.Text!.Trim()), ("Port", number.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                ("Default Keyspace", database.Text?.Trim() ?? string.Empty), ("Username", user.Text ?? string.Empty), ("Password", password.Text ?? string.Empty)),
            DatabaseKind.Redis => Written(baseline, ("Host", host.Text!.Trim()), ("Port", number.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                ("Database", RedisNames.Database(RedisNames.Number(database.Text?.Trim() ?? string.Empty))), ("Username", user.Text ?? string.Empty),
                ("Password", password.Text ?? string.Empty)),
            _ => Written(baseline, ("account", host.Text!.Trim()), ("db", database.Text?.Trim() ?? string.Empty), ("user", user.Text ?? string.Empty), ("password", password.Text ?? string.Empty)),
        };

        static string Written(string connection, params (string Key, string Value)[] values) =>
            values.Aggregate(connection, (written, value) => DatabaseKinds.With(written, value.Key, value.Value));
    }

    private string SqlAddress(string written, int number)
    {
        if (initial?.Kind == DatabaseKind.SqlServer)
        {
            string original = new SqlConnectionStringBuilder(initial.ConnectionString).DataSource;
            if (!original.Contains(',', StringComparison.Ordinal) && original == written && number == 1433) { return original; }
        }
        return string.Create(CultureInfo.InvariantCulture, $"{written},{number}");
    }

    private static void MarkConnection(string text) => DatabaseKinds.MarkFound(text);
}
