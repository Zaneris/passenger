using Passenger.Inspector;

namespace Passenger.UnitTests.LiveTree;

/// <summary>An app's tree made into the wire's elements inside the app, and walked there, as both inspectors do: as deep as
/// the tree is read, on a small stack, the element there saying it holds more; each element told where its holder is,
/// and the framework's order kept. An app's code can nest its elements as deep as it likes, and a walk that ran out of
/// stack would end the person's app.</summary>
public sealed class ElementTreesTests
{
    /// <summary>An element of a framework's tree, as an app's code nests them.</summary>
    private sealed class Part(string name)
    {
        public string Name { get; } = name;

        public List<Part> Held { get; } = [];
    }

    /// <summary>A row says its element's own text first, a line; a button or a list's item with none of its own the first
    /// text in it, whatever is under it; a panel nothing of what it holds; and nothing of a password's box, or in one.</summary>
    [Fact]
    public void A_row_says_its_elements_own_text_else_a_buttons_first_words_and_never_a_passwords()
    {
        Part Holding(string name, params Part[] held)
        {
            Part part = new(name);
            part.Held.AddRange(held);
            return part;
        }
        Assert.Equal("Add an order", Says(new Part("Text:Add an order")));
        Assert.Equal("Two lines, one row", Says(new Part("Text:  Two lines,\r\n\t one row ")));
        Assert.Equal("Add", Says(Holding("Button", Holding("Border", new Part("Icon"), new Part("Text: "), new Part("Text:Add"), new Part("Text:an order")))));
        Assert.Null(Says(Holding("Panel", new Part("Text:Add"))));
        Assert.Null(Says(Holding("Button", new Part("Icon"))));
        Assert.Null(Says(Holding("Password:hunter2", new Part("Text:hunter2"))));
        Assert.Equal("Sign in", Says(Holding("Button", Holding("Password:hunter2", new Part("Text:hunter2")), new Part("Text:Sign in"))));

        static string? Says(Part part) => ElementTrees.Says(part, p => p.Name.IndexOf(':') is var at and >= 0 ? p.Name[(at + 1)..] : null,
            p => p.Name.StartsWith("Password", StringComparison.Ordinal), p => p.Name == "Button", p => p.Held);
    }

    /// <summary>Elements each holding the next, the first outermost.</summary>
    private static Part Chain(int deep)
    {
        Part root = new("Link0");
        Part at = root;
        for (int i = 1; i < deep; i++)
        {
            Part next = new($"Link{i}");
            at.Held.Add(next);
            at = next;
        }
        return root;
    }

    /// <summary>The wire's element of a part: its name as its type, and where its holder said it is as its id.</summary>
    private static Element Made(Part root) =>
        ElementTrees.Made(root, 0, part => part.Held, (_, holder) => holder + 1, (part, depth, children) => new Element(depth, part.Name, null, [], false, false, true, children));

    [Fact]
    public void An_apps_elements_are_made_and_walked_inside_it_on_a_small_stack_each_told_its_holder() => Cases.All(
        ("a tree nested past what a stack holds is made to its bound on a small stack the element there saying it holds more", A_tree_nested_past_what_a_stack_holds_is_made_to_its_bound_on_a_small_stack_the_element_there_saying_it_holds_more),
        ("each element is made in the frameworks order from where its holder is", Each_element_is_made_in_the_frameworks_order_from_where_its_holder_is),
        ("what an element holds is walked on a small stack each before what it holds as the frameworks own walk goes", What_an_element_holds_is_walked_on_a_small_stack_each_before_what_it_holds_as_the_frameworks_own_walk_goes));

    private void A_tree_nested_past_what_a_stack_holds_is_made_to_its_bound_on_a_small_stack_the_element_there_saying_it_holds_more()
    {
        Part root = Chain(100_000);
        Element? made = null;
        SmallStack.Run(64 * 1024, () => made = Made(root));
        List<Element> all = [.. AppTree.Walk([made!]).Select(walked => walked.Element)];
        Assert.Equal(Element.DeepestNesting, all.Count);
        Assert.Equal([.. Enumerable.Range(0, Element.DeepestNesting).Select(i => $"Link{i}")], all.Select(e => e.Type));
        Assert.Equal([.. Enumerable.Range(1, Element.DeepestNesting).Select(i => (long)i)], all.Select(e => e.Id));
        Assert.True(all[^1] is { Children: [], Deeper: true } && all.Take(all.Count - 1).All(e => e.Deeper is null),
            "The element at the bound did not say it holds more, or another did: the Live Visual Tree and app_tree would not say what they left out");
    }

    private void Each_element_is_made_in_the_frameworks_order_from_where_its_holder_is()
    {
        Part window = new("Window");
        Part panel = new("Panel");
        Part first = new("First");
        Part second = new("Second");
        Part status = new("Status");
        window.Held.AddRange([panel, status]);
        panel.Held.AddRange([first, second]);
        List<string> placed = [];
        Element made = ElementTrees.Made(window, string.Empty, part => part.Held, (part, holder) =>
        {
            placed.Add(part.Name);
            return $"{holder}/{part.Name}";
        }, (_, place, children) => new Element(0, place, null, [], false, false, true, children));
        Assert.Equal(["/Window", "/Window/Panel", "/Window/Panel/First", "/Window/Panel/Second", "/Window/Status"],
            AppTree.Walk([made]).Select(walked => walked.Element.Type));
        Assert.Equal(["Window", "Panel", "First", "Second", "Status"], placed);
    }

    private void What_an_element_holds_is_walked_on_a_small_stack_each_before_what_it_holds_as_the_frameworks_own_walk_goes()
    {
        Part window = new("Window");
        Part panel = new("Panel");
        panel.Held.AddRange([new Part("First"), new Part("Second")]);
        window.Held.AddRange([panel, new Part("Status")]);
        List<string> nested = [];
        Nested(window);
        Assert.Equal(nested, ElementTrees.Below(window, part => part.Held).Select(part => part.Name));

        Part deep = Chain(100_000);
        int count = 0;
        string? last = null;
        SmallStack.Run(64 * 1024, () =>
        {
            foreach (Part part in ElementTrees.Below(deep, part => part.Held))
            {
                count++;
                last = part.Name;
            }
        });
        Assert.Equal((99_999, "Link99999"), (count, last));

        void Nested(Part part)
        {
            foreach (Part held in part.Held)
            {
                nested.Add(held.Name);
                Nested(held);
            }
        }
    }
}
