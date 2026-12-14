using System.Globalization;
using System.Net;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.App.Theme;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>Settings | General | Network: the proxy Passenger's own requests go through, its host, port, username and
/// password (the password kept in the system's store, never settings.json), the hosts it leaves alone, which proxy is in
/// force, and Test, which reads Passenger's themes repository through the proxy as typed and says what came back: read, or
/// why not, a 407 said as the proxy asking for authentication.</summary>
public partial class SettingsDialog
{
    /// <summary>How long Test waits for the themes repository's index.</summary>
    private static readonly TimeSpan TestLimit = TimeSpan.FromSeconds(15);

    /// <summary>The proxy's choice, as Settings' row edits it.</summary>
    public ComboBox ProxyBox { get; private set; } = null!;

    /// <summary>The custom proxy's host, as its row edits it.</summary>
    public TextBox ProxyHostBox { get; private set; } = null!;

    /// <summary>The custom proxy's port, as its row edits it.</summary>
    public NumericUpDown ProxyPortBox { get; private set; } = null!;

    /// <summary>The custom proxy's username, as its row edits it.</summary>
    public TextBox ProxyUsernameBox { get; private set; } = null!;

    /// <summary>The custom proxy's password, masked, as its row edits it.</summary>
    public TextBox ProxyPasswordBox { get; private set; } = null!;

    /// <summary>The hosts the custom proxy leaves alone, as its row edits them.</summary>
    public TextBox ProxyNoProxyForBox { get; private set; } = null!;

    /// <summary>The button reading the themes repository through the proxy as typed.</summary>
    public Button ProxyTestButton { get; private set; } = null!;

    /// <summary>What Test said: the index read, or why not.</summary>
    public TextBlock ProxyTestSaid { get; private set; } = null!;

    /// <summary>Which proxy is in force, under the rows.</summary>
    public TextBlock ProxyInForceSaid { get; private set; } = null!;

    /// <summary>The password typed in the Password row, kept in the system's store as Apply puts the settings in force; the
    /// store's for the host typed where nothing was typed.</summary>
    private string? proxyPassword;

    /// <summary>The host the Password row last showed a password for.</summary>
    private string? proxyPasswordHost;

    /// <summary>Whether the password was typed since the row was last filled from the system's store.</summary>
    private bool proxyPasswordEdited;

    private void AddNetwork()
    {
        Add(Declared.Proxy, ProxyBox = Declared.Proxy.Box(Working, Change));
        Add(Declared.ProxyHost, ProxyHostBox = Declared.ProxyHost.Box(Working, Change));
        Add(Declared.ProxyPort, ProxyPortBox = Declared.ProxyPort.Box(Working, Change));
        Add(Declared.ProxyUsername, ProxyUsernameBox = Declared.ProxyUsername.Box(Working, Change));
        AddPassword();
        Add(Declared.ProxyNoProxyFor, ProxyNoProxyForBox = Declared.ProxyNoProxyFor.Box(Working, Change));
        AddTest();
        AddInForce();
    }

    /// <summary>The proxy's password, masked, greyed while the proxy is not custom: what the system's store keeps for the
    /// host typed, taken for it as the host changes while nothing was typed; Apply keeps what was typed in the store, or
    /// forgets it where the box was emptied.</summary>
    private void AddPassword()
    {
        ProxyPasswordBox = new TextBox { PasswordChar = '●', MaxWidth = OptionRow.EditorWidth };
        Fill();
        TypedText.Hear(ProxyPasswordBox, () =>
        {
            proxyPassword = ProxyPasswordBox.Text;
            proxyPasswordEdited = true;
        });
        WorkingChanged += (_, _) => Fill();
        onApply.Add(KeepPassword);
        Add(NetworkPage, SettingsWords.ProxyPasswordLabel, () =>
            Following(SettingsWords.ProxyPasswordLabel, ProxyPasswordBox, Declared.ProxyCustom), SettingsWords.ProxyPasswordWords, SettingsWords.ProxyPasswordNote);

        // The password the box shows, for the host typed: the store's, refilled as the host changes while nothing was typed.
        void Fill()
        {
            if (Working.ProxyHost != proxyPasswordHost && !proxyPasswordEdited)
            {
                proxyPasswordHost = Working.ProxyHost;
                proxyPassword = NetworkProxy.Password(proxyPasswordHost);
                TypedText.Set(ProxyPasswordBox, proxyPassword ?? string.Empty);
            }
            ShownWords.Set(ProxyPasswordBox, TextBox.PlaceholderTextProperty, NetworkProxy.Password(proxyPasswordHost) is not null
                ? SettingsWords.ProxyPasswordKept : SettingsWords.ProxyPasswordNone);
        }

        void KeepPassword()
        {
            if (Working.Proxy == ProxyUse.Custom && Working.ProxyHost is { Length: > 0 } host && proxyPasswordEdited)
            {
                if (proxyPassword is { Length: > 0 })
                {
                    NetworkProxy.Keep(host, proxyPassword);
                }
                else
                {
                    NetworkProxy.Forget(host);
                }
                proxyPasswordEdited = false;
            }
        }
    }

