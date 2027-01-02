using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>Where Unity's shaders name a property, across a shader and the HLSL files of the project it includes: from any name
/// of it to its line in Properties, and from there to every use. An include file belongs to each shader reaching it, so a
/// name in one may be several shaders' property. Each file is read once an ask, through the reader given; it reads the disk.</summary>
public sealed class UnityShaderNames(string? project, Func<string, string?> read)
{
    private readonly Dictionary<string, string?> texts = new(PathNames.Comparer);
    private readonly Dictionary<string, IReadOnlyList<string>> included = new(PathNames.Comparer);

    /// <summary>A property's declaration in its shader.</summary>
    public sealed record Declaration(string Shader, ShaderLabFile File, ShaderLabProperty Property);

    /// <summary>What a shader's file is named by, as an older Godot's was.</summary>
    private const string ShaderExtension = GodotFileKinds.OlderShader;

    /// <summary>The declarations of the property named at an offset of a shader, or of an HLSL file for each shader of the
    /// project that reaches it; none for a name of no property.</summary>
    public IReadOnlyList<Declaration> DeclaredAt(string path, int offset)
    {
        if (TextOf(path) is not { } text)
        {
            return [];
        }
        if (IsShader(path))
        {
            ShaderLabFile file = ShaderLabFile.Read(text);
            return file.PropertyAt(offset) is { } property ? [new Declaration(path, file, property)] : [];
        }
        if (project is null || HlslText.Read(text, 0, text.Length).Names.FirstOrDefault(n => n.Start <= offset && offset <= n.End) is not { End: > 0 } at)
        {
            return [];
        }
        string name = text[at.Start..at.End];
        List<Declaration> declared = [];
        foreach (string shader in UnityProject.OwnFolders(project).Where(Directory.Exists).SelectMany(own => FolderWalk.Files(own, built: true)).Where(IsShader).Order(PathNames.Comparer))
        {
            if (TextOf(shader) is { } written && Reached(shader).Contains(path, PathNames.Comparer) && ShaderLabFile.Read(written) is var file
                && ShaderLabFile.PropertyOf(name, file.Properties) is { } property)
            {
                declared.Add(new Declaration(shader, file, property));
            }
        }
        return declared;
    }

    /// <summary>Everywhere a property is named: in its shader, and in each file of the project the shader reaches.</summary>
    public IReadOnlyList<(string Path, int Start, int End)> UsesOf(Declaration declared) =>
        [.. declared.File.UsesOf(declared.Property).Select(u => (declared.Shader, u.Start, u.End)),
            .. Reached(declared.Shader).SelectMany(path => TextOf(path) is { } text ? HlslText.Read(text, 0, text.Length).Names
                .Where(n => ShaderLabFile.PropertyOf(text[n.Start..n.End], declared.File.Properties)?.Name == declared.Property.Name).Select(n => (path, n.Start, n.End)) : [])];

    /// <summary>The file an include names at an offset of a shader or an HLSL file; null for no include there, or one of no file.</summary>
    public string? IncludedAt(string path, int offset) => TextOf(path) is { } text
        && (IsShader(path) ? ShaderLabFile.Read(text).Hlsl : [HlslText.Read(text, 0, text.Length)]).SelectMany(h => h.Includes)
            .FirstOrDefault(i => i.Start <= offset && offset <= i.End) is { Path: { } named } ? FileOf(path, named) : null;

    /// <summary>The project's own files a shader's programs include, and those they include, each once.</summary>
    private HashSet<string> Reached(string shader)
    {
        HashSet<string> reached = new(PathNames.Comparer);
        Queue<string> next = new([shader]);
        while (next.TryDequeue(out string? path))
        {
            foreach (string file in IncludesOf(path))
            {
                if (reached.Add(file))
                {
                    next.Enqueue(file);
                }
            }
        }
        return reached;
    }

    /// <summary>The files of the project's own a file includes: a fetched package's are Unity's to name its properties in.</summary>
    private IReadOnlyList<string> IncludesOf(string path)
    {
        if (included.TryGetValue(path, out IReadOnlyList<string>? known))
        {
            return known;
        }
        IEnumerable<HlslText> written = TextOf(path) is not { } text ? [] : IsShader(path) ? ShaderLabFile.Read(text).Hlsl : [HlslText.Read(text, 0, text.Length)];
        return included[path] = [.. written.SelectMany(h => h.Includes).Select(i => FileOf(path, i.Path)).OfType<string>()
            .Where(file => project is null || UnityProject.OwnFolders(project).Any(own => PathNames.IsUnder(file, own)))];
    }

    /// <summary>The file an include names as Unity finds it: beside the file including it, else from the project's folder
    /// (Assets/…, Packages/…), a package that isn't embedded from where Unity fetched it.</summary>
    private string? FileOf(string from, string named)
    {
        if (named.Length == 0 || Path.IsPathRooted(named))
        {
            return null;
        }
        if (Found(Path.Combine(Path.GetDirectoryName(from)!, named)) is { } beside)
        {
            return beside;
        }
        if (project is null)
        {
            return null;
        }
        if (Found(Path.Combine(project, named)) is { } own)
        {
            return own;
        }
        string[] parts = named.Split('/', 3);
        string cache = Path.Combine(project, UnityProject.PackageCache);
        if (parts is not [UnityProject.Packages, { Length: > 0 } package, { Length: > 0 } inside] || !Directory.Exists(cache))
        {
            return null;
        }
        // Each fetched package in a folder of its name, then @ and what Unity fetched of it.
        return Directory.EnumerateDirectories(cache).Where(folder => Path.GetFileName(folder).Split('@')[0] == package)
            .Select(folder => Found(Path.Combine(folder, inside))).FirstOrDefault(file => file is not null);
    }

    private static string? Found(string path) => FoundPaths.File(path);

    private static bool IsShader(string path) => path.EndsWith(ShaderExtension, StringComparison.OrdinalIgnoreCase);

    private string? TextOf(string path) => texts.TryGetValue(path, out string? text) ? text : texts[path] = read(path);
}
