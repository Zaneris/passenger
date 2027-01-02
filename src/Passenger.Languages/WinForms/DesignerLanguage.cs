using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace.WinForms;

namespace Passenger.Languages.WinForms;

/// <summary>A language Windows Forms' designer writes a form in, C# or Visual Basic: how its files are named and read, each read as
/// <see cref="DesignerCode"/> says it, and where it says which method handles an event.</summary>
public abstract class DesignerLanguage
{
    public static DesignerLanguage CSharp { get; } = new OfCSharp();

    public static DesignerLanguage VisualBasic { get; } = new OfVisualBasic();

    public static IReadOnlyList<DesignerLanguage> All { get; } = [CSharp, VisualBasic];

    /// <summary>The language of a file by its name; null for one of neither.</summary>
    public static DesignerLanguage? Of(string path) => All.FirstOrDefault(l => path.EndsWith(l.Extension, StringComparison.OrdinalIgnoreCase));

    /// <summary>Its files' ending.</summary>
    public abstract string Extension { get; }

    /// <summary>What a designer file's name ends in.</summary>
    public string DesignerExtension => ".Designer" + Extension;

    /// <summary>What a comment begins with.</summary>
    internal abstract string Comment { get; }

    /// <summary>What a class ends with.</summary>
    internal abstract string Closing { get; }

    /// <summary>Where the texts stand in a method's statements that go over several lines.</summary>
    internal abstract IReadOnlyList<(int Start, int End)> Texts(string statements);

    public abstract DesignerSource? Read(string text, string fullName);

    public abstract IReadOnlyList<string> Designed(string text);

    public abstract bool Declares(string text, string fullName);

    public abstract int? NameOf(string text, string fullName);

    public abstract (int Named, int Body)? MethodOf(string text, string fullName, string method);

    public abstract IReadOnlyList<string> Handling(string text, string fullName, string returns, string parameters);

    public abstract (int Brace, string Indent)? ClassEnd(string text, string fullName);

    public abstract IReadOnlyList<string> NamesOf(string text, string fullName);

    public abstract (string Base, IReadOnlyList<string> Usings)? BaseOf(string text, string fullName);

    /// <summary>The classes a file declares, or a part of one, for whether the Toolbox would offer them.</summary>
    public abstract IReadOnlyList<DeclaredClass> Components(string text);

    /// <summary>A method's declaration that handles an event, by its return type and parameters as the designer lists them for C#.</summary>
    public abstract string Declaration(string returns, string method, string parameters);

    /// <summary>The body of a method of nothing, under its declaration (<paramref name="step"/>, one step of the file's indentation).</summary>
    internal abstract IReadOnlyList<string> Body(string step);

    /// <summary>Whether a method says itself which events it handles, in its own file, rather than the designer file hooking it.</summary>
    public virtual bool HandlesInCode => false;

    /// <summary>The events the class's methods in a file say they handle; none in a language whose designer file hooks them.</summary>
    public virtual IReadOnlyList<FormHandled> Handled(string text, string fullName) => [];

    /// <summary>A file's edits for what its class's methods are to handle: events <paramref name="gone"/> from their methods, those
    /// <paramref name="come"/> to theirs, a method of a <paramref name="declaration"/> made where the file has none; none in a language
    /// whose designer file hooks them.</summary>
    public virtual IReadOnlyList<TextEdit> Handle(string text, string fullName, IReadOnlyList<FormHandled> gone, IReadOnlyList<FormHandled> come, string? declaration) => [];

    private sealed class OfCSharp : DesignerLanguage
    {
        public override string Extension => ".cs";

        internal override string Comment => "//";

        internal override string Closing => "}";

        internal override IReadOnlyList<(int Start, int End)> Texts(string statements) => DesignerCode.Texts(statements);

        public override DesignerSource? Read(string text, string fullName) => DesignerCode.Read(text, fullName);

        public override IReadOnlyList<string> Designed(string text) => DesignerCode.Designed(text);

        public override bool Declares(string text, string fullName) => DesignerCode.Declares(text, fullName);

