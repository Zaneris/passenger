using System.CodeDom.Compiler;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.VisualStudio.TextTemplating;
using Mono.TextTemplating;
using Passenger.Workspace.CustomTools;

namespace Passenger.TextTemplates;

/// <summary>What a template asks of the program that runs it: the files its directives name, by the project's variables and beside the
/// template, and the libraries, the project's own and .NET's; and what is said of it, as a person reads it at its lines.</summary>
internal sealed class Host : TemplateGenerator, ITextTemplatingEngineHost, IServiceProvider
{
    private readonly TemplateAsk ask;
    private readonly List<ToolSaid> said = [];
    private readonly HashSet<string> unresolved = [];

    /// <summary>The template and the files it included, by the bare names the code written of them marks its lines with.</summary>
    private readonly Dictionary<string, string> files = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The app's folder, over this program's.</summary>
    private static readonly string App = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!;

    /// <summary>Two libraries .NET Framework had within its own and .NET has as packages, which .NET's own of those names lead to: the
    /// app's reader of configuration files, and SQL Server's older client.</summary>
    private static readonly string[] Apart = [Path.Combine(App, "System.Configuration.ConfigurationManager.dll"), Path.Combine(AppContext.BaseDirectory, "System.Data.SqlClient.dll")];

    private static readonly Dictionary<string, string> Own = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Concat(Apart.Where(File.Exists))
        .GroupBy(p => Path.GetFileNameWithoutExtension(p)!, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

    public Host(TemplateAsk ask)
    {
        this.ask = ask;
        TemplateFile = ask.Path;
        files[Path.GetFileName(ask.Path)] = ask.Path;
        Imports.Clear();
        Imports.Add("System");
        Refs.Clear();
    }

    public IReadOnlyList<ToolSaid> Said => said;

    public bool HasErrors => said.Any(s => s.IsError);

    public string? Extension { get; set; }

    public Encoding? Encoding { get; set; }

    void ITextTemplatingEngineHost.SetFileExtension(string extension) => Extension = extension;

    void ITextTemplatingEngineHost.SetOutputEncoding(Encoding encoding, bool fromOutputDirective) => Encoding = encoding;

    void ITextTemplatingEngineHost.LogErrors(CompilerErrorCollection errors) => Log(errors);

    /// <summary>No service: those a template asks for by GetService are Visual Studio's own.</summary>
    public object? GetService(Type serviceType) => serviceType.IsInstanceOfType(this) ? this : null;

    /// <summary>What a template asks of Visual Studio by name: the namespace its code is to be in, which Entity Framework's do. Open, as
    /// <see cref="ResolvePath"/> is, for those that call the host by its methods' names.</summary>
    public new string? ResolveParameterValue(string directiveId, string processorName, string parameterName) =>
        parameterName == "namespaceHint" ? ask.Namespace : base.ResolveParameterValue(directiveId, processorName, parameterName);

    /// <summary>A file named in a directive or by the template: its variables given, then beside the template.</summary>
    public new string ResolvePath(string path)
    {
        string given = Given(path);
        if (given.Length == 0)
        {
            return Path.GetDirectoryName(ask.Path)!;
        }
        string whole = Path.GetFullPath(given.Replace('\\', '/'), Path.GetDirectoryName(ask.Path)!);
        return File.Exists(whole) || Directory.Exists(whole) ? whole : path;
    }

    protected override bool LoadIncludeText(string requestFileName, out string content, out string location)
    {
        string given = Given(requestFileName).Replace('\\', '/');
        foreach (string folder in (string[])[Path.GetDirectoryName(ask.Path)!, .. ask.Includes])
        {
            if (Path.GetFullPath(given, folder) is var path && File.Exists(path))
            {
                string read = File.ReadAllText(path);
                // A class that runs in the program writes its own files.
                content = ask.Class is null ? EntityFiles.Taken(read) : read;
                location = path;
                files.TryAdd(Path.GetFileName(path), path);
                return true;
            }
        }
        content = location = string.Empty;
        return false;
    }

    protected override Type ResolveDirectiveProcessor(string processorName) => processorName == VisualStudioDirectives.Name ? typeof(VisualStudioDirectives) : base.ResolveDirectiveProcessor(processorName);

    protected override string ResolveAssemblyReference(string assemblyReference) => Library(assemblyReference) ?? assemblyReference;

    /// <summary>The files the libraries a template names are, .NET's own always among them; one that is nowhere is said.</summary>
    public IEnumerable<string> References(IEnumerable<string> named)
    {
        HashSet<string> libraries = new(Own.Values, StringComparer.Ordinal) { typeof(TextTransformation).Assembly.Location, typeof(CompilerError).Assembly.Location, typeof(Host).Assembly.Location };
        foreach (string each in named.Where(n => !IsVisualStudios(n)))
        {
            if (Library(each) is { } file)
            {
                libraries.Add(file);
            }
            else if (unresolved.Add(each))
            {
                string bare = Name(each);
                int line = Array.FindIndex(ask.Text.Split('\n'), l => l.Contains("<#@", StringComparison.Ordinal) && l.Contains(each, StringComparison.Ordinal)) + 1;
                said.Add(new ToolSaid(ask.Path, line, 0, IsError: true, null, bare, Library: bare));
            }
        }
        // One library of a name: the project's own over .NET's.
        return libraries.Reverse().DistinctBy(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>What the references need as they run comes from beside them, read whole so no build is kept from writing it.</summary>
    public void LoadsFrom(IReadOnlyList<string> references)
    {
        string[] folders = [.. references.Select(r => Path.GetDirectoryName(r)!).Append(App).Distinct(StringComparer.Ordinal)];
        AssemblyLoadContext.Default.Resolving += (context, wanted) => (references.FirstOrDefault(r => Path.GetFileNameWithoutExtension(r).Equals(wanted.Name, StringComparison.OrdinalIgnoreCase))
            ?? folders.Select(f => Path.Combine(f, wanted.Name + ".dll")).FirstOrDefault(File.Exists)) is { } found ? Loaded(context.LoadFromStream(new MemoryStream(File.ReadAllBytes(found)))) : null;

        static Assembly Loaded(Assembly library)
        {
            if (library.GetName().Name == Databases.Client)
            {
                Databases.Lead(library);
            }
            return library;
        }
    }

    private string? Library(string named)
    {
        string given = Given(named).Replace('\\', '/');
        if (given.Contains('/') || given.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || given.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            string whole = Path.GetFullPath(given, Path.GetDirectoryName(ask.Path)!);
            if (File.Exists(whole))
            {
                return whole;
            }
        }
        string name = Name(named);
        return ask.Libraries.GetValueOrDefault(name) ?? Own.GetValueOrDefault(name);
    }

    /// <summary>A library's name alone, of a path to it, one with Visual Studio's folder before it (%VSAPPIDDIR%) among them, or of its
    /// full name.</summary>
    private string Name(string named)
    {
        string last = Given(named).Replace('\\', '/').Split('/')[^1].Split('%')[^1].Split(',')[0].Trim();
        return Path.GetExtension(last).ToLowerInvariant() is ".dll" or ".exe" ? Path.GetFileNameWithoutExtension(last) : last;
    }

    /// <summary>Whether a library is one of Visual Studio's own that templates name for its object model or its words, which are not to be
    /// had: a template that has another way without it goes that way, and code that needs it is an error at its line.</summary>
    private bool IsVisualStudios(string named) => Name(named) is "Microsoft.VisualStudio.Interop" or "Microsoft.Data.Entity.Design" or "EnvDTE" or "EnvDTE80";

    /// <summary>A text with its $(Name) and %NAME% given.</summary>
    private string Given(string text)
    {
        foreach ((string name, string value) in ask.Variables)
        {
            text = text.Replace($"$({name})", value, StringComparison.OrdinalIgnoreCase);
        }
        return Environment.ExpandEnvironmentVariables(text);
    }

    public void Log(CompilerErrorCollection errors)
    {
        foreach (CompilerError error in errors)
        {
            Add(new ToolSaid(error.FileName is { Length: > 0 } file ? files.GetValueOrDefault(Path.GetFileName(file), file) : ask.Path, Math.Max(error.Line, 0), Math.Max(error.Column, 0), !error.IsWarning, error.ErrorNumber is { Length: > 0 } code ? code : null, error.ErrorText ?? string.Empty));
        }
    }

    public void Told(Diagnostic diagnostic)
    {
        FileLinePositionSpan at = diagnostic.Location.GetMappedLineSpan();
        // A warning of the class around the template's own code says nothing of the template.
        string? file = at.HasMappedPath ? files.GetValueOrDefault(Path.GetFileName(at.Path)) : null;
        if (file is not null || diagnostic.Severity == DiagnosticSeverity.Error)
        {
            Add(new ToolSaid(file ?? ask.Path, file is null ? 0 : at.StartLinePosition.Line + 1, 0,
                diagnostic.Severity == DiagnosticSeverity.Error, diagnostic.Id, diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>What a template threw, at the last of its own lines it ran; of a call by a method's name, what that method threw.</summary>
    public void Threw(Exception thrown)
    {
        Exception cause = thrown;
        while (cause is TargetInvocationException { InnerException: { } inner })
        {
            cause = inner;
        }
        StackFrame? frame = new StackTrace(thrown, fNeedFileInfo: true).GetFrames().FirstOrDefault(f => f.GetFileName() is { } named && files.ContainsKey(Path.GetFileName(named)) && f.GetFileLineNumber() > 0);
        Add(new ToolSaid(frame is null ? ask.Path : files[Path.GetFileName(frame.GetFileName()!)], frame?.GetFileLineNumber() ?? 0, 0, IsError: true, null, $"{cause.GetType().Name}: {cause.Message}"));
    }

    private void Add(ToolSaid one)
    {
        if (!said.Contains(one))
        {
            said.Add(one);
        }
    }
}
