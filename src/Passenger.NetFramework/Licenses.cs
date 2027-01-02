using System.ComponentModel;
using System.ComponentModel.Design;
using System.Reflection;

namespace Passenger.NetFramework;

/// <summary>The licences of the controls a project's licenses.licx names, as each control's own maker gives them on a machine
/// where it is licensed, written for the program to carry: what the Windows SDK's lc.exe does.</summary>
internal static class Licenses
{
    /// <summary>Makes each control named once, which has its maker's licence asked for, and writes what was given for the
    /// program called <paramref name="target"/>. False where one failed, said at its line as MSBuild reads an error.</summary>
    public static bool Write(IReadOnlyList<string> lists, string target, string output, Libraries libraries)
    {
        DesigntimeLicenseContext context = new();
        bool whole = true;
        foreach (string list in lists)
        {
            string[] lines = File.ReadAllLines(list);
            for (int at = 0; at < lines.Length; at++)
            {
                string name = lines[at].Trim();
                if (name.Length > 0 && name[0] != '#' && Refused(name, context, libraries) is { } why)
                {
                    whole = false;
                    Console.WriteLine($"{list}({at + 1}): error PNF0005: {why}");
                }
            }
        }
        if (whole)
        {
            using FileStream written = File.Create(output);
            // The program asks for them by its own name in capitals.
            DesigntimeLicenseContextSerializer.Serialize(written, target.ToUpperInvariant(), context);
        }
        return whole;
    }

    /// <summary>Why a control gave no licence; null where it did, or needs none.</summary>
    private static string? Refused(string name, LicenseContext context, Libraries libraries)
    {
        try
        {
            if (libraries.Named(name) is not { } type)
            {
                return $"No library the project refers to has {name}";
            }
            (LicenseManager.CreateWithContext(type, context) as IDisposable)?.Dispose();
            return null;
        }
        // A control's own code runs here, which may throw anything.
        catch (Exception error)
        {
            return $"{name.Split(',')[0]} gave no licence: {Program.Reason(error)}";
        }
    }
}