        public override int? NameOf(string text, string fullName) => DesignerCode.NameOf(text, fullName);

        public override (int Named, int Body)? MethodOf(string text, string fullName, string method) => DesignerCode.MethodOf(text, fullName, method);

        public override IReadOnlyList<string> Handling(string text, string fullName, string returns, string parameters) => DesignerCode.Handling(text, fullName, returns, parameters);

        public override (int Brace, string Indent)? ClassEnd(string text, string fullName) => DesignerCode.ClassEnd(text, fullName);

        public override IReadOnlyList<string> NamesOf(string text, string fullName) => DesignerCode.NamesOf(text, fullName);

        public override (string Base, IReadOnlyList<string> Usings)? BaseOf(string text, string fullName) => DesignerCode.BaseOf(text, fullName);

        public override IReadOnlyList<DeclaredClass> Components(string text) => DeclaredComponents.Of(text);

        public override string Declaration(string returns, string method, string parameters) => $"private {returns} {method}({parameters})";

        internal override IReadOnlyList<string> Body(string step) => ["{", step, "}"];
    }

    private sealed class OfVisualBasic : DesignerLanguage
    {
        public override string Extension => VisualBasicNames.Extension;

        internal override string Comment => "'";

        internal override string Closing => "End Class";

        internal override IReadOnlyList<(int Start, int End)> Texts(string statements) => BasicDesignerCode.Texts(statements);

        public override DesignerSource? Read(string text, string fullName) => BasicDesignerCode.Read(text, fullName);

        public override IReadOnlyList<string> Designed(string text) => BasicDesignerCode.Designed(text);

        public override bool Declares(string text, string fullName) => BasicDesignerCode.Declares(text, fullName);

        public override int? NameOf(string text, string fullName) => BasicDesignerCode.NameOf(text, fullName);

        public override (int Named, int Body)? MethodOf(string text, string fullName, string method) => BasicDesignerCode.MethodOf(text, fullName, method);

        public override IReadOnlyList<string> Handling(string text, string fullName, string returns, string parameters) => BasicDesignerCode.Handling(text, fullName, returns, parameters);

        public override (int Brace, string Indent)? ClassEnd(string text, string fullName) => BasicDesignerCode.ClassEnd(text, fullName);

        public override IReadOnlyList<string> NamesOf(string text, string fullName) => BasicDesignerCode.NamesOf(text, fullName);

        public override (string Base, IReadOnlyList<string> Usings)? BaseOf(string text, string fullName) => BasicDesignerCode.BaseOf(text, fullName);

        public override IReadOnlyList<DeclaredClass> Components(string text) => BasicDesignerCode.Components(text);

        public override string Declaration(string returns, string method, string parameters) => BasicDesignerCode.Declaration(returns, method, parameters);

        internal override IReadOnlyList<string> Body(string step) => [step, "End Sub"];

        public override bool HandlesInCode => true;

        public override IReadOnlyList<FormHandled> Handled(string text, string fullName) => BasicDesignerCode.Handled(text, fullName);

        public override IReadOnlyList<TextEdit> Handle(string text, string fullName, IReadOnlyList<FormHandled> gone, IReadOnlyList<FormHandled> come, string? declaration) =>
            BasicDesignerCode.Handle(text, fullName, gone, come, declaration);
    }
}

/// <summary>A form's class in its files' language: its full name as its files declare it, which in Visual Basic leaves out its
/// project's root namespace.</summary>
public sealed record DesignerClass(DesignerLanguage Language, string FullName)
{
    /// <summary>Its name alone.</summary>
    public string Name => FullName[(FullName.LastIndexOfAny(['.', '+']) + 1)..];

    /// <summary>Its designer code as a file's text gives it; null where that declares none.</summary>
    public DesignerSource? Read(string text) => Language.Read(text, FullName);

    /// <summary>Whether a method of it is declared in a file's text.</summary>
    public bool Has(string text, string method) => Language.MethodOf(text, FullName, method) is not null;
}
