using System.Globalization;
using System.Text;

namespace Passenger.Tests.Debugging;

/// <summary>A C# program made at random from a seed, which runs the same however often it is run and says what it did: before each
/// statement that begins a line, the call it is in, the line and every local's value, where it is built with LOG; built
/// without, those calls are none of it and its lines and columns stay as they were. What a recording says of the one is held
/// against what the other says.</summary>
internal sealed class RandomPrograms(int seed)
{
    private readonly Random random = new(seed);
    private readonly StringBuilder text = new();
    private int line = 1;
    private int depth;
    private int names;
    private int loops;

    /// <summary>A local or parameter in scope: its name, its type, and whether statements set it.</summary>
    private sealed record Local(string Name, string Type, bool Set = true);

    /// <summary>A method: its name, its parameters' types, what it returns, and how it is called.</summary>
    private sealed record Method(string Name, string[] Takes, string Returns, string Kind);

    private readonly List<Method> methods = [];
    private Method current = null!;
    private readonly List<Local> scope = [];

    private static readonly string[] Values = ["int", "long", "double", "string", "bool", "decimal", "byte", "Colour", "int?", "Pair", "short", "uint", "float"];

    /// <summary>The program's text: <paramref name="count"/> methods calling those before them, each called a few times.</summary>
    public string Text(int count)
    {
        foreach (string head in Head.Split('\n'))
        {
            Line(head.TrimEnd('\r'));
        }
        for (int i = 0; i < count; i++)
        {
            string kind = random.Next(12) switch { 0 => "async", 1 => "iterator", 2 or 3 or 4 => "instance", _ => "static" };
            Method made = new($"M{i}", [.. Enumerable.Range(0, random.Next(4)).Select(_ => Pick(Values))], kind == "iterator" ? "int" : Pick(Values), kind);
            Write(made);
            methods.Add(made);
        }
        Line("    static void Main()");
        Line("    {");
        depth = 2;
        foreach (Method method in methods)
        {
            for (int times = random.Next(1, 4); times > 0; times--)
            {
                Line($"        try {{ {Call(method, constants: true)}; }} catch (Exception e) {{ Console.WriteLine(e.GetType().Name); }}");
            }
        }
        Line("        Log.Close();");
        Line("        Console.WriteLine(\"ended\"); // ended");
        Line("    }");
        Line("}");
        return text.ToString();
    }

    private void Line(string written)
    {
        text.Append(written).Append('\n');
        line++;
    }

    private string Pick(string[] of) => of[random.Next(of.Length)];

    private void Write(Method method)
    {
        current = method;
        scope.Clear();
        string parameters = string.Concat(method.Takes.Index().Select(t => $", {t.Item} p{t.Index}"));
        string returned = method.Kind switch { "async" => $"async Task<{method.Returns}>", "iterator" => "IEnumerable<int>", _ => method.Returns };
        Line($"    {(method.Kind == "instance" ? string.Empty : "static ")}{returned} {method.Name}(int id{parameters})");
        Line("    {");
        depth = 2;
        scope.Add(new Local("id", "int", false));
        scope.AddRange(method.Takes.Index().Select(t => new Local($"p{t.Index}", t.Item)));
        Block(random.Next(3, 9), 0);
        if (method.Kind == "iterator")
        {
            Statement($"yield return {Value("int", 1)};");
        }
        else
        {
            Statement($"return {Value(method.Returns, 2)};");
        }
        Line("    }");
    }

    /// <summary>A statement that begins a line, what the log says before it on the same line, as the columns stay without it.</summary>
    private void Statement(string statement, bool logged = true)
    {
        string pad = new(' ', depth * 4);
        string said = logged ? $"Log.At(id, {line.ToString(CultureInfo.InvariantCulture)}, {string.Join(", ", scope.Where(l => l.Name != "id").SelectMany(Said))}); ".Replace(", )", ")", StringComparison.Ordinal) : string.Empty;
        Line($"{pad}{said}/**/ {statement}");
    }

    private static IEnumerable<string> Said(Local local) => local.Type == "Pair"
        ? [$"\"{local.Name}.A\", {local.Name}.A", $"\"{local.Name}.B\", {local.Name}.B", $"\"{local.Name}.C\", {local.Name}.C", $"\"{local.Name}.K\", {local.Name}.K"]
        : [$"\"{local.Name}\", {local.Name}"];

