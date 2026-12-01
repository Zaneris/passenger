#nullable enable

using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Debugger.Interop;

/// <summary>
/// <para>Provides methods for the storage and retrieval of metadata information in tables.</para>
/// </summary>
/// <remarks>
/// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-interface">Microsoft Learn</see>.</para>
/// </remarks>
[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[NativeMarshalling(typeof(InterfacePointers<IMetaDataTables>))]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("D8F579AB-402D-4B8E-82D9-5D63B1065C68")]
public partial interface IMetaDataTables
{
    /// <summary>
    /// <para>Gets the size, in bytes, of the string heap.</para>
    /// </summary>
    /// <param name="pcbStrings">
    /// <para>A pointer to the size, in bytes, of the string heap.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-getstringheapsize-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetStringHeapSize(out uint pcbStrings);

    /// <summary>
    /// <para>Gets the size, in bytes, of the binary large object (BLOB) heap.</para>
    /// </summary>
    /// <param name="pcbBlobs">
    /// <para>A pointer to the size, in bytes, of the BLOB heap.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-getblobheapsize-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetBlobHeapSize(out uint pcbBlobs);

    /// <summary>
    /// <para>Gets the size, in bytes, of the GUID heap.</para>
    /// </summary>
    /// <param name="pcbGuids">
    /// <para>A pointer to the size, in bytes, of the GUID heap.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-getguidheapsize-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetGuidHeapSize(out uint pcbGuids);

    /// <summary>
    /// <para>Gets the size, in bytes, of the user string heap.</para>
    /// </summary>
    /// <param name="pcbBlobs">
    /// <para>A pointer to the size, in bytes, of the user string heap.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-getuserstringheapsize-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetUserStringHeapSize(out uint pcbBlobs);

    /// <summary>
    /// <para>Gets the number of tables in the scope of the current <c>IMetaDataTables</c> instance.</para>
    /// </summary>
    /// <param name="pcTables">
    /// <para>A pointer to the number of tables in the current instance scope.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-getnumtables-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetNumTables(out uint pcTables);

    /// <summary>
    /// <para>Gets the index for the table referenced by the specified token.</para>
    /// </summary>
    /// <param name="token">
    /// <para>The token that references the table.</para>
    /// </param>
    /// <param name="pixTbl">
    /// <para>A pointer to the returned index for the referenced table.</para>
    /// </param>
    /// <remarks>
    /// <para>We do not recommend the use of this method, because it does not return consistent results. For information about the GUID table, see the Common Language Infrastructure (CLI) documentation, especially "Partition II: Metadata Definition and Semantics". The documentation is available online; see <see href="https://learn.microsoft.com/dotnet/fundamentals/standards">ECMA C# and Common Language Infrastructure Standards</see> and <see href="https://www.ecma-international.org/publications-and-standards/standards/ecma-335/">Standard ECMA-335 - Common Language Infrastructure (CLI)</see>.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-gettableindex-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetTableIndex(uint token, out uint pixTbl);

    /// <summary>
    /// <para>Gets the name, row size, number of rows, number of columns, and key column index of the specified table.</para>
    /// </summary>
    /// <param name="ixTbl">
    /// <para>The identifier of the table whose properties to return.</para>
    /// </param>
    /// <param name="pcbRow">
    /// <para>A pointer to the size, in bytes, of a table row.</para>
    /// </param>
    /// <param name="pcRows">
    /// <para>A pointer to the number of rows in the table.</para>
    /// </param>
    /// <param name="pcCols">
    /// <para>A pointer to the number of columns in the table.</para>
    /// </param>
    /// <param name="piKey">
    /// <para>A pointer to the index of the key column, or -1 if the table has no key column.</para>
    /// </param>
    /// <param name="ppName">
    /// <para>A pointer to a pointer to the table name.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-gettableinfo-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    unsafe int TryGetTableInfo(uint ixTbl, out uint pcbRow, out uint pcRows, out uint pcCols, out uint piKey, out sbyte* ppName);

