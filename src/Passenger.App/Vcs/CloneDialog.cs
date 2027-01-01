using System.Globalization;
using System.IO.Enumeration;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>Clone Repository: a repository's URL and the folder to clone it into, git's progress while it clones,
/// and why it could not when it fails, beside the buttons until the field it is of, given the keys, changes. Cancel while
/// it clones stops git and removes what it had made; a clone that succeeds closes the dialog with the folder it made in
/// <see cref="Cloned"/>.</summary>
public sealed partial class CloneDialog : IdeWindow
{
    private readonly TextBox url;
    private readonly TextBox parent;
    private readonly TextBlock into;
    private readonly ProgressBar bar;
    private readonly TextBlock progress;
    private readonly TextBlock problem;
    private readonly Button clone;
    private readonly BrowseRow folderRow;
    private readonly StackPanel working;
    private CancellationTokenSource? cloning;

    /// <summary>The field the problem shown is of; null while either may be what is wrong.</summary>
    private TextBox? wrong;

    /// <param name="folder">The folder offered to clone into.</param>
    public CloneDialog(string folder)
    {
        FormRows.Scope(this);
        this[ShownWords.TitleProperty] = VcsWords.CloneTitle;
        DialogWidths.Fix(this, DialogWidths.Form);

        url = new TextBox { [ShownWords.PlaceholderTextProperty] = VcsWords.CloneUrlHint };
        parent = new TextBox { Text = folder };
        TypedText.Hear(url, () => Changed(url));
        TypedText.Hear(parent, () => Changed(parent));
        folderRow = BrowseRow.Of(parent, BrowseAsync);
        into = FormRows.Note(path: true);
        bar = new ProgressBar { IsIndeterminate = true, Minimum = 0, Maximum = 100 };
        progress = new TextBlock { Classes = { StyleClasses.Muted, StyleClasses.Caption }, TextTrimming = TextTrimming.CharacterEllipsis };
        working = new StackPanel { Spacing = Gaps.Small, IsVisible = false, VerticalAlignment = VerticalAlignment.Center, Children = { bar, progress } };
        problem = new WrappingWords { IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
        problem.Classes.Add(StyleClasses.Error);

        clone = DialogFooter.Default(VcsWords.CloneButton);
        clone.Click += (_, _) => IdeErrors.Observe(CloneAsync());
        Closing += (_, _) => cloning?.Cancel();

        StackPanel fields = new()
        {
            Spacing = FormRows.Between,
            Children =
            {
                FormRows.Of(VcsWords.UrlLabel, url),
                FormRows.Of(VcsWords.DirectoryLabel, folderRow, [into]),
            },
        };

        // Beside the buttons, where there is room for either from the start, so neither moves what the pointer is on.
        Content = DialogFooter.Page(new Border { [DialogFooter.InsetProperty] = true, Child = fields },
            DialogFooter.OkCancel(clone, Cancel, new Panel { Children = { problem, working } }));
        ShowDestination();
        FirstKeys = url;
    }

    public string Url
    {
        get => url.Text ?? string.Empty;
        set => url.Text = value;
    }

    /// <summary>The folder the repository is cloned into a folder of its own in.</summary>
    public string Folder
    {
        get => parent.Text ?? string.Empty;
        set => parent.Text = value;
    }

    /// <summary>Where the repository goes: a folder named as it is, in <see cref="Folder"/>; null until both say.</summary>
    public string? Destination =>
        RepositoryName(Url) is { } name && Folder.Trim() is { Length: > 0 } folder ? Path.Combine(Path.GetFullPath(folder), name) : null;

    /// <summary>Why the last clone could not be made, or null.</summary>
    public string? Problem => problem.IsVisible ? problem.Text : null;

    /// <summary>What git said last of its progress.</summary>
    public string? Progress => progress.Text;

    public bool IsCloning => cloning is not null;

    /// <summary>The folder cloned into, canonical, once the clone is made; null until then, and when given up.</summary>
    public string? Cloned { get; private set; }

    /// <summary>The name git gives the folder of a repository cloned from a URL: its last part, without .git.</summary>
    public static string? RepositoryName(string url)
    {
        string trimmed = url.Trim().TrimEnd('/', '\\');
        if (trimmed.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^4].TrimEnd('/', '\\');
        }
        string name = trimmed[(trimmed.LastIndexOfAny(['/', '\\', ':']) + 1)..];
        return name is "" or "." or ".." ? null : name;
    }

