#nullable enable

using System;
using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Debugger.Interop;

/// <summary>
/// <para>Extends <see cref="T:Passenger.Debugger.Interop.IMetaDataTables">IMetaDataTables</see> to include methods for working with metadata streams.</para>
/// </summary>
/// <remarks>
/// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables2-interface">Microsoft Learn</see>.</para>
/// </remarks>
[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[NativeMarshalling(typeof(InterfacePointers<IMetaDataTables2>))]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("BADB5F70-58DA-43A9-A1C6-D74819F19B15")]
public partial interface IMetaDataTables2 : IMetaDataTables
{
    /// <summary>
    /// <para>Gets the size and contents of the metadata stored in the specified section.</para>
    /// </summary>
    /// <param name="ppvMd">
    /// <para>A pointer to a metadata section.</para>
    /// </param>
    /// <param name="pcbMd">
    /// <para>The size of the metadata stream.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables2-getmetadatastorage-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetMetaDataStorage(out nint ppvMd, out uint pcbMd);

    /// <summary>
    /// <para>Gets the name, size, and contents of the metadata stream at the specified index.</para>
    /// </summary>
    /// <param name="ix">
    /// <para>The index of the requested metadata stream.</para>
    /// </param>
    /// <param name="ppchName">
    /// <para>A pointer to the name of the stream.</para>
    /// </param>
    /// <param name="ppv">
    /// <para>A pointer to the metadata stream.</para>
    /// </param>
    /// <param name="pcb">
    /// <para>The size, in bytes, of <c>ppv</c>.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables2-getmetadatastreaminfo-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    unsafe int TryGetMetaDataStreamInfo(uint ix, out sbyte* ppchName, out nint ppv, out uint pcb);

}
