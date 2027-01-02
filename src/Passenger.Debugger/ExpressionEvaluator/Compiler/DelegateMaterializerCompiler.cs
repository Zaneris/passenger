using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

namespace Passenger.Debugger.ExpressionEvaluator.Compiler;

internal sealed record DelegateMaterializerAssembly(string AssemblyName, Guid ModuleVersionId, string TypeName, string MethodName, byte[] Assembly);
internal static class DelegateMaterializerCompiler
{
    /// <summary>Each evaluation's code in a collectible load context of its own, which finds what it names beside the code it stands
    /// in, and is unloaded as the evaluation ends.</summary>
    private const string OwnLoadContext = """
		private sealed class DelegateAssemblyLoadContext : System.Runtime.Loader.AssemblyLoadContext
		{
			private readonly System.Runtime.Loader.AssemblyLoadContext? _context;

			public DelegateAssemblyLoadContext(System.Reflection.Assembly contextAssembly)
				: base("Passenger.Evaluation." + System.Guid.NewGuid().ToString("N"), isCollectible: true)
			{
				_context = System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(contextAssembly);
			}

			protected override System.Reflection.Assembly? Load(System.Reflection.AssemblyName requested)
			{
				if (_context != null)
				{
					foreach (var candidate in _context.Assemblies)
					{
						if (System.Reflection.AssemblyName.ReferenceMatchesDefinition(candidate.GetName(), requested)) return candidate;
					}
				}
				foreach (var candidate in System.Runtime.Loader.AssemblyLoadContext.Default.Assemblies)
				{
					if (System.Reflection.AssemblyName.ReferenceMatchesDefinition(candidate.GetName(), requested)) return candidate;
				}
				return null;
			}
		}

		private sealed record DelegateAssemblySession(DelegateAssemblyLoadContext LoadContext, System.Reflection.Assembly Assembly);

		public static int Begin(byte[] assembly, string contextModuleVersionId)
		{
			var loadContext = new DelegateAssemblyLoadContext(FindModule(contextModuleVersionId).Assembly);
			System.Reflection.Assembly loaded;
			using (var stream = new System.IO.MemoryStream(assembly, writable: false)) loaded = loadContext.LoadFromStream(stream);
			lock (DelegateAssemblySessionLock)
			{
				var sessionId = ++NextSessionId;
				DelegateAssemblySessions.Add(sessionId, new DelegateAssemblySession(loadContext, loaded));
				return sessionId;
			}
		}

		public static void End(int sessionId)
		{
			DelegateAssemblySession? session;
			lock (DelegateAssemblySessionLock)
			{
				if (!DelegateAssemblySessions.Remove(sessionId, out session)) return;
			}
			session.LoadContext.Unload();
		}
		""";

    /// <summary>A type looked for first among the assemblies of the load context the code stands in.</summary>
    private const string ContextFirst = """
			var loadContext = System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(contextAssembly);
			if (loadContext != null)
			{
				foreach (var candidate in loadContext.Assemblies)
				{
					if (System.Reflection.AssemblyName.ReferenceMatchesDefinition(candidate.GetName(), requested)) return candidate;
				}
			}
		""";

    /// <summary>Each evaluation's code loaded for good, in a program whose runtime has no load contexts to unload.</summary>
    private const string KeptLoaded = """
		private sealed class DelegateAssemblySession(System.Reflection.Assembly assembly)
		{
			public System.Reflection.Assembly Assembly => assembly;
		}

		public static int Begin(byte[] assembly, string contextModuleVersionId)
		{
			var loaded = System.Reflection.Assembly.Load(assembly);
			lock (DelegateAssemblySessionLock)
			{
				var sessionId = ++NextSessionId;
				DelegateAssemblySessions.Add(sessionId, new DelegateAssemblySession(loaded));
				return sessionId;
			}
		}

		public static void End(int sessionId)
		{
			lock (DelegateAssemblySessionLock) DelegateAssemblySessions.Remove(sessionId);
		}
		""";

