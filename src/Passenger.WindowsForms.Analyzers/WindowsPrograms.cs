using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.WindowsForms.Analyzers;

/// <summary>A program of Windows' own that the code starts by its name (<c>Process.Start("cmd.exe")</c>, a <c>ProcessStartInfo</c> of it), where that is reached off
/// Windows. Explorer and Notepad open a file, a folder or a page there as well, so each is told only where it is started with nothing.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp, LanguageNames.VisualBasic)]
public sealed class WindowsPrograms : DiagnosticAnalyzer
{
    private const string Ending = ".exe", Diagnostics = "System.Diagnostics";

    /// <summary>The programs that open what they are given off Windows too.</summary>
    private static readonly HashSet<string> Openers = new(StringComparer.OrdinalIgnoreCase) { "explorer", "notepad" };

    /// <summary>Windows' programs. One that another system has by the same name is among them where it takes other arguments there, as the layer starts none in its place.</summary>
    internal static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "arp", "at", "attrib", "bcdedit", "calc", "certmgr", "certutil", "charmap", "chkdsk", "cleanmgr", "cmd", "conhost", "control", "cscript", "defrag", "devcon", "devmgmt.msc", "diskpart", "dism", "driverquery", "dxdiag",
        "eventvwr", "expand", "fc", "find", "findstr", "fsutil", "gpedit.msc", "gpupdate", "icacls", "iexplore", "ipconfig", "label", "logoff", "magnify", "mmc", "mode", "msconfig", "msedge", "mshta", "msiexec", "msinfo32", "mspaint",
        "mstsc", "net", "netsh", "netstat", "osk", "ping", "pnputil", "powershell", "print", "qprocess", "reg", "regedit", "regsvr32", "replace", "robocopy", "route", "rundll32", "runas", "sc", "schtasks", "services.msc", "sfc",
        "shutdown", "snippingtool", "sort", "systeminfo", "takeown", "taskkill", "tasklist", "taskmgr", "timeout", "tracert", "tskill", "vssadmin", "w32tm", "wevtutil", "wevtvwr", "where", "winver", "wmic", "wmplayer", "wordpad", "write", "wscript", "wt", "xcopy",
    };

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Rules.Program];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(start => Reached.Tell(start, [OperationKind.Invocation, OperationKind.ObjectCreation, OperationKind.SimpleAssignment],
            asked => Started(asked) is { } program ? Diagnostic.Create(Rules.Program, asked.Syntax.GetLocation(), program) : null));
    }

    /// <summary>The program of Windows' that something starts or gets ready to; null for anything else.</summary>
    private static string? Started(IOperation asked)
    {
        (IOperation? named, bool isAlone) = asked switch
        {
            IInvocationOperation { TargetMethod: { Name: "Start", ContainingType.Name: "Process", IsStatic: true } method, Arguments: { Length: > 0 } given } when IsOfDiagnostics(method) => (given[0].Value, given.Length == 1),
            IObjectCreationOperation { Constructor: { ContainingType.Name: "ProcessStartInfo" } made, Arguments: { Length: > 0 } given } when IsOfDiagnostics(made) => (given[0].Value, false),
            ISimpleAssignmentOperation { Target: IPropertyReferenceOperation { Property: { Name: "FileName", ContainingType.Name: "ProcessStartInfo" } property }, Value: var value } when IsOfDiagnostics(property) => (value, false),
            _ => (null, false),
        };
        if (named is null || Last(named) is not { } name || name.Contains("://"))
        {
            return null;
        }
        string file = name.Trim().Trim('"');
        file = file.Substring(file.LastIndexOfAny(['\\', '/']) + 1);
        string bare = file.EndsWith(Ending, StringComparison.OrdinalIgnoreCase) ? file.Substring(0, file.Length - Ending.Length) : file;
        return Names.Contains(bare) || isAlone && Openers.Contains(bare) ? file : null;
    }

    private static bool IsOfDiagnostics(ISymbol member) => member.ContainingNamespace.ToDisplayString() == Diagnostics;

    /// <summary>The end of a program's path as the code has it written: the whole of it, or what is put behind a folder.</summary>
    private static string? Last(IOperation path) => path switch
    {
        { ConstantValue: { HasValue: true, Value: string text } } => text,
        IConversionOperation { Operand: var held } => Last(held),
        IBinaryOperation { RightOperand: var end } => Last(end),
        IInvocationOperation { TargetMethod: { Name: "Combine", ContainingType.Name: "Path" }, Arguments: { Length: > 0 } parts } => Last(parts.Last().Value),
        _ => null,
    };
}
