extern alias FormsBuild;
using System.Data;
using System.Diagnostics;
using System.IO.Compression;
using System.IO.MemoryMappedFiles;
using System.Net;
using System.Net.Mail;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using System.Security.Cryptography.X509Certificates;
using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;
using System.Xml.Xsl;
using Microsoft.VisualBasic.FileIO;
using Passenger.WindowsForms;
using FormsBuild::Passenger.WindowsForms.Build;

namespace Passenger.UnitTests.Forms;

/// <summary>The calls a Windows Forms app gives a path to go through Passenger.WindowsForms: held to what .NET has, so a member that takes
/// a path is stood in for or left out with a reason, by the arguments and the answer it has.</summary>
public sealed class PathCallsTests
{
    private static readonly Type[] Types =
    [
        typeof(File), typeof(Directory), typeof(Path), typeof(FileInfo), typeof(DirectoryInfo), typeof(FileStream), typeof(StreamReader), typeof(StreamWriter), typeof(FileSystemWatcher),
        typeof(MemoryMappedFile), typeof(ZipFile), typeof(ZipFileExtensions), typeof(XmlDocument), typeof(XmlReader), typeof(XmlWriter), typeof(XmlTextReader), typeof(XmlTextWriter), typeof(XPathDocument),
        typeof(XslCompiledTransform), typeof(XDocument), typeof(XElement), typeof(DataSet), typeof(DataTable), typeof(Assembly), typeof(AssemblyName), typeof(AssemblyLoadContext), typeof(FileVersionInfo),
        typeof(Attachment), typeof(WebClient), typeof(X509CertificateLoader), typeof(Microsoft.VisualBasic.FileSystem), typeof(FileSystem), typeof(TextFieldParser),
    ];

    /// <summary>What .NET's arguments that are a path, or a search below one, are called.</summary>
    private static readonly HashSet<string> PathNames =
    [
        "path", "path1", "paths", "relativeTo", "searchPattern", "sourceFileName", "destFileName", "destinationFileName", "destinationBackupFileName", "sourceDirName", "destDirName", "linkPath",
        "destinationDirectoryName", "sourceDirectoryName", "archiveFileName", "sourceArchiveFileName", "destinationArchiveFileName", "fileName", "filename", "assemblyFile", "assemblyPath", "nativeImagePath", "outputFileName", "resultsFile",
        "stylesheetUri", "inputUri", "uri", "url",
        // Visual Basic's.
        "Path", "PathName", "Source", "Destination", "FileName", "OldPath", "NewPath", "directory", "file", "baseDirectory", "relativePath",
    ];

    /// <summary>Why a member that takes a path is left as it is, by its name.</summary>
    private static readonly Dictionary<string, string> Left = new(StringComparer.Ordinal)
    {
        ["File.Encrypt"] = "Windows' own encryption, which no other system has",
        ["File.Decrypt"] = "Windows' own encryption, which no other system has",
        ["File.GetUnixFileMode"] = "of a system that is not Windows, whose paths an app that calls it writes",
        ["File.SetUnixFileMode"] = "of a system that is not Windows, whose paths an app that calls it writes",
        ["Path.TryJoin"] = "joins into room it is given, which no app of the study's does",
        ["File.CreateHardLink"] = NewerThanTheHelpers,
    };

    /// <summary>The helpers are built for the oldest .NET whose apps they go with, which has no such member to do in its place.</summary>
    private const string NewerThanTheHelpers = "new in .NET 11";

    private static readonly Type[] LeftArguments =
    [
        typeof(ZipFileCreationOptions), typeof(ZipExtractionOptions), typeof(ZipEncryptionMethod),
    ];

    private static string Written(string type, string member, IEnumerable<Type> arguments) => $"{type}.{member}({string.Join(", ", arguments)})";

