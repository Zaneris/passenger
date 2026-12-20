using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>A commit's words, as every list of commits shows them (the Git log's, those a push sends, a rebase's steps and
/// the history it makes): its short hash muted in the code's font, its subject cut with an ellipsis and naming its row, a
/// merge's muted as it mostly says only what it brought in, its author and when it was made muted. Each list lays the parts
/// it shows in its own row, beside its own (the log's graph and refs, a rebase's step), and shows another commit in place.</summary>
public sealed class ShownCommit
{
    public TextBlock Hash { get; } = Muted(StyleClasses.Code);

    public TextBlock Subject { get; } = ReusedRows.Names(new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });

    public TextBlock Author { get; } = Muted();

    public TextBlock Date { get; } = Muted();

    /// <summary>Shows a commit's hash, subject, author and when it was made, a merge's subject muted.</summary>
    public void Show(CommitInfo commit)
    {
        Hash.Text = commit.Short;
        ShowSubject(commit.Subject, muted: commit.Parents.Count > 1);
        Author.Text = commit.Author;
        ShownWords.Set(Date, TextBlock.TextProperty, Moments.Words(commit.Time, MomentParts.Recent));
    }

    /// <summary>Shows a subject of a commit not yet made (one a rebase makes), muted where its list says so.</summary>
    public void ShowSubject(string subject, bool muted)
    {
        Subject.Text = subject;
        Subject.Classes.Set(StyleClasses.Muted, muted);
    }

    private static TextBlock Muted(params string[] classes)
    {
        TextBlock block = new() { Classes = { StyleClasses.Muted }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(Gaps.Normal, 0) };
        block.Classes.AddRange(classes);
        return block;
    }
}
