using System.Globalization;

namespace Passenger.WindowsForms.SqlServer;

/// <summary>SQL Server's types, each stronger than those after it: where two meet, the weaker becomes the stronger.</summary>
internal enum SqlKind
{
    DateTime2, DateTime, SmallDateTime, Date, Time, Float, Real, Decimal, Money, SmallMoney, BigInt, Int, SmallInt, TinyInt, Bit, NText, Text, Image, RowVersion, UniqueIdentifier, NVarChar, NChar, VarChar, Char, VarBinary, Binary,
}

/// <summary>A type with what its name takes: a length in letters or bytes (<see cref="Max"/> for max), or a precision and a scale.</summary>
internal readonly record struct SqlType(SqlKind Kind, int Length = 0, byte Precision = 0, byte Scale = 0)
{
    public const int Max = -1;

    /// <summary>As many letters or bytes as a type with a length of its own holds.</summary>
    public const int Longest = 8000, LongestWide = 4000;

    private const byte MostDigits = 38;

    public static readonly SqlType Int = new(SqlKind.Int), BigInt = new(SqlKind.BigInt), Bit = new(SqlKind.Bit), Float = new(SqlKind.Float), Money = new(SqlKind.Money), Date = new(SqlKind.Date), DateTime = new(SqlKind.DateTime),
        Identity = new(SqlKind.Decimal, 0, MostDigits), RowVersion = new(SqlKind.RowVersion, 8), LongText = new(SqlKind.VarChar, Max), LongWide = new(SqlKind.NVarChar, Max);

    public bool IsText => Kind is SqlKind.VarChar or SqlKind.NVarChar or SqlKind.Char or SqlKind.NChar or SqlKind.Text or SqlKind.NText;

    public bool IsWide => Kind is SqlKind.NVarChar or SqlKind.NChar or SqlKind.NText;

    public bool IsBinary => Kind is SqlKind.VarBinary or SqlKind.Binary or SqlKind.Image or SqlKind.RowVersion;

    /// <summary>text, ntext and image: kept and given, but taken by few operators.</summary>
    public bool IsOld => Kind is SqlKind.Text or SqlKind.NText or SqlKind.Image;

    public bool IsWhole => Kind is SqlKind.BigInt or SqlKind.Int or SqlKind.SmallInt or SqlKind.TinyInt or SqlKind.Bit;

    public bool IsMoney => Kind is SqlKind.Money or SqlKind.SmallMoney;

    public bool IsFloat => Kind is SqlKind.Float or SqlKind.Real;

    public bool IsNumber => IsWhole || IsMoney || IsFloat || Kind == SqlKind.Decimal;

    public bool IsMoment => Kind is SqlKind.DateTime2 or SqlKind.DateTime or SqlKind.SmallDateTime or SqlKind.Date or SqlKind.Time;

    public bool IsMax => Length == Max || IsOld;

    /// <summary>Whether a value has always the same length, filled up at its end.</summary>
    public bool IsFilled => Kind is SqlKind.Char or SqlKind.NChar or SqlKind.Binary;

    public static SqlType Decimal(int precision, int scale) => new(SqlKind.Decimal, 0, (byte)precision, (byte)scale);

    /// <summary>The decimal that holds every value of a whole or money type.</summary>
    public SqlType AsDecimal() => Kind switch
    {
        SqlKind.Decimal => this,
        SqlKind.BigInt => Decimal(19, 0),
        SqlKind.Int => Decimal(10, 0),
        SqlKind.SmallInt => Decimal(5, 0),
        SqlKind.TinyInt => Decimal(3, 0),
        SqlKind.Bit => Decimal(1, 0),
        SqlKind.Money => Decimal(19, 4),
        SqlKind.SmallMoney => Decimal(10, 4),
        _ => throw new InvalidOperationException(ToString()),
    };

    /// <summary>The type two values have where they are one column or compared: the stronger's, wide enough for both.</summary>
    public static SqlType Common(SqlType one, SqlType other)
    {
        (SqlType strong, SqlType weak) = one.Kind <= other.Kind ? (one, other) : (other, one);
        if (strong.Kind == SqlKind.Decimal && weak.IsNumber)
        {
            (SqlType a, SqlType b) = (strong, weak.AsDecimal());
            int scale = Math.Max(a.Scale, b.Scale), whole = Math.Max(a.Precision - a.Scale, b.Precision - b.Scale);
            return whole + scale <= MostDigits ? Decimal(whole + scale, scale) : Decimal(MostDigits, Math.Max(0, MostDigits - whole));
        }
        if (strong.IsText && weak.IsText || strong.IsBinary && weak.IsBinary)
        {
            // One that is filled up beside one that isn't is so no longer.
            SqlKind kind = strong.Kind == SqlKind.NChar && weak.Kind == SqlKind.VarChar ? SqlKind.NVarChar : strong.Kind;
            return strong.IsOld ? strong : strong with { Kind = kind, Length = one.IsMax || other.IsMax ? Max : Math.Max(one.Length, other.Length) };
        }
        return strong.Kind is SqlKind.DateTime2 or SqlKind.Time && weak.IsMoment ? strong with { Scale = Math.Max(Finest(one), Finest(other)) } : strong;

        // How many places a second's parts have.
        static byte Finest(SqlType type) => type.Kind == SqlKind.DateTime ? (byte)3 : type.Scale;
    }

    /// <summary>The type two values are compared in: no moment is rounded for it, and a text beside a small number is read as an int, as it may be larger
    /// than the number could.</summary>
    public static SqlType Compared(SqlType one, SqlType other)
    {
        const byte Ticks = 7;
        SqlType common = Common(one, other);
        return common.Kind switch
        {
            SqlKind.DateTime2 or SqlKind.Time => common with { Scale = Ticks },
            SqlKind.TinyInt or SqlKind.SmallInt when one.IsText || other.IsText => Int,
            SqlKind.SmallMoney => Money,
            _ => common,
        };
    }

    /// <summary>The type an answer of two decimals has, its digits after the point given up where there is no room for all.</summary>
    public static SqlType OfAnswer(char sign, SqlType a, SqlType b)
    {
        int whole = Math.Max(a.Precision - a.Scale, b.Precision - b.Scale), scale = Math.Max(a.Scale, b.Scale);
        (int precision, scale) = sign switch
        {
            '+' or '-' => (whole + scale + 1, scale),
            '*' => (a.Precision + b.Precision + 1, a.Scale + b.Scale),
            '/' => (a.Precision - a.Scale + b.Scale + Math.Max(6, a.Scale + b.Precision + 1), Math.Max(6, a.Scale + b.Precision + 1)),
            _ => (Math.Min(a.Precision - a.Scale, b.Precision - b.Scale) + scale, scale),
        };
        if (precision <= MostDigits)
        {
            return Decimal(precision, scale);
        }
        return sign is '+' or '-' ? Decimal(MostDigits, Math.Min(scale, MostDigits - Math.Min(whole, MostDigits))) : Decimal(MostDigits, Math.Max(Math.Min(scale, MostDigits - (precision - scale)), Math.Min(scale, 6)));
    }

    /// <summary>The type by its name and what stands in brackets after it, as the catalog keeps it and a column definition says it.</summary>
    public static SqlType? Of(string name, IReadOnlyList<string> given)
    {
        int First(int none) => given.Count == 0 ? none : given[0].Equals("max", StringComparison.OrdinalIgnoreCase) ? Max : int.Parse(given[0], CultureInfo.InvariantCulture);
        return name.ToUpperInvariant() switch
        {
            "BIT" => Bit, "TINYINT" => new(SqlKind.TinyInt), "SMALLINT" => new(SqlKind.SmallInt), "INT" or "INTEGER" => Int, "BIGINT" => BigInt,
            "DECIMAL" or "DEC" or "NUMERIC" => Decimal(First(18), given.Count > 1 ? int.Parse(given[1], CultureInfo.InvariantCulture) : 0),
            "MONEY" => Money, "SMALLMONEY" => new(SqlKind.SmallMoney), "REAL" => new(SqlKind.Real), "FLOAT" => new(First(53) <= 24 ? SqlKind.Real : SqlKind.Float),
            "DATE" => Date, "DATETIME" => DateTime, "SMALLDATETIME" => new(SqlKind.SmallDateTime), "TIME" => new(SqlKind.Time, 0, 0, (byte)First(7)), "DATETIME2" => new(SqlKind.DateTime2, 0, 0, (byte)First(7)),
            "CHAR" or "CHARACTER" => new(SqlKind.Char, First(1)), "VARCHAR" => new(SqlKind.VarChar, First(1)), "NCHAR" => new(SqlKind.NChar, First(1)), "NVARCHAR" => new(SqlKind.NVarChar, First(1)), "SYSNAME" => new(SqlKind.NVarChar, 128),
            "TEXT" => new(SqlKind.Text), "NTEXT" => new(SqlKind.NText), "IMAGE" => new(SqlKind.Image), "BINARY" => new(SqlKind.Binary, First(1)), "VARBINARY" => new(SqlKind.VarBinary, First(1)), "UNIQUEIDENTIFIER" => new(SqlKind.UniqueIdentifier), "ROWVERSION" or "TIMESTAMP" => RowVersion,
            _ => null,
        };
    }

    /// <summary>The type by its whole text, as <see cref="ToString"/> writes it.</summary>
    public static SqlType Read(string text)
    {
        int open = text.IndexOf('(', StringComparison.Ordinal);
        return Of(open < 0 ? text : text[..open], open < 0 ? [] : text[(open + 1)..^1].Split(',')) ?? throw new InvalidDataException(text);
    }

    /// <summary>The type's bare name, as SQL Server's own messages have it.</summary>
    public string Name => Kind == SqlKind.RowVersion ? "timestamp" : Kind.ToString().ToLowerInvariant();

    /// <summary>The name where a conversion or a sum is spoken of: a decimal is numeric there.</summary>
    public string NumericName => Kind == SqlKind.Decimal ? "numeric" : Name;

    public override string ToString() => Kind switch
    {
        SqlKind.Decimal => string.Create(CultureInfo.InvariantCulture, $"decimal({Precision},{Scale})"),
        SqlKind.Time or SqlKind.DateTime2 => string.Create(CultureInfo.InvariantCulture, $"{Name}({Scale})"),
        SqlKind.Char or SqlKind.VarChar or SqlKind.NChar or SqlKind.NVarChar or SqlKind.Binary or SqlKind.VarBinary => string.Create(CultureInfo.InvariantCulture, $"{Name}({(Length == Max ? "max" : Length)})"),
        _ => Name,
    };
}
