using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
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
        Name = "DatabaseSignIn", ItemsSource = DropDown.Choices([DatabaseWords.PasswordAbove, .. CloudSignIns.Titles]), SelectedIndex = 0,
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

    /// <summary>Where a cloud sign-in goes and how, said under it.</summary>
    private readonly TextBlock signInSaid = MutedText.Wrapped(string.Empty);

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
    /// folder's trust); a login its file sent elsewhere before the person edited it is asked about through <paramref name="askServer"/>.</summary>
    public DatabaseConnectionDialog(string folder, DatabaseSource? initial = null, Action<Uri>? browse = null, Func<DatabaseSource, Words?>? whyNotOpened = null,
        Func<LoginElsewhere, Task<bool>>? askServer = null)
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
        TextBlock sslNote = MutedText.Wrapped(string.Empty);
        sslNote.Name = "DatabaseSslNote";
        sslFold.Rows.Children.Add(sslNote);
        Grid[] client = [Row(sslFold.Rows, DatabaseWords.ClientCertificateLabel, BrowseRow.Of(clientCertificate, () => BrowseAsync(clientCertificate, DatabaseWords.ClientCertificatePicker))),
            Row(sslFold.Rows, DatabaseWords.ClientKeyLabel, BrowseRow.Of(clientKey, () => BrowseAsync(clientKey, DatabaseWords.ClientKeyPicker))),
            Row(sslFold.Rows, DatabaseWords.KeyPasswordLabel, clientKeyPassword)];
        Row(signInFold.Rows, DatabaseWords.SignInWithLabel, signIn);
        Grid[] awsRows = [Row(signInFold.Rows, DatabaseWords.AwsProfileLabel, awsProfile), Row(signInFold.Rows, DatabaseWords.RegionLabel, awsRegion)];
        Grid secretRow = Row(signInFold.Rows, DatabaseWords.SecretLabel, awsSecret);
        Grid clusterRow = Row(signInFold.Rows, DatabaseWords.ClusterLabel, awsCluster);
        TextBlock signInNote = MutedText.Wrapped(DatabaseWords.AwsSignInNote);
        signInFold.Rows.Children.Add(signInNote);
        Grid accountRow = Row(signInFold.Rows, DatabaseWords.AccountLabel, new NarrowingField(entraAccount, entraSignIn));
        Grid serverRow = Row(signInFold.Rows, DatabaseWords.ServerLabel, entraServer);
        Grid[] entraRows = [accountRow, serverRow, Row(signInFold.Rows, DatabaseWords.TenantLabel, entraTenant)];
        TextBlock entraNote = MutedText.Wrapped(DatabaseWords.EntraSignInNote);
        signInFold.Rows.Children.Add(entraNote);
        signInFold.Rows.Children.Add(entraSaid);
        signInFold.Rows.Children.Add(entraCode);
        signInSaid.Name = "DatabaseSignInSaid";
        signInFold.Rows.Children.Add(signInSaid);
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
                port.Value = chosen.Kind.Engine.Port;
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
            HoldSsl();
        };
        TypedText.Hear(sshHost, HoldSsl);
        sshPort.ValueChanged += (_, _) => HoldSsl();
        port.ValueChanged += (_, _) => HoldSsl();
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
                if (kind.Engine.IsFile)
                {
                    written = kind.Engine.FileMadeWhole(written, folder);
                }
                else if (sslChosen)
                {
                    written = DatabaseSsl.With(kind, written, chosen, keyPassword);
                }
                string title = name.Text?.Trim() is { Length: > 0 } named ? named
                    : kind.Engine.TitleOf(written);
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
            if (tunnel.IsChecked != true || !made.Engine.Tunnels)
            {
                if (await GoesAsync(made with { Tunnel = null }) is { } direct)
                {
                    await EndAsync(direct, testOnly);
                }
                return;
            }
            if (sshHost.Text?.Trim() is not { Length: > 0 } through)
            {
                Say(Refusals.NoSshHost);
                return;
            }
            string typed = sshSecret.Text ?? string.Empty;
            ContainerSecrets.Mark(typed);
            SshTunnel given = new(through, sshPort.Value is { } number ? decimal.ToInt32(decimal.Truncate(number)) : 0, sshUser.Text?.Trim() ?? string.Empty)
            {
                KeyFile = Located(sshKey),
                HostKeys = trusted,
            };
            if (await GoesAsync(made with { Tunnel = given }) is not { } agreed)
            {
                return;
            }
            string? secret = typed.Length > 0 ? typed
                : initial?.Tunnel is not null ? SystemCredentials.Read(DatabaseController.CredentialService, initial.TunnelAccount) : null;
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
                        ConfirmDialog trust = new(DatabaseWords.TrustHostKey, question, DatabaseWords.Trust) { Lasting = true, EnterAgrees = false, PersonsAlone = Refusals.SshHostKeyByThePerson };
                        if (!await trust.AskAsync(this))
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
            await EndAsync(agreed with { Tunnel = given, TunnelSecret = typed.Length > 0 ? typed : null }, testOnly);
        }

        // Where a kept login goes is the person's to change here; one the file had sent elsewhere before is asked about first.
        async Task<DatabaseSource?> GoesAsync(DatabaseSource source)
        {
            if (initial is null || source.SignIn is not null || !LoginServers.Reads(initial))
            {
                return source;
            }
            // As it would be kept: a password typed is given anew, and no change of where it goes.
            DatabaseSource asKept = source with
            {
                ConnectionString = source.Found is null ? KeptConnection.Split(source.Kind, source.ConnectionString).Kept : source.ConnectionString,
                Over = source.Over.Length > 0 ? KeptConnection.Split(source.Kind, source.Over).Kept : string.Empty,
            };
            bool belonged = LoginServers.Belongs(initial);
            if ((!belonged || !(password.Text is { Length: > 0 } && source.Tunnel is null) && LoginServers.Moves(initial, asKept)) && AgentAsks.PersonsAlone(Refusals.SignInServerByThePerson))
            {
                Say(Refusals.SignInServerByThePerson);
                return null;
            }
            if (belonged)
            {
                return source;
            }
            LoginElsewhere? elsewhere = await BackgroundWork.Run(() => LoginServers.Elsewhere(asKept));
            return elsewhere is null or { FirstOfItsOwn: true } || askServer is not null && await askServer(elsewhere) ? source with { AgreedAnew = true } : null;
        }

        // Where a sign-in goes is the person's alone to choose, to keep it or to try it.
        async Task EndAsync(DatabaseSource source, bool testOnly)
        {
            if (LoginServers.Chooses(initial, source) && AgentAsks.PersonsAlone(Refusals.SignInServerByThePerson))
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

        // Test Connection's check: the connection opened as the form gives it, its sign-in sent only where keeping it would send it.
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
                LoginServers.Keep(checking.SettingsAccount, source.SignIn is null ? null
                    : LoginServers.Chooses(initial, source) ? LoginServers.TakenFor(initial, source) : LoginServers.ChosenFor(source));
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
                    LoginServers.Keep(checking.SettingsAccount, null);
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
            ConnectionFields kept = initial.Engine.FieldsOf(initial.ConnectionString);
            host.Text = kept.Host ?? host.Text;
            port.Value = kept.Port ?? port.Value;
            database.Text = kept.Database ?? database.Text;
            user.Text = kept.User ?? user.Text;
            password.Text = kept.Password ?? password.Text;
            connection.Text = kept.Connection ?? connection.Text;
            integrated.IsChecked = kept.Integrated ?? integrated.IsChecked;
            if (foundOnly)
            {
                own.ForEach(row => row.IsVisible = false);
                stringFold.Opener.IsVisible = false;
            }
        }

        // The SSL a cloud sign-in holds the connection to, shown in place of the person's own choice, which comes back without one, and where the sign-in goes.
        void HoldSsl()
        {
            bool named = foundOnly || !string.IsNullOrWhiteSpace(host.Text) || !string.IsNullOrWhiteSpace(connection.Text);
            (SslChoice? held, Words? said) = SignedIn() is { SignIn: { } cloud } given
                ? (DatabaseSsl.HeldTo(given.Kind, given.ConnectionString, cloud.Kind), named ? LoginServers.Said(given, cloud) : null) : (null, null);
            holdingSsl = true;
            ssl.SelectedIndex = (int)(held ?? ownSsl);
            holdingSsl = false;
            ShowSsl();
            ShownWords.Set(signInSaid, TextBlock.TextProperty, said);
            signInSaid.IsVisible = said is not null;
        }

        // The person's own choice, which the connection keeps whatever a sign-in holds it to, as far as the files given under a sign-in are kept with it.
        SslChoice OwnSsl() => signIn.SelectedIndex <= 0 ? ownSsl
            : ownSsl < SslChoice.VerifyAuthority && Located(certificate) is not null ? SslChoice.VerifyAuthority
            : ownSsl == SslChoice.Off && Located(clientCertificate) is not null ? SslChoice.Required : ownSsl;

        // The connection as the form gives it with the sign-in chosen, its server, SSL and tunnel alone; null without a sign-in, or while what is typed reads as none.
        DatabaseSource? SignedIn()
        {
            DatabaseKind kind = foundOnly ? initial!.Kind : (DatabaseKind)provider.SelectedIndex;
            if (signIn.SelectedIndex <= 0 || !CloudSignIns.Signs((CloudSignInKind)(signIn.SelectedIndex - 1), kind))
            {
                return null;
            }
            try
            {
                string at = host.Text?.Trim() ?? string.Empty;
                int number = port.Value is { } typed ? decimal.ToInt32(decimal.Truncate(typed)) : kind.Engine.Port;
                string given = foundOnly ? DatabaseKinds.LaidOver(kind, initial!.ConnectionString, initial.Over)
                    : !string.IsNullOrWhiteSpace(connection.Text) ? connection.Text
                    : kind.Engine.AtHost(at, number, Was(kind));
                return new DatabaseSource(string.Empty, kind, folder)
                {
                    ConnectionString = OwnSsl() is SslChoice.Driver ? given : DatabaseSsl.With(kind, given, new SslSettings(OwnSsl(), Located(certificate))),
                    SignIn = new CloudSignIn((CloudSignInKind)(signIn.SelectedIndex - 1), string.Empty, string.Empty),
                    Tunnel = tunnel.IsChecked == true && sshHost.Text?.Trim() is { Length: > 0 } through ? new SshTunnel(through, decimal.ToInt32(sshPort.Value ?? 0), string.Empty) : null,
                };
            }
            catch (Exception unfinished) when (unfinished is ArgumentException or FormatException or OverflowException)
            {
                return null;
            }
        }

        void ShowSsl()
        {
            bool remote = DatabaseSsl.Offered((DatabaseKind)provider.SelectedIndex);
            certificateRow.IsVisible = remote && (ssl.SelectedIndex >= (int)SslChoice.VerifyAuthority || SignedIn() is { SignIn: { } cloud } given && DatabaseSsl.Unverified(given.Kind, given.ConnectionString, cloud.Kind));
            Words? why = remote ? ((DatabaseKind)provider.SelectedIndex).Engine.WhyNotSsl(new SslSettings(OwnSsl(), Located(certificate))) : null;
            ShownWords.Set(sslNote, TextBlock.TextProperty, why);
            sslNote.IsVisible = why is not null;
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
            clusterRow.IsVisible = signIn.SelectedIndex == (int)CloudSignInKind.AwsIam + 1 && kind.Engine.IamByCluster;
            signInNote.IsVisible = aws;
            foreach (Grid row in entraRows)
            {
                // A connection a file names goes to the file's server, which no choice here changes.
                row.IsVisible = entra && (row != serverRow || !foundOnly);
            }
            entraNote.IsVisible = entra;
            entraSaid.IsVisible = entra && entraSaid.Text is { Length: > 0 };
            entraCode.IsVisible = entraSaid.IsVisible && entraCode.Text is not null;
            bool remote = !kind.Engine.IsFile;
            // Redshift's IAM sign-in, as a secret, gives the user it signs in as.
            userRow.IsVisible = remote && !foundOnly && !secretRow.IsVisible && !clusterRow.IsVisible && kind.Engine.AsksUser;
            ShownWords.Set(user, TextBox.PlaceholderTextProperty, entra ? DatabaseWords.AccountsName : null);
            ShownWords.Set(entraTenant, TextBox.PlaceholderTextProperty, kind.Engine.EntraIsAzureSql ? DatabaseWords.ServersOwnTenant : DatabaseWords.AccountsOwnTenant);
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
            if (serversListed && !foundOnly)
            {
                SayEntra(DatabaseWords.ServersFound(count: listed.Length - 1, kind: kind.Engine.Title));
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
                Cluster = chosen == CloudSignInKind.AwsIam && kind.Engine.IamByCluster ? awsCluster.Text?.Trim() ?? string.Empty : string.Empty,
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
            bool remote = !kind.Engine.IsFile;
            sslFold.Opener.IsVisible = DatabaseSsl.Offered(kind);
            tunnelFold.Opener.IsVisible = kind.Engine.Tunnels;
            bool clouds = Enum.GetValues<CloudSignInKind>().Any(sign => CloudSignIns.Signs(sign, kind));
            signInFold.Opener.IsVisible = clouds;
            signInFold.IsOpen &= clouds;
            signIn.SelectedIndex = clouds ? signIn.SelectedIndex : 0;
            sslFold.IsOpen &= DatabaseSsl.Offered(kind);
            tunnelFold.IsOpen &= kind.Engine.Tunnels;
            ShownWords.Set(certificateLabel, TextBlock.TextProperty, kind.Engine.PinsServerCertificate ? DatabaseWords.ServerCertificateLabel : DatabaseWords.CertificateAuthorityLabel);
            ShowSsl();
            ShowTunnel();
            bool account = kind.Engine.ReachedByAccount;
            foreach (Grid row in (Grid[])[hostRow, portRow, userRow, passwordRow])
            {
                row.IsVisible = remote && !foundOnly && (row != portRow || !account) && (row != userRow || kind.Engine.AsksUser);
            }
            ShownWords.Set(hostLabel, TextBlock.TextProperty, kind.Engine.HostLabel);
            ShownWords.Set(passwordLabel, TextBlock.TextProperty, kind.Engine.PasswordLabel);
            ShownWords.Set(userLabel, TextBlock.TextProperty, kind.Engine.UserLabel);
            // A server's usual host is this machine, an account never.
            host.Text = account && host.Text == Localhost ? string.Empty
                : !account && string.IsNullOrEmpty(host.Text) && initial is null ? Localhost : host.Text;
            ShownWords.Set(host, TextBox.PlaceholderTextProperty, kind.Engine.HostPlaceholder);
            ShownWords.Set(databaseLabel, TextBlock.TextProperty, kind.Engine.DatabaseLabel);
            ShownWords.Set(database, TextBox.PlaceholderTextProperty, kind.Engine.DatabasePlaceholder);
            port.Value = kind.Engine.Port;
            integratedRow.IsVisible = kind.Engine.TakesIntegratedSecurity && !foundOnly;
            ShowAuthentication();
            ShowSignIn();
        }

        void ShowAuthentication()
        {
            bool credentials = !((DatabaseKind)provider.SelectedIndex).Engine.TakesIntegratedSecurity || integrated.IsChecked != true;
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

    private string Build(DatabaseKind kind)
    {
        if (!string.IsNullOrWhiteSpace(connection.Text))
        {
            return kind.Engine.FromConnectionText(connection.Text, database.Text);
        }
        if (kind.Engine.WhyNotWritten(host.Text, database.Text) is { } why)
        {
            throw new RefusedException(why);
        }
        if (port.Value is not { } value || value != decimal.Truncate(value) || value is < 1 or > 65535)
        {
            throw new RefusedException(DatabaseWords.EnterPort);
        }
        return kind.Engine.Written(Was(kind) ?? string.Empty, new ConnectionFields(host.Text, decimal.ToInt32(value), database.Text, user.Text, password.Text, null, integrated.IsChecked == true),
            Was(kind));
    }

    /// <summary>The connection string the dialog was opened on, where it is of <paramref name="kind"/>.</summary>
    private string? Was(DatabaseKind kind) => initial?.Kind == kind ? initial.ConnectionString : null;

    private static void MarkConnection(string text) => DatabaseKinds.MarkFound(text);
}
