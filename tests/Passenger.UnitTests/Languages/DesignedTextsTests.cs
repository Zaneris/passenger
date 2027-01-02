using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.VisualBasic;
using Passenger.Core;
using Passenger.Languages.WinForms;
using Passenger.Text;
using Passenger.UnitTests.Forms;
using Passenger.Workspace.WinForms;

namespace Passenger.UnitTests.Languages;

/// <summary>A text a form holds is the same once the designer wrote it, whatever is in it, in each style a designer file is written in (#4043): written, and then read
/// by the compiler of its language and by the designer.</summary>
public sealed class DesignedTextsTests
{
    private const int Texts = 76;

    private static readonly (string Name, bool IsBasic, bool IsQualified, string Break)[] Styles =
        [.. from isBasic in new[] { false, true } from isQualified in new[] { false, true } from broken in new[] { "\n", "\r\n" }
            select ($"{(isBasic ? "Visual Basic" : "C#")}, .NET{(isQualified ? " Framework" : "")}'s, {(broken.Length > 1 ? "CR LF" : "LF")}", isBasic, isQualified, broken)];

    [Fact]
    public void A_text_written_into_a_form_is_read_back_as_it_was() => Cases.Each(Styles, style =>
    {
        Random random = new(4043);
        (string[] first, string[] then) = ([.. Enumerable.Range(0, Texts).Select(i => Made(random, i))], [.. Enumerable.Range(0, Texts).Select(i => Made(random, i))]);
        DesignerLanguage language = style.IsBasic ? DesignerLanguage.VisualBasic : DesignerLanguage.CSharp;
        string form = Form(style.IsBasic, style.IsQualified).ReplaceLineEndings(style.Break);
        DesignerSource source = Read(language, form);
        Assert.Equal(style.IsQualified, source.Layout.Qualified);
        DesignerStatement given = source.Statements[^1];
        string With(DesignerSource into, string member, string text) => into.Model().Code.Statement(given with { Member = member, Value = Literal(text) })!;

        int before = source.Statements.Count;
        string inserted = TextEdit.Applied(form, DesignerWriter.Edits(form, source, [.. first.Select((text, i) => new DesignerChange(DesignerChangeKinds.Insert, source.Statements.Count - 1) { Text = With(source, $"P{i}", text) })]));
        Holds("put in", inserted, first);
        DesignerSource held = Read(language, inserted);
        string replaced = TextEdit.Applied(inserted, DesignerWriter.Edits(inserted, held, [.. then.Select((text, i) => new DesignerChange(DesignerChangeKinds.Replace, before + i) { Text = With(held, $"P{i}", text) })]));
        Holds("put in another's place", replaced, then);
        string whole = Whole(language, replaced);
        Holds("written whole", whole, then);
        Assert.True(whole == Whole(language, whole), "A form written whole twice is another one the second time");

        void Holds(string what, string made, string[] texts)
        {
            Assert.True(made.Replace(style.Break, string.Empty, StringComparison.Ordinal).AsSpan().IndexOfAny('\r', '\n') < 0, $"{what}: a line of the file ends otherwise than its others, which Git or an editor makes alike");
            Assert.True(made == Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(made)), $"{what}: a text holds what no file can");
            IReadOnlyList<DesignerStatement> read = [.. Read(language, made).Statements.Skip(before)];
            IReadOnlyList<string?> compiled = Compiled(made, style.IsBasic);
            for (int i = 0; i < texts.Length; i++)
            {
                Assert.True(read[i].Value is { Kind: DesignerValueKinds.Literal, Type: "string" } value && value.Text == texts[i], $"{what}: the designer reads another text than {Shown(texts[i])}: {Shown(read[i].Value?.Text)}");
                Assert.True(compiled[before - 1 + i] == texts[i], $"{what}: the app shows another text than {Shown(texts[i])}: {Shown(compiled[before - 1 + i])}");
            }
        }
    }, style => style.Name);

    /// <summary>Code the designer doesn't take apart goes along with a form written whole: a text in it over several lines is the same, and its other lines stay at their column.</summary>
    [Fact]
    public void Code_with_texts_over_several_lines_stands_as_it_did() => Cases.Each<(string Name, bool Basic, string Code)>(
        [
            ("a text with a name in it", false, "$@\"one {1}\n  two\n\n    three\""), ("a raw one", false, "true ? \"\"\"\n            one\n              two\n            \"\"\" : null"),
            ("a lambda", false, "new Func<string>(() =>\n        {\n            return @\"one\n  two\";\n        })"), ("Visual Basic's", true, "If(True, \"one\n  two\", Nothing)"),
        ],
        row =>
        {
            foreach (string broken in new[] { "\n", "\r\n" })
            {
                DesignerLanguage language = row.Basic ? DesignerLanguage.VisualBasic : DesignerLanguage.CSharp;
                string form = Form(row.Basic, isQualified: false).Replace("\"first\"", row.Code, StringComparison.Ordinal).ReplaceLineEndings(broken);
                Assert.Equal(form, Whole(language, form));
            }
        },
        row => row.Name);

    private static DesignerSource Read(DesignerLanguage language, string text) => language.Read(text, "Form1") ?? throw new InvalidOperationException($"The form was not read:\n{text}");

    private static string Whole(DesignerLanguage language, string text)
    {
        DesignerSource source = Read(language, text);
        return TextEdit.Applied(text, [DesignerWriter.Body(text, source, source.Model().Code.Body(source.Statements) ?? throw new InvalidOperationException("A statement no designer writes"))]);
    }

    private static DesignerValue Literal(string text) => new(DesignerValueKinds.Literal) { Type = "string", Text = text };

    private static string Shown(string? text) => text is null ? "none" : string.Concat(text.Select(c => c is > ' ' and < '\u007F' ? c.ToString() : $"<{(int)c:X}>"));

    /// <summary>A text of one of the lengths at which a designer writes otherwise, out of all that a language's texts say in a way of their own.</summary>
    private static string Made(Random random, int number)
    {
        string[] parts = ["\r\n", "\n", "\r", "\u2028", "\u2029", "\u0085", "\"", "\"\"", "'", "\\", "\\n", "{", "}", "{0}", "\t", "\0", "0", "\v", "\f", "\u001B", "\u201C", "\u201D", "\uFF02", " ", "    ", "é", "漢", "😀", "\uD83D", "\uDE00",
            "\uFEFF", "@", "$", "//", "' ", "_", " _", "&", "a", "word", "Ünder"];
        int[] lengths = [0, 1, 2, 79, 80, 81, 82, 160, 161, 254, 255, 256, 257, 300, 700, 1499, 1500, 1501, 1700];
        int length = lengths[number % lengths.Length];
        // Some with few kinds of them, so that long ones without a null or without a line's end come too.
        string[] own = number % 3 == 0 ? parts : [.. random.GetItems(parts, 3), "a"];
        StringBuilder text = new();
        while (text.Length < length)
        {
            text.Append(random.NextDouble() < 0.7 ? "text" : own[random.Next(own.Length)]);
        }
        return text.ToString(0, length);
    }

    /// <summary>What the language's compiler makes of the value each of a's properties is given.</summary>
    private static IReadOnlyList<string?> Compiled(string text, bool isBasic)
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        SyntaxTree tree = isBasic ? VisualBasicSyntaxTree.ParseText(text, cancellationToken: cancel) : CSharpSyntaxTree.ParseText(text, cancellationToken: cancel);
        Assert.Empty(tree.GetDiagnostics(cancel));
        Compilation app = isBasic ? VisualBasicCompilation.Create("App", [tree], WindowsCallsTests.References, new VisualBasicCompilationOptions(OutputKind.DynamicallyLinkedLibrary, globalImports: [GlobalImport.Parse("Microsoft.VisualBasic")]))
            : CSharpCompilation.Create("App", [tree], WindowsCallsTests.References);
        SemanticModel model = app.GetSemanticModel(tree);
        IEnumerable<SyntaxNode> values = isBasic ? tree.GetRoot(cancel).DescendantNodes().OfType<Microsoft.CodeAnalysis.VisualBasic.Syntax.AssignmentStatementSyntax>().Select(each => each.Right)
            : tree.GetRoot(cancel).DescendantNodes().OfType<AssignmentExpressionSyntax>().Select(each => each.Right);
        return [.. values.Select(value => model.GetConstantValue(value, cancel).Value as string).Skip(1)];
    }

    private static string Form(bool isBasic, bool isQualified)
    {
        string own = !isQualified ? string.Empty : isBasic ? "Me." : "this.";
        return isBasic ? $"Partial Class Form1\n    Inherits System.Windows.Forms.Form\n\n    Private Sub InitializeComponent()\n        {own}label1 = New System.Windows.Forms.Label()\n        {own}label1.Text = \"first\"\n    End Sub\n\n    Friend WithEvents label1 As System.Windows.Forms.Label\nEnd Class\n"
            : $"partial class Form1\n{{\n    private void InitializeComponent()\n    {{\n        {own}label1 = new System.Windows.Forms.Label();\n        {own}label1.Text = \"first\";\n{(isQualified ? "\n" : "")}    }}\n\n    private System.Windows.Forms.Label label1;\n}}\n";
    }
}
