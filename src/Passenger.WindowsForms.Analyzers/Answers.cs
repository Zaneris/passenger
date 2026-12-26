using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;
using Passenger.Win32;

namespace Passenger.WindowsForms.Analyzers;

/// <summary>Which of Windows' functions there are off Windows (Answered.txt, read from Passenger.Win32 as this is built).</summary>
internal static class Answers
{
    private static readonly Lazy<HashSet<string>> Names = new(() => [.. Lines("Answered.txt")]);

    /// <summary>Whether a call by this import finds its function: by the very name, or by the one of two bytes a letter that the build gives it. One that Windows
    /// has not itself is told as found, as nothing here is worse than there.</summary>
    public static bool Has(string library, string name, CharSet letters, bool isExact)
    {
        if (!WindowsLibraries.Has(library))
        {
            return false;
        }
        HashSet<string> names = Names.Value;
        string stem = name.EndsWith("A", StringComparison.Ordinal) ? name.Substring(0, name.Length - 1) : name;
        return names.Contains(name) || names.Contains(name + "W") || names.Contains(stem + "W") || (letters is CharSet.None or CharSet.Ansi && !isExact && names.Contains(name + "A"));
    }

    internal static string[] Lines(string resource)
    {
        using Stream held = typeof(Answers).Assembly.GetManifestResourceStream(resource)!;
        using StreamReader reader = new(held);
        return [.. reader.ReadToEnd().Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0)];
    }
}
