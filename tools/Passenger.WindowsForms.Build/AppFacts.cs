using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.RegularExpressions;

namespace Passenger.WindowsForms.Build;

/// <summary>What an app says of itself to those it is given to: read from its assembly, as Windows reads it from the .exe, so it is the same whether the project's file or an
/// AssemblyInfo of its own says it.</summary>
/// <param name="Program">The name of the app's own file.</param>
/// <param name="Name">What people know it by, which Windows shows for a program: its title.</param>
/// <param name="Version">Three numbers at most, as macOS takes one.</param>
internal sealed partial record AppFacts(string Program, string Name, string Company, string Copyright, string About, string Version)
{
    /// <summary>What the SDK has for a package's description where the project gives none.</summary>
    private const string NoAbout = "Package Description";

    public static AppFacts Of(string assembly)
    {
        using PEReader file = new(File.OpenRead(assembly));
        MetadataReader metadata = file.GetMetadataReader();
        AssemblyDefinition own = metadata.GetAssemblyDefinition();
        Dictionary<string, string> said = [];
        foreach (CustomAttribute each in own.GetCustomAttributes().Select(metadata.GetCustomAttribute))
        {
            const string By = "System.Reflection.Assembly", End = "Attribute";
            if (Members.TypeOf(metadata, each) is { } type && type.StartsWith(By, StringComparison.Ordinal) && type.EndsWith(End, StringComparison.Ordinal)
                && metadata.GetBlobReader(each.Value) is { Length: > sizeof(ushort) } value && value.ReadUInt16() == 1 && type[By.Length..^End.Length] is "Title" or "Company" or "Copyright" or "Description" or "InformationalVersion" or "FileVersion")
            {
                said[type[By.Length..^End.Length]] = Line(value.ReadSerializedString() ?? string.Empty);
            }
        }
        string program = Path.GetFileNameWithoutExtension(assembly);
        return new AppFacts(program, Said("Title") is { Length: > 0 } title ? title : program, Said("Company"), Said("Copyright"), Said("Description") is var about && about == NoAbout ? string.Empty : about,
            Numbers(Said("InformationalVersion")) ?? Numbers(Said("FileVersion")) ?? own.Version.ToString(3));

        string Said(string what) => said.GetValueOrDefault(what, string.Empty);
    }

    /// <summary>The name as a file can have it on every system.</summary>
    public string FileName => Unfit().Replace(Name, "-").Trim(' ', '.') is { Length: > 0 } fit ? fit : Program;

    /// <summary>What the systems tell the app from others by, of who makes it and its own name, where its project says no other (ApplicationId): letters, numbers, dots and hyphens.</summary>
    public string Identifier
    {
        get
        {
            (string company, string name) = (Plain(Company), Plain(Program) is { Length: > 0 } plain ? plain : "app");
            return company.Length == 0 || company == name || name.StartsWith(company + ".", StringComparison.Ordinal) ? name : $"{company}.{name}";
        }
    }

    private static string Plain(string text) => Dots().Replace(Apart().Replace(Marks().Replace(text.Normalize(NormalizationForm.FormD), string.Empty).ToLowerInvariant(), "-"), ".").Trim('-', '.');

    /// <summary>A text on one line, with nothing in it that no file of the systems' may hold.</summary>
    private static string Line(string text) => Blank().Replace(text, " ").Trim();

    private static string? Numbers(string version) => First().Match(version) is { Success: true } first ? first.Value : null;

    [GeneratedRegex(@"[/\\:;*?""<>|%$@']+", RegexOptions.CultureInvariant)]
    private static partial Regex Unfit();

    /// <summary>An accent apart from its letter.</summary>
    [GeneratedRegex(@"\p{M}+", RegexOptions.CultureInvariant)]
    private static partial Regex Marks();

    [GeneratedRegex("[^a-z0-9.]+", RegexOptions.CultureInvariant)]
    private static partial Regex Apart();

    [GeneratedRegex(@"-*\.[-.]*", RegexOptions.CultureInvariant)]
    private static partial Regex Dots();

    [GeneratedRegex(@"[\s\p{C}]+", RegexOptions.CultureInvariant)]
    private static partial Regex Blank();

    [GeneratedRegex(@"^\d+(\.\d+){0,2}", RegexOptions.CultureInvariant)]
    private static partial Regex First();
}
