using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>Clone Repository: a repository's URL and the folder to clone it into, git's progress while it clones,
/// and why it could not when it fails, the URL left to correct. Cancel while it clones stops git and removes what it had
/// made; a clone that succeeds closes the dialog with the folder it made in <see cref="Cloned"/>.</summary>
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

    /// <param name="folder">The folder offered to clone into.</param>
    public CloneDialog(string folder)
    {
        FormRows.Scope(this);
        this[ShownWords.TitleProperty] = VcsWords.CloneTitle;
        Width = DialogWidths.Form;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        url = new TextBox { [ShownWords.PlaceholderTextProperty] = VcsWords.CloneUrlHint };
        parent = new TextBox { Text = folder };
        TypedText.Hear(url, ShowDestination);
        TypedText.Hear(parent, ShowDestination);
        folderRow = BrowseRow.Of(parent, BrowseAsync);
        into = FormRows.Note(path: true);
        bar = new ProgressBar { IsIndeterminate = true, Minimum = 0, Maximum = 100 };
        progress = new TextBlock { Classes = { StyleClasses.Muted, StyleClasses.Caption }, TextTrimming = TextTrimming.CharacterEllipsis };
        working = new StackPanel { Spacing = Gaps.Small, IsVisible = false, Children = { bar, progress } };
        problem = new TextBlock { TextWrapping = TextWrapping.Wrap, IsVisible = false };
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

        Content = DialogFooter.Page(new StackPanel
        {
            [DialogFooter.InsetProperty] = true,
            Spacing = Gaps.Group,
            Children =
            {
                fields,
                working,
                problem,
            },
        }, DialogFooter.OkCancel(clone, Cancel));
        ShowDestination();
        Opened += (_, _) => Dispatcher.UIThread.Post(() => url.Focus(), DispatcherPriority.Loaded);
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
            Fail(refused);
            return;
        }
        string destination = Destination!;
        bool existed = Directory.Exists(destination);
        using CancellationTokenSource cancel = new();
        cloning = cancel;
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
            Fail(VcsWords.CouldNotClone(Words.Verbatim(Said(result))));
        }
        catch (OperationCanceledException)
        {
            // Stopped: git is ended, and what it made goes.
            await RemoveAsync(destination, existed);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The folder to clone into could not be made.
            Fail(VcsWords.CouldNotClone(Words.Verbatim(error.Message)));
        }
        finally
        {
            cloning = null;
            Busy(false, null);
        }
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

    private Words? WhyNot()
    {
        if (Url.Trim().Length == 0)
        {
            return VcsWords.UrlNeeded;
        }
        if (Folder.Trim().Length == 0)
        {
            return VcsWords.DirectoryNeeded;
        }
        if (Destination is not { } destination)
        {
            return VcsWords.NamesNoRepository(Words.Verbatim(Url.Trim()));
        }
        // Git on Windows says a missing folder "does not appear to be a git repository", which hides the plain reason.
        if (Path.IsPathFullyQualified(Url.Trim()) && !Directory.Exists(Url.Trim()) && !File.Exists(Url.Trim()))
        {
            return VcsWords.DoesNotExist(Words.Verbatim(Url.Trim()));
        }
        if (File.Exists(destination))
        {
            return VcsWords.IsAFile(Words.Verbatim(destination));
        }
        return Directory.Exists(destination) && Directory.EnumerateFileSystemEntries(destination).Any()
            ? VcsWords.ExistsNotEmpty(Words.Verbatim(destination))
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

    private void ShowDestination()
    {
        into[ShownWords.TextProperty] = Destination is { } destination ? VcsWords.ClonesInto(Words.Verbatim(destination)) : Words.Verbatim(string.Empty);
    }

    private void Fail(Words? why)
    {
        problem[ShownWords.TextProperty] = why;
        problem.IsVisible = why is not null;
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
    /// writes its objects read-only, which Windows will not delete as they are.</summary>
    private static Task RemoveAsync(string destination, bool existed) => BackgroundWork.Run(() =>
    {
        try
        {
            if (!Directory.Exists(destination))
            {
                return true;
            }
            foreach (string file in Directory.EnumerateFiles(destination, "*", SearchOption.AllDirectories))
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
        IReadOnlyList<IStorageFolder> picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = VcsWords.DirectoryToCloneInto.Shown });
        if (picked.Count == 1 && picked[0].TryGetLocalPath() is { } path)
        {
            Folder = path;
        }
    }
}
