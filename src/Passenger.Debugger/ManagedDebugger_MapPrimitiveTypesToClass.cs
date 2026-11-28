using System.Runtime.InteropServices;
using Passenger.Core;
using Passenger.Debugger.Interop;
using Passenger.Dap;

namespace Passenger.Debugger;

public partial class ManagedDebugger
{
    public Dictionary<CorElementType, ICorDebugClass> CorElementToValueClassMap { get; set; } = [];
    public ICorDebugClass? CorDecimalClass { get; set; }
    public ICorDebugClass? CorVoidClass { get; set; }

    private void MapRuntimePrimitiveTypesToCorDebugClass(ModuleInfo coreLib)
    {
        if (!IsCoreLib(coreLib))
        {
            throw new DebuggerException(DebuggerWords.PrimitivesNotCoreLib(coreLib.ModuleName));
        }
        ICorDebugModule module = coreLib.Module;

        IMetaDataImport metadataImport = module.GetMetaDataInterface<IMetaDataImport>();

        mdTypeDef? typeDef = metadataImport.FindTypeDefByNameOrNull("System.Decimal", mdToken.Nil);
        if (typeDef is null || typeDef.Value.IsNil)
        {
            throw new DebuggerException(DebuggerWords.CoreLibTypeMissing(typeof(decimal).FullName!));
        }

        CorDecimalClass = module.GetClassFromToken(typeDef.Value);

        typeDef = metadataImport.FindTypeDefByNameOrNull("System.Void", mdToken.Nil);
        if (typeDef is null || typeDef.Value.IsNil)
        {
            throw new DebuggerException(DebuggerWords.CoreLibTypeMissing(typeof(void).FullName!));
        }

        CorVoidClass = module.GetClassFromToken(typeDef.Value);

        // The class a value of each primitive is boxed in, as a value returned is kept.
        foreach (PrimitiveType primitive in PrimitiveTypes.All.Where(row => row.IsPrimitiveValue))
        {
            mdTypeDef? typedef = metadataImport.FindTypeDefByNameOrNull(primitive.SystemName, mdToken.Nil);
            if (typedef is null || typedef.Value.IsNil)
            {
                throw new DebuggerException(DebuggerWords.CoreLibTypeMissing(primitive.SystemName));
            }

            CorElementToValueClassMap[MetadataTypeNames.ElementTypeOf(primitive.Code!.Value)] = module.GetClassFromToken(typedef.Value);
        }
    }
}
