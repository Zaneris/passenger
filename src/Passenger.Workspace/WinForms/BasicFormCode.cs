using System.Globalization;
using System.Text;
using Microsoft.VisualBasic;
using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>Designer code written as the Windows Forms designer writes Visual Basic: a file of .NET Framework's designer as CodeDOM
/// writes it (<c>Me.</c>, casts by CType, flags in parentheses), any other as .NET's designer does, by the members' names alone.
/// The design's statements say types and names as C# does whichever its file's language; here they are Visual Basic's own. Its
/// components' fields are WithEvents, by which its methods say what they handle.</summary>
public sealed class BasicFormCode(bool qualified, IReadOnlySet<string> members, IReadOnlySet<string>? locals = null) : FormCode(qualified, members, locals)
{
    /// <summary>The accesses of a field by C#'s words, and Visual Basic's for each.</summary>
    private static readonly Dictionary<string, string> Accesses = new(StringComparer.Ordinal)
    {
        ["public"] = "Public", ["protected"] = "Protected", ["protected internal"] = "Protected Friend", ["internal"] = "Friend", ["private"] = "Private",
    };

    /// <summary>A component's properties as its designer lists them in Visual Basic: a field's access in its words, Friend where nothing
    /// is said of it.</summary>
    public static IReadOnlyList<DesignProperty> Listed(IReadOnlyList<DesignProperty> properties)
    {
        return [.. properties.Select(p => p is { Name: "Modifiers", DesignOnly: true } access
            ? access with { Text = Said(access.Text), Default = "Friend", Set = Said(access.Text) != "Friend", Choices = access.Choices is { } choices ? [.. choices.Select(Said)] : null } : p)];

        static string Said(string access) => access.Replace("Internal", "Friend", StringComparison.Ordinal);
    }

    public override bool IsBasic => true;

    public override string Access => "internal";

    public override StringComparer Names => StringComparer.OrdinalIgnoreCase;

    public override string Cased(string name) => char.ToUpperInvariant(name[0]) + name[1..];

    public override string Kept(string name) => Cased(name);

    public override string? Statement(DesignerStatement statement) => statement.Act switch
    {
        DesignerAct.Create when statement.Value is { } made => $"{Member(statement.Target)} = {Value(made)}",
        DesignerAct.Assign when statement.Value is { } value => $"{Path(statement.Target, statement.Member!)} = {Value(value)}",
        DesignerAct.Hook when statement.Value is { } handler => $"AddHandler {Path(statement.Target, statement.Member!)}, {Handler(handler)}",
        DesignerAct.Call => $"{Called(statement)}({Arguments(statement.Arguments ?? [])})",
        DesignerAct.Other when statement.Target.Length > 0 && statement.Value is { Kind: DesignerValueKinds.Declared, Type: { } declared } => $"Dim {Escaped(statement.Target)} As {Typed(declared)}",
        DesignerAct.Other when statement.Target.Length > 0 && statement.Value is { Type: { } type } local => $"Dim {Escaped(statement.Target)} As {Typed(type)} = {Value(local)}",
        _ => null,
    };

    /// <summary>A field's declaration: a component's WithEvents, but the container's, which raises nothing the form hears.</summary>
    public override string Declaration(DesignerField field) =>
        $"{Accesses.GetValueOrDefault(field.Modifiers, "Private")} {(field.Name == FormModel.Container || field.Mute ? string.Empty : "WithEvents ")}{Escaped(field.Name)} As {Typed(field.Type)}";

    public override IReadOnlyList<string> Header(string section) => Qualified ? ["'", $"'{section}", "'"] : ["' ", $"' {section}", "' "];

    protected override string Member(string name) => Qualified && !IsLocal(name) ? $"Me.{Escaped(name)}" : Escaped(name);

    private string Called(DesignerStatement call)
    {
        string path = Path(call.Target, call.Member!);
        if (call.Via is not { } via)
        {
            return path;
        }
        int dot = path.LastIndexOf('.');
        return $"CType({(dot < 0 ? "Me" : path[..dot])}, {Typed(via)}).{path[(dot + 1)..]}";
    }

    private string Handler(DesignerValue handler) => handler switch
    {
        { Kind: DesignerValueKinds.New, Arguments: [{ Kind: DesignerValueKinds.Name, Name: { } method }] } => $"AddressOf {Member(method)}",
        { Kind: DesignerValueKinds.Name, Name: { } method } => $"AddressOf {Member(method)}",
        _ => Value(handler),
    };

    public override string Value(DesignerValue value) => value.Kind switch
    {
        DesignerValueKinds.Literal => Literal(value),
        DesignerValueKinds.Name => Named(value.Name!),
        DesignerValueKinds.New => $"New {Typed(value.Type ?? string.Empty)}({Arguments(value.Arguments ?? [])})",
        DesignerValueKinds.Call => $"{Named(value.Name!)}({Arguments(value.Arguments ?? [])})",
        DesignerValueKinds.Array => $"{(value.Type is { } element ? $"New {Typed(element)}() " : string.Empty)}{{{Arguments(value.Arguments ?? [])}}}",
        DesignerValueKinds.Cast when value.Arguments is [var cast] => $"CType({Value(cast)}, {Typed(value.Type!)})",
        DesignerValueKinds.Or when value.Arguments is [var left, var right] => Qualified ? Ored(left, right) : $"{Value(left)} Or {Value(right)}",
        DesignerValueKinds.Negate when value.Arguments is [var negated] => $"-{(negated.Kind is DesignerValueKinds.Or or DesignerValueKinds.Negate ? $"({Value(negated)})" : Value(negated))}",
        DesignerValueKinds.TypeOf => $"GetType({Typed(value.Type!)})",
        _ => value.Text ?? string.Empty,
    };