    /// <summary>Each helper by the call it is marked for, what an instance's is called on its first argument.</summary>
    private static Dictionary<string, MethodInfo> Helpers() => typeof(Here).Assembly.GetTypes().SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
        .SelectMany(method => method.GetCustomAttributes<InsteadOfAttribute>().Select(mark => (Call: Written(mark.Type.Name, mark.Member, method.GetParameters().Select(each => each.ParameterType)), method)))
        .ToDictionary(each => each.Call, each => each.method, StringComparer.Ordinal);

    [Fact]
    public void Every_member_of_NETs_that_takes_a_path_is_stood_in_for_or_left_with_a_reason()
    {
        Dictionary<string, MethodInfo> helpers = Helpers();
        List<string> missing = [];
        foreach (Type type in Types)
        {
            foreach (MethodBase member in type.GetMembers(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly).OfType<MethodBase>())
            {
                ParameterInfo[] arguments = member.GetParameters();
                bool takesPath = arguments.Any(each => PathNames.Contains(each.Name ?? string.Empty) && (each.ParameterType == typeof(string) || each.ParameterType == typeof(string[])))
                    && !Left.ContainsKey($"{type.Name}.{member.Name}") && !arguments.Any(each => LeftArguments.Contains(each.ParameterType)) && !arguments.Any(each => each.ParameterType == typeof(UnixFileMode)) && member.GetCustomAttribute<ObsoleteAttribute>() is null;
                IEnumerable<Type> taken = arguments.Select(each => each.ParameterType);
                string call = Written(type.Name, member.Name, member is ConstructorInfo || member.IsStatic ? taken : taken.Prepend(type));
                if (!takesPath)
                {
                    continue;
                }
                Type answers = member is MethodInfo method ? method.ReturnType : type;
                if (!helpers.TryGetValue(call, out MethodInfo? helper))
                {
                    missing.Add(call);
                }
                else if (helper.ReturnType != answers)
                {
                    missing.Add($"{call}, whose helper answers {helper.ReturnType} and not {answers}");
                }
            }
        }
        Assert.True(missing.Count == 0, $"{missing.Count} members of .NET's that take a path go by an app's Windows paths as they are, so they find nothing off Windows:\n{string.Join('\n', missing)}");
    }

    /// <summary>A helper marked for a call .NET has not is never used, whatever it was meant for.</summary>
    [Fact]
    public void Every_helper_stands_in_for_a_member_there_is()
    {
        string[] unknown = [.. Helpers().Where(each => !IsThere(each.Value)).Select(each => each.Key)];
        Assert.True(unknown.Length == 0, $"Helpers marked for calls .NET has not: {string.Join("; ", unknown)}");

        static bool IsThere(MethodInfo helper) => helper.GetCustomAttributes<InsteadOfAttribute>().All(mark =>
        {
            Type[] arguments = [.. helper.GetParameters().Select(each => each.ParameterType)];
            return mark.Member == ".ctor" ? mark.Type.GetConstructor(arguments) is not null
                : mark.Type.GetMethod(mark.Member, BindingFlags.Public | BindingFlags.Static, arguments) is not null
                    || arguments.Length > 0 && arguments[0] == mark.Type && mark.Type.GetMethod(mark.Member, BindingFlags.Public | BindingFlags.Instance, arguments[1..]) is not null;
        });
    }

    /// <summary>Why a call Windows Forms' own assemblies make with a path is left as it is, by its member.</summary>
    private static readonly Dictionary<string, string> LeftInWindowsForms = new(StringComparer.Ordinal)
    {
        ["FileNotFoundException..ctor"] = "says which file is missing, as the app named it",
        ["ProcessStartInfo..ctor"] = "System.CodeDom's, which starts the compiler of .NET Framework that only Windows has",
    };

    /// <summary>Why nothing a type of Passenger's own calls with a path is an app's, in what stands among those assemblies (System.Management.dll, System.Security.Principal.Windows.dll).</summary>
    private static readonly Dictionary<string, string> SystemsOwn = new(StringComparer.Ordinal)
    {
        ["Passenger.Win32.Machine"] = "asks the system of the machine by the system's own files (/proc, /sys, the list of parts' names) and of the drive its app data is on",
        ["System.Security.Principal.Accounts"] = "asks the system for the machine's id by its own names (/etc/machine-id)",
        ["System.Management.Facts"] = "asks Linux of its disks by the kernel's own names (/sys/block)",
    };

