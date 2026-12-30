using System.Collections.Immutable;
using System.Composition;
using System.Reflection;
using Microsoft.CodeAnalysis.Host.Mef;
using Microsoft.CodeAnalysis.LanguageServer;
using Microsoft.CodeAnalysis.LanguageServer.FileBasedPrograms;
using Microsoft.CodeAnalysis.LanguageServer.Handler;
using Microsoft.CommonLanguageServerProtocol.Framework;
using Passenger.Core;

namespace Passenger.Roslyn.Extension;

/// <summary><see cref="ProjectMethods.LooseFiles"/>: the files the server may load by itself as file-based programs, where no
/// project of Passenger's holds them. The server as Passenger carries it (tools/Passenger.RoslynPatch) asks before each such
/// load, one it does again as the file changes among them, and takes any it was not named for a plain file.</summary>
[Method(ProjectMethods.LooseFiles)]
internal sealed class LooseFilesHandler : ILspServiceNotificationHandler<LooseFilesParams>
{
    /// <summary>The static field of the server's loader the carried server asks through (the patch's LooseFiles.Field).</summary>
    private const string Field = "PassengerNames";

    /// <summary>Compared as the file system compares names: the server may spell a path otherwise than Passenger named it, a
    /// Windows drive's letter among them.</summary>
    private static volatile ImmutableHashSet<string> named = ImmutableHashSet.Create<string>(PathNames.Comparer);

    private readonly FileBasedProgramsProjectSystem loader;

    public LooseFilesHandler(FileBasedProgramsProjectSystem loader)
    {
        this.loader = loader;
        FieldInfo asked = typeof(FileBasedProgramsProjectSystem).GetField(Field, BindingFlags.Public | BindingFlags.Static)
            ?? throw new InvalidOperationException($"The C# language server loads any file by itself: it was not written by Passenger.RoslynPatch, which gives {nameof(FileBasedProgramsProjectSystem)} its {Field}");
        asked.SetValue(null, (Func<string, bool>)(path => named.Contains(Whole(path))));
    }

    /// <summary>In turn with the client's other changes, so the latest word stands.</summary>
    public bool MutatesSolutionState => true;

    public bool RequiresLSPSolution => false;

    /// <summary>Takes the files named in place of those named before. One whose answer changed is let go of where the server
    /// holds it by itself, and taken in anew, as its answer now is, at the next question about it.</summary>
    public async Task HandleNotificationAsync(LooseFilesParams request, RequestContext requestContext, CancellationToken cancellationToken)
    {
        ImmutableHashSet<string> before = named;
        named = request.Files.Select(Whole).ToImmutableHashSet(PathNames.Comparer);
        foreach (string changed in before.SymmetricExcept(named))
        {
            await loader.TryUnloadProjectAsync(changed).ConfigureAwait(false);
        }
    }

    private static string Whole(string path) => Path.GetFullPath(path);
}

[ExportCSharpVisualBasicLspServiceFactory(typeof(LooseFilesHandler), WellKnownLspServerKinds.Any)]
[Shared]
internal sealed class LooseFilesHandlerFactory : ILspServiceFactory
{
    [ImportingConstructor]
    public LooseFilesHandlerFactory()
    {
    }

    public ILspService CreateILspService(LspServices lspServices, WellKnownLspServerKinds serverKind) =>
        new LooseFilesHandler((FileBasedProgramsProjectSystem)lspServices.GetRequiredService<ILspMiscellaneousFilesWorkspaceProvider>());
}
