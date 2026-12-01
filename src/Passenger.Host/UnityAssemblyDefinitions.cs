using System.Text.Json;
using Passenger.Core;

namespace Passenger.Host;

/// <summary>The assembly definition (.asmdef) a project Unity generated is made from, which the project lists among its
/// files: a test assembly's names NUnit among its precompiled references, as the Unity Test Framework's own asks, or
/// TestAssemblies among its optional Unity references, as older ones do. A project of Unity's MSBuild mode says it of
/// itself instead, its definition listed only in design-time builds.</summary>
public static class UnityAssemblyDefinitions
{
    /// <summary>An assembly definition's extension.</summary>
    public const string Extension = ".asmdef";

    /// <summary>The property a project Unity's MSBuild mode writes for a test assembly sets true.</summary>
    public const string TestAssembly = "IsUnityTestAssembly";

    /// <summary>The assembly definition among a project's files, or null.</summary>
    public static string? Of(IEnumerable<EvaluatedItem> items) =>
        items.FirstOrDefault(i => i.Path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))?.Path;

    /// <summary>Whether an assembly definition's text makes a test assembly.</summary>
    public static bool HoldsTests(string text)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            return JsonMembers.Texts(read.RootElement, "precompiledReferences").Any(r => r.Equals("nunit.framework.dll", StringComparison.OrdinalIgnoreCase))
                || JsonMembers.Texts(read.RootElement, "optionalUnityReferences").Any(r => r.Equals("TestAssemblies", StringComparison.Ordinal));
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Whether the assembly definition at a path makes a test assembly; false where it cannot be read.</summary>
    public static bool FileHoldsTests(string path)
    {
        try
        {
            return HoldsTests(File.ReadAllText(path));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
