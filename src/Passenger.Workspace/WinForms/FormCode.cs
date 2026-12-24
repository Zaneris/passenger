using System.Text;
using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>Designer code written as the classic Windows Forms designer writes it, from a design's statements and fields: a
/// file of .NET Framework's designer (<c>qualified</c>) as CodeDOM's C# writes it (<c>this.</c>, casts and operations in
/// parentheses, an array's items a line each at the statement's own column), any other as .NET's designer writes it (the
/// class's members by name alone, flags ored bare, handlers by their methods' names). Types and names are written as the
/// values hold them, so code read from a designer's file is written again as it stood. Lines break with '\n', each later
/// line at the first's column. Literals follow CodeDOM's C# generator (dotnet/runtime, MIT).</summary>
public sealed class FormCode(bool qualified, IReadOnlySet<string> members, IReadOnlySet<string>? locals = null)
{
    /// <summary>Whether the file writes its code as .NET Framework's designer did.</summary>
    public bool Qualified => qualified;

    /// <summary>The code with one more member of the class, a component an edit makes.</summary>
    public FormCode Knowing(string member) => new(qualified, new HashSet<string>(members, StringComparer.Ordinal) { member }, locals);

    /// <summary>The code with one more local of InitializeComponent, an item an edit makes.</summary>
    public FormCode KnowingLocal(string local) => new(qualified, members, new HashSet<string>(locals ?? new HashSet<string>(), StringComparer.Ordinal) { local });

    /// <summary>The column CodeDOM breaks a long string's literal at.</summary>
    private const int LineLength = 80;

    /// <summary>A statement's code; null for one no designer writes (an <see cref="DesignerAct.Other"/> but a local).</summary>
    public string? Statement(DesignerStatement statement) => statement.Act switch
    {
        DesignerAct.Create when statement.Value is { } made => $"{Member(statement.Target)} = {Value(made)};",
        DesignerAct.Assign when statement.Value is { } value => $"{Path(statement.Target, statement.Member!)} = {Value(value)};",
        DesignerAct.Hook when statement.Value is { } handler => $"{Path(statement.Target, statement.Member!)} += {Handler(handler)};",
        DesignerAct.Call => $"{Called(statement)}({Arguments(statement.Arguments ?? [])});",
        DesignerAct.Other when statement.Target.Length > 0 && statement.Value is { Kind: DesignerValueKinds.Declared, Type: { } declared } => $"{declared} {statement.Target};",
        DesignerAct.Other when statement.Target.Length > 0 && statement.Value is { Type: { } type } local => $"{type} {statement.Target} = {Value(local)};",
        _ => null,
    };

    /// <summary>A field's declaration.</summary>
    public static string Field(DesignerField field) => $"{field.Modifiers} {field.Type} {field.Name};";

    /// <summary>A component's section comment, as the designer heads its statements: its name between two empty comments.</summary>
    public static IReadOnlyList<string> Header(string section) => ["// ", $"// {section}", "// "];

    /// <summary>InitializeComponent's body as its lines, unindented: each statement under its section's comment where it is the
    /// first of that section; null where a statement is one no designer writes.</summary>
    public IReadOnlyList<string>? Method(IReadOnlyList<DesignerStatement> statements)
    {
        List<string> lines = [];
        for (int i = 0; i < statements.Count; i++)
        {
            if (statements[i].Section is { } section && (i == 0 || statements[i - 1].Section != section))
            {
                lines.AddRange(Header(section));
            }
            if (Statement(statements[i]) is not { } written)
            {
                return null;
            }
            lines.AddRange(written.Split('\n'));
        }
        return lines;
    }

    /// <summary>InitializeComponent's body as the file holds it: <see cref="Method"/>'s lines, and in a qualified file the
    /// blank line .NET Framework's designer leaves before the method's closing brace.</summary>
    public IReadOnlyList<string>? Body(IReadOnlyList<DesignerStatement> statements)
    {
        IReadOnlyList<string>? lines = Method(statements);
        return lines is not null && qualified ? [.. lines, string.Empty] : lines;
    }

    /// <summary>What a call is made on and its method: through the interface it names, a cast in parentheses.</summary>
    private string Called(DesignerStatement call)
    {
        string path = Path(call.Target, call.Member!);
        if (call.Via is not { } via)
        {
            return path;
        }
        int dot = path.LastIndexOf('.');
        string on = dot < 0 ? "this" : path[..dot];
        string method = path[(dot + 1)..];
        return qualified ? $"(({via})({on})).{method}" : $"(({via}){on}).{method}";
    }

    /// <summary>A component's member by its dotted name: the root's own (an empty field), a field's, or a local's method (the
    /// resource manager's), which no <c>this.</c> reaches.</summary>
    private string Path(string target, string member) => target.Length == 0
        ? locals?.Contains(member.Split('.')[0]) == true ? member : Member(member)
        : $"{Member(target)}.{member}";

    /// <summary>A member of the class, with <c>this.</c> in a qualified file; a local of InitializeComponent as it is.</summary>
    private string Member(string name) => qualified && locals?.Contains(name) != true ? $"this.{name}" : name;