    /// <summary>
    /// <para>Gets data about the specified column in the specified table.</para>
    /// </summary>
    /// <param name="ixTbl">
    /// <para>The index of the desired table.</para>
    /// </param>
    /// <param name="ixCol">
    /// <para>The index of the desired column.</para>
    /// </param>
    /// <param name="poCol">
    /// <para>A pointer to the offset of the column in the row.</para>
    /// </param>
    /// <param name="pcbCol">
    /// <para>A pointer to the size, in bytes, of the column.</para>
    /// </param>
    /// <param name="pType">
    /// <para>A pointer to the type of the values in the column.</para>
    /// </param>
    /// <param name="ppName">
    /// <para>A pointer to a pointer to the column name.</para>
    /// </param>
    /// <remarks>
    /// <para>The returned column type falls within a range of values:</para>
    /// <list type="table">
    /// <listheader><term>pType</term><description>Description</description><description>Helper function</description></listheader>
    /// <item><term><c>0</c>..<c>iRidMax</c><br />(0..63)</term><description>Rid</description><description><b>IsRidType</b><br /><b>IsRidOrToken</b></description></item>
    /// <item><term><c>iCodedToken</c>..<c>iCodedTokenMax</c><br />(64..95)</term><description>Coded token</description><description><b>IsCodedTokenType</b> <br /><b>IsRidOrToken</b></description></item>
    /// <item><term><c>iSHORT</c> (96)</term><description>Int16</description><description><b>IsFixedType</b></description></item>
    /// <item><term><c>iUSHORT</c> (97)</term><description>UInt16</description><description><b>IsFixedType</b></description></item>
    /// <item><term><c>iLONG</c> (98)</term><description>Int32</description><description><b>IsFixedType</b></description></item>
    /// <item><term><c>iULONG</c> (99)</term><description>UInt32</description><description><b>IsFixedType</b></description></item>
    /// <item><term><c>iBYTE</c> (100)</term><description>Byte</description><description><b>IsFixedType</b></description></item>
    /// <item><term><c>iSTRING</c> (101)</term><description>String</description><description><b>IsHeapType</b></description></item>
    /// <item><term><c>iGUID</c> (102)</term><description>Guid</description><description><b>IsHeapType</b></description></item>
    /// <item><term><c>iBLOB</c> (103)</term><description>Blob</description><description><b>IsHeapType</b></description></item>
    /// </list>
    /// <para>Values that are stored in the <i>heap</i> (that is, <c>IsHeapType == true</c>) can be read using:</para>
    /// <list type="bullet">
    /// <item><description><para><c>iSTRING</c>: <b>IMetadataTables.GetString</b></para>
    /// </description></item>
    /// <item><description><para><c>iGUID</c>: <b>IMetadataTables.GetGUID</b></para>
    /// </description></item>
    /// <item><description><para><c>iBLOB</c>: <b>IMetadataTables.GetBlob</b></para>
    /// </description></item>
    /// </list>
    /// <para><b>Note:</b> To use the constants defined in the table above, include the directive  #define _DEFINE_META_DATA_META_CONSTANTS  provided by the  cor.h  header file.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-getcolumninfo-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    unsafe int TryGetColumnInfo(uint ixTbl, uint ixCol, out uint poCol, out uint pcbCol, out uint pType, out sbyte* ppName);

    /// <summary>
    /// <para>Gets a pointer to an array of tokens associated with the specified row index.</para>
    /// </summary>
    /// <param name="ixCdTkn">
    /// <para>The kind of coded token to return.</para>
    /// </param>
    /// <param name="pcTokens">
    /// <para>A pointer to the length of <c>ppTokens</c>.</para>
    /// </param>
    /// <param name="ppTokens">
    /// <para>A pointer to a pointer to an array that contains the list of returned tokens.</para>
    /// </param>
    /// <param name="ppName">
    /// <para>A pointer to a pointer to the name of the token at <c>ixCdTkn</c>.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-getcodedtokeninfo-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    unsafe int TryGetCodedTokenInfo(uint ixCdTkn, out uint pcTokens, out uint* ppTokens, out sbyte* ppName);

    /// <summary>
    /// <para>Gets the row at the specified row index, in the table at the specified table index.</para>
    /// </summary>
    /// <param name="ixTbl">
    /// <para>The index of the table from which the row will be retrieved.</para>
    /// </param>
    /// <param name="rid">
    /// <para>The index of the row to get.</para>
    /// </param>
    /// <param name="ppRow">
    /// <para>A pointer to a pointer to the row.</para>
    /// </param>
    /// <remarks>
    /// <para>We do not recommend the use of this method, because it does not return consistent results. For information about the GUID table, see the Common Language Infrastructure (CLI) documentation, especially "Partition II: Metadata Definition and Semantics". The documentation is available online; see <see href="https://learn.microsoft.com/dotnet/fundamentals/standards">ECMA C# and Common Language Infrastructure Standards</see> and <see href="https://www.ecma-international.org/publications-and-standards/standards/ecma-335/">Standard ECMA-335 - Common Language Infrastructure (CLI)</see>.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-getrow-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetRow(uint ixTbl, uint rid, out nint ppRow);