    private void Block(int statements, int nested)
    {
        int held = scope.Count;
        for (int i = 0; i < statements; i++)
        {
            One(nested);
        }
        scope.RemoveRange(held, scope.Count - held);
    }

    private void Braced(Action inside)
    {
        Line(new string(' ', depth * 4) + "{");
        depth++;
        int held = scope.Count;
        inside();
        scope.RemoveRange(held, scope.Count - held);
        depth--;
        Line(new string(' ', depth * 4) + "}");
    }

    private void One(int nested)
    {
        int choice = random.Next(nested < 3 ? 34 : 20);
        switch (choice)
        {
            case < 6:
            {
                string type = Pick([.. Values, "List<int>", "int[]", "Node", "Dictionary<string, int>", "object", "Node", "List<double>"]);
                string name = $"v{names++}";
                string value = Value(type, 2);
                Statement($"{type} {name} = {value};");
                scope.Add(new Local(name, type));
                break;
            }
            case < 11 when Any(l => l.Set && Values.Contains(l.Type)) is { } set:
                Statement($"{set.Name} = {Value(set.Type, 2)};");
                break;
            case 11 when Any(l => l.Set && l.Type is "int" or "long" or "double" or "decimal" or "uint" or "short" or "byte" or "float") is { } added:
                Statement(random.Next(2) == 0 ? $"{added.Name}++;" : $"{added.Name} += {(added.Type is "short" or "byte" ? "1" : Value(added.Type, 1))};");
                break;
            case 12 when Any(l => l.Set && l.Type == "Pair") is { } pair:
                Statement(random.Next(4) switch
                {
                    0 => $"{pair.Name}.A = {Value("int", 1)};",
                    1 => $"{pair.Name}.B = {Value("double", 1)};",
                    2 => $"{pair.Name}.C = {Value("string", 1)};",
                    _ => $"{pair.Name}.Grow({Value("int", 1)});",
                });
                break;
            case 13 when Any(l => l.Type == "Node") is { } node:
                Statement(random.Next(5) switch
                {
                    0 => $"{node.Name}.Count = {Value("int", 1)};",
                    1 => $"{node.Name}.Price = {Value("double", 1)};",
                    2 => $"{node.Name}.Next = {Value("Node", 1)};",
                    3 => $"{node.Name}.Both = {Value("Pair", 1)};",
                    _ => $"{node.Name}.Name += {Value("string", 1)};",
                });
                break;
            case 14 when Any(l => l.Type == "List<int>") is { } list:
                Statement(random.Next(3) switch { 0 => $"{list.Name}.Add({Value("int", 1)});", 1 => $"{list.Name}.Sort();", _ => $"{list.Name}.RemoveAll(x => x > {Value("int", 0)});" });
                break;
            case 15 when Any(l => l.Set && l.Type == "int") is { } taken:
                Statement(random.Next(4) switch
                {
                    0 => $"int.TryParse({Value("string", 1)}, out {taken.Name});",
                    1 => $"Swap(ref {taken.Name}, {Value("int", 1)});",
                    2 when Any(l => l.Type == "Dictionary<string, int>") is { } map => $"{map.Name}.TryGetValue({Value("string", 1)}, out {taken.Name});",
                    _ => $"Interlocked.Add(ref {taken.Name}, {Value("int", 1)});",
                });
                break;
            case 16 when methods.Count > 0:
                Statement($"{Call(methods[random.Next(methods.Count)])};");
                break;
            case 17 when Any(l => l.Type == "Dictionary<string, int>") is { } held:
                Statement($"{held.Name}[{Value("string", 1)} ?? \"\"] = {Value("int", 1)};");
                break;
            case 18 when current.Kind == "async":
                Statement("await Task.Yield();");
                break;
            case 18 when current.Kind == "iterator":
                Statement($"yield return {Value("int", 1)};");
                break;
            case 18:
                Statement($"total += {Value("double", 1)};");
                break;
            case 19 when Any(l => l.Type == "int[]") is { } array:
                Statement($"if ({array.Name}.Length > 0) {array.Name}[{Value("int", 0)} & 1 & ({array.Name}.Length - 1)] = {Value("int", 1)};");
                break;
            case 20 or 21:
                Statement($"if ({Value("bool", 2)})");
                Braced(() => Block(random.Next(1, 4), nested + 1));
                if (random.Next(2) == 0)
                {
                    Line(new string(' ', depth * 4) + "else");
                    Braced(() => Block(random.Next(1, 3), nested + 1));
                }
                break;
            case 22 or 23 when loops < 2:
            {
                string i = $"i{names++}";
                Statement($"for (int {i} = 0; {i} < {random.Next(1, 7)}; {i}++)");
                Loop([new Local(i, "int", false)], nested);
                break;
            }
            case 24 or 25 when loops < 2:
            {
                (string over, string type) = random.Next(6) switch
                {
                    0 => ("\"héllo\"", "char"),
                    1 when Any(l => l.Type == "List<double>") is { } doubles => ($"{doubles.Name}.ToArray()", "double"),
                    2 => ($"Enumerable.Range(0, {random.Next(1, 5)}).Select(x => x * 1.5)", "double"),
                    3 => ("new[] { new Pair(1, 2.5, \"a\"), default }", "Pair"),
                    4 when methods.Find(m => m.Kind == "iterator") is { } iterates => (Raw(iterates), "int"),
                    _ => ($"new List<int> {{ 1, {Value("int", 0)}, 3 }}", "int"),
                };
                string each = $"e{names++}";
                Statement($"foreach ({type} {each} in {over})");
                Loop([new Local(each, type, false)], nested);
                break;
            }
            case 26 when loops < 2:
            {
                string n = $"n{names++}";
                Statement($"int {n} = {random.Next(1, 6)};");
                scope.Add(new Local(n, "int", false));
                Statement($"while ({n}-- > 0{(random.Next(2) == 0 ? $" && {Value("bool", 1)}" : string.Empty)})", logged: false);
                Loop([], nested);
                break;
            }
            case 27 or 28:
                Statement("try");
                Braced(() =>
                {
                    Block(random.Next(1, 3), nested + 1);
                    if (random.Next(2) == 0)
                    {
                        Statement(random.Next(5) switch
                        {
                            0 => "throw new InvalidOperationException(\"no\");",
                            1 => $"Console.Out.Write(int.Parse(\"x{random.Next(9)}\"));",
                            2 => "Fail(id);",
                            3 => $"Console.Out.Write(10 / (id & 0));",
                            _ => "((Node?)null)!.Count = 1;",
                        });
                        Statement("total++;");
                    }
                });
                if (random.Next(3) > 0 && current.Kind != "iterator")
                {
                    string caught = $"x{names++}";
                    Line(new string(' ', depth * 4) + (random.Next(3) switch { 0 => $"catch (Exception {caught}) when ({caught}.Message.Length > {random.Next(4)})", 1 => $"catch (Exception {caught})", _ => "catch" }));
                    Braced(() => Block(random.Next(1, 3), nested + 1));
                    if (random.Next(2) == 0)
                    {
                        Line(new string(' ', depth * 4) + "finally");
                        Braced(() => Block(random.Next(1, 3), nested + 1, noYield: true));
                    }
                }
                else
                {
                    Line(new string(' ', depth * 4) + "finally");
                    Braced(() => Block(random.Next(1, 3), nested + 1, noYield: true));
                }
                break;
            case 29:
                bool ofText = random.Next(2) == 0;
                Statement($"switch ({(ofText ? Value("string", 1) : $"{Value("int", 1)} & 3")})");
                Line(new string(' ', depth * 4) + "{");
                depth++;
                for (int c = 0; c < 3; c++)
                {
                    Line(new string(' ', depth * 4) + (ofText ? $"case \"{"abc"[c]}\":" : $"case {c}:"));
                    Braced(() => { Block(random.Next(1, 3), nested + 1); Statement("break;"); });
                }
                Line(new string(' ', depth * 4) + "default:");
                Braced(() => { Block(1, nested + 1); Statement("break;"); });
                depth--;
                Line(new string(' ', depth * 4) + "}");
                break;
            case 30 when Any(l => l.Type is "object" or "Node") is { } what:
            {
                string named = $"w{names++}";
                Statement($"if ({what.Name} is {(what.Type == "Node" ? "Node" : Pick(["int", "string", "Node"]))} {named})");
                Braced(() => Block(random.Next(1, 3), nested + 1));
                break;
            }
            case 31 when Any(l => l.Type is "int" or "double" && l.Set) is { } captured && current.Kind == "static" && loops == 0:
                // Another call of its own, as a captured local is a field of an object its lambda holds.
                Statement($"total += Apply(x => x + {Value("double", 0)}, {captured.Name});");
                break;
            default:
                Statement($"last = {Value("string", 2)};");
                break;
        }
    }

