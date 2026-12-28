using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>What a list or a pane says in place of what it would show: its words, muted and centred as every such text
/// is (<c>emptyText</c>), and under them each action it offers that would give it something to show, a link apiece (Create
/// Git Repository where the folder is in no repository), named by the action's title with its keys in the keymap in force,
/// wrapping inside the words' margins with its keys on one line, which <see cref="ActionRequested"/> asks the window for. Its words never name an action: an action it names is a link
/// (UiRulesTests). Where its window leaves it less room than its words take, they wrap as every wrapping words do (<see
/// cref="WrappingWords"/>) and are cut below, never drawn over what is beside it. It is the one place such words are made.</summary>
public sealed class EmptyState : StackPanel
{
    private readonly WrappingWords words = new() { Classes = { StyleClasses.EmptyText } };
    private readonly StackPanel links = new() { HorizontalAlignment = HorizontalAlignment.Center, IsVisible = false, Spacing = Gaps.Hair, Margin = new Thickness(Gaps.Group, 0) };
    private IReadOnlyList<(string Action, Words Title)> offered = [];

    public EmptyState()
    {
        VerticalAlignment = VerticalAlignment.Center;
        ClipToBounds = true;
        Children.Add(words);
        Children.Add(links);
    }

    /// <summary>The least it stands in with no word of what it says cut: its widest word and the room around it.</summary>
    public double Least => words.LeastWidth + words.Margin.Left + words.Margin.Right + Margin.Left + Margin.Right;

    /// <summary>One saying <paramref name="text"/>.</summary>
    public EmptyState(Words text) : this() => Say(text);

    /// <summary>What it says, in the language in force; words set here are verbatim, said the same in every language.</summary>
    public string? Text
    {
        get => words.Text;
        set => Say(value is null ? null : Words.Verbatim(value));
    }

    /// <summary>Has it say <paramref name="said"/>, again in place as the language changes.</summary>
    public void Say(Words? said) => ShownWords.Set(words, TextBlock.TextProperty, said);

    /// <summary>Has it say why a list has no row: what went wrong as it was read (<paramref name="failed"/>), else that it is looked
    /// through still (<paramref name="looking"/>), and only else that there is nothing (<paramref name="none"/>), so no list says
    /// there is nothing while it doesn't know.</summary>
    public void SayNone(Words none, Words? failed, Words? looking = null) => Say(NoneSaid(none, failed, looking));

    /// <summary>What <see cref="SayNone"/> says, for a model that keeps the words.</summary>
    public static Words NoneSaid(Words none, Words? failed, Words? looking = null) => failed ?? looking ?? none;

    /// <summary>The action its link asks for, by its id and its title in the registry, the link naming its keys; none with null.</summary>
    public void Offer(string? action, Words? title) => Offer(action is null ? [] : [(action, title ?? Words.Verbatim(action))]);

    /// <summary>The actions its links ask for, one under another in this order, each by its id and its title in the
    /// registry, each link naming its keys; none with an empty list.</summary>
    public void Offer(IReadOnlyList<(string Action, Words Title)> offers)
    {
        if (offers.SequenceEqual(offered))
        {
            return;
        }
        offered = offers;
        links.Children.Clear();
        foreach ((string action, Words title) in offers)
        {
            // Named by its action, as every button asking for one is, so a test, a screen reader or a screenshot finds it.
            Button link = new() { Name = action, Classes = { StyleClasses.Link }, HorizontalAlignment = HorizontalAlignment.Center };
            link.Click += (_, _) => ActionRequested?.Invoke(this, action);
            ActionTips.SetWords(link, action, keys => ActionTips.Named(title, keys));
            links.Children.Add(link);
        }
        links.IsVisible = offers.Count > 0;
        if (offers.Count == 0)
        {
            words.ClearValue(MarginProperty);
            return;
        }
        // The links sit under the words as their next lines, not a paragraph apart.
        words.Margin = new Thickness(Gaps.Group, Gaps.Group, Gaps.Group, Gaps.Tight);
    }

    /// <summary>Links to where something for it to show comes from (a running app's address), in place of any action's.</summary>
    public void Lead(IReadOnlyList<(Words Words, Action Go)> places)
    {
        Offer([]);
        links.Children.Clear();
        foreach ((Words said, Action go) in places)
        {
            Button link = new() { Classes = { StyleClasses.Link }, HorizontalAlignment = HorizontalAlignment.Center, [ShownWords.ContentProperty] = said };
            link.Click += (_, _) => go();
            links.Children.Add(link);
        }
        links.IsVisible = places.Count > 0;
        if (places.Count > 0)
        {
            words.Margin = new Thickness(Gaps.Group, Gaps.Group, Gaps.Group, Gaps.Tight);
        }
    }

    /// <summary>A link's words as its template lays them out (Shell.axaml): wrapping, centred as the words over it, with no
    /// break inside the keys in brackets among them, wherever the language puts them; where a line has no room for the keys,
    /// without them, as its tip has them.</summary>
    public static IValueConverter OfLink { get; } = new FuncValueConverter<object?, object?>(content =>
    {
        if (content is not string words)
        {
            return content;
        }
        int keys = words.LastIndexOf('(');
        int end = keys < 0 ? -1 : words.IndexOf(')', keys);
        return new WrappingWords
        {
            Text = end < 0 ? words : words[..keys] + words[keys..end].Replace(' ', '\u00a0') + words[end..],
            Short = end < 0 ? null : $"{words[..keys].TrimEnd()} {words[(end + 1)..].TrimStart()}".TrimEnd(),
            TextAlignment = TextAlignment.Center,
        };
    });

    /// <summary>The first link's words, naming the action offered and its keys, or null while none is.</summary>
    public string? Offered => links.IsVisible && links.Children is [Button { Content: string first }, ..] ? first : null;

    /// <summary>A link pressed, naming the action it offers.</summary>
    public event EventHandler<string>? ActionRequested;
}
