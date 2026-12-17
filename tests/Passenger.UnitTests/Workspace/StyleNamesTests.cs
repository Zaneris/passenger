using Passenger.TestTables;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>Every place a stylesheet, a page or a script names a class or an id, which Rename changes and Find Usages lists,
/// and those that may name one, which a rename says before it leaves them: a name in an at-rule, a nested rule, an
/// attribute selector; what SCSS and Less put together; a page's attributes; a script's strings by what takes them.</summary>
public sealed class StyleNamesTests
{
    /// <summary>A stylesheet: the language it is in, its text, the name asked of, how many times it is named whole, and what
    /// may name it.</summary>
    private sealed record Sheet(string What, StyleSyntax Syntax, string Css, string Name, int Whole, params string[] Guessed)
    {
        public bool Id { get; init; }
    }

    [Fact]
    public void A_stylesheet_names_a_class_wherever_a_selector_does_and_says_where_it_puts_one_together() => Cases.Each(
        [
            new Sheet("At-rules and nesting", StyleSyntax.Css, """
                .foo { color: red } .bar .foo, .foo.bar { color: blue }
                @media (min-width: 600px) { .foo { color: green } @supports (display: grid) { .foo:hover { gap: .5em } } }
                @layer base { .foo { margin: 0 } } @container (width > 30em) { .foo { margin: 1px } } @starting-style { .foo { opacity: 0 } }
                .card { color: red; .foo { color: blue } &:hover .foo { color: teal } &.foo { color: plum } }
                a:not(.foo):is(.bar, .foo) { color: red } /* .foo */ .x::after { content: ".foo" } .foo-bar, .foobar { color: red }
                """, "foo", 13),
            new Sheet("A scope's own selectors and an attribute's", StyleSyntax.Css, """
                @scope (.foo) to (.bar > .foo) { :scope { color: red } .foo { color: blue } }
                [class~="foo"] { color: red } [class="bar foo"] { color: red } [class~=foo] { color: red } [data-x="foo"] { color: red }
                """, "foo", 6),
            new Sheet("An attribute given in part", StyleSyntax.Css, """[class^="icon-"], [class*=" icon-"] { color: red } [class$="-home"] { color: blue }""", "icon-home", 0, "icon-", " icon-", "-home"),
            new Sheet("An id", StyleSyntax.Css, "#foo, a[href='#foo'] { color: #foo } [id=foo] { color: red } .foo { color: red }", "foo", 2) { Id = true },
            new Sheet("Escapes", StyleSyntax.Css, ".md\\:flex { display: flex } @media print { .md\\:flex { display: none } }", "md:flex", 2),
            new Sheet("SCSS's suffixes", StyleSyntax.Scss, """
                .card, .panel { &-title { color: red; &-big { color: blue } } &:hover { color: teal } } // .card-title
                .card-title { color: green }
                """, "card-title", 1, "&-title", "&-big"),
            new Sheet("A parent whose suffixes follow it", StyleSyntax.Scss, ".card { @media print { &-title { color: red } } &_x { color: red } & &__y { color: red } }", "card", 1, "&-title", "&_x", "&__y"),
            new Sheet("SCSS's interpolation, extends and mixins", StyleSyntax.Scss, """
                @mixin on($x) { .icon-home { color: $x } @content; } @function f() { @return 1; }
                @each $n in home, away { .icon-#{$n} { @extend .icon-home; color: red; } } .a { font: { family: x; } @include on(red) { .icon-home { margin: 0 } } }
                #{$root}-home { color: red }
                """, "icon-home", 3, ".icon-#{$n}", "#{$root}-home"),
            new Sheet("Less's mixins, extends and interpolation", StyleSyntax.Less, """
                .foo-bar(@x: 1px) when (@x > 0) { margin: @x } .a { .foo-bar(2px); .foo-bar; &:extend(.foo-bar all); color: red }
                .@{n}-bar { color: red } @media print { .b { .foo-bar() } } // .foo-bar
                """, "foo-bar", 5, ".@{n}-bar"),
        ],
        sheet =>
        {
            StyleNaming naming = CssRules.Read(sheet.Css, sheet.Syntax).Naming;
            List<StyleName> named = [.. naming.Names.Where(n => n.Name == sheet.Name && n.Id == sheet.Id)];
            Assert.True(named.Count == sheet.Whole, $"{sheet.Name} is named {named.Count} times, not {sheet.Whole}: {string.Join(" | ", named.Select(n => Around(sheet.Css, n.Start)))}");
            Assert.All(named, n => Assert.Equal(StyleNames.Written(sheet.Name, n.Writing), sheet.Css.Substring(n.Start, n.Length)));
            Assert.Equal(sheet.Guessed, naming.Guesses.Where(g => g.Gives(sheet.Name, sheet.Id)).OrderBy(g => g.Start).Select(g => sheet.Css.Substring(g.Start, g.Length)));
        }, sheet => sheet.What);

