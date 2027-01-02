using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.WindowsForms.Analyzers;

/// <summary>A path cut at <c>\</c> by hand, which has none on macOS or Linux: <c>LastIndexOf</c>, <c>IndexOf</c> and <c>Split</c> of a text that is surely a
/// path, as the same method got it from a dialog, a file or a folder, or gives it to one. A text that may be another, a registry key or MACHINE\name, is
/// left alone, as is one looked through for <c>/</c> too.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp, LanguageNames.VisualBasic)]
public sealed class CutPaths : DiagnosticAnalyzer
{
    private const char Windows = '\\', Elsewhere = '/';

    /// <summary>The properties that are a path, or several, by the type that has them.</summary>
    private static readonly ImmutableHashSet<string> Properties =
    [
        "FileDialog.FileName", "FileDialog.FileNames", "FolderBrowserDialog.SelectedPath", "FileSystemInfo.FullName", "FileInfo.DirectoryName", "DirectoryInfo.FullName", "FileStream.Name", "FileSystemEventArgs.FullPath",
        "Application.ExecutablePath", "Application.StartupPath", "Application.UserAppDataPath", "Application.LocalUserAppDataPath", "Application.CommonAppDataPath", "Environment.CurrentDirectory", "Environment.ProcessPath",
        "Assembly.Location", "AppDomain.BaseDirectory", "AppContext.BaseDirectory", "ProcessModule.FileName", "AssemblyInfo.DirectoryPath",
    ];

    /// <summary>The functions that give a path, or several.</summary>
    private static readonly ImmutableHashSet<string> Functions =
    [
        "Path.GetFullPath", "Path.Combine", "Path.Join", "Path.GetDirectoryName", "Path.ChangeExtension", "Path.GetTempPath", "Path.GetTempFileName", "Environment.GetFolderPath", "Directory.GetCurrentDirectory",
        "Directory.GetFiles", "Directory.GetDirectories", "Directory.GetFileSystemEntries", "Directory.EnumerateFiles", "Directory.EnumerateDirectories", "Directory.EnumerateFileSystemEntries",
    ];

