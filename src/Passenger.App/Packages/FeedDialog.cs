using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.App.Welcome;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Packages;

namespace Passenger.App.Packages;

/// <summary>The Sources tab's dialog for a feed, new or edited: its name, URL, user and password, whether it is enabled
/// and allows insecure connections, and the file its credentials are saved in. The password is never shown: left empty,
/// the file keeps the one it has. OK closes it with <see cref="Result"/> once the name is new to the file and a URL or
/// folder is given.</summary>
public sealed class FeedDialog : IdeWindow
{
    private readonly ConfigFile file;
    private readonly ConfigFeed? feed;
    private readonly TextBox name;
    private readonly TextBox url;
    private readonly TextBox user;
    private readonly TextBox password;
    private readonly CheckBox enabled;
    private readonly CheckBox insecure;
    private readonly TextBlock problem;

    public FeedDialog(ConfigFile file, ConfigFeed? feed)
    {
        FormRows.Scope(this);
        this.file = file;
        this.feed = feed;
        ShownWords.Set(this, TitleProperty, feed is null ? PackagesWords.NewFeed : PackagesWords.EditingFeed(Words.Verbatim(feed.Name)));
        Width = DialogWidths.Form;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        name = new TextBox { [ShownWords.TextProperty] = feed?.Name is { } named ? Words.Verbatim(named) : PackagesWords.NewFeed };
        url = new TextBox { Text = feed?.Value ?? string.Empty, [ShownWords.PlaceholderTextProperty] = PackagesWords.FeedUrlHint };
        user = new TextBox { Text = feed?.Username ?? string.Empty };
        password = new TextBox { PasswordChar = '•', [ShownWords.PlaceholderTextProperty] = feed?.HasPassword == true ? PackagesWords.Unchanged : null };
        enabled = new CheckBox { [ShownWords.ContentProperty] = PackagesWords.Enabled, IsChecked = feed is null || !feed.DisabledHere };
        insecure = new CheckBox { [ShownWords.ContentProperty] = PackagesWords.AllowInsecure, IsChecked = feed?.AllowInsecure == true };
        problem = new TextBlock { TextWrapping = TextWrapping.Wrap, IsVisible = false };
        problem.Classes.Add(StyleClasses.Error);

        StackPanel fields = new()
        {
            Spacing = Gaps.Normal,
            Children =
            {
                FormRows.Of(PackagesWords.FeedName, name),
                FormRows.Of(PackagesWords.FeedUrl, url),
                FormRows.Of(PackagesWords.FeedUser, user),
                FormRows.Of(PackagesWords.FeedPassword, password),
                FormRows.Of(null, enabled),
                FormRows.Of(null, insecure),
            },
        };

        TextBlock saved = new()
        {
            Classes = { StyleClasses.Muted, StyleClasses.Caption },
            TextWrapping = TextWrapping.Wrap,
            [ShownWords.TextProperty] = OperatingSystem.IsWindows() ? PackagesWords.CredentialsTo(Words.Verbatim(RecentRow.Home(file.Path)))
                : PackagesWords.CredentialsClear(Words.Verbatim(RecentRow.Home(file.Path))),
        };

        Button ok = DialogFooter.Default();
        ok.Click += (_, _) => Accept();
        Content = DialogFooter.Page(new StackPanel
        {
            [DialogFooter.InsetProperty] = true,
            Spacing = FormRows.Between,
            Children =
            {
                fields,
                saved,
                problem,
            },
        }, DialogFooter.OkCancel(ok, () => Close(false)));
        Opened += (_, _) => Dispatcher.UIThread.Post(() => (feed is null ? url : name).Focus(), DispatcherPriority.Loaded);
    }

    /// <summary>The feed as the dialog left it, once OK took it.</summary>
    public FeedEdit? Result { get; private set; }

    /// <summary>Why OK did not close it, or null.</summary>
    public string? Problem => problem.IsVisible ? problem.Text : null;

    public string FeedName
    {
        get => name.Text ?? string.Empty;
        set => ShownWords.Set(name, TextBox.TextProperty, Words.Verbatim(value));
    }

    public string Url
    {
        get => url.Text ?? string.Empty;
        set => url.Text = value;
    }

    public string User
    {
        get => user.Text ?? string.Empty;
        set => user.Text = value;
    }

    public string Password
    {
        set => password.Text = value;
    }

    public bool FeedEnabled
    {
        get => enabled.IsChecked == true;
        set => enabled.IsChecked = value;
    }

    public bool AllowInsecure
    {
        get => insecure.IsChecked == true;
        set => insecure.IsChecked = value;
    }

    /// <summary>OK: the feed, unless its name or URL will not do.</summary>
    public void Accept()
    {
        string chosen = FeedName.Trim();
        Words? why = chosen.Length == 0 ? PackagesWords.FeedNeedsName
            : Url.Trim().Length == 0 ? PackagesWords.FeedNeedsUrl
            : file.Feeds.Any(f => f.Name.Equals(chosen, StringComparison.OrdinalIgnoreCase) && !f.Name.Equals(feed?.Name, StringComparison.OrdinalIgnoreCase))
                ? PackagesWords.FeedNamedAlready(Words.Verbatim(Path.GetFileName(file.Path)), Words.Verbatim(chosen))
            // NuGet refuses to read a file whose credentials name a user without a password.
            : User.Trim().Length > 0 && password.Text is not { Length: > 0 } && feed?.HasPassword != true ? PackagesWords.UserNeedsPassword
            : null;
        if (why is not null)
        {
            ShownWords.Set(problem, TextBlock.TextProperty, why);
            problem.IsVisible = true;
            return;
        }
        Result = new FeedEdit(chosen, Url.Trim(), FeedEnabled, AllowInsecure, User.Trim().Length == 0 ? null : User.Trim(), password.Text is { Length: > 0 } secret ? secret : null);
        Close(true);
    }
}