    /// <summary>A class only an attribute selector or a scope names is one the stylesheet defines, so no page writing it is
    /// told that no stylesheet does.</summary>
    [Fact]
    public void A_class_named_by_an_attribute_selector_or_a_scope_is_defined() =>
        Assert.Equal(["tag", "card", "media", "note"], CssRules.Read("[class~=\"tag\"] { color: red } @scope (.card) to (.media) { .note { color: red } }").Rules.Select(r => r.Name));

    private const string Page = """
        <label for="total" class="foo bar">Total</label> <output id="total" aria-labelledby="total other"></output>
        <a href="#total">Up</a> <a href="/cart#total">Cart</a> <button data-bs-target="#total" data-hide=".foo">Show</button>
        <svg><rect fill="url(#total)" /></svg> <p class="@(on ? "foo" : "off") foo-@kind @size-foo x@@foo" title="foo">foo</p>
        """;

    [Fact]
    public void A_page_names_classes_and_ids_in_the_attributes_that_take_them()
    {
        StyleNaming naming = MarkupTags.Naming(Page, razor: true);
        Assert.Equal(["class=\"", "data-hide=\".", "\""], Before("foo", id: false));
        Assert.Equal(["for=\"", "id=\"", "aria-labelledby=\"", "href=\"#", "data-bs-target=\"#", "fill=\"url(#"], Before("total", id: true));
        Assert.Equal(["total"], naming.Guesses.Where(g => g.Gives("total", true)).Select(g => Page.Substring(g.Start, g.Length)));
        Assert.Equal(["foo-@kind"], naming.Guesses.Where(g => g.Gives("foo-big", false)).Select(g => Page.Substring(g.Start, g.Length)));

        // What stands before each place the name is written whole, back to the last space.
        IEnumerable<string> Before(string name, bool id) => naming.Names.Where(n => n.Name == name && n.Id == id && Page.Substring(n.Start, n.Length) == name)
            .Select(n => Page[(Page.LastIndexOfAny([' ', '\n'], n.Start) + 1)..n.Start]);
    }

    /// <summary>Each script's line by what it names whole of <c>card-title</c> and what may: a class list's, an attribute's, a
    /// selector's, markup's in a string; a name put together, and a string that only says it.</summary>
    [Fact]
    public void A_script_names_a_class_by_what_takes_the_string_and_may_by_any_other() => Cases.Each<(string Script, int Whole, int Guessed)>(
        [
            ("el.classList.add('x', 'card-title');", 1, 0),
            ("el.classList?.toggle(`card-title`, on ? 'a' : 'b');", 1, 0),
            ("el.className = on ? 'card-title' : 'off';", 0, 1),
            ("el.className = 'big card-title';", 1, 0),
            ("const a = <p className=\"card-title\" title=\"Don't\">It's</p>;", 1, 0),
            ("const a = <p className={on ? 'card-title' : 'x'} />;", 1, 0),
            ("clsx('a', { 'card-title': on }, [on && 'card-title'])", 2, 0),
            ("document.querySelector('div > .card-title:hover, #card-title')", 1, 0),
            ("$('.card-title').on('card-title', () => { go('card-title'); });", 1, 2),
            ("el.innerHTML = '<b class=\"x card-title\">';", 1, 0),
            ("el.innerHTML = `<b class=\"card-title ${x}\">`;", 1, 0),
            ("el.setAttribute('class', 'card-title')", 1, 0),
            ("el.classList.add('card-' + kind); el.classList.add(kind + '-title');", 0, 2),
            ("const c = `x card-${kind}`; const d = `${kind}-title`;", 0, 2),
            ("const name = 'card-title'; say('A card-title, here'); // 'card-title'", 0, 1),
            ("import './card-title.css'; go('card-title-big', 'the card');", 0, 0),
            ("el.className = `big ${on ? 'card-title' : 'off'}`; el.className = `x-${on ? 'card-title' : 'y'}`;", 1, 1),
            ("if (el.className === 'card-title' || kind === 'card-title') { }", 1, 1),
            ("clsx({ 'card-title': on, [`card-${kind}`]: on })", 1, 1),
            ("const g = { class: { pattern: /a/, alias: 'card-title' }, x: { class: 'card-title' } };", 1, 1),
            ("el.innerHTML = `<b className=\"card-title ${x}\" htmlFor=\"card-title\">`;", 1, 0),
        ],
        row =>
        {
            StyleNaming naming = ScriptNames.Read(row.Script).Naming;
            Assert.Equal((row.Whole, row.Guessed), (naming.Names.Count(n => n is { Name: "card-title", Id: false }), naming.Guesses.Count(g => g.Gives("card-title", false))));
            Assert.All(naming.Names.Where(n => n.Name == "card-title"), n => Assert.Equal("card-title", row.Script.Substring(n.Start, n.Length)));
        }, row => row.Script);

