using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Passenger.App.Database;

/// <summary>SQL Server's geography, geometry and hierarchyid values read from their bytes as Microsoft's published
/// serialization formats lay them out ([MS-SSCLRT] sections 2.1 and 2.2): the spatial ones as their Well-Known Text, as
/// SSMS shows them, a hierarchyid as its path (/1/2/). SqlClient's GetValue reads them only through
/// Microsoft.SqlServer.Types, whose licence is Microsoft's own and which DB Deck does not carry.</summary>
public static class SqlServerClrTypes
{
    /// <summary>A type of SQL Server's own that SqlClient reads through Microsoft.SqlServer.Types.</summary>
    public enum Kind
    {
        Geography,
        Geometry,
        HierarchyId,
    }

    /// <summary>Each OpenGIS type's word in Well-Known Text, by its number in a SHAPE structure.</summary>
    private static readonly string[] Names =
    [
        string.Empty, "POINT", "LINESTRING", "POLYGON", "MULTIPOINT", "MULTILINESTRING", "MULTIPOLYGON", "GEOMETRYCOLLECTION",
        "CIRCULARSTRING", "COMPOUNDCURVE", "CURVEPOLYGON", "FULLGLOBE",
    ];

    private const byte Point = 1;
    private const byte LineString = 2;
    private const byte Polygon = 3;
    private const byte MultiPoint = 4;
    private const byte MultiLineString = 5;
    private const byte MultiPolygon = 6;
    private const byte CircularString = 8;
    private const byte CompoundCurve = 9;
    private const byte CurvePolygon = 10;
    private const byte FullGlobe = 11;

    /// <summary>A version 2 figure of arcs alone, and one of line and arc segments.</summary>
    private const byte ArcFigure = 2;
    private const byte CompositeFigure = 3;

    /// <summary>Each hierarchyid level's prefix, the pattern of its offset's bits (a dot a bit of the offset, a 0 or 1 one
    /// that is always so), and the least integer its range holds, from [MS-SSCLRT]'s table of them.</summary>
    private static readonly (string Prefix, string Offset, long Least)[] Levels =
    [
        ("000100", "..............0.....................0......0...0.1...", -281479271682120),
        ("000101", "...................0......0...0.1...", -4294971464),
        ("000110", ".....0...0.1...", -4168),
        ("0010", "..0.1...", -72),
        ("00111", "...", -8),
        ("01", "..", 0),
        ("100", "..", 4),
        ("101", "...", 8),
        ("110", "..0.1...", 16),
        ("1110", "...0...0.1...", 80),
        ("11110", ".....0...0.1...", 1104),
        ("111110", "...................0......0...0.1...", 5200),
        ("111111", "..............0.....................0......0...0.1...", 4294972496),
    ];

    /// <summary>The kind a column's type is, as SqlClient names it (geography, or with its schema, sys.geography); null for
    /// any other type.</summary>
    public static Kind? Of(string typeName) => typeName[(typeName.LastIndexOf('.') + 1)..].ToLowerInvariant() switch
    {
        "geography" => Kind.Geography,
        "geometry" => Kind.Geometry,
        "hierarchyid" => Kind.HierarchyId,
        _ => null,
    };

    /// <summary>A value's text: Well-Known Text for a spatial one, the path for a hierarchyid; null where its bytes do not
    /// read as its kind lays them out.</summary>
    public static string? Text(Kind kind, ReadOnlySpan<byte> bytes) => kind == Kind.HierarchyId ? Path(bytes) : Spatial.Read(bytes, kind == Kind.Geography);

    /// <summary>A hierarchyid's path: each level's integer, a dot after one its label goes on from (a fake level) and a
    /// slash after one it ends (a real level), read until the bits left are the zero padding to the byte.</summary>
    private static string? Path(ReadOnlySpan<byte> bytes)
    {
        StringBuilder path = new("/");
        int bit = 0;
        int total = bytes.Length * 8;
        while (!ZeroFrom(bytes, bit))
        {
            if (LevelAt(bytes, bit) is not { } level)
            {
                return null;
            }
            bit += level.Prefix.Length;
            if (bit + level.Offset.Length + 1 > total)
            {
                return null;
            }
            long offset = 0;
            foreach (char expected in level.Offset)
            {
                int read = BitAt(bytes, bit++);
                if (expected == '.')
                {
                    offset = (offset << 1) | (uint)read;
                }
                else if (read != expected - '0')
                {
                    return null;
                }
            }
            bool real = BitAt(bytes, bit++) == 1;
            long label = level.Least + offset - (real ? 0 : 1);
            path.Append(label.ToString(CultureInfo.InvariantCulture)).Append(real ? '/' : '.');
        }
        return path.ToString();
    }

