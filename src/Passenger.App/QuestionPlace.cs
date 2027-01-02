using Avalonia.Controls;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>Where a question Passenger asks of its own accord (<see cref="UnpromptedQuestion"/>) stands: a banner over what
/// it is about, moving that down rather than covering it, with its Yes, its No and the way to its page in Settings. It
/// takes no keys, and no key answers it but on its own links.</summary>
public sealed class QuestionPlace
{
    private Action<bool>? answered;
    private Action? opened;

    public QuestionPlace(Banner banner)
    {
        Banner = banner;
        Settings = banner.Link(SharedWords.ShowInSettings, () => opened?.Invoke());
        No = banner.Link(null, () => Answer(false));
        Yes = banner.Link(null, () => Answer(true));
    }

    /// <summary>One over a view of its own making, wrapping its words to be read whole.</summary>
    public QuestionPlace()
        : this(Banner.Wrapping())
    {
    }

    public Banner Banner { get; }

    public Button Yes { get; }

    public Button No { get; }

    /// <summary>The way to its page in Settings, shown where it has one.</summary>
    public Button Settings { get; }

    /// <summary>What it asks; null while it asks nothing.</summary>
    public string? Asked => Banner.Said;

    /// <summary>Whether what it stands over is on screen, so a question there would be seen: a hidden tool window's is in no window.</summary>
    public bool IsInSight => Banner.IsAttachedToVisualTree() && Banner.GetVisualParent() is Control { IsEffectivelyVisible: true };

    /// <summary>Asks, <paramref name="answer"/> given the answer; <paramref name="settings"/> opens its page, null for none.</summary>
    internal void Ask(Words said, Words yes, Words no, Action<bool> answer, Action? settings)
    {
        ShownWords.Set(Yes, ContentControl.ContentProperty, yes);
        ShownWords.Set(No, ContentControl.ContentProperty, no);
        Settings.IsVisible = settings is not null;
        opened = settings;
        answered = answer;
        Banner.Say(said);
    }

    internal void Clear()
    {
        (answered, opened) = (null, null);
        Banner.Say(null);
    }

    /// <summary>Answers it as its links do.</summary>
    public void Answer(bool answer)
    {
        if (answered is not { } given)
        {
            return;
        }
        Clear();
        given(answer);
    }
}