    private void Block(int statements, int nested, bool noYield)
    {
        Method was = current;
        // An iterator yields in no finally, and an async method's await there is its compiler's own code.
        current = noYield && current.Kind is "iterator" or "async" ? current with { Kind = "static " } : current;
        Block(statements, nested);
        current = was;
    }

    private void Loop(Local[] its, int nested)
    {
        loops++;
        Braced(() =>
        {
            scope.AddRange(its);
            Block(random.Next(1, 4), nested + 1);
            if (random.Next(4) == 0)
            {
                Statement($"if ({Value("bool", 1)}) {(random.Next(2) == 0 ? "break" : "continue")};");
                Statement("last = \"on\";");
            }
        });
        loops--;
    }

    private Local? Any(Func<Local, bool> of)
    {
        Local[] found = [.. scope.Where(of)];
        return found.Length == 0 ? null : found[random.Next(found.Length)];
    }

    private string Raw(Method method, bool constants = false) =>
        $"{(method.Kind == "instance" ? "One." : string.Empty)}{method.Name}(Ids.Next(){string.Concat(method.Takes.Select(t => ", " + (constants ? Constant(t) : Value(t, 1))))})";

    private string Call(Method method, bool constants = false) => method.Kind switch
    {
        "async" => $"{Raw(method, constants)}.GetAwaiter().GetResult()",
        "iterator" => $"Console.Out.Write({Raw(method, constants)}.Take({random.Next(1, 9)}).Count())",
        _ => Raw(method, constants),
    };

