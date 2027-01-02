#nullable disable
using System.Collections;
using System.Globalization;

namespace System.Management;

/// <summary>One property of an object: its name, its type as Windows has it, and what is known of it. Null where it isn't.</summary>
public partial class PropertyData
{
    private readonly bool isSecret;

    /// <summary>All of its kind Windows always has and this system hasn't, where it is one Windows always has.</summary>
    private readonly string[] lacking;
    private object value;

    internal PropertyData(string origin, Question.Property told, object value, string[] lacking)
    {
        (Origin, Name, Type, IsArray, isSecret) = (origin, told.Name, told.Type, told.IsArray, ReferenceEquals(value, Question.Secret));
        this.value = isSecret ? null : value;
        this.lacking = lacking;
    }

    public bool IsArray { get; }

    public bool IsLocal => true;

    public string Name { get; }

    public string Origin { get; }

    public QualifierDataCollection Qualifiers => throw Refusals.Of("PropertyData.Qualifiers");

    public CimType Type { get; }

    /// <summary>What it is. One the system keeps to itself says so, as an empty answer would pass for one.</summary>
    public object Value
    {
        get
        {
            value = isSecret ? throw Refusals.OfSecret($"{Origin}.{Name}") : Fitting(value is Func<object> asks ? asks() : value);
            if (value is null && lacking is { Length: > 0 })
            {
                // Passenger.WindowsForms' App.TellsData, by whoever runs the program.
                (AppContext.GetData("Passenger.Forms.Tells") as Action<string>)?.Invoke($"{Origin} hasn't here what Windows always has of it, which is empty where the program asks for it: {string.Join(", ", lacking)}");
            }
            return value;
        }
        set => this.value = value;
    }

    /// <summary>A number as the type Windows has for it, whatever it was counted in; none where that type can't hold it, as Windows never had such a one.</summary>
    private object Fitting(object told)
    {
        try
        {
            return Fits(told);
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    private object Fits(object told) => told is null or string or bool or Array ? told : Type switch
    {
        CimType.UInt8 => Convert.ToByte(told, CultureInfo.InvariantCulture), CimType.UInt16 => Convert.ToUInt16(told, CultureInfo.InvariantCulture), CimType.UInt32 => Convert.ToUInt32(told, CultureInfo.InvariantCulture), CimType.UInt64 => Convert.ToUInt64(told, CultureInfo.InvariantCulture),
        CimType.SInt16 => Convert.ToInt16(told, CultureInfo.InvariantCulture), CimType.SInt64 => Convert.ToInt64(told, CultureInfo.InvariantCulture), _ => told,
    };

    /// <summary>What a condition compares: nothing for what is kept.</summary>
    internal object Compared => isSecret ? null : value = Fitting(value is Func<object> asks ? asks() : value);
}

public partial class PropertyDataCollection : ICollection
{
    private readonly PropertyData[] all;
    private readonly string of;

    internal PropertyDataCollection(string of, PropertyData[] all) => (this.of, this.all) = (of, all);

    public int Count => all.Length;

    public bool IsSynchronized => false;

    public object SyncRoot => this;

    public virtual PropertyData this[string propertyName]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(propertyName);
            return Array.Find(all, each => each.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase)) ?? throw new ManagementException(ManagementStatus.NotFound, $"{of} has no {propertyName}, or it wasn't asked for.");
        }
    }

    public virtual void Add(string propertyName, object propertyValue) => throw Refusals.Of("PropertyDataCollection.Add");

    public void Add(string propertyName, object propertyValue, CimType propertyType) => throw Refusals.Of("PropertyDataCollection.Add");

    public void Add(string propertyName, CimType propertyType, bool isArray) => throw Refusals.Of("PropertyDataCollection.Add");

    public virtual void Remove(string propertyName) => throw Refusals.Of("PropertyDataCollection.Remove");

    public void CopyTo(Array array, int index) => all.CopyTo(array, index);

    public void CopyTo(PropertyData[] propertyArray, int index) => all.CopyTo(propertyArray, index);

    public PropertyDataEnumerator GetEnumerator() => new(all);

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public partial class PropertyDataEnumerator : IEnumerator
    {
        private readonly PropertyData[] all;
        private int at = -1;

        internal PropertyDataEnumerator(PropertyData[] all) => this.all = all;

        public PropertyData Current => all[at];

        object IEnumerator.Current => Current;

        public bool MoveNext() => ++at < all.Length;

        public void Reset() => at = -1;
    }
}
