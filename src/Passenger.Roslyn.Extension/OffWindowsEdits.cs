using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Contracts.EditAndContinue;
using Microsoft.CodeAnalysis.Emit;
using Passenger.WindowsForms.Build;

namespace Passenger.Roslyn.Extension;

/// <summary>The assemblies of a Hot Reload session that the program's build changed so that they run off Windows
/// (tools/Passenger.WindowsForms.Build). An edit is worked out against the assembly the program loaded, as the build may have
/// changed only a copy of a library's, and the calls of its new code go where the build has the others go. One whose names
/// can't be told for certain is refused.</summary>
internal sealed class OffWindowsEdits
{
    private const string Refused = "PWF0003";

    private readonly ChangedAssemblies changed = new();

    /// <summary>The folders the program's modules were loaded from, as its last emit says them.</summary>
    public void Take(IReadOnlyList<string> loaded) => changed.Take(loaded);

    /// <summary>What a project was built to: the assembly the program loaded where that was changed, else the compiler's.</summary>
    public CompilationOutputs OutputsOf(Project project) => new CompilationOutputFilesWithImplicitPdbPath(ChangedOf(project)?.Path ?? project.CompilationOutputInfo.AssemblyPath);

    private ChangedAssembly? ChangedOf(Project project) => changed.Of(project.CompilationOutputInfo.AssemblyPath, () => StaleCallers.Mvid(project));

    /// <summary>An update's code with its calls going where the build has them go. One worked out before the changed assembly was
    /// found is numbered after another's names, and refused for it.</summary>
    /// <exception cref="EditException">It can't be told for certain what the code calls, or a call has nowhere to go.</exception>
    public byte[] Through(ManagedHotReloadUpdate update, Project? project) =>
        (changed.Known(update.Module) ?? (project is null ? null : ChangedOf(project)))?.Through(update.MetadataDelta, update.ILDelta) ?? [.. update.ILDelta];

    public void Commit() => changed.Commit();

    public void Discard() => changed.Discard();

    /// <summary>The refusal, at the first line the edit changed.</summary>
    public static HotReloadProblem Problem(string module, IReadOnlyList<HotReloadFirstChange> changes, EditException why)
    {
        Wording said = Wordings.OffWindowsNeedsRestart(Path.GetFileName(module));
        HotReloadFirstChange? first = changes.Count > 0 ? changes[0] : null;
        return new HotReloadProblem(Refused, $"{said.English} ({why.Message})", Error: true, RestartRequired: true, first?.Document, first?.Line ?? 0, 0, first?.Line ?? 0, 0, null, said);
    }
}
