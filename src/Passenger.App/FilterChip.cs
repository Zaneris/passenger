using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.Core;

namespace Passenger.App;

/// <summary>A filter in force, shown as a chip beside what it narrows (the branch the Git log is narrowed to, the shortcut
/// the Keymap page is): its words on the chosen ground and an × that clears it, named by what it clears, the words ending in
/// an ellipsis where the chip has less room than they take, whole in their tip. Hidden while no filter is in force.</summary>
public sealed class FilterChip : Border
{
    private readonly TextBlock words = new() { Classes = { StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center };

    /// <param name="clears">What the × is named and tipped (Clear Branch Filter).</param>
    public FilterChip(Words clears)
    {
        Classes.Add(StyleClasses.Chip);
        IsVisible = false;
        VerticalAlignment = VerticalAlignment.Center;
        Clear = ToolButtons.Small(IconKeys.Close, clears, () => Cleared?.Invoke(this, EventArgs.Empty));
        Child = new ShrinkingRow { Spacing = Gaps.Small, Children = { words, Clear } };
    }

    /// <summary>Styled as the Border it is.</summary>
    protected override Type StyleKeyOverride => typeof(Border);

    /// <summary>The × was pressed: the filter is to go.</summary>
    public event EventHandler? Cleared;

    /// <summary>The × that clears the filter.</summary>
    public Button Clear { get; }

    /// <summary>What the filter is, shown while it is in force; null hides the chip.</summary>
    public Words? Words
    {
        get => Editor.ShownWords.Of(words, TextBlock.TextProperty);
        set
        {
            Editor.ShownWords.Set(words, TextBlock.TextProperty, value);
            IsVisible = value is not null;
        }
    }
}