    public static DelegateMaterializerAssembly Compile(IEnumerable<MetadataReference> references, bool loadContexts)
    {
        string id = Guid.NewGuid().ToString("N");
        string assemblyName = $"Passenger.DelegateMaterializer.{id}";
        string typeName = $"PassengerDelegateMaterializer_{id}";
        string source = $$"""
			public static class {{typeName}}
			{
				{{(loadContexts ? OwnLoadContext : KeptLoaded)}}

				private static readonly object DelegateAssemblySessionLock = new();
				private static readonly System.Collections.Generic.Dictionary<int, DelegateAssemblySession> DelegateAssemblySessions = new();
				private static int NextSessionId;

				private static System.Reflection.Module FindModule(string moduleVersionId)
				{
					var expected = new System.Guid(moduleVersionId);
					foreach (var candidate in System.AppDomain.CurrentDomain.GetAssemblies())
					{
						foreach (var module in candidate.GetModules())
						{
							if (module.ModuleVersionId == expected) return module;
						}
					}
					throw new System.InvalidOperationException("The requested module is not loaded");
				}

				private static System.Reflection.Assembly ResolveAssembly(
					System.Reflection.AssemblyName requested,
					System.Reflection.Assembly contextAssembly)
				{
					{{(loadContexts ? ContextFirst : string.Empty)}}
					foreach (var candidate in System.AppDomain.CurrentDomain.GetAssemblies())
					{
						if (System.Reflection.AssemblyName.ReferenceMatchesDefinition(candidate.GetName(), requested)) return candidate;
					}
					throw new System.InvalidOperationException("The requested type assembly is not loaded");
				}

				private static System.Type ResolveType(string typeName, string contextModuleVersionId)
				{
					var contextAssembly = FindModule(contextModuleVersionId).Assembly;
					return System.Type.GetType(
						typeName,
						requested => ResolveAssembly(requested, contextAssembly),
						(assembly, name, ignoreCase) => (assembly ?? contextAssembly).GetType(name, throwOnError: true, ignoreCase),
						throwOnError: true)!;
				}

				private static DelegateAssemblySession GetSession(int sessionId)
				{
					lock (DelegateAssemblySessionLock) return DelegateAssemblySessions[sessionId];
				}

				public static object CreateObject(int sessionId, int constructorToken)
				{
					var constructor = (System.Reflection.ConstructorInfo)GetSession(sessionId).Assembly.ManifestModule.ResolveMethod(constructorToken);
					return constructor.Invoke(null);
				}

				public static void SetField(int sessionId, int fieldToken, object target, object value)
				{
					var field = GetSession(sessionId).Assembly.ManifestModule.ResolveField(fieldToken);
					field.SetValue(target, value);
				}

				public static object Create(int sessionId, string methodModuleVersionId, int methodToken, string delegateTypeName, string contextModuleVersionId, object target)
				{
					var module = sessionId == 0 ? FindModule(methodModuleVersionId) : GetSession(sessionId).Assembly.ManifestModule;
					var method = (System.Reflection.MethodInfo)module.ResolveMethod(methodToken);
					var delegateType = ResolveType(delegateTypeName, contextModuleVersionId);
					return method.CreateDelegate(delegateType, target);
				}
			}
			""";
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName,
            [SyntaxFactory.ParseSyntaxTree(source)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));
        using MemoryStream stream = new MemoryStream();
        EmitResult emit = compilation.Emit(stream);
        if (!emit.Success)
        {
            string errors = string.Join("; ", emit.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Select(diagnostic => diagnostic.GetMessage()));
            throw new Dap.DebuggerException(Dap.DebuggerWords.MaterializerNotCompiled(errors));
        }
        byte[] assembly = stream.ToArray();
        using PEReader peReader = new PEReader(new MemoryStream(assembly, writable: false));
        MetadataReader reader = peReader.GetMetadataReader();
        Guid moduleVersionId = reader.GetGuid(reader.GetModuleDefinition().Mvid);
        return new DelegateMaterializerAssembly(assemblyName, moduleVersionId, typeName, "Create", assembly);
    }
}
