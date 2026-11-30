namespace Passenger.Dap;

/// <summary>How the debugger names a document it decompiled for an assembly that ships no symbols of its own:
/// <c>decompiled/Assembly/Mvid/Namespace/Type.cs</c>, the assembly by its name and its version by its module's id. A
/// breakpoint asked for at such a name binds in that version of the assembly once its symbols are decompiled.</summary>
public static class DecompiledDocuments
{
    /// <summary>The first folder of every decompiled document's name.</summary>
    public const string Folder = "decompiled";

    /// <summary>The folder one version of an assembly's decompiled documents are named under.</summary>
    public static string FolderOf(string assembly, Guid mvid) => Path.Combine(Folder, assembly, mvid.ToString());

    /// <summary>A decompiled document's assembly, the module id of its version and its path below them, by its parts; null
    /// for a document named otherwise.</summary>
    public static (string Assembly, Guid Mvid, string[] Below)? Of(string document) =>
        document.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries) is [Folder, var assembly, var id, _, ..] parts && Guid.TryParse(id, out Guid mvid)
            ? (assembly, mvid, parts[3..])
            : null;
}
