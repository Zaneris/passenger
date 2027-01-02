using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Microsoft.VisualBasic;

namespace Passenger.WindowsForms;

/// <summary>Visual Basic's calls by a file's number that need changing: <c>FileOpen</c>, the one that takes a path, and
/// <c>InputString</c>. .NET keeps the numbers of each assembly apart by who calls, so each is called in the name of the assembly that
/// asks: its numbers are its own, and every other call by one (<c>LineInput</c>, <c>FileClose</c>) goes to .NET as the app wrote it.
/// <c>Lock</c> is left to .NET, which refuses it on macOS: a record locked there would keep another copy of the app from opening the file.</summary>
[DebuggerNonUserCode]
public static class VisualBasicNumbers
{
    private const string OpenFile = "Microsoft.VisualBasic.CompilerServices.VB6File, Microsoft.VisualBasic.Core";

    /// <summary>Each assembly's own calls, by what they call.</summary>
    private static readonly ConditionalWeakTable<Assembly, ConcurrentDictionary<MethodInfo, Delegate>> Calls = [];

    // Neither is put into its caller, which would then be asked who called it.
    [InsteadOf(typeof(FileSystem), nameof(FileSystem.FileOpen))]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void FileOpen(int fileNumber, string fileName, OpenMode mode, OpenAccess access, OpenShare share, int recordLength)
    {
        Assembly asks = Assembly.GetCallingAssembly();
        By(asks, (Action<int, string, OpenMode, OpenAccess, OpenShare, int>)FileSystem.FileOpen)(fileNumber, Here.Into(fileName, mode is OpenMode.Input ? FileMode.Open : FileMode.OpenOrCreate), mode, access, share, recordLength);
        if (!OperatingSystem.IsWindows() && mode is OpenMode.Output or OpenMode.Append)
        {
            EndLinesAsOnWindows(asks, fileNumber);
        }
    }

    /// <summary>Has what is written to a file end its lines as on Windows. .NET ends them as the system does, which its own Input then
    /// takes for no end of a value, and counts each as the two letters it is on Windows.</summary>
    private static void EndLinesAsOnWindows(Assembly asks, int fileNumber)
    {
        try
        {
            if (WriterOf(FileOf(null, asks, fileNumber)) is { } writer)
            {
                writer.NewLine = "\r\n";
            }
        }
        catch (Exception e) when (IsGone(e))
        {
            // The file is open all the same, its lines ended as .NET ends them.
        }
    }

    /// <summary>The next letters of a file. Visual Basic locks the whole of it while it reads, which .NET refuses on macOS, so there it is read without.</summary>
    [InsteadOf(typeof(FileSystem), nameof(FileSystem.InputString))]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static string InputString(int fileNumber, int charCount)
    {
        Assembly asks = Assembly.GetCallingAssembly();
        if (!OperatingSystem.IsMacOS())
        {
            return By(asks, (Func<int, int, string>)FileSystem.InputString)(fileNumber, charCount);
        }
        if (charCount is < 0 or > int.MaxValue / 2)
        {
            throw new ArgumentException(null, nameof(charCount));
        }
        try
        {
            return Read(FileOf(null, asks, fileNumber), charCount);
        }
        catch (Exception e) when (IsGone(e))
        {
            // Refused, as .NET refuses the call itself.
            throw new PlatformNotSupportedException(null, e);
        }
    }

    /// <summary>Whether a .NET's Visual Basic has no such member as is asked for any more (VisualBasicNumbersTests says when).</summary>
    private static bool IsGone(Exception thrown) => thrown is MissingMemberException or TypeLoadException;

    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "GetChannelObj")]
    [return: UnsafeAccessorType(OpenFile)]
    private static extern object FileOf(FileSystem? of, Assembly assembly, int number);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "InputString")]
    private static extern string Read([UnsafeAccessorType(OpenFile)] object file, int count);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "m_sw")]
    private static extern ref StreamWriter? WriterOf([UnsafeAccessorType(OpenFile)] object file);

    /// <summary>A call as an assembly makes it: by a method of that assembly's that does nothing else.</summary>
    private static T By<T>(Assembly assembly, T call) where T : Delegate => (T)Calls.GetOrCreateValue(assembly).GetOrAdd(call.Method, static (called, asks) =>
    {
        Type[] arguments = [.. called.GetParameters().Select(each => each.ParameterType)];
        DynamicMethod made = new(called.Name, called.ReturnType, arguments, asks.ManifestModule);
        ILGenerator code = made.GetILGenerator();
        for (int i = 0; i < arguments.Length; i++)
        {
            code.Emit(OpCodes.Ldarg, i);
        }
        code.Emit(OpCodes.Call, called);
        // A call right before the end may leave its caller's place on the stack to the one it calls, and .NET looks for this one there.
        code.Emit(OpCodes.Nop);
        code.Emit(OpCodes.Ret);
        return made.CreateDelegate(typeof(T));
    }, assembly);
}
