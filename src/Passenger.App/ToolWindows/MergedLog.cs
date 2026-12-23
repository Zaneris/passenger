using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Passenger.Core;

namespace Passenger.App.ToolWindows;

/// <summary>A console of several sources' lines merged, a Compose project's services' and an Aspire AppHost's resources'
/// alike: a toggle per source whose lines it shows, the editor's own Find over it (its button, and Find's keys while the
/// window has them: case, whole words, regular expressions, every match marked), and the log's own words or toggles at the
/// bar's right (a container's Timestamps). Its owner streams what the toggles choose, again as one changes.</summary>
public sealed class MergedLog : DockPanel
{
    private readonly ToolFlow bar;
    private readonly List<ToggleButton> toggles = [];
    private readonly HashSet<string> hidden = new(StringComparer.Ordinal);

    /// <param name="findName">The Find button's name.</param>
    /// <param name="own">What stands after Find at the bar's right: words give way before a toggle does, ending in an
    /// ellipsis; every toggle stays whole, on another row of the bar where the log is too narrow for one.</param>
    public MergedLog(string findName, params Control[] own)
    {
        Console = new OutputView(toolbar: false);
        Button finding = ToolButtons.Of(IconKeys.Search, ToolWindowWords.FindInLog, OpenFind);
        finding.Name = findName;
        finding.VerticalAlignment = VerticalAlignment.Center;
        foreach (TextBlock said in own.OfType<TextBlock>())
        {
            ToolFlow.SetFills(said, new ToolLayout.Fills(0, Own: true));
        }
        bar = ToolBars.Flow([ToolFlow.Spring(), finding, .. own]);
        Children.Add(ToolBars.Top(bar));
        Children.Add(Console);
    }

    /// <summary>The console the sources' lines stream into.</summary>
    public OutputView Console { get; }

    /// <summary>Find over the log, the console's own, made once the log is shown or Find asked for.</summary>
    public Editors.FindBar Find => Console.Find;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _ = Find;
    }

    /// <summary>Opens Find over the log.</summary>
    public void OpenFind() => Console.OpenFind();

    /// <summary>The sources' toggles, each on while its lines are shown.</summary>
    public IReadOnlyList<ToggleButton> Toggles => toggles;

    /// <summary>A toggle was turned: the owner streams what is shown now.</summary>
    public event EventHandler? Toggled;

    /// <summary>Whether a source's lines are shown (its toggle on).</summary>
    public bool Shows(string source) => !hidden.Contains(source);

    /// <summary>The sources offered, a toggle each (by key, in its words); one turned off before stays off unless
    /// <paramref name="forget"/> says the sources are another's.</summary>
    public void Offer(IReadOnlyList<(string Key, string Words)> offered, bool forget)
    {
        if (forget)
        {
            hidden.Clear();
        }
        bar.Children.RemoveAll(toggles);
        toggles.Clear();
        foreach ((string key, string words) in offered)
        {
            ToggleButton toggle = Segments.Toggle(Words.Verbatim(words));
            toggle.IsChecked = !hidden.Contains(key);
            toggle.IsCheckedChanged += (_, _) =>
            {
                if (toggle.IsChecked == true)
                {
                    hidden.Remove(key);
                }
                else
                {
                    hidden.Add(key);
                }
                Toggled?.Invoke(this, EventArgs.Empty);
            };
            toggles.Add(toggle);
        }
        bar.Children.InsertRange(0, toggles);
    }
}