    private string Constant(string type) => type switch
    {
        "int" => random.Next(-5, 100).ToString(CultureInfo.InvariantCulture),
        "short" => $"(short){random.Next(0, 3000)}",
        "byte" => $"(byte){random.Next(0, 256)}",
        "uint" => $"{random.Next()}u",
        "long" => $"{random.NextInt64(1L << 40)}L",
        "double" => (random.Next(-1000, 1000) / 8.0).ToString("0.0###", CultureInfo.InvariantCulture) + "d",
        "float" => (random.Next(-1000, 1000) / 8.0).ToString("0.0###", CultureInfo.InvariantCulture) + "f",
        "decimal" => (random.Next(-10000, 10000) / 100m).ToString(CultureInfo.InvariantCulture) + "m",
        "string" => Pick(["\"a\"", "\"b\"", "\"12\"", "\"\"", "(string)null", "\"some longer text, of more characters than a copy of it holds, so that it is cut where it ends\""]),
        "bool" => Pick(["true", "false"]),
        "Colour" => Pick(["Colour.Red", "Colour.Green", "(Colour)7"]),
        "int?" => Pick(["null", "5", "(int?)-1"]),
        "Pair" => $"new Pair({random.Next(9)}, {random.Next(9)}.5, \"p\")",
        "Node" => Pick(["null", $"new Node({random.Next(9)})", "One"]),
        "List<int>" => "new List<int> { 3, 1, 2 }",
        "List<double>" => "new List<double> { 0.5, 1.25 }",
        "int[]" => Pick(["new int[2]", "new[] { 4, 5, 6 }", "new int[0]"]),
        "Dictionary<string, int>" => "new Dictionary<string, int> { [\"a\"] = 1, [\"12\"] = 7 }",
        _ => Pick(["null", "5", "\"boxed\"", "new Node(2)"]),
    };