    /// <summary>A handler hooked to an event: a qualified file's delegate made of the class's method.</summary>
    private string Handler(DesignerValue handler) => handler switch
    {
        { Kind: DesignerValueKinds.New, Type: { } type, Arguments: [{ Kind: DesignerValueKinds.Name, Name: { } method }] } => $"new {type}({Member(method)})",
        { Kind: DesignerValueKinds.Name, Name: { } method } => Member(method),
        _ => Value(handler),
    };

    /// <summary>A value as the file writes it.</summary>
    public string Value(DesignerValue value) => value.Kind switch
    {
        DesignerValueKinds.Literal => Literal(value),
        DesignerValueKinds.Name => Named(value.Name!),
        DesignerValueKinds.New => $"new {value.Type}({Arguments(value.Arguments ?? [])})",
        DesignerValueKinds.Call => $"{Named(value.Name!)}({Arguments(value.Arguments ?? [])})",
        DesignerValueKinds.Array => Array(value),
        DesignerValueKinds.Cast when value.Arguments is [var cast] => qualified ? $"(({value.Type})({Value(cast)}))" : $"({value.Type}){Operand(cast)}",
        DesignerValueKinds.Or when value.Arguments is [var left, var right] => qualified ? Ored(left, right) : $"{Value(left)} | {Value(right)}",
        DesignerValueKinds.Negate when value.Arguments is [var negated] => $"-{Operand(negated)}",
        DesignerValueKinds.TypeOf => $"typeof({value.Type})",
        _ => value.Text ?? string.Empty,
    };

    /// <summary>Flags ored as CodeDOM writes them: in parentheses, the operator on a line of its own where either side is
    /// itself an operation.</summary>
    private string Ored(DesignerValue left, DesignerValue right) =>
        $"({Value(left)} {(left.Kind == DesignerValueKinds.Or || right.Kind == DesignerValueKinds.Or ? "\n" : string.Empty)}| {Value(right)})";

    /// <summary>A name as the class reads it: a qualified file's own component (a field, the container) after <c>this.</c>.</summary>
    private string Named(string name)
    {
        int dot = name.IndexOf('.');
        string first = dot < 0 ? name : name[..dot];
        return qualified && name != "this" && members.Contains(first) ? $"this.{name}" : name;
    }

    /// <summary>An operand of a cast or a sign: in parentheses where it is an operation, a cast or a negative number.</summary>
    private string Operand(DesignerValue value)
    {
        string written = Value(value);
        return value.Kind is DesignerValueKinds.Or or DesignerValueKinds.Cast || written.StartsWith('-') ? $"({written})" : written;
    }

    private string Array(DesignerValue array)
    {
        IReadOnlyList<DesignerValue> items = array.Arguments ?? [];
        string type = array.Type is { } element ? $"{element}[]" : "[]";
        if (qualified)
        {
            // CodeDOM's items a line each, the brace closing on the last; the file's designer puts them at the statement's column.
            return $"new {type} {{\n{string.Join(",\n", items.Select(Value))}}}";
        }
        return items.Count == 0 ? $"new {type} {{ }}" : $"new {type} {{ {Arguments(items)} }}";
    }

    private string Arguments(IReadOnlyList<DesignerValue> arguments) => string.Join(", ", arguments.Select(Value));

    /// <summary>A literal as CodeDOM's C# writes it: a float with F, a double with D, a decimal with m, an unsigned with u.</summary>
    private string Literal(DesignerValue literal)
    {
        string text = literal.Text ?? string.Empty;
        return literal.Type switch
        {
            "null" => "null",
            "string" => qualified ? Quoted(text) : CSharpLiterals.Quoted(text),
            "char" => CSharpLiterals.Quoted(text, '\''),
            "float" => text + "F",
            "double" => text + "D",
            "decimal" => text + "m",
            "uint" => text + "u",
            "ulong" => text + "ul",
            "long" => text + "L",
            _ => text,
        };
    }

    /// <summary>A string as CodeDOM quotes it: C's escapes, a quote of either kind escaped, broken every 80 characters
    /// into a sum in parentheses; a string of 256 to 1500 characters without a NUL verbatim.</summary>
    private static string Quoted(string value)
    {
        if (value.Length is >= 256 and <= 1500 && !value.Contains('\0'))
        {
            return $"@\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
        }
        StringBuilder written = new(value.Length + 5);
        written.Append('"');
        bool broken = false;
        for (int i = 0; i < value.Length; i++)
        {
            written.Append(value[i] switch
            {
                '\r' => "\\r",
                '\t' => "\\t",
                '"' => "\\\"",
                '\'' => "\\'",
                '\\' => "\\\\",
                '\0' => "\\0",
                '\n' => "\\n",
                '\u2028' or '\u2029' or '\u0085' => $"\\u{(int)value[i]:X4}",
                _ => value[i].ToString(),
            });
            if (i > 0 && i % LineLength == 0)
            {
                if (char.IsHighSurrogate(value[i]) && i < value.Length - 1 && char.IsLowSurrogate(value[i + 1]))
                {
                    written.Append(value[++i]);
                }
                if (i != value.Length - 1)
                {
                    written.Append("\" +\n\"");
                    broken = true;
                }
            }
        }
        written.Append('"');
        return broken ? $"({written})" : written.ToString();
    }
}
