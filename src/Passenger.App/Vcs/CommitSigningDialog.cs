using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>Commit Signing…: what commits are signed with, set up in one step. SSH comes first, offered with the key the
/// person pushes with, then GPG and X.509, each with the person's own keys to choose from (<see cref="SigningKeys"/>) or
/// a key typed; set in this repository's git config or the global one; every commit signed or only those Sign is
/// checked for. An SSH key is listed in an allowed signers file, so git shows the person's own signatures as good. OK
/// closes it with <see cref="Choice"/>.</summary>
public sealed class CommitSigningDialog : IdeWindow
{
    private readonly Git? repository;
    private readonly RadioButton ssh;
    private readonly RadioButton gpg;
    private readonly RadioButton x509;
    private readonly TextBox key;
    private readonly Button ok;
    private readonly WrapPanel found;
    private readonly TextBlock foundNone;
    private readonly RadioButton here;
    private readonly RadioButton everywhere;
    private readonly CheckBox every;
    private readonly TextBlock listed;
    private readonly string? globalSigners;
    private int finding;

    public CommitSigningDialog(SigningSetup setup, Git? repository, string? globalSigners)
    {
        FormRows.Scope(this);
        this.repository = repository;
        this.globalSigners = globalSigners;
        bool configured = setup.IsSetUp;
        ssh = Radio("format", VcsWords.SshKeyFormat, !configured || setup.Format is SigningFormat.Ssh);
        gpg = Radio("format", VcsWords.GpgKeyFormat, configured && setup.Format is SigningFormat.OpenPgp);
        x509 = Radio("format", VcsWords.X509Format, configured && setup.Format is SigningFormat.X509);
        key = new TextBox { Name = "SigningKey", Text = setup.Key ?? string.Empty };
        found = new WrapPanel { ItemSpacing = Gaps.Wide, Margin = new Thickness(0, Gaps.Small, 0, 0) };
        foundNone = MutedText.Wrapped(string.Empty);
        foundNone.Margin = new Thickness(0, Gaps.Small, 0, 0);
        // With no home to find git's own folder in, there is no global allowed signers file to list the key in.
        here = Radio("scope", VcsWords.ThisRepository, setup.KeyScope is not "global" || globalSigners is null);
        everywhere = Radio("scope", VcsWords.AllRepositories, setup.KeyScope is "global" && globalSigners is not null);
        everywhere.IsEnabled = globalSigners is not null;
        every = new CheckBox { [ShownWords.ContentProperty] = VcsWords.SignEveryCommit(Words.Verbatim(GitConfigKeys.CommitGpgSign)), IsChecked = setup.Signs || !configured };
        listed = MutedText.Wrapped(string.Empty);
        foreach (RadioButton format in new[] { ssh, gpg, x509 })
        {
            format.IsCheckedChanged += (_, _) =>
            {
                if (format.IsChecked == true)
                {
                    key.Text = string.Empty;
                    Say();
                    Find();
                }
            };
        }
        here.IsCheckedChanged += (_, _) => Say();
        TypedText.Hear(key, Say);

        StackPanel fields = new()
        {
            Spacing = FormRows.Between,
            Children =
            {
                FormRows.Of(VcsWords.SignWith, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Group, Children = { ssh, gpg, x509 } }),
                new StackPanel { Children = { FormRows.Of(VcsWords.KeyLabel, key), FormRows.Of(null, found), FormRows.Of(null, foundNone) } },
                FormRows.Of(VcsWords.SetIn, new StackPanel { Spacing = Gaps.Small, Children = { here, everywhere } }, top: true),
                FormRows.Of(null, every),
            },
        };
        ok = DialogFooter.Default();
        ok.Click += (_, _) => Accept();
        DialogFooter.Question(this, VcsWords.CommitSigningTitle, [fields, listed], DialogFooter.Of(ok, DialogFooter.Cancel(() => Close(null))));
        FirstKeys = ok;
        Say();
        Looked = FindAsync();
        IdeErrors.Observe(Looked);
    }

    /// <summary>The format chosen.</summary>
    public SigningFormat Format => ssh.IsChecked == true ? SigningFormat.Ssh : x509.IsChecked == true ? SigningFormat.X509 : SigningFormat.OpenPgp;

    /// <summary>The key typed or chosen.</summary>
    public string Key
    {
        get => key.Text?.Trim() ?? string.Empty;
        set => key.Text = value;
    }

    /// <summary>Whether it is set in the global git config rather than the repository's.</summary>
    public bool Global
    {
        get => everywhere.IsChecked == true;
        set => (value ? everywhere : here).IsChecked = true;
    }

    public bool SignEvery
    {
        get => every.IsChecked == true;
        set => every.IsChecked = value;
    }

    /// <summary>Chooses a format, as a click on its button does.</summary>
    public void Choose(SigningFormat format) => (format switch
    {
        SigningFormat.Ssh => ssh,
        SigningFormat.X509 => x509,
        _ => gpg,
    }).IsChecked = true;

    /// <summary>Done once the keys of the format it opens with were looked for: the dialog shows after that, as what is found
    /// changes its height, and its buttons would move from under a press.</summary>
    public Task Looked { get; }

    /// <summary>The keys offered for the format chosen, once found.</summary>
    public IReadOnlyList<SigningKey> Found { get; private set; } = [];

    /// <summary>What OK set up, once pressed: null until then, and when cancelled.</summary>
    public SigningChoice? Choice { get; private set; }

    /// <summary>OK: the choice made, the allowed signers file the global one where it is set globally (the repository's
    /// own, in its git folder, where it is set there).</summary>
    public void Accept()
    {
        Choice = new SigningChoice(Format, Key.Length > 0 ? Key : null, SignEvery, Global, Global ? globalSigners : null);
        Close(true);
    }

    private void Find() => IdeErrors.Observe(FindAsync());

    /// <summary>The person's keys for the format chosen, each a link that takes it; the first taken where none is typed.</summary>
    private async Task FindAsync()
    {
        int find = ++finding;
        SigningFormat format = Format;
        IReadOnlyList<SigningKey> keys = await SigningKeys.FindAsync(format, repository);
        if (find != finding)
        {
            return;
        }
        Found = keys;
        found.Children.Clear();
        foreach (SigningKey offered in keys)
        {
            Button take = new() { Classes = { StyleClasses.Link }, [ShownWords.ContentProperty] = offered.Shown };
            take.Click += (_, _) =>
            {
                key.Text = offered.Value;
                Say();
            };
            found.Children.Add(take);
        }
        foundNone[ShownWords.TextProperty] = keys.Count > 0 ? Words.Verbatim(string.Empty) : format switch
        {
            SigningFormat.Ssh => VcsWords.NoSshKeyFound,
            SigningFormat.X509 => VcsWords.NoCertificate,
            _ => VcsWords.NoGpgKey,
        };
        foundNone.IsVisible = keys.Count == 0;
        if (Key.Length == 0 && keys.Count > 0)
        {
            key.Text = keys[0].Value;
        }
        Say();
    }

    /// <summary>Says where an SSH key is listed as the person's, so their signatures show as good.</summary>
    private void Say()
    {
        // SSH signs with no default key, so OK waits for one, the keys in the field meanwhile.
        ToolButtons.Grey(ok, Format is SigningFormat.Ssh && Key.Length == 0 ? VcsWords.SshNeedsKey : null);
        listed.IsVisible = Format is SigningFormat.Ssh;
        listed[ShownWords.TextProperty] = Global && globalSigners is { } file ? VcsWords.KeyListedIn(Words.Verbatim(file)) : VcsWords.KeyListedHere;
    }

    private static RadioButton Radio(string group, Words words, bool chosen) => new() { GroupName = group, [ShownWords.ContentProperty] = words, IsChecked = chosen };
}
