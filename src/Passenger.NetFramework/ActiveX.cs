using System.Reflection;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using System.Windows.Forms.Design;

namespace Passenger.NetFramework;

/// <summary>Windows Forms controls over the ActiveX controls of a COM library, which aximp.exe of the Windows SDK's makes, made
/// by the importer .NET Framework's own designers use. It reads what the library says of them; no control is made.</summary>
internal static class ActiveX
{
    /// <summary>Writes the controls of <paramref name="library"/> to a library at <paramref name="output"/>;
    /// <paramref name="wrapperOf"/> says where the wrapper of a COM library its types name lies, asked by the library or by the
    /// wrapper's own name.</summary>
    public static void Wrap(object library, string output, StrongNameKeyPair? key, Func<object, string> wrapperOf)
    {
        File.Delete(output);
        AxImporter importer = new(new AxImporter.Options
        {
            outputDirectory = Path.GetDirectoryName(Path.GetFullPath(output)),
            outputName = Path.GetFileName(output),
            keyPair = key,
            noLogo = true,
            silentMode = true,
            overwriteRCW = false,
            references = (AxImporter.IReferenceResolver)new References(wrapperOf).GetTransparentProxy(),
        });
        // It and the interface below take a library by an interface .NET Framework has since given another name.
        typeof(AxImporter).GetMethods().Single(m => m.Name == nameof(AxImporter.GenerateFromTypeLibrary) && m.GetParameters().Length == 1).Invoke(importer, [library]);
    }

    /// <summary>Answers the importer where each library it asks for lies.</summary>
    private sealed class References(Func<object, string> wrapperOf) : RealProxy(typeof(AxImporter.IReferenceResolver))
    {
        public override IMessage Invoke(IMessage message)
        {
            IMethodCallMessage call = (IMethodCallMessage)message;
            object? answer = call.MethodName switch
            {
                nameof(AxImporter.IReferenceResolver.ResolveManagedReference) => Managed((string)call.InArgs[0]),
                nameof(AxImporter.IReferenceResolver.ResolveComReference) => wrapperOf(call.InArgs[0]),
                nameof(AxImporter.IReferenceResolver.ResolveActiveXReference) => null,
                _ => call.MethodBase.Invoke(this, call.Args),
            };
            return new ReturnMessage(answer, null, 0, call.LogicalCallContext, call);
        }

        /// <summary>One of .NET Framework's own, beside its core library.</summary>
        private static string Managed(string name) => Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, name + ".dll");
    }
}
