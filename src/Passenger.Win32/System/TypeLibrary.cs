using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Win32;

/// <summary>ITypeLib as far as it is asked here, its calls in their table's order.</summary>
[GeneratedComInterface, Guid("00020402-0000-0000-C000-000000000046")]
internal unsafe partial interface ITypeLibrary
{
    [PreserveSig]
    uint GetTypeInfoCount();

    [PreserveSig]
    int GetTypeInfo(uint index, nint* made);

    [PreserveSig]
    int GetTypeInfoType(uint index, int* kind);

    [PreserveSig]
    int GetTypeInfoOfGuid(Guid* which, nint* made);

    [PreserveSig]
    int GetLibAttr(nint* into);

    [PreserveSig]
    int GetTypeComp(nint* into);
}

/// <summary>ITypeInfo as far as it is asked here, its calls in their table's order.</summary>
[GeneratedComInterface, Guid("00020401-0000-0000-C000-000000000046")]
internal unsafe partial interface ITypeKnown
{
    [PreserveSig]
    int GetTypeAttr(nint* into);

    [PreserveSig]
    int GetTypeComp(nint* into);

    [PreserveSig]
    int GetFuncDesc(uint index, nint* into);

    [PreserveSig]
    int GetVarDesc(uint index, nint* into);

    [PreserveSig]
    int GetNames(int member, nint* names, uint most, uint* got);

    [PreserveSig]
    int GetRefTypeOfImplType(uint index, uint* type);

    [PreserveSig]
    int GetImplTypeFlags(uint index, int* flags);

    [PreserveSig]
    int GetIDsOfNames(nint* names, uint count, int* members);

    [PreserveSig]
    int Invoke(nint on, int member, ushort flags, nint arguments, nint result, nint failure, uint* wrong);
}

/// <summary>A library of types there is nothing of but that it is there: each type asked for is one that says nothing of itself.</summary>
[GeneratedComClass]
internal sealed unsafe partial class TypeLibrary : ITypeLibrary
{
    public uint GetTypeInfoCount() => 0;

    public int GetTypeInfo(uint index, nint* made) => Results.NotImplemented;

    public int GetTypeInfoType(uint index, int* kind) => Results.NotImplemented;

    public int GetTypeInfoOfGuid(Guid* which, nint* made) => ComCalls.Made(new TypeKnown(), typeof(ITypeKnown).GUID, made);

    public int GetLibAttr(nint* into) => Results.NotImplemented;

    public int GetTypeComp(nint* into) => Results.NotImplemented;
}

[GeneratedComClass]
internal sealed unsafe partial class TypeKnown : ITypeKnown
{
    public int GetTypeAttr(nint* into) => Results.NotImplemented;

    public int GetTypeComp(nint* into) => Results.NotImplemented;

    public int GetFuncDesc(uint index, nint* into) => Results.NotImplemented;

    public int GetVarDesc(uint index, nint* into) => Results.NotImplemented;

    public int GetNames(int member, nint* names, uint most, uint* got) => Results.NotImplemented;

    public int GetRefTypeOfImplType(uint index, uint* type) => Results.NotImplemented;

    public int GetImplTypeFlags(uint index, int* flags) => Results.NotImplemented;

    public int GetIDsOfNames(nint* names, uint count, int* members) => Results.NotImplemented;

    public int Invoke(nint on, int member, ushort flags, nint arguments, nint result, nint failure, uint* wrong) => Results.NotImplemented;
}