    /// <summary>The level whose prefix the bits at <paramref name="bit"/> begin with; null for none.</summary>
    private static (string Prefix, string Offset, long Least)? LevelAt(ReadOnlySpan<byte> bytes, int bit)
    {
        foreach ((string Prefix, string Offset, long Least) level in Levels)
        {
            if (Starts(bytes, bit, level.Prefix))
            {
                return level;
            }
        }
        return null;
    }

    private static int BitAt(ReadOnlySpan<byte> bytes, int bit) => (bytes[bit / 8] >> (7 - (bit % 8))) & 1;

    private static bool Starts(ReadOnlySpan<byte> bytes, int bit, string prefix)
    {
        if (bit + prefix.Length > bytes.Length * 8)
        {
            return false;
        }
        for (int i = 0; i < prefix.Length; i++)
        {
            if (BitAt(bytes, bit + i) != prefix[i] - '0')
            {
                return false;
            }
        }
        return true;
    }

    private static bool ZeroFrom(ReadOnlySpan<byte> bytes, int bit)
    {
        for (int at = bit; at < bytes.Length * 8; at++)
        {
            if (BitAt(bytes, at) == 1)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>A GEOGRAPHY or GEOMETRY structure read whole, then written as Well-Known Text from its first shape.</summary>
    private sealed class Spatial
    {
        private readonly double[] xs;
        private readonly double[] ys;
        private readonly double[]? zs;
        private readonly double[]? ms;
        private readonly (byte Attribute, int Point)[] figures;
        private readonly (int Parent, int Figure, byte Type)[] shapes;
        private readonly byte[] segments;
        private readonly byte version;

        /// <summary>The next of <see cref="segments"/> a composite figure's segments begin at, as figures are written in order.</summary>
        private int segmentAt;

        private Spatial(double[] xs, double[] ys, double[]? zs, double[]? ms, (byte, int)[] figures, (int, int, byte)[] shapes, byte[] segments, byte version)
        {
            this.xs = xs;
            this.ys = ys;
            this.zs = zs;
            this.ms = ms;
            this.figures = figures;
            this.shapes = shapes;
            this.segments = segments;
            this.version = version;
        }

        /// <summary>The structure's Well-Known Text; null where its bytes end early, run on, or point past what they hold.</summary>
        public static string? Read(ReadOnlySpan<byte> bytes, bool geography)
        {
            Reader read = new(bytes);
            if (!read.Int(out int srid) || srid == -1 || !read.Byte(out byte version) || version is not (1 or 2) || !read.Byte(out byte properties))
            {
                return null;
            }
            bool z = (properties & 0x01) != 0;
            bool m = (properties & 0x02) != 0;
            bool single = (properties & 0x08) != 0;
            bool segment = (properties & 0x10) != 0;
            int points = single ? 1 : segment ? 2 : -1;
            if (points < 0 && !read.Count(out points, 16))
            {
                return null;
            }
            double[] xs = new double[points];
            double[] ys = new double[points];
            for (int i = 0; i < points; i++)
            {
                // A geography's point holds its latitude first, which Well-Known Text writes second.
                if (!read.Double(out double first) || !read.Double(out double second))
                {
                    return null;
                }
                (xs[i], ys[i]) = geography ? (second, first) : (first, second);
            }
            double[]? zs = z ? read.Doubles(points) : null;
            double[]? ms = m ? read.Doubles(points) : null;
            if ((z && zs is null) || (m && ms is null))
            {
                return null;
            }
            (byte, int)[] figures;
            (int, int, byte)[] shapes;
            if (single || segment)
            {
                figures = [(1, 0)];
                shapes = [(-1, 0, single ? Point : LineString)];
            }
            else if (!Figures(ref read, points, out figures) || !Shapes(ref read, figures.Length, out shapes))
            {
                return null;
            }
            byte[] segments = [];
            if (version == 2 && !read.Done)
            {
                if (!read.Count(out int count, 1) || read.Bytes(count) is not { } segmentBytes)
                {
                    return null;
                }
                segments = segmentBytes;
            }
            if (!read.Done || shapes.Length == 0)
            {
                return null;
            }
            StringBuilder text = new();
            return new Spatial(xs, ys, zs, ms, figures, shapes, segments, version).Write(text, 0, tagged: true) ? text.ToString() : null;
        }

        private static bool Figures(ref Reader read, int points, out (byte, int)[] figures)
        {
            figures = [];
            if (!read.Count(out int count, 5))
            {
                return false;
            }
            figures = new (byte, int)[count];
            for (int i = 0; i < count; i++)
            {
                if (!read.Byte(out byte attribute) || !read.Int(out int point) || point < 0 || point > points)
                {
                    return false;
                }
                figures[i] = (attribute, point);
            }
            return true;
        }

        private static bool Shapes(ref Reader read, int figureCount, out (int, int, byte)[] shapes)
        {
            shapes = [];
            if (!read.Count(out int count, 9))
            {
                return false;
            }
            shapes = new (int, int, byte)[count];
            for (int i = 0; i < count; i++)
            {
                if (!read.Int(out int parent) || !read.Int(out int figure) || !read.Byte(out byte type)
                    || parent < -1 || parent >= i || figure < -1 || figure > figureCount || type is 0 or > FullGlobe)
                {
                    return false;
                }
                shapes[i] = (parent, figure, type);
            }
            return true;
        }

        /// <summary>A shape written into <paramref name="text"/>, its type's word first where <paramref name="tagged"/>
        /// (a multipoint's points and the like are written without); false where its parts point past what is held.</summary>
        private bool Write(StringBuilder text, int shape, bool tagged)
        {
            (_, int figure, byte type) = shapes[shape];
            if (tagged)
            {
                text.Append(Names[type]);
                if (type == FullGlobe)
                {
                    return true;
                }
                text.Append(' ');
            }
            if (figure == -1)
            {
                text.Append("EMPTY");
                return true;
            }
            switch (type)
            {
                case Point:
                case LineString:
                case CircularString:
                    return Run(text, figure);
                case Polygon:
                    return Rings(text, shape, curved: false);
                case CurvePolygon:
                    return Rings(text, shape, curved: true);
                case CompoundCurve:
                    return Compound(text, figure);
                default:
                    return Parts(text, shape, tagged: type is not (MultiPoint or MultiLineString or MultiPolygon));
            }
        }

        /// <summary>A collection's parts, the shapes whose parent it is, in order, each with its word where <paramref name="tagged"/>.</summary>
        private bool Parts(StringBuilder text, int shape, bool tagged)
        {
            text.Append('(');
            bool first = true;
            for (int part = shape + 1; part < shapes.Length; part++)
            {
                if (shapes[part].Parent != shape)
                {
                    continue;
                }
                if (!first)
                {
                    text.Append(", ");
                }
                first = false;
                if (!Write(text, part, tagged))
                {
                    return false;
                }
            }
            text.Append(')');
            return true;
        }

        /// <summary>A polygon's rings, each a figure of its own: in a curve polygon a ring of arcs or of mixed segments is
        /// written with its word, as a curve polygon's boundary is.</summary>
        private bool Rings(StringBuilder text, int shape, bool curved)
        {
            text.Append('(');
            int last = FiguresEnd(shape);
            for (int figure = shapes[shape].Figure; figure < last; figure++)
            {
                if (figure > shapes[shape].Figure)
                {
                    text.Append(", ");
                }
                byte attribute = figures[figure].Attribute;
                bool written = !curved || version == 1 || attribute is not (ArcFigure or CompositeFigure) ? Run(text, figure)
                    : attribute == ArcFigure ? Tagged(text, CircularString, () => Run(text, figure))
                    : Tagged(text, CompoundCurve, () => Compound(text, figure));
                if (!written)
                {
                    return false;
                }
            }
            text.Append(')');
            return true;
        }

        private static bool Tagged(StringBuilder text, byte type, Func<bool> write)
        {
            text.Append(Names[type]).Append(' ');
            return write();
        }

        /// <summary>The figure after a shape's last: the next shape's first that holds any, else the end of the figures.</summary>
        private int FiguresEnd(int shape)
        {
            for (int next = shape + 1; next < shapes.Length; next++)
            {
                if (shapes[next].Figure >= 0)
                {
                    return shapes[next].Figure;
                }
            }
            return figures.Length;
        }

        /// <summary>A figure's points in parentheses, comma-separated.</summary>
        private bool Run(StringBuilder text, int figure) => Points(text, figure, 0, int.MaxValue);

        /// <summary>A composite figure's segments, a run of lines in parentheses and a run of arcs as a circular string, each
        /// run beginning at its first segment and sharing its first point with the run before.</summary>
        private bool Compound(StringBuilder text, int figure)
        {
            (int start, int end) = PointsOf(figure);
            text.Append('(');
            int at = 0;
            bool first = true;
            while (start + at < end - 1)
            {
                if (segmentAt >= segments.Length || segments[segmentAt] is not (2 or 3))
                {
                    return false;
                }
                bool arc = segments[segmentAt] == 3;
                int from = at;
                do
                {
                    at += arc ? 2 : 1;
                    segmentAt++;
                }
                while (segmentAt < segments.Length && segments[segmentAt] == (arc ? 1 : 0) && start + at < end - 1);
                if (start + at > end - 1)
                {
                    return false;
                }
                if (!first)
                {
                    text.Append(", ");
                }
                first = false;
                if (arc)
                {
                    text.Append(Names[CircularString]).Append(' ');
                }
                if (!Points(text, figure, from, at - from + 1))
                {
                    return false;
                }
            }
            text.Append(')');
            return true;
        }

        /// <summary>The range of the points a figure holds: from its first to the next figure's first, or the last point.</summary>
        private (int Start, int End) PointsOf(int figure) => (figures[figure].Point, figure + 1 < figures.Length ? figures[figure + 1].Point : xs.Length);

        /// <summary>Up to <paramref name="count"/> of a figure's points from its <paramref name="skip"/>th, in parentheses.</summary>
        private bool Points(StringBuilder text, int figure, int skip, int count)
        {
            (int start, int end) = PointsOf(figure);
            if (start > end || start + skip >= end)
            {
                return false;
            }
            text.Append('(');
            int last = (int)Math.Min(end, (long)start + skip + count);
            for (int point = start + skip; point < last; point++)
            {
                if (point > start + skip)
                {
                    text.Append(", ");
                }
                Coordinate(text, point);
            }
            text.Append(')');
            return true;
        }

        /// <summary>A point's x and y, then its z and m where the structure holds them, a missing z or m as NULL.</summary>
        private void Coordinate(StringBuilder text, int point)
        {
            text.Append(Number(xs[point])).Append(' ').Append(Number(ys[point]));
            if (zs is not null || ms is not null)
            {
                text.Append(' ').Append(zs is null || double.IsNaN(zs[point]) ? "NULL" : Number(zs[point]));
            }
            if (ms is not null)
            {
                text.Append(' ').Append(double.IsNaN(ms[point]) ? "NULL" : Number(ms[point]));
            }
        }

        private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    }

    /// <summary>The structure's fields read in turn, little-endian, each refused past the bytes' end.</summary>
    private ref struct Reader(ReadOnlySpan<byte> bytes)
    {
        private readonly ReadOnlySpan<byte> bytes = bytes;
        private int at;

        public readonly bool Done => at == bytes.Length;

        public bool Byte(out byte value)
        {
            value = 0;
            if (at >= bytes.Length)
            {
                return false;
            }
            value = bytes[at++];
            return true;
        }

        public bool Int(out int value)
        {
            value = 0;
            if (at + 4 > bytes.Length)
            {
                return false;
            }
            value = BinaryPrimitives.ReadInt32LittleEndian(bytes[at..]);
            at += 4;
            return true;
        }

        /// <summary>A count of items of <paramref name="size"/> bytes each, refused where they could not all follow.</summary>
        public bool Count(out int count, int size) => Int(out count) && count >= 0 && (long)count * size <= bytes.Length - at;

        public bool Double(out double value)
        {
            value = 0;
            if (at + 8 > bytes.Length)
            {
                return false;
            }
            value = BinaryPrimitives.ReadDoubleLittleEndian(bytes[at..]);
            at += 8;
            return true;
        }

        public double[]? Doubles(int count)
        {
            if ((long)count * 8 > bytes.Length - at)
            {
                return null;
            }
            double[] values = new double[count];
            for (int i = 0; i < count; i++)
            {
                Double(out values[i]);
            }
            return values;
        }

        public byte[]? Bytes(int count)
        {
            if (count > bytes.Length - at)
            {
                return null;
            }
            byte[] read = bytes.Slice(at, count).ToArray();
            at += count;
            return read;
        }
    }
}
