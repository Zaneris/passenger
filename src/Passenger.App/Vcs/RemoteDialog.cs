using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>What Add Remote… and Edit Remote… open on: the remote edited (null for a new one), the other remotes' names,
/// how many of its branches this repository holds and which local branches track it, and why nothing can be fetched here
/// (a folder not trusted), if so.</summary>
public sealed record RemoteStart(RemoteInfo? Editing, IReadOnlyList<string> Others, IReadOnlyList<string> Branches, IReadOnlyList<string> Tracking, Words? WhyNotFetch);

/// <summary>Add Remote… and Edit Remote…: a remote's name and URL, and for a new one whether its branches are fetched at
/// once; under them what it will do before anything runs, in words and in git's. A URL that holds a password or token is
/// shown masked, and kept as it is until the person types another. Add Remote (Save Remote) closes it with the plan,
/// greyed with why while git would refuse it.</summary>
public sealed class RemoteDialog : IdeWindow
{
    private readonly RemoteStart start;
    private readonly TextBox name;
    private readonly TextBox url;
    private readonly TextBlock urlNote = FormRows.Note();
    private readonly FormDropDown then;
    private readonly StackPanel said = new() { Spacing = Gaps.Tight };
    private readonly TextBlock gitWords = new() { Classes = { StyleClasses.Code, StyleClasses.Muted }, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock problem = new() { Classes = { StyleClasses.Error }, TextWrapping = TextWrapping.Wrap };

    /// <summary>The URL as the box first showed it: masked where it holds a secret, which keeps the URL as it is.</summary>
    private readonly string shownUrl;
    private bool touched;

    public RemoteDialog(RemoteStart start)
    {
        this.start = start;
        FormRows.Scope(this);
        Words title = start.Editing is null ? VcsWords.AddRemoteTitle : VcsWords.EditRemoteTitle;
        this[ShownWords.TitleProperty] = title;
        Width = DialogWidths.Form;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        shownUrl = start.Editing is { } editing ? VcsController.UrlShown(editing.Url) : string.Empty;
        name = new TextBox { Text = start.Editing?.Name ?? (start.Others.Contains(DefaultRemote, StringComparer.Ordinal) ? string.Empty : DefaultRemote), PlaceholderText = DefaultRemote };
        url = new TextBox { Text = shownUrl, [ShownWords.PlaceholderTextProperty] = VcsWords.RemoteUrlHint };
        urlNote[ShownWords.TextProperty] = shownUrl != start.Editing?.Url && start.Editing is not null ? VcsWords.UrlMasked : null;
        TypedText.Hear(name, Typed);
        TypedText.Hear(url, Typed);
        then = new FormDropDown { ItemsSource = (string[])[VcsWords.FetchNow.Shown, VcsWords.LeaveUnfetched.Shown], SelectedIndex = start.WhyNotFetch is null ? 0 : 1 };
        ToolButtons.Grey(then, start.WhyNotFetch);
        then.SelectionChanged += (_, _) => Lay();
        StackPanel fields = new()
        {
            Spacing = FormRows.Between,
            Children = { FormRows.Of(VcsWords.NameLabel, name), FormRows.Of(VcsWords.UrlLabel, url, [urlNote]) },
        };
        if (start.Editing is null)
        {
            fields.Children.Add(FormRows.Of(VcsWords.ThenLabel, then));
        }
        StackPanel preview = new()
        {
            Spacing = Gaps.Tight,
            Children =
            {
                new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = VcsWords.WhatItDoes },
                new Border { Classes = { StyleClasses.Framed }, Padding = new Thickness(Gaps.Normal), Child = new StackPanel { Spacing = Gaps.Normal, Children = { said, gitWords } } },
            },
        };
        SaveButton = DialogFooter.Default(start.Editing is null ? VcsWords.AddRemoteTitle : VcsWords.SaveRemote);
        SaveButton.Click += (_, _) => Save();
        Content = DialogFooter.Headed(title,
            new TextBlock
            {
                Classes = { StyleClasses.Muted },
                TextWrapping = TextWrapping.Wrap,
                [ShownWords.TextProperty] = VcsWords.RemoteAbout,
            },
            new StackPanel { Spacing = Gaps.Group, Children = { fields, preview } },
            DialogFooter.OkCancel(SaveButton, () => Close(null), problem));
        Lay();
        Opened += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            TextBox first = start.Editing is null && name.Text!.Length > 0 ? url : name;
            first.Focus();
            first.SelectAll();
        }, DispatcherPriority.Loaded);
    }

    /// <summary>The name git gives a repository's first remote, offered for the first one added.</summary>
    private const string DefaultRemote = "origin";

    public Button SaveButton { get; }

    public TextBox NameBox => name;

    public TextBox UrlBox => url;

    /// <summary>Fetch its branches now, or leave it until fetched: a new remote's.</summary>
    public ComboBox ThenBox => then;

    /// <summary>What it will do, a sentence each, as the preview says it.</summary>
    public IReadOnlyList<string> WhatItDoes => [.. said.Children.OfType<TextBlock>().Select(t => t.Text ?? string.Empty)];

    /// <summary>What it does in git's words, a URL's secret masked.</summary>
    public string GitWords => gitWords.Text ?? string.Empty;

    /// <summary>Why it will not save, once the person has had a hand in it; empty while it will.</summary>
    public string Problem => problem.Text ?? string.Empty;

    /// <summary>The plan it closed with; null until then, and when given up.</summary>
    public RemotePlan? Plan { get; private set; }

    /// <summary>Add Remote or Save Remote: the plan taken where git would carry it out, else why not said.</summary>
    public void Save()
    {
        touched = true;
        if (Planned() is { } plan)
        {
            Plan = plan;
            Close(plan);
        }
    }

    private string RemoteName => (name.Text ?? string.Empty).Trim();

    /// <summary>The URL planned: the one the remote has while the box shows it masked, else what is typed.</summary>
    private string Url => start.Editing is { } editing && url.Text == shownUrl ? editing.Url : (url.Text ?? string.Empty).Trim();

    private bool Fetches => start.Editing is null && then.SelectedIndex == 0 && start.WhyNotFetch is null;

    private void Typed()
    {
        touched = true;
        Lay();
    }

    /// <summary>The plan as the dialog stands where git would carry it out; null, with why said, where not.</summary>
    private RemotePlan? Planned()
    {
        Words? why = WhyNot();
        problem[ShownWords.TextProperty] = touched ? why : null;
        SaveButton.IsEnabled = why is null;
        return why is null ? new RemotePlan(start.Editing?.Name, RemoteName, Url, Fetches) : null;
    }

    private Words? WhyNot()
    {
        IReadOnlyList<string> others = [.. start.Others.Where(o => o != start.Editing?.Name)];
        if ((Remotes.WhyNot(RemoteName, others) ?? Remotes.WhyNotUrl(Url)) is { } refused)
        {
            return refused;
        }
        return start.Editing is { } editing && editing.Name == RemoteName && editing.Url == Url ? VcsWords.ChangeNameOrUrl : null;
    }

    /// <summary>What it will do said again, in words and in git's.</summary>
    private void Lay()
    {
        RemotePlan? plan = Planned();
        said.Children.Clear();
        foreach (Words sentence in Sentences(plan))
        {
            said.Children.Add(new TextBlock { [ShownWords.TextProperty] = sentence, TextWrapping = TextWrapping.Wrap });
        }
        gitWords.Text = plan is null ? null : GitSaid(plan);
        gitWords.IsVisible = plan is not null;
    }

    /// <summary>The preview's sentences: what is added or changed, what comes of it here, and what the remote keeps.</summary>
    private IEnumerable<Words> Sentences(RemotePlan? plan)
    {
        if (plan is null)
        {
            yield return start.Editing is null ? VcsWords.NameRemoteAndUrl : VcsWords.NothingYet;
            yield break;
        }
        Words shown = Words.Verbatim(VcsController.UrlShown(plan.Url));
        if (start.Editing is not { } editing)
        {
            yield return VcsWords.AddsRemote(Words.Verbatim(plan.Name), shown);
            yield return plan.Fetch ? VcsWords.FetchesNow(Words.Verbatim(plan.Name)) : VcsWords.FetchesNothingYet;
            yield break;
        }
        if (plan.Name != editing.Name)
        {
            yield return VcsWords.RenamesRemote(editing.Name, plan.Name, start.Branches.Count, start.Tracking.Count, Plural.Listed(Words.Names(start.Tracking)));
        }
        if (plan.Url != editing.Url)
        {
            yield return VcsWords.FetchesFromNow(shown, Words.Verbatim(VcsController.UrlShown(editing.Url)));
        }
        yield return VcsWords.RemoteKept;
    }

    /// <summary>The plan in git's own words, a URL's secret masked.</summary>
    [VerbatimWords("git's command line, as a shell takes it")]
    private string GitSaid(RemotePlan plan)
    {
        string shown = VcsController.UrlShown(plan.Url);
        if (plan.Was is null)
        {
            return plan.Fetch ? $"git remote add {plan.Name} {shown}\ngit fetch {plan.Name}" : $"git remote add {plan.Name} {shown}";
        }
        List<string> lines = [];
        if (plan.Name != plan.Was)
        {
            lines.Add($"git remote rename {plan.Was} {plan.Name}");
        }
        if (plan.Url != start.Editing!.Url)
        {
            lines.Add($"git remote set-url {plan.Name} {shown}");
        }
        return string.Join('\n', lines);
    }
}
