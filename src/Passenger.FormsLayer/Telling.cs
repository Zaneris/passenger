using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using Passenger.WindowsForms;

namespace Passenger.FormsLayer;

/// <summary>What a program's author is to know: said on its error output, and where nobody reads that, as with an app started from the
/// desktop, in a file too, for a person to hand on. It names functions and the program's methods, never what the person gave it.</summary>
internal static partial class Telling
{
    /// <summary>The file's name, in the program's own folder among the person's app data.</summary>
    private const string FileName = "passenger-forms.log";

    /// <summary>The most the file holds, in letters: a start that goes on for months keeps to it.</summary>
    private const int Most = 1_000_000;

    private static readonly Lock Writing = new();
    private static int written;

    /// <summary>The file, made anew by the first line of a start; none where the error output is read, or it can't be made.</summary>
    private static readonly Lazy<StreamWriter?> Kept = new(Made);

    public static void Say(string line)
    {
        Console.Error.WriteLine(line);
        lock (Writing)
        {
            if (written < Most)
            {
                written += line.Length;
                Kept.Value?.WriteLine(written < Most ? line : "passenger-forms: this file is full, and what comes after isn't kept");
            }
        }
    }

    /// <summary>The same where .NET lacks its library of languages, without which it ends the program as the console opens any output by its encoding: the bytes alone.</summary>
    public static void SayBare(string line)
    {
        const int ErrorOutput = 2;
        using SafeFileHandle output = new(ErrorOutput, ownsHandle: false);
        using FileStream bytes = new(output, FileAccess.Write, bufferSize: 0);
        bytes.Write(Encoding.UTF8.GetBytes(line + "\n"));
    }

    private static StreamWriter? Made()
    {
        if (IsRead())
        {
            return null;
        }
        try
        {
            Directory.CreateDirectory(Here.Places.Drives);
            return new StreamWriter(Path.Combine(Here.Places.Drives, FileName), append: false) { AutoFlush = true };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Whether somebody has the error output: a terminal, a file or a program that takes it (Passenger's Run window). The one
    /// device that is no terminal is that which keeps nothing, and a socket is the system's journal.</summary>
    private static bool IsRead()
    {
        const int ErrorOutput = 2, KindMask = 0xF000, Device = 0x2000, Socket = 0xC000;
        return !Console.IsErrorRedirected || Mode(ErrorOutput) is not { } mode || (mode & KindMask) is not (Device or Socket);
    }

    /// <summary>What kind of file a descriptor is of, as the system has it (st_mode), which .NET tells from 11 on; null where it doesn't say.</summary>
    private static unsafe int? Mode(int descriptor)
    {
        // Past the largest of the systems' own, and where each has it.
        const int Room = 512, OnMac = 4, OnLinuxX64 = 24, OnLinuxArm64 = 16;
        byte* told = stackalloc byte[Room];
        try
        {
            bool isIntelMac = OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.X64;
            if ((isIntelMac ? FileStatusOfIntelMac(descriptor, told) : FileStatus(descriptor, told)) != 0)
            {
                return null;
            }
        }
        catch (EntryPointNotFoundException)
        {
            // An older C library of Linux's has it by another name.
            return null;
        }
        return OperatingSystem.IsMacOS() ? *(ushort*)(told + OnMac) : RuntimeInformation.ProcessArchitecture switch { Architecture.X64 => *(int*)(told + OnLinuxX64), Architecture.Arm64 => *(int*)(told + OnLinuxArm64), _ => null };
    }

    [LibraryImport("libc", EntryPoint = "fstat")]
    private static unsafe partial int FileStatus(int descriptor, byte* told);

    [LibraryImport("libc", EntryPoint = "fstat$INODE64")]
    private static unsafe partial int FileStatusOfIntelMac(int descriptor, byte* told);
}