    /// <summary>A method's type by its whole name, the one it is written in where the compiler made it one of its own.</summary>
    private static string HolderOf(MetadataReader metadata, MethodDefinition method)
    {
        TypeDefinition holder = metadata.GetTypeDefinition(method.GetDeclaringType());
        while (!holder.GetDeclaringType().IsNil)
        {
            holder = metadata.GetTypeDefinition(holder.GetDeclaringType());
        }
        return $"{metadata.GetString(holder.Namespace)}.{metadata.GetString(holder.Name)}";
    }

    /// <summary>Windows Forms' own assemblies are given an app's paths too (a picture's, a dialog's, My.Computer's): their calls go through the
    /// helpers as the app's do, each of .NET's that takes a path, of whichever type.</summary>
    [Fact]
    public void Each_call_of_Windows_Forms_own_that_takes_a_path_goes_through_the_helpers_or_is_left_with_a_reason()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows Forms is Windows' own there, and nothing of it is changed");
        string built = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        string[] assemblies = Directory.GetFiles(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(built))!, "Passenger.FormsHost", Path.GetFileName(built), "winforms"), "*.dll");
        Assert.NotEmpty(assemblies);
        SortedSet<string> missing = new(StringComparer.Ordinal);
        foreach (string path in assemblies)
        {
            using PEReader file = new(File.OpenRead(path));
            MetadataReader metadata = file.GetMetadataReader();
            HashSet<int> used = [.. metadata.MethodDefinitions.Select(metadata.GetMethodDefinition).Where(method => method.RelativeVirtualAddress != 0 && !SystemsOwn.ContainsKey(HolderOf(metadata, method)))
                .SelectMany(method => Calls(file.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!))];
            missing.UnionWith(metadata.MemberReferences.Where(each => used.Contains(MetadataTokens.GetToken(each))).Select(each => Unread(metadata, each)).OfType<string>().Select(call => $"{Path.GetFileName(path)}: {call}"));
        }
        Assert.True(missing.Count == 0, $"{missing.Count} calls of Windows Forms' own go by an app's Windows paths as they are:\n{string.Join('\n', missing)}");

        static IEnumerable<int> Calls(byte[] code) => Instructions.Of(code).Where(each => each.Does.OperandType == OperandType.InlineMethod).Select(each => BitConverter.ToInt32(code, each.At + each.Does.Size));
    }

    /// <summary>A member of .NET's that takes a path, as an assembly calls it; null for one that takes none, or that is left with a reason.</summary>
    private static string? Unread(MetadataReader metadata, MemberReferenceHandle handle)
    {
        MemberReference member = metadata.GetMemberReference(handle);
        if (Members.Of(metadata, handle) is not { } call || metadata.GetTypeReference((TypeReferenceHandle)member.Parent) is not { ResolutionScope.Kind: HandleKind.AssemblyReference } type)
        {
            return null;
        }
        string scope = metadata.GetString(metadata.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope).Name);
        string name = metadata.GetString(member.Name);
        if (scope == Helped || Type.GetType($"{Names.Reference(metadata, (TypeReferenceHandle)member.Parent)}, {scope}") is not { } found || Left.ContainsKey($"{found.Name}.{name}") || LeftInWindowsForms.ContainsKey($"{found.Name}.{name}"))
        {
            return null;
        }
        bool takes = found.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance).OfType<MethodBase>()
            .Where(each => each.Name == name && Members.Written(found.FullName!, name, each.GetParameters().Select(argument => argument.ParameterType.ToString()), !each.IsStatic) == call)
            .Any(each => each.GetParameters() is var given && given.Any(argument => PathNames.Contains(argument.Name ?? string.Empty) && argument.ParameterType == typeof(string)) && !given.Any(argument => LeftArguments.Contains(argument.ParameterType)));
        return takes ? call : null;
    }

    private const string Helped = "Passenger.WindowsForms";
}
