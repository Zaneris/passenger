using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Showing;

/// <summary>A tool window's pages, by the tabs in its header, for a look at one that isn't the page shown: turned to as a press on its tab
/// does, and back once it was looked at.</summary>
internal static class ShownPages
{
    /// <summary>Every row of tabs in a tool window, its header's first: the pages of it and of what it shows.</summary>
    private static IReadOnlyList<IChoices> Of(Docking.ToolWindow shown)
    {
        // Its view first: the header is the view's.
        Control view = shown.Content;
        return [.. new[] { shown.HeaderTools, view }.OfType<Control>().SelectMany(part => part.GetLogicalDescendants().Prepend(part)).OfType<ToolTabs.ITabbed>().OfType<IChoices>()];
    }

    /// <summary>What a tab says, in English, its own control's words where it shows one; empty for one that says none.</summary>
    private static string NameOf(ToggleButton tab) => ShownWords.Of(tab, ContentControl.ContentProperty)?.English
        ?? tab.GetLogicalDescendants().OfType<TextBlock>().Select(w => ShownWords.Of(w, TextBlock.TextProperty)?.English ?? w.Text).FirstOrDefault(w => !string.IsNullOrWhiteSpace(w)) ?? string.Empty;

    /// <summary>The page of a tool window <paramref name="named"/> turned to, until let go of, one within another after its name
    /// (<c>telemetry metrics</c>); nothing done where it is the one shown. Refused where it has no such page, with what
    /// <paramref name="otherwise"/> has to say of the name, or the page is greyed, and where <paramref name="stays"/>, as on the
    /// person's screen.</summary>
    [VerbatimWords(ShownViews.AgentsWords)]
    public static IDisposable Turned(Docking.ToolWindow shown, string named, bool stays, Func<string, string?> otherwise)
    {
        List<(IChoices Tabs, int At, string Name)> pages = [.. Of(shown).SelectMany(tabs => tabs.Toggles.Select((tab, i) => (tabs, i, NameOf(tab)))).Where(p => p.Item3.Length > 0 && p.tabs.Toggles[p.i].IsVisible)];
        string title = shown.Title.English;
        // A tab may count what it holds after its name.
        if (pages.OrderBy(p => p.Name.Length).FirstOrDefault(p => $"{p.Name} ".StartsWith($"{named} ", StringComparison.OrdinalIgnoreCase)) is not { Tabs: { } at } page)
        {
            if (pages.Where(p => named.StartsWith(p.Name + " ", StringComparison.OrdinalIgnoreCase)).OrderByDescending(p => p.Name.Length).FirstOrDefault() is { Tabs: not null } outer)
            {
                IDisposable first = Turned(shown, outer.Name, stays, otherwise);
                try
                {
                    return new Turns(first, Turned(shown, named[outer.Name.Length..].Trim(), stays, otherwise));
                }
                catch
                {
                    first.Dispose();
                    throw;
                }
            }
            string there = pages.Count == 0 ? "nor any other" : $"only {Plural.Listed([.. pages.Select(p => p.Name).Distinct(StringComparer.Ordinal)])}";
            throw new ArgumentException($"{title} has no page {named} now, {there}{(otherwise(named) is { } instead ? $". {instead}" : string.Empty)}");
        }
        ToggleButton tab = at.Toggles[page.At];
        int was = at.Toggles.ToList().FindIndex(t => t.IsChecked == true);
        if (was == page.At)
        {
            return new Turn(at, -1);
        }
        if (!tab.IsEnabled)
        {
            throw new InvalidOperationException($"{title}'s page {page.Name} is greyed{(ShownWords.Of(tab, ToolTip.TipProperty)?.English is { } why ? $": {why}" : string.Empty)}");
        }
        if (stays)
        {
            throw new InvalidOperationException($"{title} stands on the person's screen{(was < 0 ? string.Empty : $" at its page {NameOf(at.Toggles[was])}")}, and turning it to {page.Name} is theirs");
        }
        at.Press(page.At);
        return new Turn(at, was);
    }

    private sealed class Turns(IDisposable outer, IDisposable inner) : IDisposable
    {
        public void Dispose()
        {
            inner.Dispose();
            outer.Dispose();
        }
    }

    private sealed class Turn(IChoices pages, int was) : IDisposable
    {
        public void Dispose()
        {
            if (was >= 0 && was < pages.Toggles.Count)
            {
                pages.Press(was);
            }
        }
    }
}
