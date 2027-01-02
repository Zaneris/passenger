using System.CodeDom;
using System.CodeDom.Compiler;
using System.Configuration;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CSharp;
using Microsoft.VisualBasic;
using TypedDataSetGenerator = System.Data.Design.TypedDataSetGenerator;

namespace Passenger.NetFramework;

/// <summary>The code of a typed DataSet, its tables, TableAdapters and what updates them together, by the generator .NET Framework has
/// for it: the .xsd is read from the program's input and the code written to a file, as a provider's library may write to the console.</summary>
internal static class DataSets
{
    /// <param name="language">cs or vb.</param>
    /// <param name="space">The namespace of the code; empty for none.</param>
    /// <param name="english">Whether what the code says as it fails is English, else in the machine's language.</param>
    /// <param name="built">The folder of the project's last build, whose libraries bring the providers .NET Framework lacks; empty for none.</param>
    /// <param name="written">The file the code goes to.</param>
    public static int Write(string language, string space, bool english, string built, string written)
    {
        UTF8Encoding utf8 = new(encoderShouldEmitUTF8Identifier: false);
        string schema;
        using (StreamReader input = new(Console.OpenStandardInput(), utf8))
        {
            schema = input.ReadToEnd();
        }
        if (english)
        {
            Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;
        }
        try
        {
            foreach (Match provider in Regex.Matches(schema, "<Connection [^>]*\\bProvider=\"([^\"]+)\"", RegexOptions.CultureInvariant))
            {
                Provide(provider.Groups[1].Value, built);
            }
            using CodeDomProvider writer = language == "vb" ? new VBCodeProvider() : new CSharpCodeProvider();
            CodeCompileUnit unit = new();
            CodeNamespace main = new(space);
            unit.Namespaces.Add(main);
            if (language == "vb")
            {
                unit.UserData["AllowLateBound"] = true;
                unit.UserData["RequireVariableDeclaration"] = true;
            }
            TypedDataSetGenerator.Generate(schema, unit, main, writer,
                TypedDataSetGenerator.GenerateOption.HierarchicalUpdate | TypedDataSetGenerator.GenerateOption.LinqOverTypedDatasets, dataSetNamespace: null);
            using StreamWriter output = new(written, append: false, utf8);
            writer.GenerateCodeFromCompileUnit(unit, output, new CodeGeneratorOptions());
            return 0;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // Its generator throws a bare Exception, the reason within.
            Exception reason = error;
            while (reason.InnerException is { } within)
            {
                reason = within;
            }
            Console.Error.WriteLine(Program.Reason(reason));
            return 1;
        }
    }

    /// <summary>A provider .NET Framework doesn't know, taken from the library of the project's build that is named as it begins
    /// (MySql.Data.dll for MySql.Data.MySqlClient) and put in the list the generator asks.</summary>
    private static void Provide(string provider, string built)
    {
        if (ConfigurationManager.GetSection("system.data") is not DataSet { Tables: { Count: > 0 } tables } || tables[0].Rows.Cast<DataRow>().Any(r => (string)r["InvariantName"] == provider)
            || !Directory.Exists(built))
        {
            return;
        }
        string? library = Directory.GetFiles(built).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".dll" or ".exe")
            .Where(f => Path.GetFileNameWithoutExtension(f) is var name && (provider.Equals(name, StringComparison.OrdinalIgnoreCase) || provider.StartsWith(name + ".", StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(f => f.Length).FirstOrDefault();
        if (library is null)
        {
            return;
        }
        // From their bytes, so a build beside this one writes them all the same.
        AppDomain.CurrentDomain.AssemblyResolve += (_, asked) => AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == new AssemblyName(asked.Name).Name)
            ?? (Path.Combine(built, new AssemblyName(asked.Name).Name + ".dll") is var beside && File.Exists(beside) ? Assembly.Load(File.ReadAllBytes(beside)) : null);
        Type? factory = Assembly.Load(File.ReadAllBytes(library)).GetExportedTypes()
            .FirstOrDefault(t => typeof(DbProviderFactory).IsAssignableFrom(t) && t.GetField("Instance", BindingFlags.Public | BindingFlags.Static) is not null);
        if (factory is not null)
        {
            tables[0].Rows.Add(provider, provider, provider, factory.AssemblyQualifiedName);
        }
    }
}
