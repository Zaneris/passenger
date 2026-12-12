using System.Collections.Concurrent;
using System.Composition;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.Host;
using Microsoft.CodeAnalysis.LanguageServer;
using Microsoft.CodeAnalysis.MetadataAsSource;
using Microsoft.CodeAnalysis.PdbSourceDocument;
using Microsoft.CodeAnalysis.Shared.Extensions;
using Microsoft.CodeAnalysis.Structure;
using Passenger.Core;
using Roslyn.LanguageServer.Protocol;

namespace Passenger.Roslyn.Extension;

/// <summary>Library code the server holds beside what it writes for Go to Declaration, through the place its writer of
/// library code gives a writer of its own: Passenger's own copies of a library's code (the debugger's decompiled and Source
/// Link files, XAML's), each entry's files a project of the server's library workspace made as the server makes its own
/// and mapped, as its own are, to the solution's project the code was written for (<see cref="MapDocument"/>), so the
/// server's Go to Declaration, Quick Info and Find Usages read them as they read its own copies; a framework's code
/// written from the runtime's own assemblies, never its reference pack's; and the sources of a project the server does
/// not load, as its build names them (<see cref="BuiltSources"/>; both in <see cref="GetGeneratedFileAsync"/>).</summary>
[ExportMetadataAsSourceFileProvider(ProviderName), Shared]
[ExtensionOrder(Before = PdbSourceDocumentMetadataAsSourceFileProvider.ProviderName)]
internal sealed class LibraryFiles : IMetadataAsSourceFileProvider
{
    public const string ProviderName = "Passenger";

    /// <summary>The server's writer of a library's sources from its symbols, one of this writer's own, which finds a
    /// reference assembly's own assembly and a document's file as the builds name them (<see cref="sources"/>).</summary>
    private readonly PdbSourceDocumentMetadataAsSourceFileProvider built;

    /// <summary>What <see cref="built"/> asks of the assembly it reads and of its documents' files.</summary>
    private readonly BuiltSources sources;

    /// <summary>Made by the server's composition alone, as the writer it makes is.</summary>
    [ImportingConstructor]
    [Obsolete("Made by the server's composition alone", error: true)]
    public LibraryFiles(IPdbFileLocatorService symbols, IPdbSourceDocumentLoaderService loader, IImplementationAssemblyLookupService implementations,
        [Import(AllowDefault = true)] IPdbSourceDocumentLogger? logger)
    {
        sources = new(loader, implementations);
        built = new PdbSourceDocumentMetadataAsSourceFileProvider(symbols, sources, sources, logger);
    }

    /// <summary>Each entry's project in the library workspace, by the entry's folder.</summary>
    private readonly ConcurrentDictionary<string, ProjectId> entries = new(PathNames.Comparer);

    /// <summary>The solution's project each entry's project was made for, in the workspace holding it.</summary>
    private readonly ConcurrentDictionary<ProjectId, (Microsoft.CodeAnalysis.Workspace Workspace, ProjectId Project)> writtenFor = new();

    /// <summary>The writer of the server's own, of a solution, as the server's writer of library code holds it: made
    /// through that writer's own list, so the writer asks it to map what it holds as it asks its own.</summary>
    public static LibraryFiles? Of(MetadataAsSourceFileService service) =>
        service._providers.Value.Select(p => p.Value).OfType<LibraryFiles>().FirstOrDefault();

