using Passenger.Languages.WinForms;
using Passenger.Workspace.WinForms;

namespace Passenger.App.WinForms;

/// <summary>A file beside a form's own two that declares a part of its class, or of a form it derives from, with its text.</summary>
public sealed record FormPart(string Path, string Class, string Text);

/// <summary>The other files of a form's class, and those of the forms it derives from: a handler declared in one of them is the form's as much as one in its code.</summary>
public sealed record FormParts(FormFiles Files, IReadOnlyList<FormPart> All)
{
    /// <summary>What the methods of the class's other files say they handle, as Visual Basic's do.</summary>
    public IReadOnlyList<FormHandled> Handled => [.. Own.SelectMany(p => Files.Language.Handled(p.Text, p.Class))];

    /// <summary>The class's own, no base form's.</summary>
    public IEnumerable<FormPart> Own => All.Where(IsOwn);

    private bool IsOwn(FormPart part) => NamesOf(Files.Language).Equals(part.Class, Files.Class);

    private static StringComparer NamesOf(DesignerLanguage language) => language == DesignerLanguage.VisualBasic ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>The part that declares a method; null for none.</summary>
    public FormPart? Declaring(string method) => All.FirstOrDefault(p => Declares(p, method));

    /// <summary>Whether a part declares a method the form may hook: of a base form's, none that is that one's alone.</summary>
    public bool Declares(FormPart part, string method)
    {
        if (Files.Language.MethodOf(part.Text, part.Class, method) is not { } declared)
        {
            return false;
        }
        string[] before = part.Text[(part.Text.LastIndexOf('\n', declared.Named) + 1)..declared.Named].Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return IsOwn(part) || (Files.Language == DesignerLanguage.VisualBasic ? !before.Contains("Private", StringComparer.OrdinalIgnoreCase) : before.Any(word => word is "public" or "protected" or "internal"));
    }

    /// <summary>The files that declare a class and those that declare the classes it derives from, as far as they are among those given, its own first.</summary>
    /// <param name="declared">The classes of a project's files, a file for each part, by the names its files give them.</param>
    /// <param name="usings">The namespaces every file uses.</param>
    /// <param name="root">The namespace the project puts its classes in without its files' saying so; none but in Visual Basic.</param>
    public static IReadOnlyList<(string File, string Class)> FilesOf(IReadOnlyList<(string File, string Class)> declared, DesignerLanguage language, string fullName, IReadOnlyList<string> usings, string? root, Func<string, string?> text)
    {
        StringComparer names = NamesOf(language);
        HashSet<string> passed = new(names);
        List<(string File, string Class)> files = [];
        for (string? name = fullName; name is not null && passed.Add(name);)
        {
            (string File, string Class)[] own = [.. declared.Where(d => names.Equals(d.Class, name))];
            files.AddRange(own);
            name = own.Select(o => text(o.File) is { } read ? language.BaseOf(read, o.Class) : null).FirstOrDefault(based => based is not null) is var (written, near) ? Meant(written, name, [.. near, .. usings]) : null;
        }
        return files;

        // As the compiler looks: in the class's own namespace, those around it, then those used; two used that have one leave it unsure, and then none is taken.
        string? Meant(string written, string by, IEnumerable<string> used)
        {
            for (string space = by; space.Length > 0;)
            {
                space = space.LastIndexOf('.') is > 0 and var dot ? space[..dot] : string.Empty;
                if (Declared(space.Length == 0 ? Unrooted(written) : $"{space}.{written}") is { } nearest)
                {
                    return nearest;
                }
            }
            return used.Select(space => Declared(Unrooted($"{space}.{written}"))).OfType<string>().Distinct(names).ToArray() is [var only] ? only : null;
        }

        string? Declared(string full) => declared.Select(d => d.Class).FirstOrDefault(d => names.Equals(d, full));

        string Unrooted(string full) => root is { Length: > 0 } && full.StartsWith(root + ".", StringComparison.OrdinalIgnoreCase) ? full[(root.Length + 1)..] : full;
    }
}