    /// <summary>An expression of a type, at most <paramref name="deep"/> operations deep.</summary>
    private string Value(string type, int deep)
    {
        if (deep == 0 || random.Next(6) == 0)
        {
            return Any(l => l.Type == type) is { } local && random.Next(4) > 0 ? local.Name : type is "string" or "Node" or "object" && random.Next(3) > 0 ? Constant(type) : Constant(type);
        }
        int d = deep - 1;
        if (random.Next(7) == 0 && methods.FindAll(m => m.Returns == type && m.Kind is not "iterator") is { Count: > 0 } calls && loops == 0)
        {
            return Call(calls[random.Next(calls.Count)]);
        }
        if (random.Next(5) == 0)
        {
            return $"({Value("bool", d)} ? {Value(type, d)} : {Value(type, d)})";
        }
        string node = Any(l => l.Type == "Node") is { } held ? $"({held.Name} ?? One)" : "One";
        return type switch
        {
            "int" => random.Next(14) switch
            {
                0 or 1 => $"unchecked({Value("int", d)} {Pick(["+", "-", "*", "&", "|", "^"])} {Value("int", d)})",
                2 => $"({Value("int", d)} % {random.Next(2, 9)})",
                3 => $"unchecked((int){Value("double", d)})",
                4 => $"({Value("string", d)} ?? \"\").Length",
                5 when Any(l => l.Type == "List<int>") is { } list => $"{list.Name}.Count",
                6 when Any(l => l.Type == "List<int>") is { } list => $"{list.Name}.Sum()",
                7 => $"{node}.Count",
                8 when Any(l => l.Type == "Pair") is { } pair => $"{pair.Name}.A",
                9 => $"Math.Max({Value("int", d)}, {Value("int", d)})",
                10 when Any(l => l.Type == "int[]") is { } array => $"({array.Name}.Length > 1 ? {array.Name}[1] : {array.Name}.Length)",
                11 when Any(l => l.Type == "int?") is { } maybe => random.Next(2) == 0 ? $"({maybe.Name} ?? {Value("int", d)})" : $"{maybe.Name}.GetValueOrDefault()",
                12 => $"({Value("int", d)} >> {random.Next(1, 5)})",
                _ => $"unchecked((int){Value("long", d)})",
            },
            "long" => random.Next(3) switch { 0 => $"((long){Value("int", d)} << {random.Next(1, 20)})", 1 => $"unchecked({Value("long", d)} * {Value("int", d)})", _ => $"({Value("long", d)} ^ {Value("long", d)})" },
            "uint" => random.Next(3) switch { 0 => $"unchecked((uint){Value("int", d)})", 1 => $"({Value("uint", d)} / {random.Next(1, 9)}u)", _ => $"({Value("uint", d)} >> 3)" },
            "short" => $"unchecked((short){Value("int", d)})",
            "byte" => $"unchecked((byte){Value("int", d)})",
            "float" => random.Next(2) == 0 ? $"({Value("float", d)} * {Value("float", d)})" : $"(float){Value("double", d)}",
            "double" => random.Next(7) switch
            {
                0 or 1 => $"({Value("double", d)} {Pick(["+", "-", "*", "/"])} {Value("double", d)})",
                2 => $"{node}.Price",
                3 when Any(l => l.Type == "Pair") is { } pair => $"{pair.Name}.B",
                4 => $"Math.Round({Value("double", d)}, 1)",
                5 when Any(l => l.Type == "List<double>") is { } list => $"{list.Name}[0]",
                _ => $"(double){Value("int", d)}",
            },
            "decimal" => random.Next(4) switch
            {
                0 => $"({Value("decimal", d)} + {Value("decimal", d)})",
                1 => $"({Value("decimal", d)} * {random.Next(1, 4)})",
                2 => $"{node}.Cost",
                _ => $"(decimal){Value("int", d)}",
            },
            "string" => random.Next(9) switch
            {
                0 => $"({Value("string", d)} + {Value("string", d)})",
                1 => $"$\"{{{Value("int", d)}}}-{{{Value("bool", d)}}}\"".Replace("\\\"", "\"", StringComparison.Ordinal) is { } made && !made[2..^1].Contains('"', StringComparison.Ordinal) && !made.Contains('?', StringComparison.Ordinal) ? made : "\"plain\"",
                2 => $"{node}.Name",
                3 when Any(l => l.Type == "Pair") is { } pair => $"{pair.Name}.C",
                4 => $"({Value("string", d)} ?? \"none\").Trim()",
                5 => $"({Value("int", d)}).ToString(CultureInfo.InvariantCulture)",
                6 => $"string.Join(\",\", new[] {{ {Value("int", d)}, {Value("int", d)} }})",
                7 => $"{node}.Title",
                _ => Constant("string"),
            },
            "bool" => random.Next(12) switch
            {
                0 or 1 or 2 => $"({Value("int", d)} {Pick(["<", ">", "==", "!=", "<=", ">="])} {Value("int", d)})",
                3 => $"({Value("double", d)} {Pick(["<", ">", "<=", ">="])} {Value("double", d)})",
                4 => $"({Value("bool", d)} {Pick(["&&", "||"])} {Value("bool", d)})",
                5 => $"!{Value("bool", d)}",
                6 => $"({Value("string", d)} == {Value("string", d)})",
                7 when Any(l => l.Type == "int?") is { } maybe => $"{maybe.Name}.HasValue",
                8 when Any(l => l.Type is "Node" or "List<int>" or "object") is { } what => $"({what.Name} {Pick(["==", "!="])} null)",
                9 => $"({Value("decimal", d)} > {Value("decimal", d)})",
                10 when Any(l => l.Type == "Node") is { } same => $"ReferenceEquals({same.Name}, {node})",
                _ => $"({Value("Colour", d)} == Colour.Green)",
            },
            "Colour" => random.Next(2) == 0 ? $"(Colour)({Value("int", d)} & 3)" : $"{node}.Shade",
            "int?" => $"(int?){Value("int", d)}",
            "Pair" => random.Next(3) switch { 0 => $"new Pair({Value("int", d)}, {Value("double", d)}, {Value("string", d)})", 1 => $"{node}.Both", _ => "default(Pair)" },
            "Node" => random.Next(3) switch { 0 => $"new Node({Value("int", d)})", 1 => $"{node}.Next", _ => node },
            "List<int>" => $"new List<int> {{ {Value("int", d)}, {Value("int", d)} }}",
            "object" => $"(object){Value(Pick(["int", "string", "double"]), d)}",
            _ => Constant(type),
        };
    }