    /// <summary>Clones, as the Clone button does: the dialog closes once the clone is made, or says why it was not.</summary>
    public async Task CloneAsync()
    {
        if (cloning is not null)
        {
            return;
        }
        if (WhyNot() is { } refused)
        {
            Fail(refused.Why, refused.Of);
            return;
        }
        string destination = Destination!;
        bool existed = Directory.Exists(destination);
        using CancellationTokenSource cancel = new();
        cloning = cancel;
        Words? failed = null;
        Fail(null);
        Busy(true, VcsWords.CloningInto(Words.Verbatim(destination)));
        try
        {
            GitResult result = await Git.CloneAsync(Url.Trim(), destination, UiThread.Marshal<string>(ShowProgress), cancel.Token,
                VcsController.AskerOf((question, stop) => UiThread.InvokeAsync(() => AskAsync(question, stop))));
            if (result.Succeeded)
            {
                Cloned = PathNames.Canonical(destination);
                cloning = null;
                Close(Cloned);
                return;
            }
            failed = VcsWords.CouldNotClone(Words.Verbatim(Said(result)));
        }
        catch (OperationCanceledException)
        {
            // Stopped: git is ended, and what it made goes.
            await RemoveAsync(destination, existed);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The folder to clone into could not be made.
            failed = VcsWords.CouldNotClone(RefusedException.Of(error));
        }
        finally
        {
            cloning = null;
            Busy(false, null);
        }
        // Once its fields take the keys again.
        Fail(failed);
    }

    /// <summary>The question git asked last while it cloned, while the dialog asks it; null once answered.</summary>
    public GitQuestionDialog? Question { get; private set; }

    /// <summary>What git asks while it clones (a login), put to the person over the dialog; Cancel takes it away.</summary>
    private async Task<GitAnswer> AskAsync(GitQuestion question, CancellationToken stop)
    {
        GitQuestionDialog dialog = new(question, agent: null);
        Question = dialog;
        using CancellationTokenRegistration closing = stop.Register(() => UiThread.Post(() =>
        {
            if (dialog.IsVisible)
            {
                dialog.Close();
            }
        }));
        try
        {
            await dialog.ShowDialog(this);
        }
        finally
        {
            Question = null;
        }
        return dialog.Answer is { Text: not null } answer ? answer : GitAnswer.No(VcsWords.AskCancelled(question.Asks));
    }

    /// <summary>Cancel: stops a clone under way and removes what it made, and closes the dialog.</summary>
    public void Cancel()
    {
        cloning?.Cancel();
        Close(null);
    }

    /// <summary>Why nothing can be cloned as the fields stand, and the field to put right, null for either.</summary>
    private (Words Why, TextBox? Of)? WhyNot()
    {
        if (Url.Trim().Length == 0)
        {
            return (VcsWords.UrlNeeded, url);
        }
        if (Folder.Trim().Length == 0)
        {
            return (VcsWords.DirectoryNeeded, parent);
        }
        if (Destination is not { } destination)
        {
            return (VcsWords.NamesNoRepository(Words.Verbatim(Url.Trim())), url);
        }
        // Git on Windows says a missing folder "does not appear to be a git repository", which hides the plain reason.
        if (Path.IsPathFullyQualified(Url.Trim()) && !Directory.Exists(Url.Trim()) && !File.Exists(Url.Trim()))
        {
            return (VcsWords.DoesNotExist(Words.Verbatim(Url.Trim())), url);
        }
        if (File.Exists(destination))
        {
            return (VcsWords.IsAFile(Words.Verbatim(destination)), null);
        }
        return Directory.Exists(destination) && Directory.EnumerateFileSystemEntries(destination).Any()
            ? (VcsWords.ExistsNotEmpty(Words.Verbatim(destination)), null)
            : null;
    }