    /// <summary>
    /// <para>Gets a pointer to the value contained in the cell of the specified column and row in the given table.</para>
    /// </summary>
    /// <param name="ixTbl">
    /// <para>The index of the table.</para>
    /// </param>
    /// <param name="ixCol">
    /// <para>The index of the column in the table.</para>
    /// </param>
    /// <param name="rid">
    /// <para>The index of the row in the table.</para>
    /// </param>
    /// <param name="pVal">
    /// <para>A pointer to the value in the cell.</para>
    /// </param>
    /// <remarks>
    /// <para>The interpretation of the value returned through <c>pVal</c> depends on the column's type. The column type can be determined by calling <see cref="M:Passenger.Debugger.Interop.IMetaDataTables.TryGetColumnInfo(System.UInt32,System.UInt32,System.UInt32@,System.UInt32@,System.UInt32@,System.SByte*@)">IMetaDataTables.GetColumnInfo</see>.</para>
    /// <list type="bullet">
    /// <item><description><para>The <b>GetColumn</b> method automatically converts columns of type <b>Rid</b> or <b>CodedToken</b> to full 32-bit <c>mdToken</c> values.</para>
    /// </description></item>
    /// <item><description><para>It also automatically converts 8-bit or 16-bit values to full 32-bit values.</para>
    /// </description></item>
    /// <item><description><para>For <i>heap</i> type columns, the returned <i>pVal</i> will be an index into the corresponding heap.</para>
    /// </description></item>
    /// </list>
    /// <list type="table">
    /// <listheader><term>Column type</term><description>pVal contains</description><description>Comment</description></listheader>
    /// <item><term><c>0</c>..<c>iRidMax</c><br />(0..63)</term><description>mdToken</description><description><i>pVal</i> will contain a full Token. The function automatically converts the Rid into a full token.</description></item>
    /// <item><term><c>iCodedToken</c>..<c>iCodedTokenMax</c><br />(64..95)</term><description>mdToken</description><description>Upon return, <i>pVal</i> will contain a full Token. The function automatically decompresses the CodedToken into a full token.</description></item>
    /// <item><term><c>iSHORT</c> (96)</term><description>Int16</description><description>Automatically sign-extended to 32-bit.</description></item>
    /// <item><term><c>iUSHORT</c> (97)</term><description>UInt16</description><description>Automatically sign-extended to 32-bit.</description></item>
    /// <item><term><c>iLONG</c> (98)</term><description>Int32</description><description></description></item>
    /// <item><term><c>iULONG</c> (99)</term><description>UInt32</description><description></description></item>
    /// <item><term><c>iBYTE</c> (100)</term><description>Byte</description><description>Automatically sign-extended to 32-bit.</description></item>
    /// <item><term><c>iSTRING</c> (101)</term><description>String heap index</description><description><i>pVal</i> is an index into the String heap. Use <see cref="M:Passenger.Debugger.Interop.IMetaDataTables.TryGetString(System.UInt32,System.SByte*@)">IMetadataTables::GetString</see> to get the actual column String value.</description></item>
    /// <item><term><c>iGUID</c> (102)</term><description>Guid heap index</description><description><i>pVal</i> is an index into the Guid heap. Use <see cref="M:Passenger.Debugger.Interop.IMetaDataTables.TryGetGuid(System.UInt32,System.Guid*@)">IMetadataTables::GetGuid</see> to get the actual column Guid value.</description></item>
    /// <item><term><c>iBLOB</c> (103)</term><description>Blob heap index</description><description><i>pVal</i> is an index into the Blob heap. Use <see cref="M:Passenger.Debugger.Interop.IMetaDataTables.TryGetBlob(System.UInt32,System.UInt32@,System.IntPtr@)">IMetadataTables::GetBlob</see> to get the actual column Blob value.</description></item>
    /// </list>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-getcolumn-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetColumn(uint ixTbl, uint ixCol, uint rid, out uint pVal);

    /// <summary>
    /// <para>Gets the string at the specified index from the table column in the current reference scope.</para>
    /// </summary>
    /// <param name="ixString">
    /// <para>The index at which to start to search for the next value.</para>
    /// </param>
    /// <param name="ppString">
    /// <para>A pointer to a pointer to the returned string value.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-getstring-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    unsafe int TryGetString(uint ixString, out sbyte* ppString);

    /// <summary>
    /// <para>Gets a pointer to the binary large object (BLOB) at the specified column index.</para>
    /// </summary>
    /// <param name="ixBlob">
    /// <para>The memory address from which to get <c>ppData</c>.</para>
    /// </param>
    /// <param name="pcbData">
    /// <para>A pointer to the size, in bytes, of <c>ppData</c>.</para>
    /// </param>
    /// <param name="ppData">
    /// <para>A pointer to a pointer to the binary data retrieved.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-getblob-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetBlob(uint ixBlob, out uint pcbData, out nint ppData);

