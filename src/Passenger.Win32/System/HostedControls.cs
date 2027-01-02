using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>An ActiveX control a form holds (Windows Forms' AxHost, as aximp and the designer write them), which is installed on no system but Windows: a form that has one from its start would end its
/// app as it is made. It gets a stand-in, unless a method of the app's own is ready to catch that the control isn't there, and shows something of its own then.</summary>
internal static class HostedControls
{
    private const string Host = "System.Windows.Forms.AxHost", Made = "TransitionUpTo", Windows = "System.Windows.Forms.Application", Designer = "Passenger.WinFormsDesigner";

    /// <summary>Whether the class asked for just now is that of a control on its way into a form, and nobody catches that it isn't there.</summary>
    public static bool WantStandIn()
    {
        StackFrame[] frames = new StackTrace(fNeedFileInfo: false).GetFrames();
        int host = Array.FindIndex(frames, frame => frame.GetMethod() is { Name: Made, DeclaringType.FullName: Host });
        return host >= 0 && !frames.Skip(host + 1).TakeWhile(frame => !IsStart(frame.GetMethod())).Any(Catches);
    }

    /// <summary>Where a program starts, or its windows' messages come from: who catches there ends the app or tells of any fault, and shows nothing in the control's place.</summary>
    private static bool IsStart(MethodBase? method) => method is { IsStatic: true, Name: "Main" or "<Main>$" } || IsLoop(method) || (method is not null && !IsOfTheSystem(method.Module.Assembly.GetName().Name) && RunsWindows(method));

    private static bool IsLoop(MethodBase? method) => method is { IsStatic: true, Name: "Run" or "RunDialog" or "RunMessageLoop", DeclaringType.FullName: Windows };

    /// <summary>Whether a method has the program's windows run (Application.Run), as one does that Main calls for it.</summary>
    private static bool RunsWindows(MethodBase method)
    {
        const byte Call = 0x28;
        byte[] code;
        try
        {
            code = method.GetMethodBody()?.GetILAsByteArray() ?? [];
        }
        catch (Exception e) when (IsUnreadable(e))
        {
            return false;
        }
        for (int i = 0; i + sizeof(int) < code.Length; i++)
        {
            if (code[i] != Call)
            {
                continue;
            }
            try
            {
                if (IsLoop(method.Module.ResolveMethod(BitConverter.ToInt32(code, i + 1))))
                {
                    return true;
                }
            }
            catch (Exception e) when (IsUnreadable(e) || e is ArgumentException)
            {
                // No call, but a part of something else that looks like one, or one of what isn't there.
            }
        }
        return false;
    }

    /// <summary>What reading a method's code throws where something it names isn't there, or it has none.</summary>
    private static bool IsUnreadable(Exception e) => e is InvalidOperationException or NotSupportedException or TypeLoadException or FileNotFoundException or FileLoadException or BadImageFormatException or MissingMemberException;

    private static bool Catches(StackFrame frame)
    {
        if (frame.GetMethod() is not { } method || IsOfTheSystem(method.Module.Assembly.GetName().Name))
        {
            return false;
        }
        int at = frame.GetILOffset();
        try
        {
            return method.GetMethodBody()?.ExceptionHandlingClauses.Any(clause => at >= clause.TryOffset && at <= clause.TryOffset + clause.TryLength
                && (clause.Flags == ExceptionHandlingClauseOptions.Filter || (clause.Flags == ExceptionHandlingClauseOptions.Clause && clause.CatchType?.IsAssignableFrom(typeof(COMException)) == true))) == true;
        }
        catch (Exception e) when (IsUnreadable(e))
        {
            // What it catches is of a type that isn't there, or its code can't be read.
            return false;
        }
    }

    /// <summary>Whether an assembly is no program's own: the designer is one, as it says of a control that isn't there in its own way.</summary>
    private static bool IsOfTheSystem(string? assembly) => assembly is null || assembly.StartsWith("System.", StringComparison.Ordinal) || assembly.StartsWith("Microsoft.", StringComparison.Ordinal)
        || (assembly.StartsWith("Passenger.", StringComparison.Ordinal) && assembly != Designer);
}
