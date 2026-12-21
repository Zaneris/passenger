using Passenger.App.Database;
using Passenger.TestTables;

namespace Passenger.UnitTests.Database;

/// <summary>SQL Server's geography, geometry and hierarchyid read from their bytes, over the examples [MS-SSCLRT] gives
/// of each (sections 3.1 and 3.2), written as SSMS writes them; bytes that end early or break the format read as none.</summary>
public sealed class SqlServerClrTypesTests
{
    [Fact]
    public void The_specifications_examples_read_as_their_text() => Cases.Each(
        ((SqlServerClrTypes.Kind Kind, string Hex, string? Text)[])
        [
            (SqlServerClrTypes.Kind.Geometry, "00000000 01 04 00000000 00000000 01000000 FFFFFFFF FFFFFFFF 01", "POINT EMPTY"),
            (SqlServerClrTypes.Kind.Geometry, "E6100000 01 0C 0000000000001440 0000000000002440", "POINT (5 10)"),
            (SqlServerClrTypes.Kind.Geometry,
                "E6100000 01 05 03000000 0000000000000000 000000000000F03F 0000000000000840 0000000000000040 0000000000001040 0000000000001440 "
                + "000000000000F03F 0000000000000040 000000000000F8FF 01000000 01 00000000 01000000 FFFFFFFF 00000000 02",
                "LINESTRING (0 1 1, 3 2 2, 4 5 NULL)"),
            (SqlServerClrTypes.Kind.Geography,
                "E6100000 01 04 0D000000 "
                + "0000000000000000 0000000000001040 0000000000000040 0000000000001040 0000000000000840 0000000000001440 0000000000000000 "
                + "0000000000000000 0000000000000000 0000000000000840 0000000000000840 0000000000000840 0000000000000840 0000000000000000 "
                + "0000000000000000 0000000000000000 000000000000F03F 000000000000F03F 0000000000000040 000000000000F03F 0000000000000040 "
                + "0000000000000040 000000000000F03F 0000000000000040 000000000000F03F 000000000000F03F "
                + "04000000 01 00000000 01 01000000 02 03000000 00 08000000 "
                + "04000000 FFFFFFFF 00000000 07 00000000 00000000 01 00000000 01000000 02 00000000 02000000 03",
                "GEOMETRYCOLLECTION (POINT (4 0), LINESTRING (4 2, 5 3), POLYGON ((0 0, 3 0, 3 3, 0 3, 0 0), (1 1, 1 2, 2 2, 2 1, 1 1)))"),
            (SqlServerClrTypes.Kind.Geography,
                "E6100000 02 24 05000000 0000000000000000 0000000000000000 0000000000000040 0000000000000000 0000000000000040 "
                + "0000000000000040 0000000000000000 000000000000F03F 0000000000000000 0000000000000000 "
                + "01000000 03 00000000 01000000 FFFFFFFF 00000000 0A 03000000 02 00 03",
                "CURVEPOLYGON (COMPOUNDCURVE ((0 0, 0 2, 2 2), CIRCULARSTRING (2 2, 1 0, 0 0)))"),
            (SqlServerClrTypes.Kind.HierarchyId, "", "/"),
            (SqlServerClrTypes.Kind.HierarchyId, "58", "/1/"),
            (SqlServerClrTypes.Kind.HierarchyId, "59FB0540", "/1/-2.18/"),
            // A point cut short, and a hierarchyid level whose fixed bit is 1 where the format says 0.
            (SqlServerClrTypes.Kind.Geometry, "E6100000 01 0C 0000000000001440 00000000", null),
            (SqlServerClrTypes.Kind.HierarchyId, "59FB1540", null),
        ],
        row => Assert.Equal(row.Text, SqlServerClrTypes.Text(row.Kind, Convert.FromHexString(row.Hex.Replace(" ", string.Empty, StringComparison.Ordinal)))));

    [Fact]
    public void A_columns_type_is_known_by_its_name_whatever_its_schema() => Cases.Each(
        ((string Type, SqlServerClrTypes.Kind? Kind)[])
        [
            ("geography", SqlServerClrTypes.Kind.Geography),
            ("sys.geometry", SqlServerClrTypes.Kind.Geometry),
            ("master.sys.HierarchyId", SqlServerClrTypes.Kind.HierarchyId),
            ("dbo.Money", null),
            ("varbinary", null),
        ],
        row => Assert.Equal(row.Kind, SqlServerClrTypes.Of(row.Type)));
}
