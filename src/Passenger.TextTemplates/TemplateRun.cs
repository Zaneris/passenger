using System.CodeDom;
using System.CodeDom.Compiler;
using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.VisualStudio.TextTemplating;
using Mono.TextTemplating;
using Passenger.Workspace.CustomTools;

namespace Passenger.TextTemplates;

/// <summary>A template read, written as a class, compiled and run, or written as a class alone.</summary>
internal static class TemplateRun
{
    public static TemplateAnswer Of(TemplateAsk ask)
    {
        Host host = new(ask);
        string? made = null;
        try
        {
            made = Run(ask, host);
        }
        // Whatever a template throws, or its parser of one it can't read, is said at the template's line it came of.
        catch (Exception thrown) when (thrown is not OutOfMemoryException)
        {
            host.Threw(thrown is TargetInvocationException { InnerException: { } inner } ? inner : thrown);
        }
        return new TemplateAnswer(host.HasErrors ? null : made, host.Extension, host.Encoding?.WebName, host.Said, EntityFiles.Made);
    }

    private static string? Run(TemplateAsk ask, Host host)
    {
        ParsedTemplate template = host.ParseTemplate(ask.Path, ask.Text);
        host.Log(template.Errors);
        if (host.HasErrors)
        {
            return null;
        }
        TemplateSettings settings = TemplatingEngine.GetSettings(host, template);
        host.Extension = settings.Extension;
        host.Encoding = settings.Encoding ?? host.Encoding;
        bool isVisualBasic = settings.Provider?.FileExtension == "vb";
        if (ask.Class is { } named)
        {
            settings.Name = named;
            settings.Namespace = ask.Namespace;
            settings.IncludePreprocessingHelpers = string.IsNullOrEmpty(settings.Inherits);
            settings.IsPreprocessed = true;
            template.Errors.Clear();
            CodeCompileUnit written = TemplatingEngine.GenerateCompileUnit(host, ask.Text, template, settings);
            host.Log(template.Errors);
            IndentedClass.Mend(written);
            return host.HasErrors ? null : Code(settings, written);
        }
        settings.Namespace = "Passenger.Template";
        settings.Inherits = settings.Inherits is { Length: > 0 } own ? own : typeof(Transformation).FullName;
        template.Errors.Clear();
        CodeCompileUnit unit = TemplatingEngine.GenerateCompileUnit(host, ask.Text, template, settings);
        host.Log(template.Errors);
        if (host.HasErrors || settings.Provider is null)
        {
            return null;
        }
        string code = Code(settings, unit);
        string[] references = [.. host.References(settings.Assemblies)];
        if (host.HasErrors || Compiler.Compile(code, isVisualBasic, settings.LangVersion, references, host.Told) is not var (assembly, symbols))
        {
            return null;
        }
        host.LoadsFrom(references);
        Databases.Ready();
        Type type = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(assembly), new MemoryStream(symbols)).GetType(settings.GetFullName(), throwOnError: true)!;
        object transformation = Activator.CreateInstance(type)!;
        if (type.GetProperty("Host") is { CanWrite: true } property && property.PropertyType.IsInstanceOfType(host))
        {
            property.SetValue(transformation, host);
        }
        CultureInfo culture = CultureInfo.CurrentCulture;
        ToStringHelper.FormatProvider = settings.Culture ?? CultureInfo.InvariantCulture;
        try
        {
            type.GetMethod("Initialize", Type.EmptyTypes)?.Invoke(transformation, null);
            string? made = type.GetMethod("TransformText", Type.EmptyTypes)?.Invoke(transformation, null) as string;
            if (type.GetProperty("Errors", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(transformation) is CompilerErrorCollection reported)
            {
                host.Log(reported);
            }
            return made;
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            (transformation as IDisposable)?.Dispose();
        }
    }

    private static string Code(TemplateSettings settings, CodeCompileUnit unit)
    {
        using StringWriter code = new(CultureInfo.InvariantCulture);
        settings.Provider.GenerateCodeFromCompileUnit(unit, code, new CodeGeneratorOptions());
        return code.ToString();
    }
}