    /// <summary>A framework's symbol's code as the runtime's own assembly holds it, where the project compiles against its
    /// reference pack (<see cref="RuntimeAssemblies"/>), written by the server's own writers of the symbol in the project
    /// compiled against the runtime's assemblies, so Go to Declaration in it leads on through the runtime's code. A symbol of
    /// a reference assembly a build names the assembly of, or of an assembly whose symbols name its sources from a folder
    /// above it (Unity's own compilation's), in its source; null for any other symbol, which the server's writers take.</summary>
    public async Task<MetadataAsSourceFile?> GetGeneratedFileAsync(MetadataAsSourceWorkspace metadataWorkspace, Microsoft.CodeAnalysis.Workspace sourceWorkspace,
        Project sourceProject, ISymbol symbol, bool signaturesOnly, MetadataAsSourceOptions options, string tempPath, TelemetryMessage? telemetryMessage,
        CancellationToken cancellationToken)
    {
        if (signaturesOnly || (await sourceProject.GetRequiredCompilationAsync(cancellationToken).ConfigureAwait(false)).GetMetadataReference(symbol.ContainingAssembly)
            is not PortableExecutableReference { FilePath: { } reference })
        {
            return null;
        }
        bool referenceAssembly = MetadataAsSourceHelpers.IsReferenceAssembly(symbol.ContainingAssembly);
        if (referenceAssembly ? BuiltSources.Names(reference) : BuiltSources.NamesFromAbove(reference))
        {
            if (!referenceAssembly)
            {
                sources.ReadAsBuilt(reference);
            }
            return await built.GetGeneratedFileAsync(metadataWorkspace, sourceWorkspace, sourceProject, symbol, signaturesOnly, options, tempPath, telemetryMessage, cancellationToken)
                .ConfigureAwait(false);
        }
        if (!referenceAssembly)
        {
            return null;
        }
        if (!options.NavigateToDecompiledSources || !RuntimeAssemblies.StandsIn(reference) || RuntimeAssemblies.Of(sourceProject) is not { } runtime
            || SymbolKey.Create(symbol, cancellationToken).Resolve(await runtime.GetRequiredCompilationAsync(cancellationToken).ConfigureAwait(false),
                ignoreAssemblyKey: true, cancellationToken).Symbol is not { } implemented)
        {
            return null;
        }
        foreach (IMetadataAsSourceFileProvider writer in metadataWorkspace.FileService._providers.Value.Select(p => p.Value).Where(p => p != this))
        {
            if (await writer.GetGeneratedFileAsync(metadataWorkspace, sourceWorkspace, runtime, implemented, signaturesOnly, options,
                Path.Combine(Path.GetDirectoryName(tempPath) ?? tempPath, writer.GetType().Name), telemetryMessage, cancellationToken).ConfigureAwait(false) is { } file)
            {
                return file;
            }
        }
        return null;
    }

    /// <summary>Holds a file of Passenger's own copy of a library's code (a path as the server names it) in the library
    /// workspace, beside the other files of its entry (<paramref name="entry"/>, the folder one version of a library's files
    /// are kept in): its entry's project, made once, of the assembly named, compiled as the project of the solution's that
    /// reaches an assembly of that name (<see cref="WrittenForAsync"/>) is, against the runtime's own assemblies of its
    /// frameworks (<see cref="RuntimeAssemblies"/>). False where the solution has no C# project.</summary>
    public async Task<bool> HoldAsync(MetadataAsSourceFileService service, Solution solution, string path, string entry, string? assembly, CancellationToken cancel)
    {
        if (await WrittenForAsync(solution, assembly, cancel).ConfigureAwait(false) is not { } written)
        {
            return false;
        }
        await service._gate.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            MetadataAsSourceWorkspace workspace = service._workspace ??= new MetadataAsSourceWorkspace(service, solution.Workspace.Services.HostServices);
            if (!workspace.CurrentSolution.GetDocumentIdsWithFilePath(path).IsEmpty)
            {
                return true;
            }
            if (entries.TryGetValue(entry, out ProjectId? kept) && workspace.CurrentSolution.ContainsProject(kept))
            {
                workspace.OnDocumentAdded(DocumentOf(workspace, kept, path));
                return true;
            }
            ProjectId project = ProjectId.CreateNewId();
            string name = assembly ?? Path.GetFileName(entry);
            workspace.OnProjectAdded(ProjectInfo.Create(project, VersionStamp.Default, name, name, LanguageNames.CSharp,
                compilationOptions: workspace.Services.SolutionServices.GetLanguageServices(LanguageNames.CSharp).GetRequiredService<ICompilationFactoryService>()
                    .GetDefaultCompilationOptions().WithOutputKind(OutputKind.DynamicallyLinkedLibrary),
                parseOptions: written.ParseOptions, documents: [DocumentOf(workspace, project, path)], metadataReferences: (RuntimeAssemblies.Of(written) ?? written).MetadataReferences));
            entries[entry] = project;
            writtenFor[project] = (solution.Workspace, written.Id);
            return true;
        }
        finally
        {
            service._gate.Release();
        }
    }

    /// <summary>A held file as a document of its entry's project, read from the disk as the server reads its own copies.</summary>
    private static DocumentInfo DocumentOf(MetadataAsSourceWorkspace workspace, ProjectId project, string path) =>
        DocumentInfo.Create(DocumentId.CreateNewId(project), Path.GetFileName(path), loader: new WorkspaceFileTextLoader(workspace.Services.SolutionServices, path, Encoding.UTF8),
            filePath: path, isGenerated: true).WithDesignTimeOnly(true);

    /// <summary>The solution's C# project a library's code is read as written for: the first referencing an assembly of its
    /// name, else the first running on a framework holding it (System.Private.CoreLib, which no reference pack names), else
    /// the first, where no project reaches it; null for none.</summary>
    private static async Task<Project?> WrittenForAsync(Solution solution, string? assembly, CancellationToken cancel)
    {
        Project[] projects = [.. solution.Projects.Where(p => p.Language == LanguageNames.CSharp)];
        if (assembly is not null)
        {
            foreach (Project project in projects)
            {
                if (await project.GetCompilationAsync(cancel).ConfigureAwait(false) is { } compilation
                    && compilation.ReferencedAssemblyNames.Any(r => string.Equals(r.Name, assembly, StringComparison.OrdinalIgnoreCase)))
                {
                    return project;
                }
            }
            if (projects.FirstOrDefault(p => RuntimeAssemblies.Of(p)?.MetadataReferences.OfType<PortableExecutableReference>()
                .Any(r => string.Equals(Path.GetFileNameWithoutExtension(r.FilePath), assembly, StringComparison.OrdinalIgnoreCase)) == true) is { } running)
            {
                return running;
            }
        }
        return projects.FirstOrDefault();
    }

    public void CleanupGeneratedFiles(MetadataAsSourceWorkspace workspace)
    {
        foreach (ProjectId project in entries.Values)
        {
            workspace.OnProjectRemoved(project);
        }
        entries.Clear();
        writtenFor.Clear();
        built.CleanupGeneratedFiles(workspace);
    }

    public bool ShouldCollapseOnOpen(MetadataAsSourceWorkspace workspace, string filePath, BlockStructureOptions blockStructureOptions) => false;

    public Project? MapDocument(Document document) =>
        writtenFor.TryGetValue(document.Project.Id, out (Microsoft.CodeAnalysis.Workspace Workspace, ProjectId Project) written)
            ? written.Workspace.CurrentSolution.GetProject(written.Project) : built.MapDocument(document);
}