    /// <summary>What git said of why it failed: its fatal and error lines on, without their prefixes.</summary>
    private static string Said(GitResult result)
    {
        if (result.Unanswered is { } why)
        {
            return why;
        }
        string[] lines = Containers.ContainerSecrets.InSaid(result.Error).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        int first = Array.FindIndex(lines, l => l.StartsWith("fatal:", StringComparison.Ordinal) || l.StartsWith("error:", StringComparison.Ordinal));
        if (first < 0)
        {
            return result.Message;
        }
        return string.Join(' ', lines[first..].Select(l => Prefix().Replace(l, string.Empty)));
    }

    [GeneratedRegex("^(fatal|error): ")]
    private static partial Regex Prefix();

    [GeneratedRegex(@"(\d{1,3})%")]
    private static partial Regex Percent();

    private void ShowProgress(string line)
    {
        if (cloning is null)
        {
            return;
        }
        ShownWords.Set(progress, TextBlock.TextProperty, Words.Verbatim(line));
        if (Percent().Match(line) is { Success: true } percent)
        {
            bar.IsIndeterminate = false;
            bar.Value = int.Parse(percent.Groups[1].Value, CultureInfo.InvariantCulture);
        }
    }

    /// <summary>A field typed in: where the clone goes said again, and the problem gone if it was of this field.</summary>
    private void Changed(TextBox field)
    {
        ShowDestination();
        if (cloning is null && (wrong is null || wrong == field))
        {
            Fail(null);
        }
    }

    private void ShowDestination()
    {
        into[ShownWords.TextProperty] = Destination is { } destination ? VcsWords.ClonesInto(Words.Verbatim(destination)) : Words.Verbatim(string.Empty);
    }

    /// <summary>Says a problem, null for none, and gives the keys to the field it is <paramref name="of"/>, else to the URL's.</summary>
    private void Fail(Words? why, TextBox? of = null)
    {
        problem[ShownWords.TextProperty] = why;
        problem.IsVisible = why is not null;
        wrong = of;
        if (why is not null)
        {
            (of ?? url).Focus();
        }
    }

    private void Busy(bool busy, Words? saying)
    {
        working.IsVisible = busy;
        ShownWords.Set(progress, TextBlock.TextProperty, saying);
        bar.IsIndeterminate = true;
        url.IsEnabled = !busy;
        parent.IsEnabled = !busy;
        folderRow.Browse.IsEnabled = !busy;
        clone.IsEnabled = !busy;
    }

    /// <summary>What a clone stopped part way made: the folder, or what it put in one that was there and empty. Git
    /// writes its objects read-only, which Windows will not delete as they are. No link the clone holds is followed.</summary>
    public static Task RemoveAsync(string destination, bool existed) => BackgroundWork.Run(() =>
    {
        try
        {
            if (!Directory.Exists(destination))
            {
                return true;
            }
            FileSystemEnumerable<string> own = new(destination, (ref FileSystemEntry entry) => entry.ToFullPath(), new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 })
            {
                ShouldIncludePredicate = (ref FileSystemEntry entry) => !entry.IsDirectory && !FileLinks.Is(ref entry),
                ShouldRecursePredicate = (ref FileSystemEntry entry) => !FileLinks.Is(ref entry),
            };
            foreach (string file in own)
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
            if (!existed)
            {
                Directory.Delete(destination, recursive: true);
                return true;
            }
            foreach (string entry in Directory.EnumerateFileSystemEntries(destination))
            {
                if (Directory.Exists(entry))
                {
                    Directory.Delete(entry, recursive: true);
                }
                else
                {
                    File.Delete(entry);
                }
            }
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"A clone stopped part way left {destination}: {error.Message}");
            return false;
        }
    });

    private async Task BrowseAsync()
    {
        if (await Pickers.FolderAsync(this, VcsWords.DirectoryToCloneInto) is { } path)
        {
            Folder = path;
        }
    }
}
