using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.AgentMode.Issues;

namespace Passenger.App.AgentMode;

/// <summary>The seven stages an issue goes through, a dot and words each: those behind it done, the one it is at now (in
/// the warning's colour where that stage waits for the person, its words strong), those ahead hollow.</summary>
public sealed class StageStrip : WrapPanel
{
    public StageStrip()
    {
        Orientation = Orientation.Horizontal;
        ItemSpacing = Gaps.Wide;
        LineSpacing = Gaps.Tight;
    }

    /// <summary>The stages as drawn, the one the issue is at in capitals.</summary>
    public string Said => string.Join(" › ", Children.OfType<StackPanel>().Select(s => SaidOf((TextBlock)s.Children[1])));

    private static string? SaidOf(TextBlock words) => words.Classes.Contains(StyleClasses.Strong) ? words.Text?.ToUpperInvariant() : words.Text;

    /// <summary>Shows where a state stands, its step lit as waiting for the person where <paramref name="waits"/> (else as
    /// its stage has it).</summary>
    public void Show(IssueState state, bool? waits = null)
    {
        Children.Clear();
        IssueStage? at = IssueStages.Of(state);
        for (int i = 0; i < IssueStages.All.Count; i++)
        {
            bool done = at is { } s && (i < s.At || s.Finished);
            bool now = at is { } n && i == n.At && !n.Finished;
            bool waiting = now && (waits ?? at!.Value.WaitsForPerson);
            Border dot = new() { Classes = { StyleClasses.Stage } };
            dot.Classes.Set(StyleClasses.Done, done);
            dot.Classes.Set(StyleClasses.Now, now && !waiting);
            dot.Classes.Set(StyleClasses.Waits, waiting);
            TextBlock words = new() { Classes = { StyleClasses.Caption }, Text = IssueStages.All[i], VerticalAlignment = VerticalAlignment.Center };
            words.Classes.Set(StyleClasses.Strong, now);
            words.Classes.Set(StyleClasses.Muted, !now && !done);
            Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Small, Children = { dot, words } });
        }
    }
}
