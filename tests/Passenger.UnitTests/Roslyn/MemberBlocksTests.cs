using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Roslyn.Extension;
using Passenger.TestTables;

namespace Passenger.UnitTests.Roslyn;

/// <summary>A class's members put in a component's <c>@code</c> block, and a block's in a class: all that stands between the
/// braces goes, however it is laid out, at the indentation of the file it comes to, and nothing is moved where some of it
/// would be lost.</summary>
public sealed class MemberBlocksTests
{
    private static readonly IndentedBy Spaces = new(4, Tabs: false, 4);
    private static readonly IndentedBy Tabs = new(4, Tabs: true, 4);
    private static readonly IndentedBy Two = new(2, Tabs: false, 4);

    /// <summary>A code-behind, the markup beside it, how that is indented, and the markup after; null where the move is refused.</summary>
    private static readonly (string Holds, string Code, string Markup, IndentedBy Indent, string? After)[] Into =
    [
        ("a class on one line", "public partial class Form { private int count; }", "<p />\n", Spaces, "<p />\n\n@code {\n    private int count;\n}\n"),
        ("members beside both braces", "partial class Form { private int a;\n    private int b; }", "", Spaces, "@code {\n    private int a;\n    private int b;\n}\n"),
        ("members under those the block has", "partial class Form\n{\n    int b;\n}\n", "@code {\n    int a; // one\n    // last\n}\n<p />\n", Spaces,
            "@code {\n    int a; // one\n    // last\n\n    int b;\n}\n<p />\n"),
        ("comments around the class", "// Of the shop.\n\nnamespace Shop; // here\n\n/// <summary>A form.</summary>\n/* Kept\n   whole */\npartial class Form // so\n{\n    int a;\n} // end\n", "", Spaces,
            "@code {\n    // Of the shop.\n    // here\n    // <summary>A form.</summary>\n    /* Kept\n    whole */\n    // so\n    // end\n\n    int a;\n}\n"),
        ("comments between members and before the brace", "partial class Form\n{ // first\n    int a; // a\n\n    /* b's\n       own */\n    int b;\n\n    // last\n}\n", "", Spaces,
            "@code {\n    // first\n    int a; // a\n\n    /* b's\n       own */\n    int b;\n\n    // last\n}\n"),
        ("a class of a comment alone", "partial class Form\n{\n    // Nothing yet.\n}\n", "", Spaces, "@code {\n    // Nothing yet.\n}\n"),
        ("directives between the braces", "partial class Form\n{\n    #region Counts\n    int a;\n    #endregion\n#if NEVER\n    int b;\n#else\n    int c;\n#endif\n}\n", "", Spaces,
            "@code {\n    #region Counts\n    int a;\n    #endregion\n    #if NEVER\n    int b;\n    #else\n    int c;\n    #endif\n}\n"),
        ("a directive outside them", "#nullable enable\npartial class Form\n{\n    int a;\n}\n", "", Spaces, null),
        ("a directive around the class", "#if !NEVER\npartial class Form\n{\n    int a;\n}\n#endif\n", "", Spaces, null),
        ("tabs into spaces", "partial class Form\n{\n\tvoid A()\n\t{\n\t\tB();\n\t}\n}\n", "", Spaces, "@code {\n    void A()\n    {\n        B();\n    }\n}\n"),
        ("spaces into tabs", "namespace Shop\n{\n    partial class Form\n    {\n        void A()\n        {\n            B();\n        }\n    }\n}\n", "", Tabs, "@code {\n\tvoid A()\n\t{\n\t\tB();\n\t}\n}\n"),
        ("tabs into two spaces", "partial class Form\n{\n\tvoid A()\n\t{\n\t\tB();\n\t}\n}\n", "", Two, "@code {\n  void A()\n  {\n    B();\n  }\n}\n"),
        ("a string of several lines", "partial class Form\n{\n    string a = @\"one  \n two\n\n\";\n    string b = $\"\"\"\n        {1}\n          x  \n        \"\"\";\n}\n", "", Two,
            "@code {\n  string a = @\"one  \n two\n\n\";\n  string b = $\"\"\"\n        {1}\n          x  \n        \"\"\";\n}\n"),
        ("a string whose tabs would be written as spaces", "partial class Form\n{\n    string a = @\"one\n\ttwo\";\n}\n", "", Spaces, null),
        ("a string whose line breaks would be others", "partial class Form\r\n{\r\n    string a = @\"one\r\ntwo\";\r\n}\r\n", "<p />\n", Spaces, null),
        ("a file of other line breaks", "partial class Form\r\n{\r\n    int a;\r\n\r\n    int b;\r\n}\r\n", "<p />\n", Spaces, "<p />\n\n@code {\n    int a;\n\n    int b;\n}\n"),
        ("a class of nothing", "partial class Form;\n", "<p />\n", Spaces, "<p />\n"),
        ("a class not ended", "partial class Form\n{\n    int a;\n", "", Spaces, null),
    ];

    /// <summary>A class, a block's members, and the class with them in it, but for blank lines and indentation.</summary>
    private static readonly (string Holds, string Class, string Block, string After)[] Out =
    [
        ("each member by its kind", "{ int a; void B() { } }", "{ int c; int D => 1; }", "{ int a; int c; int D => 1; void B() { } }"),
        ("comments by the block's braces", "{ int a; void B() { } }", "{ // first\n int c;\n // last\n }", "{ int a; // first\n int c;\n // last\n void B() { } }"),
        ("a block of a comment alone", "{ int a; }", "{ // Nothing yet.\n }", "{ int a; // Nothing yet.\n }"),
        ("a region around members of two kinds", "{ int a; }", "{\n#region R\n int c;\n void D() { }\n#endregion\n}", "{\n#region R\n int c;\n void D() { }\n#endregion\n int a; }"),
        ("a class with code left out", "{\n#if NEVER\n int a;\n#endif\n int b;\n}", "{ int c; }", "{ int c;\n#if NEVER\n int a;\n#endif\n int b;\n}"),
        ("a directive into a class on one line", "{ int a; }", "{\n#if NEVER\n int c;\n#else\n int d;\n#endif\n}", "{\n#if NEVER\n int c;\n#else\n int d;\n#endif\n int a; }"),
    ];

    [Fact]
    public void All_a_class_holds_goes_into_the_block_or_nothing_does() => Cases.Each(Into,
        row => Assert.Equal(row.After, MemberBlocks.Into(row.Markup, Class(row.Code), "\n", row.Indent)?.Text), row => row.Holds);

    [Fact]
    public void All_a_block_holds_goes_into_the_class() => Cases.Each(Out, row =>
    {
        ClassDeclarationSyntax into = Class("partial class Form " + row.Class);
        ClassDeclarationSyntax from = Class("partial class Form " + row.Block);
        ClassDeclarationSyntax now = Class(MemberBlocks.With(into, from, new SyntaxAnnotation()).ToFullString());
        Assert.Equal(MemberBlocks.Pieces(Class("partial class Form " + row.After)), MemberBlocks.Pieces(now));
        Assert.Empty(now.SyntaxTree.GetDiagnostics());
        Assert.True(MemberBlocks.Holds(now, into, from), "What came of the two is not all they held");
        Assert.False(MemberBlocks.Holds(into, into, from), "A class without the block's members passes for one with them");
    }, row => row.Holds);

    private static ClassDeclarationSyntax Class(string code) => CSharpSyntaxTree.ParseText(code).GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().First();
}
