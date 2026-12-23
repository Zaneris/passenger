using Avalonia.Controls;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Vcs;

/// <summary>What stands in a diff's place while it has none to show: while its versions are read, or where there are no
/// lines to compare (a binary file, a version git could not read), saying so under the file's name. While it waits it stays
/// blank for <see cref="Moment"/>, so a diff that comes at once comes with nothing flashing before it. It takes the keys,
/// which the diff takes over as it comes.</summary>
public sealed class DiffNotice : DockPanel
{
    /// <summary>How long a diff is waited for before its place says so.</summary>
    public static readonly TimeSpan Moment = TimeSpan.FromMilliseconds(200);

    private readonly Border bar;
    private readonly EmptyState words;

    /// <param name="name">The file compared, as a diff's bar names it.</param>
    /// <param name="after">How long it stays blank first; none where what it says is all there will be.</param>
    public DiffNotice(Words name, Words said, TimeSpan after = default)
    {
        Focusable = true;
        Said = said;
        ShownWords.SetName(this, said);
        bar = DiffLines.Bar(name);
        words = new EmptyState(said);
        Children.Add(bar);
        Children.Add(words);
        if (after <= TimeSpan.Zero)
        {
            AttachedToVisualTree += (_, _) => Tell();
            return;
        }
        Show(false);
        Debounce blank = new(after, () =>
        {
            Show(true);
            Tell();
            return Task.CompletedTask;
        }, unheld: "what it waits for is held itself");
        AttachedToVisualTree += (_, _) => blank.Restart();
        DetachedFromVisualTree += (_, _) => blank.Stop();
    }

    /// <summary>What it says, or will once it is no longer blank.</summary>
    public Words Said { get; }

    /// <summary>Whether its words are shown.</summary>
    public bool Says => words.IsVisible;

    private void Show(bool shown)
    {
        bar.IsVisible = shown;
        words.IsVisible = shown;
    }

    private void Tell() => Announcer.Of(TopLevel.GetTopLevel(this))?.TellOnceStood(() => IsEffectivelyVisible ? Said : null, this);
}
