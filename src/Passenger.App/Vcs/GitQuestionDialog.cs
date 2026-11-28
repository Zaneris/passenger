using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>What git asks while it reaches a remote or signs a commit, put to the person: a login (its user and password
/// together, the password given as git asks for it next), a password or a key's passphrase typed unseen, whether to trust
/// a host, or git's own question. Asked for an agent's call, it says so, and that the answer goes to git alone. OK closes it with
/// <see cref="Answer"/>; Cancel, Escape or a close, with none.</summary>
public sealed class GitQuestionDialog : IdeWindow
{
    private readonly GitQuestion question;
    private readonly TextBox? user;
    private readonly TextBox? secret;

    /// <param name="agent">The agent whose call git asks for, or null for the person's own action.</param>
    public GitQuestionDialog(GitQuestion question, string? agent)
    {
        FormRows.Scope(this);
        this.question = question;
        bool yesNo = question.Kind == GitQuestionKind.YesNo;
        if (question.Kind == GitQuestionKind.User)
        {
            user = new TextBox { Name = "GitUser" };
        }
        if (!yesNo)
        {
            secret = new TextBox { Name = "GitSecret", PasswordChar = '•' };
        }
        StackPanel fields = new() { Spacing = FormRows.Between };
        if (user is not null)
        {
            fields.Children.Add(FormRows.Of(VcsWords.UserLabel, user));
        }
        if (secret is not null)
        {
            fields.Children.Add(FormRows.Of(question.Kind switch
            {
                GitQuestionKind.Passphrase => VcsWords.PassphraseLabel,
                GitQuestionKind.Other => VcsWords.AnswerLabel,
                _ => VcsWords.PasswordLabel,
            }, secret));
        }

        Button ok = new() { [ShownWords.ContentProperty] = yesNo ? VcsWords.AskYes : question.Kind == GitQuestionKind.User ? VcsWords.SignIn : SharedWords.Ok, IsDefault = agent is null, Classes = { StyleClasses.Primary } };
        Button cancel = DialogFooter.Cancel(Decline, yesNo ? VcsWords.AskNo : SharedWords.Cancel);
        ok.Click += (_, _) => Accept();
        List<Control> paragraphs = [DialogFooter.Paragraph(Said(question))];
        if (fields.Children.Count > 0)
        {
            paragraphs.Add(fields);
        }
        TextBlock kept = new()
        {
            Classes = { StyleClasses.Muted, StyleClasses.Caption },
            TextWrapping = TextWrapping.Wrap,
            Text = (agent is null ? string.Empty : VcsWords.AskedForAgent(Words.Verbatim(agent)).Shown)
                + (yesNo ? VcsWords.KnownHostsKept : question.Signs ? VcsWords.GivenToSign(Words.Verbatim(question.SignsWith)) : VcsWords.GivenToGit).Shown,
        };
        paragraphs.Add(kept);
        DialogFooter.Question(this, Titled(question), paragraphs, DialogFooter.Of(ok, cancel));
        Opened += (_, _) => Dispatcher.UIThread.Post(() => (user ?? secret ?? (Control)ok).Focus(), DispatcherPriority.Loaded);
    }

    /// <summary>What the person answered, once they did: null until then, and when they declined.</summary>
    public GitAnswer? Answer { get; private set; }

    /// <summary>Whether the person answered (true) or declined (false), once they did: what a question shown without
    /// waiting on it reads as it closes.</summary>
    public bool? Answered { get; private set; }

    /// <summary>The user name, where a login is asked.</summary>
    public string User
    {
        get => user?.Text ?? string.Empty;
        set => user?.Text = value;
    }

    /// <summary>OK: the answer typed (a login's user with its password), or yes; a secret typed is masked from now on
    /// wherever it would be shown.</summary>
    public void Accept()
    {
        string typed = secret?.Text ?? string.Empty;
        if (question.IsSecret || question.Kind == GitQuestionKind.User)
        {
            Containers.ContainerSecrets.Mark(typed);
        }
        Answer = question.Kind switch
        {
            GitQuestionKind.YesNo => new GitAnswer("yes"),
            GitQuestionKind.User => new GitAnswer(User.Trim(), typed),
            _ => new GitAnswer(typed),
        };
        Answered = true;
        Close(true);
    }

    /// <summary>Cancel, or No to a yes-or-no question, which git is given as its answer.</summary>
    public void Decline()
    {
        Answer = question.Kind == GitQuestionKind.YesNo ? new GitAnswer("no") : null;
        Answered = false;
        Close(false);
    }

    private static Words Titled(GitQuestion question) => question.Kind switch
    {
        GitQuestionKind.User => VcsWords.SignInTo(question.Place),
        GitQuestionKind.Password => question.User is { } user ? VcsWords.PasswordForUser(Words.Verbatim(user), question.Place) : VcsWords.PasswordFor(question.Place),
        GitQuestionKind.Passphrase => VcsWords.PassphraseFor(question.Place),
        GitQuestionKind.YesNo => VcsWords.TrustPlace(question.Place),
        _ => VcsWords.GitAsks,
    };

    private static Words Said(GitQuestion question)
    {
        Words about = Words.Verbatim(question.About ?? string.Empty);
        return question.Kind switch
        {
            GitQuestionKind.User => VcsWords.NeedsLogin(about),
            GitQuestionKind.Password => question.User is { } user ? VcsWords.NeedsPasswordOf(Words.Verbatim(user), about) : VcsWords.NeedsPassword(about),
            GitQuestionKind.Passphrase when question.Signs => VcsWords.SigningNeedsPassphrase(about),
            GitQuestionKind.Passphrase => VcsWords.SshNeedsPassphrase(about),
            _ => Words.Verbatim(question.Prompt.Trim()),
        };
    }
}