    /// <summary>What C# may give a class by: each string whose words could be names, a raw or a verbatim one too, one in an
    /// interpolation's code, and one a name is put together from; never a comment, a character or a string's own escape.</summary>
    [Fact]
    public void A_csharp_string_may_give_a_class_whole_or_put_together() => Cases.Each<(string Code, string Guessed)>(
        [
            ("var a = \"card-title\"; var b = @\"card-title\"; var c = \"\"\"card-title\"\"\";", "card-title | card-title | card-title"),
            ("var a = $\"card-{kind}\"; var b = \"card-\" + kind; var c = kind + \"-title\";", "card-{kind} | card- | -title"),
            ("var a = $\"{(on ? \"card-title\" : \"off\")} x\"; var b = $$\"\"\"{{kind}}-title\"\"\";", "card-title | {{kind}}-title"),
            ("// \"card-title\"\n/* \"card-title\" */ var a = 'c'; var b = \"A card-title, here\"; var c = \"card\\ntitle\";", ""),
        ],
        row => Assert.Equal(row.Guessed, string.Join(" | ", CSharpStrings.Read(row.Code, 0, row.Code.Length).Where(g => g.Gives("card-title", false)).Select(g => row.Code.Substring(g.Start, g.Length)))),
        row => row.Code);

    [Fact]
    public void A_script_names_the_stylesheets_it_imports_and_reads_a_modules_names_by_the_name_it_took()
    {
        const string Script = "import './site.css';\nimport styles from \"./card.module.scss\";\nconst less = require('./x.less');\nstyles.cardTitle; styles['card-title']; other.cardTitle; styles.card;";
        Assert.Equal([("./site.css", null), ("./card.module.scss", "styles"), ("./x.less", "less")], ScriptNames.Read(Script).Sheets);
        Assert.Equal(["styles.cardTitle", "styles['card-title']"], ScriptNames.ModuleUses(Script, "styles", "card-title").Select(u => Script.Substring(u.Start, u.Length)));
    }

    [Fact]
    public void A_name_is_written_as_each_place_takes_it()
    {
        Assert.Equal(["md\\:flex", "\\31 0", "-\\31 0", "été_x"], new[] { "md:flex", "10", "-10", "été_x" }.Select(n => StyleNames.Written(n, StyleWriting.Selector)));
        Assert.Equal("md\\\\:flex", StyleNames.Written("md:flex", StyleWriting.ScriptSelector));
        Assert.Equal("md:flex", StyleNames.Written("md:flex", StyleWriting.Plain));
        Assert.Equal([true, true, false, false, false, false], new[] { "card-title", "md:w-1/2", "a b", "", "a\"b", "a@b" }.Select(StyleNames.Valid));
    }

    private static string Around(string text, int at) => text[at..Math.Min(text.Length, at + 11)].TrimEnd('"');
}