    /// <summary>Flags ored as CodeDOM writes them: in parentheses, the operator on a line of its own where either side is itself
    /// an operation, the line before it going on.</summary>
    private string Ored(DesignerValue left, DesignerValue right) =>
        $"({Value(left)} {(left.Kind == DesignerValueKinds.Or || right.Kind == DesignerValueKinds.Or ? "_\n    " : string.Empty)}Or {Value(right)})";

    private string Named(string name) => name == FormModel.This ? "Me" : Qualifies(name) ? $"Me.{Dotted(name)}" : Dotted(name);

    /// <summary>A type by its written name, as the language names it.</summary>
    private string Typed(string type) => type == "System.DateTime" ? "Date"
        // By the System every file of a project is read in, as .NET's designer names it.
        : !Qualified && type.StartsWith("System.ComponentModel.", StringComparison.Ordinal) ? type["System.".Length..]
        : VisualBasicNames.Type(type) is var named && named.IndexOfAny(['(', '.']) < 0 ? Bare(type, named) : named;

    /// <summary>A type's own name, in brackets where it is a word of the language's that is none of its types'.</summary>
    private static string Bare(string type, string named) => named == type ? Escaped(named) : named;

    /// <summary>A dotted name, each part of it in brackets where CodeDOM would write it so, elsewhere the first alone, which must be.</summary>
    private string Dotted(string name) => string.Join('.', name.Split('.').Select((part, i) => i == 0 || Qualified ? Escaped(part) : part));

    /// <summary>What knows the language's words, asked nothing else, as it writes for one at a time.</summary>
    private static readonly VBCodeProvider Words = new();

    /// <summary>The characters of a text CodeDOM writes on a line.</summary>
    private const int LineLength = 80;

    public override bool IsWord(string name) => Escaped(name) != name;

    /// <summary>A name in brackets where it is a word of the language's.</summary>
    private static string Escaped(string name) => name.Length == 0 ? name : Words.CreateEscapedIdentifier(name);

    private string Literal(DesignerValue literal)
    {
        string text = literal.Text ?? string.Empty;
        return literal.Type switch
        {
            "null" => "Nothing",
            "bool" => text == "true" ? "True" : "False",
            "string" => Quoted(text),
            "char" => Qualified || char.IsControl(text[0]) || text[0] is '\u201C' or '\u201D' or '\uFF02' ? Numbered(text[0]) : text is "\"" ? "\"\"\"\"c" : $"\"{text}\"c",
            "float" => Qualified ? Pointed(text) + "!" : text + "F",
            "double" => (Qualified ? Pointed(text) : text) + "R",
            "decimal" => text + "D",
            "uint" => text + "UI",
            "ulong" => text + "UL",
            "long" => text + "L",
            _ => text,
        };
    }

    /// <summary>A whole number with the point Visual Studio gives one of a fraction's type (<c>6.0!</c>).</summary>
    private static string Pointed(string number) => number.AsSpan().IndexOfAny('.', 'E') < 0 ? number + ".0" : number;

    /// <summary>A character by its number.</summary>
    private string Numbered(char character) => $"{(Qualified ? "Global.Microsoft.VisualBasic." : string.Empty)}ChrW({((int)character).ToString(CultureInfo.InvariantCulture)})";

    /// <summary>A text between quotes, a quote in it doubled, joined with what no line of code holds: in a qualified file by its
    /// characters' numbers, going on in a line of its own after each 80 as CodeDOM's does, else by the language's own names.</summary>
    private string Quoted(string text)
    {
        List<string> parts = [];
        StringBuilder run = new();
        for (int i = 0; i < text.Length; i++)
        {
            string? named = text[i] switch
            {
                '\r' when !Qualified && i + 1 < text.Length && text[i + 1] == '\n' => "vbCrLf",
                '\r' when !Qualified => "vbCr",
                '\n' when !Qualified => "vbLf",
                '\t' when !Qualified => "vbTab",
                // The compiler reads any of its other quotes, doubled, as a plain one.
                '\r' or '\n' or '\t' or '\0' or '\u2028' or '\u2029' or '\u0085' or '\u201C' or '\u201D' or '\uFF02' => Numbered(text[i]),
                _ when CSharpLiterals.IsHalf(text, i) => Numbered(text[i]),
                _ => null,
            };
            if (named is not null)
            {
                End();
                parts.Add(named);
                i += named == "vbCrLf" ? 1 : 0;
            }
            else
            {
                run.Append(text[i]);
                if (text[i] == '"')
                {
                    run.Append(text[i]);
                }
            }
            if (Qualified && i > 0 && i % LineLength == 0)
            {
                if (char.IsHighSurrogate(text[i]) && i < text.Length - 1 && char.IsLowSurrogate(text[i + 1]))
                {
                    run.Append(text[++i]);
                }
                if (i < text.Length - 1)
                {
                    End();
                    parts[^1] += " & _\n   ";
                }
            }
        }
        End();
        if (parts is [var only] && only.EndsWith(')'))
        {
            // A character by its number alone is a Char, which a place that takes any object keeps as one.
            parts.Add("\"\"");
        }
        return parts.Count == 0 ? "\"\"" : string.Join(" & ", parts).Replace("& _\n    & ", "& _\n    ", StringComparison.Ordinal);

        void End()
        {
            if (run.Length > 0)
            {
                parts.Add($"\"{run}\"");
                run.Clear();
            }
        }
    }
}
