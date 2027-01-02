using System.Reflection.Metadata.Ecma335;

namespace Passenger.WindowsForms.Build;

/// <summary>How wide an index into a metadata table is written (ECMA-335, II.24.2.6): two bytes while the largest table it may point
/// into has few enough rows for the bits its tag leaves, else four.</summary>
internal static class Tables
{
    /// <summary>The indexes that carry a tag, by their names there: the tag's bits, and the tables they point into.</summary>
    public static readonly (int Bits, TableIndex[] Into) TypeDefOrRef = (2, [TableIndex.TypeDef, TableIndex.TypeRef, TableIndex.TypeSpec]),
        HasCustomAttribute = (5, [TableIndex.MethodDef, TableIndex.Field, TableIndex.TypeRef, TableIndex.TypeDef, TableIndex.Param, TableIndex.InterfaceImpl, TableIndex.MemberRef, TableIndex.Module, TableIndex.DeclSecurity,
            TableIndex.Property, TableIndex.Event, TableIndex.StandAloneSig, TableIndex.ModuleRef, TableIndex.TypeSpec, TableIndex.Assembly, TableIndex.AssemblyRef, TableIndex.File, TableIndex.ExportedType,
            TableIndex.ManifestResource, TableIndex.GenericParam, TableIndex.GenericParamConstraint, TableIndex.MethodSpec]),
        HasDeclSecurity = (2, [TableIndex.TypeDef, TableIndex.MethodDef, TableIndex.Assembly]), MemberRefParent = (3, [TableIndex.TypeDef, TableIndex.TypeRef, TableIndex.ModuleRef, TableIndex.MethodDef, TableIndex.TypeSpec]),
        HasFieldMarshal = (1, [TableIndex.Field, TableIndex.Param]), MethodDefOrRef = (1, [TableIndex.MethodDef, TableIndex.MemberRef]), MemberForwarded = (1, [TableIndex.Field, TableIndex.MethodDef]),
        Implementation = (2, [TableIndex.File, TableIndex.AssemblyRef, TableIndex.ExportedType]), CustomAttributeType = (3, [TableIndex.MethodDef, TableIndex.MemberRef]),
        ResolutionScope = (2, [TableIndex.Module, TableIndex.ModuleRef, TableIndex.AssemblyRef, TableIndex.TypeRef]), TypeOrMethodDef = (1, [TableIndex.TypeDef, TableIndex.MethodDef]);

    /// <summary>Every tagged index that points into a table something is added to.</summary>
    private static readonly (int Bits, TableIndex[] Into)[] Tagged =
        [TypeDefOrRef, HasCustomAttribute, HasFieldMarshal, HasDeclSecurity, MemberRefParent, MethodDefOrRef, MemberForwarded, Implementation, CustomAttributeType, ResolutionScope, TypeOrMethodDef];

    public static int Tag((int Bits, TableIndex[] Into) index, TableIndex table, int row) => (row << index.Bits) | Array.IndexOf(index.Into, table);

    public static bool IsWide((int Bits, TableIndex[] Into) index, Func<TableIndex, int> rows) => index.Into.Max(rows) >= 1 << (16 - index.Bits);

    public static bool IsWide(TableIndex table, Func<TableIndex, int> rows) => rows(table) >= 1 << 16;

    /// <summary>Whether every index is as wide with one count of rows as with another, so each row already written stays as it is.</summary>
    public static bool AreAlike(Func<TableIndex, int> before, Func<TableIndex, int> after) =>
        Tagged.All(index => IsWide(index, before) == IsWide(index, after)) && Enumerable.Range(0, MetadataTokens.TableCount).All(table => IsWide((TableIndex)table, before) == IsWide((TableIndex)table, after));
}