    /// <summary>What gives the same text, or some of the same texts, as it is asked of.</summary>
    private static readonly ImmutableHashSet<string> Same = ["Trim", "TrimEnd", "TrimStart", "ToString", "ToLower", "ToLowerInvariant", "ToUpper", "ToUpperInvariant",
        "ToList", "ToArray", "First", "FirstOrDefault", "Last", "LastOrDefault", "Single", "SingleOrDefault", "ElementAt", "Where", "OrderBy", "OrderByDescending", "Skip", "Take", "Reverse"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Rules.Cut];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(start => Reached.Tell(start, [OperationKind.Invocation], asked =>
            Cut((IInvocationOperation)asked, Windows) is { } text && IsPath(text, Body(asked), []) && !IsReadBothWays(text, Body(asked)) ? Diagnostic.Create(Rules.Cut, asked.Syntax.GetLocation()) : null));
    }

    /// <summary>The text that is looked through for a separator, and for no other; null for any other call.</summary>
    private static IOperation? Cut(IInvocationOperation call, char separator) =>
        call is { Instance: { Type.SpecialType: SpecialType.System_String } text, TargetMethod.Name: "LastIndexOf" or "IndexOf" or "Split", Arguments: { Length: > 0 } given } && Separators(given[0].Value).ToArray() is { Length: > 0 } looked
            && looked.All(each => each == separator) ? text : null;

    private static IEnumerable<char?> Separators(IOperation given) => given switch
    {
        IConversionOperation { Operand: var held } => Separators(held),
        IArrayCreationOperation { Initializer.ElementValues: var each } => each.SelectMany(Separators),
        { ConstantValue: { HasValue: true, Value: char letter } } => [letter],
        { ConstantValue: { HasValue: true, Value: string { Length: 1 } text } } => [text[0]],
        _ => [null],
    };

    private static IOperation Body(IOperation asked)
    {
        while (asked.Parent is { } parent)
        {
            asked = parent;
        }
        return asked;
    }

    /// <summary>Whether the same variable is looked through for the other systems' separator as well, by which its author has thought of them.</summary>
    private static bool IsReadBothWays(IOperation text, IOperation body) => Variable(text) is { } variable && body.Descendants().OfType<IInvocationOperation>().Any(call =>
        Cut(call, Elsewhere) is { } other && SymbolEqualityComparer.Default.Equals(Variable(other), variable));

    private static ISymbol? Variable(IOperation text) => text switch
    {
        ILocalReferenceOperation { Local: var local } => local,
        IParameterReferenceOperation { Parameter: var parameter } => parameter,
        IFieldReferenceOperation { Field: var field } => field,
        _ => null,
    };

    /// <summary>Whether a text, or each of several, is a path, by where it comes from in this body of code or what it is given to.</summary>
    private static bool IsPath(IOperation text, IOperation body, HashSet<ISymbol> looked) => text switch
    {
        IConversionOperation { Operand: var held } => IsPath(held, body, looked),
        IParenthesizedOperation { Operand: var held } => IsPath(held, body, looked),
        IArrayElementReferenceOperation { ArrayReference: var several } => IsPath(several, body, looked),
        IConditionalOperation { WhenTrue: var one, WhenFalse: var other } => IsPath(one, body, looked) || other is not null && IsPath(other, body, looked),
        ICoalesceOperation { Value: var one, WhenNull: var other } => IsPath(one, body, looked) || IsPath(other, body, looked),
        IPropertyReferenceOperation { Property: { IsIndexer: true }, Instance: { } several } => IsPath(several, body, looked),
        IPropertyReferenceOperation { Property: var property } => Properties.Contains(Named(property)),
        IInvocationOperation { TargetMethod: var method } call => Functions.Contains(Named(method)) || Same.Contains(method.Name) && (call.Instance ?? call.Arguments.FirstOrDefault()?.Value) is { } from && IsPath(from, body, looked),
        _ => Variable(text) is { } variable && looked.Add(variable) && IsPath(variable, body, looked),
    };

    private static string Named(ISymbol member) => $"{(member.OriginalDefinition.ContainingType is { } type ? type.Name : string.Empty)}.{member.Name}";

    private static bool IsPath(ISymbol variable, IOperation body, HashSet<ISymbol> looked)
    {
        bool isPath = false;
        foreach (IOperation each in body.Descendants())
        {
            (IOperation? value, bool isGiven) = each switch
            {
                IVariableDeclaratorOperation declared when Is(declared.Symbol) => (declared.GetVariableInitializer()?.Value, false),
                ISimpleAssignmentOperation set when Is(Variable(set.Target)) => (set.Value, false),
                IForEachLoopOperation loop when loop.Locals.Any(Is) => (loop.Collection, false),
                IAnonymousFunctionOperation function when function.Symbol.Parameters.Any(Is) => (Asked(function), false),
                IArgumentOperation { Parameter: { } taken, Value: var given } when Is(Variable(given)) && IsForPath(taken) => (given, true),
                _ => (null, false),
            };
            if (!isGiven && value is not null && HasOwn(value))
            {
                return false;
            }
            isPath |= isGiven || value is not null && IsPath(value, body, looked);
        }
        return isPath;

        bool Is(ISymbol? other) => SymbolEqualityComparer.Default.Equals(other, variable);
    }

    /// <summary>Whether a text has separators the program wrote into it, which are there on every system.</summary>
    private static bool HasOwn(IOperation value) => value is IConversionOperation { Operand: var held } ? HasOwn(held) : value is IInvocationOperation { TargetMethod.Name: "Replace" }
        || value is IBinaryOperation or IInterpolatedStringOperation or ILiteralOperation && value.DescendantsAndSelf().Any(each => each.ConstantValue is { HasValue: true, Value: string text } && text.Contains("\\"));

    /// <summary>What a function written in a call is asked for each of: the first thing the call is given, or is asked of.</summary>
    private static IOperation? Asked(IAnonymousFunctionOperation function)
    {
        IOperation? each = function;
        while (each is not (null or IInvocationOperation))
        {
            each = each.Parent;
        }
        return each is IInvocationOperation call ? call.Instance ?? call.Arguments.FirstOrDefault()?.Value : null;
    }

    /// <summary>Whether a parameter is .NET's for the path of a file or folder.</summary>
    private static bool IsForPath(IParameterSymbol parameter) => parameter is { Type.SpecialType: SpecialType.System_String, Name: "path" or "path1" or "fileName" or "filename" or "sourceFileName" or "destFileName", ContainingSymbol: { } function }
        && function.ContainingNamespace.ToDisplayString() is "System.IO" or "System.Drawing" or "System.Diagnostics";
}