    /// <summary>What a program begins with, its class open.</summary>
    public const string Head = """
        #nullable disable
        using System;
        using System.Collections.Generic;
        using System.Diagnostics;
        using System.Globalization;
        using System.IO;
        using System.Linq;
        using System.Text;
        using System.Threading;
        using System.Threading.Tasks;
        enum Colour { Red, Green, Blue, Grey }
        struct Pair
        {
            public int A; public double B; public string C; public readonly int K;
            public Pair(int a, double b, string c) { A = a; B = b; C = c; K = a + 1; }
            public void Grow(int by) { A += by; B *= 2; if (A > 50) { A = K; } }
        }
        static class Ids { static int last; public static int Next() => Interlocked.Increment(ref last); }
        static class Log
        {
            static StreamWriter file;
            [Conditional("LOG")] public static void At(int id, int line, params object[] values)
            {
                lock (typeof(Log))
                {
                    file ??= new StreamWriter(Environment.GetEnvironmentVariable("RANDOM_LOG"));
                    file.Write(id); file.Write('\t'); file.Write(line);
                    foreach (object value in values) { file.Write('\t'); file.Write(Said(value)); }
                    file.Write('\n');
                }
            }
            [Conditional("LOG")] public static void Close() => file?.Dispose();
            static string Said(object value) => value switch
            {
                null => "null", bool b => b ? "true" : "false", string s => "\"" + s, double d => "=" + d.ToString("R", CultureInfo.InvariantCulture), float f => "=" + ((double)f).ToString("R", CultureInfo.InvariantCulture),
                decimal m => m.ToString(CultureInfo.InvariantCulture), char c => "=" + (int)c, IFormattable f => f.ToString(null, CultureInfo.InvariantCulture), _ => "an object",
            };
        }
        class Program : Node
        {
            static double total; static string last; static readonly Program One = new Program();
            Program() : base(7) { Name = "one"; Next = new Node(3); }
            static void Swap(ref int a, int b) { a = b - a; }
            static void Fail(int id) { throw new ArgumentException("failed " + id); }
            static double Apply(Func<double, double> of, double to) => of(to);
        """;

    /// <summary>The class the program's own derives from, after it in its file so that its lines are the methods'.</summary>
    public const string Tail = """
        class Node
        {
            public int Count; public double Price; public decimal Cost = 1.5m; public string Name = "node"; public Node Next; public Pair Both; public Colour Shade { get; set; }
            public string Title => Name + Count; readonly int made;
            public Node(int count) { made = count; Count = made; Price = made / 4.0; Both = new Pair(count, Price, "both"); Shade = (Colour)(count & 3); }
        }
        """;
}