    /// <summary>Test: reads Passenger's themes repository's index through the proxy as the options stand (the password just
    /// typed, or the store's), and says what came back under the button: read, or why not, a 407 as the proxy asking for
    /// authentication and where its password is set.</summary>
    private void AddTest()
    {
        ProxyTestButton = new Button { [ShownWords.ContentProperty] = SettingsWords.ProxyTest };
        ProxyTestSaid = new WrappingWords { Classes = { StyleClasses.Muted }, HorizontalAlignment = HorizontalAlignment.Left };
        ProxyTestButton.Click += (_, _) => IdeErrors.Observe(TestAsync());
        Add(NetworkPage, SettingsWords.ProxyTestLabel, () =>
            new StackPanel { Spacing = Gaps.Tight, MaxWidth = OptionRow.EditorWidth, Children = { ProxyTestButton, ProxyTestSaid } },
            SettingsWords.ProxyTestWords, SettingsWords.ProxyTestNote);

        async Task TestAsync()
        {
            string? host = Working.ProxyHost;
            if (Working.Proxy == ProxyUse.Custom && string.IsNullOrWhiteSpace(host))
            {
                ShownWords.Set(ProxyTestSaid, TextBlock.TextProperty, SettingsWords.ProxyTestNoHost);
                return;
            }
            // None for that choice; the proxy in force for System, so Test reads through what Settings would use.
            IWebProxy? typed = Working.Proxy switch
            {
                ProxyUse.None => OutboundHttp.None,
                ProxyUse.Custom => OutboundHttp.Custom(host!, Working.ProxyPort, Working.ProxyUsername,
                    proxyPasswordEdited ? proxyPassword : NetworkProxy.Password(host), Parts(Working.ProxyNoProxyFor)),
                _ => null,
            };
            ThemeSource reached = ThemeSource.Repository.Reached;
            (byte[]? bytes, Words? why) = reached.Kind == ThemeSourceKind.Folder
                // A folder needs no proxy: Test reads it as the themes read it, so what it says is the folder's.
                ? await ThemeSourceReads.BytesAsync(reached, ThemeFiles.IndexFile, ThemeFiles.MostBytes, CancellationToken.None)
                : await ReadThroughAsync(typed);
            ShownWords.Set(ProxyTestSaid, TextBlock.TextProperty, bytes is null ? why
                : SettingsWords.ProxyTestReached(reached.Kind == ThemeSourceKind.Folder ? Words.Verbatim(reached.Name) : Words.Verbatim(IndexOf(reached).ToString())));

            // The themes repository's index, read through the proxy as typed.
            async Task<(byte[]? Bytes, Words? Why)> ReadThroughAsync(IWebProxy? proxy)
            {
                HttpClient client = OutboundHttp.Client(TestLimit, ThemeFiles.MostBytes, proxy: proxy);
                Uri address = IndexOf(reached);
                return await OutboundHttp.ReadAsync(client, address, ThemeFiles.MostBytes,
                    ThemeWords.FileOf(reached.Shown, ThemeFiles.IndexFile),
                    ThemeWords.AddressLacks(reached.Shown, ThemeFiles.IndexFile, address.ToString()), CancellationToken.None);
            }

            static Uri IndexOf(ThemeSource source) => new(new Uri(source.Place!), ThemeFiles.IndexFile);
        }
    }

    /// <summary>Which proxy is in force, said under the rows: the environment's where it names one, else the settings as
    /// applied, so the line follows Apply, not what the options hold.</summary>
    private void AddInForce()
    {
        ProxyInForceSaid = new WrappingWords { Classes = { StyleClasses.Muted }, HorizontalAlignment = HorizontalAlignment.Left };
        WorkingChanged += (_, _) => ShownWords.Set(ProxyInForceSaid, TextBlock.TextProperty, InForceWords());
        Add(NetworkPage, SettingsWords.ProxyInForceLabel, () => ProxyInForceSaid, SettingsWords.ProxyInForceWords);
    }

    private Words InForceWords()
    {
        if (OutboundHttp.EnvironmentNamed() is { } name)
        {
            return SettingsWords.ProxyInForceEnvironment(Words.Verbatim(name));
        }
        return applied.Proxy switch
        {
            ProxyUse.None => SettingsWords.ProxyInForceNone,
            ProxyUse.Custom when applied.ProxyHost is { Length: > 0 } host =>
                SettingsWords.ProxyInForceCustom(Words.Verbatim(host), Words.Verbatim(applied.ProxyPort.ToString(CultureInfo.InvariantCulture))),
            _ => SettingsWords.ProxyInForceSystem,
        };
    }

    /// <summary>The hosts a custom proxy leaves alone, as the setting lists them.</summary>
    private static IReadOnlyList<string> Parts(string noProxyFor) =>
        noProxyFor.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}