    /// <summary>
    /// <para>Gets a GUID from the row at the specified index.</para>
    /// </summary>
    /// <param name="ixGuid">
    /// <para>The index of the row from which to get the GUID.</para>
    /// </param>
    /// <param name="ppGUID">
    /// <para>A pointer to a pointer to the GUID.</para>
    /// </param>
    /// <remarks>
    /// <para>We do not recommend the use of this method, because it does not return consistent results. For information about the GUID table, see the Common Language Infrastructure (CLI) documentation, especially "Partition II: Metadata Definition and Semantics". The documentation is available online; see <see href="https://learn.microsoft.com/dotnet/fundamentals/standards">ECMA C# and Common Language Infrastructure Standards</see> and <see href="https://www.ecma-international.org/publications-and-standards/standards/ecma-335/">Standard ECMA-335 - Common Language Infrastructure (CLI)</see>.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-getguid-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    unsafe int TryGetGuid(uint ixGuid, out Guid* ppGUID);

    /// <summary>
    /// <para>Gets the hard-coded string at the specified index in the string column in the current scope.</para>
    /// </summary>
    /// <param name="ixUserString">
    /// <para>The index value from which the hard-coded string will be retrieved.</para>
    /// </param>
    /// <param name="pcbData">
    /// <para>A pointer to the size of <c>ppData</c>.</para>
    /// </param>
    /// <param name="ppData">
    /// <para>A pointer to a pointer to the returned string.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-getuserstring-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetUserString(uint ixUserString, out uint pcbData, out nint ppData);

    /// <summary>
    /// <para>Gets the index of the next string in the current table column.</para>
    /// </summary>
    /// <param name="ixString">
    /// <para>The index value from a string table column.</para>
    /// </param>
    /// <param name="pNext">
    /// <para>A pointer to the index of the next string in the column.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-getnextstring-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetNextString(uint ixString, out uint pNext);

    /// <summary>
    /// <para>Gets the index of the next binary large object (BLOB) in the table.</para>
    /// </summary>
    /// <param name="ixBlob">
    /// <para>The index, as returned from a column of BLOBs.</para>
    /// </param>
    /// <param name="pNext">
    /// <para>A pointer to the index of the next BLOB.</para>
    /// </param>
    /// <remarks>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-getnextblob-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetNextBlob(uint ixBlob, out uint pNext);

    /// <summary>
    /// <para>Gets the index of the next GUID value in the current table column.</para>
    /// </summary>
    /// <param name="ixGuid">
    /// <para>The index value from a GUID table column.</para>
    /// </param>
    /// <param name="pNext">
    /// <para>A pointer to the index of the next GUID value.</para>
    /// </param>
    /// <remarks>
    /// <para>We do not recommend the use of this method, because it does not return consistent results. For information about the GUID table, see the Common Language Infrastructure (CLI) documentation, especially "Partition II: Metadata Definition and Semantics". The documentation is available online; see <see href="https://learn.microsoft.com/dotnet/fundamentals/standards">ECMA C# and Common Language Infrastructure Standards</see> and <see href="https://www.ecma-international.org/publications-and-standards/standards/ecma-335/">Standard ECMA-335 - Common Language Infrastructure (CLI)</see>.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-getnextguid-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetNextGuid(uint ixGuid, out uint pNext);

    /// <summary>
    /// <para>Gets the index of the row that contains the next hard-coded string in the current table column.</para>
    /// </summary>
    /// <param name="ixUserString">
    /// <para>An index value from the current string column.</para>
    /// </param>
    /// <param name="pNext">
    /// <para>A pointer to the row index of the next string in the column.</para>
    /// </param>
    /// <remarks>
    /// <para>We do not recommend the use of this method, because it does not return consistent results. For information about the GUID table, see the Common Language Infrastructure (CLI) documentation, especially "Partition II: Metadata Definition and Semantics". The documentation is available online; see <see href="https://learn.microsoft.com/dotnet/fundamentals/standards">ECMA C# and Common Language Infrastructure Standards</see> and <see href="https://www.ecma-international.org/publications-and-standards/standards/ecma-335/">Standard ECMA-335 - Common Language Infrastructure (CLI)</see>.</para>
    /// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/metadata/interfaces/imetadatatables-getnextuserstring-method">Microsoft Learn</see>.</para>
    /// </remarks>
    [PreserveSig]
    int TryGetNextUserString(uint ixUserString, out uint pNext);
}
