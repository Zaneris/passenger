using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.App.Navigation;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Languages.CSharp;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>A Razor file's outline, as the person wrote it and never as .NET compiles it: its directives (where the page is, how
/// it runs), the parameters it takes, its markup as a tree of components, elements and the C# around them, then what its
/// <c>@code</c> declares, and under its code-behind's name what that does. The markup is read by Razor's own parser, in the
/// language server, from the text as the editor has it; the C# by Passenger's own reading, off the window's thread.</summary>
internal sealed class RazorOutline(OpenDocument document, ProjectSession session, Func<string, TextSnapshot?> open) : FileOutline
{
    /// <summary>The attributes that make a property one whoever shows the component or page gives a value.</summary>
    private static readonly HashSet<string> Given = new(StringComparer.Ordinal)
    {
        "Parameter", "CascadingParameter", "SupplyParameterFromQuery", "SupplyParameterFromForm", "BindProperty",
    };

    public override async Task<Outline<SymbolRow>> ReadAsync(string path, Outline<SymbolRow>? before, CancellationToken cancel)
    {
        TextSnapshot text = document.Text.Snapshot;
        if (session.CSharp is not { } csharp)
        {
            throw new LanguageServerFailed(session.WhyNoCSharp);
        }
        string behind = path + ".cs";
        TextSnapshot? code = open(behind);
        RazorPartsRead read = await csharp.RazorPartsAsync(text, component: path.EndsWith(RazorFiles.Component, StringComparison.OrdinalIgnoreCase), cancel);
        return await BackgroundWork.Run(() => Of(read, text, path, behind, code ?? (File.Exists(behind) && FileText.Load(behind) is { } file ? TextSnapshot.From(file.Text) : null), before, cancel), cancel);
    }

    /// <summary>The outline of a Razor text its parts were read from, with its code-behind's text where it has one.</summary>
    public static Outline<SymbolRow> Of(RazorPartsRead read, TextSnapshot text, string path, string behind, TextSnapshot? code, Outline<SymbolRow>? before = null, CancellationToken cancel = default)
    {
        List<Part> roots = [];
        List<Part> markup = [.. read.Parts.Select(p => Marked(p, text, path))];
        roots.AddRange(markup.Where(static p => p.Row.Kind == SymbolRow.DirectiveKind));
        List<Part> written = [];
        ParsedText own = SafeDeletion.Parse(RazorCode.In(text, read.Code), CSharpParsing.Default);
        foreach (ClassDeclarationSyntax block in own.Root.ChildNodes().OfType<ClassDeclarationSyntax>())
        {
            Declare(own, block, path, null, written);
        }
        List<Part> beside = [];
        if (code is not null)
        {
            ParsedText other = SafeDeletion.Parse(code.ToString(), CSharpParsing.Default);
            IEnumerable<BaseTypeDeclarationSyntax> types = other.Root.DescendantNodes(static n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<BaseTypeDeclarationSyntax>();
            string? model = read.Parts.FirstOrDefault(static p => p.Name == "@model")?.Detail?.Split('.')[^1];
            string named = path.EndsWith(RazorFiles.Component, StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(path) : model ?? string.Empty;
            foreach (BaseTypeDeclarationSyntax type in types.Where(t => t.Identifier.ValueText == named))
            {
                Declare(other, type, behind, Words.Verbatim(Path.GetFileName(behind)), beside);
            }
        }
        roots.AddRange(written.Concat(beside).Where(static p => p.IsGiven));
        roots.AddRange(markup.Where(static p => p.Row.Kind != SymbolRow.DirectiveKind));
        roots.AddRange(written.Where(static p => !p.IsGiven));
        if (beside.Any(static p => !p.IsGiven))
        {
            Part file = new(SymbolRow.OfFile(behind, null, default), Elsewhere, Elsewhere, false);
            file.Children.AddRange(beside.Where(static p => !p.IsGiven).Select(static p => p with { Row = p.Row with { Where = null } }));
            roots.Add(file);
        }
        return Outline<SymbolRow>.Of<Part>(roots, static part => part.Children, static (part, depth) => (part.Row with { Depth = depth }, part.First, part.Last), before, cancel);
    }

    /// <summary>Where a row of another file stands in this one: at no place the caret can be.</summary>
    private static readonly TextPosition Elsewhere = new(int.MaxValue, int.MaxValue);

    private static Part Marked(RazorPart part, TextSnapshot text, string path)
    {
        TextPosition last = Place(part.End);
        Part made = new(new SymbolRow(part.Name, part.Detail is { Length: > 0 } detail ? Words.Verbatim(detail) : null, null, part.Kind switch
        {
            RazorPartKind.Component => SymbolRow.ComponentKind,
            RazorPartKind.Statement => SymbolRow.StatementKind,
            RazorPartKind.Directive => SymbolRow.DirectiveKind,
            _ => SymbolRow.ElementKind,
        }, path, Place(part.At), 0, last.Line), Place(part.Start), last, false);
        made.Children.AddRange(part.Children.Select(p => Marked(p, text, path)));
        return made;

        TextPosition Place(int offset) => text.GetPosition(Math.Clamp(offset, 0, text.Length));
    }

    /// <summary>What a type declares, put into a list: its rows leading to its file, named beside each where it is another.</summary>
    private static void Declare(ParsedText syntax, Microsoft.CodeAnalysis.SyntaxNode type, string path, Words? file, List<Part> into)
    {
        foreach (Declarations.Found found in Declarations.Under(syntax, type))
        {
            Declarations.Declared declared = found.Declared;
            Part made = new(new SymbolRow(declared.Name, declared.Type is { } of ? $": {of}" : null, file, declared.Symbol, path, declared.At, 0, declared.LastLine),
                file is null ? found.First : Elsewhere, file is null ? found.Last : Elsewhere,
                found.Syntax is PropertyDeclarationSyntax property && property.AttributeLists.SelectMany(static l => l.Attributes).Any(static a => Given.Contains(a.Name.ToString().Split('.')[^1])));
            Declare(syntax, found.Syntax, path, file, made.Children);
            into.Add(made);
        }
    }

    /// <summary>A row as it will be made, where it starts and ends in the file, whether it is a parameter, and the rows under it.</summary>
    private sealed record Part(SymbolRow Row, TextPosition First, TextPosition Last, bool IsGiven)
    {
        public List<Part> Children { get; } = [];
    }
}

/// <summary>The C# of a Razor file's <c>@code</c> as a C# file of the same length, each block a class of no name and all else
/// blank, so that what Passenger reads of C# finds in it stands where it is in the Razor file.</summary>
internal static class RazorCode
{
    private const string Class = "class";

    public static string In(TextSnapshot text, IReadOnlyList<RazorStretch> code)
    {
        char[] made = text.ToString().ToCharArray();
        int from = 0;
        foreach (RazorStretch block in code)
        {
            Blank(from, block.From);
            Class.CopyTo(0, made, block.Start, Class.Length);
            made[block.From - 1] = '{';
            from = block.To;
            if (block.To < made.Length)
            {
                made[block.To] = '}';
                from++;
            }
        }
        Blank(from, made.Length);
        return new string(made);

        void Blank(int start, int end)
        {
            for (int i = start; i < end; i++)
            {
                if (!IsLineEnd(made[i]))
                {
                    made[i] = ' ';
                }
            }
        }
    }

    /// <summary>Whether a character ends a line to C#, or is part of what does.</summary>
    private static bool IsLineEnd(char character) => character is '\n' or '\r' or '\u0085' or '\u2028' or '\u2029';
}