/// <summary>Holds a file of Passenger's own copy of a library's code in the server, as its own copies are held
/// (<see cref="LibraryFiles"/>): asked before the file is opened in the server, so the server reads it there from the first.</summary>
public sealed class LibraryHold : IExtensionWorkspaceMessageHandler<LibraryFileGiven, LibraryFileHeld>
{
    public async Task<LibraryFileHeld> ExecuteAsync(LibraryFileGiven message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        new(LibraryCode.Writer(context.Solution) is MetadataAsSourceFileService service && LibraryFiles.Of(service) is { } files
            && await files.HoldAsync(service, context.Solution, new DocumentUri(message.Uri).GetDocumentFilePathFromUri(), message.Entry, message.Assembly, cancellationToken)
                .ConfigureAwait(false));
}

/// <summary>Holds a library's source the server reads where it lies (a package's file under a Unity project's
/// Library/PackageCache), opened before any Go to Declaration led to it (Go to File, a debugger's frame), as Go to
/// Declaration would have it hold the file: the code of a type whose code the file holds written first, of the reference
/// assembly a project compiles against whose own assembly's symbols name the file (<see cref="BuiltSources.Declaring"/>),
/// so the server reads it as that library's code from the first, never as a file of no project. Held already where Go to
/// Declaration wrote it; never where a project of the solution holds the file.</summary>
public sealed class LibrarySourceHold : IExtensionWorkspaceMessageHandler<LibrarySourceGiven, LibraryFileHeld>
{
    public async Task<LibraryFileHeld> ExecuteAsync(LibrarySourceGiven message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        Solution solution = context.Solution;
        string path = new DocumentUri(message.Uri).GetDocumentFilePathFromUri();
        if (!solution.GetDocumentIdsWithFilePath(path).IsEmpty || LibraryCode.Writer(solution) is not { } writer || LibraryCode.Options(solution) is not { } options)
        {
            return new(false);
        }
        if (Held(writer, path))
        {
            return new(true);
        }
        HashSet<string> asked = new(PathNames.Comparer);
        foreach (Project project in solution.Projects)
        {
            foreach (PortableExecutableReference built in project.MetadataReferences.OfType<PortableExecutableReference>())
            {
                if (built.FilePath is not { } reference || !asked.Add(reference) || BuiltSources.Declaring(path, reference) is not { Count: > 0 } types
                    || await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation
                    || compilation.GetAssemblyOrModuleSymbol(built) is not IAssemblySymbol assembly
                    || types.Select(assembly.GetTypeByMetadataName).FirstOrDefault(t => t is not null) is not { } type)
                {
                    continue;
                }
                await writer.GetGeneratedFileAsync(solution.Workspace, project, type, signaturesOnly: false, options.GetMetadataAsSourceOptions(), cancellationToken).ConfigureAwait(false);
                return new(Held(writer, path));
            }
        }
        return new(false);
    }

    /// <summary>Whether the server's library workspace holds a file.</summary>
    private static bool Held(IMetadataAsSourceFileService writer, string path) => writer.TryGetWorkspace()?.CurrentSolution.GetDocumentIdsWithFilePath(path).IsEmpty == false;
}
