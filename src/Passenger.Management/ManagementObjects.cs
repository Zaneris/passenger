#nullable disable
using System.Collections;
using System.ComponentModel;
using System.Runtime.Serialization;

namespace System.Management;

/// <summary>What a question was answered with: an object's properties, each asked for once.</summary>
[ToolboxItem(false)]
public partial class ManagementBaseObject : Component, ICloneable, ISerializable
{
    private protected ManagementBaseObject()
    {
    }

    [Obsolete("Formatters aren't answered here.", DiagnosticId = "SYSLIB0051")]
    protected ManagementBaseObject(SerializationInfo info, StreamingContext context) => throw Refusals.Of(nameof(ManagementBaseObject));

    internal Question Kind { get; private protected set; }

    /// <summary>What was told of it, once it was asked.</summary>
    internal PropertyDataCollection Told { get; private protected set; }

    /// <summary>Its properties, asked for now where they weren't yet.</summary>
    private protected virtual PropertyDataCollection Asked => Told ?? throw new ManagementException(ManagementStatus.InvalidObject, "The object names no class.");

    public virtual ManagementPath ClassPath => ManagementPath.Of(Kind?.Name ?? string.Empty, string.Empty);

    public object this[string propertyName]
    {
        get => GetPropertyValue(propertyName);
        set => SetPropertyValue(propertyName, value);
    }

    public virtual PropertyDataCollection Properties => Asked;

    public virtual QualifierDataCollection Qualifiers => throw Refusals.Of("ManagementBaseObject.Qualifiers");

    public virtual PropertyDataCollection SystemProperties
    {
        get
        {
            _ = Asked;
            return new PropertyDataCollection(Kind.Name,
            [
                Of("__CLASS", Kind.Name), Of("__PATH", (this as ManagementObject)?.Path.Path), Of("__RELPATH", (this as ManagementObject)?.Path.RelativePath), Of("__SERVER", Environment.MachineName), Of("__NAMESPACE", ClassPath.NamespacePath),
            ]);

            PropertyData Of(string name, object value) => new(Kind.Name, new Question.Property(name, CimType.String, IsArray: false, IsAlways: false), value, null);
        }
    }

    public virtual object Clone() => throw Refusals.Of("ManagementBaseObject.Clone");

    public bool CompareTo(ManagementBaseObject otherObject, ComparisonSettings settings) => throw Refusals.Of("ManagementBaseObject.CompareTo");

    public new void Dispose() => base.Dispose();

    public override bool Equals(object obj) => ReferenceEquals(this, obj) || (obj is ManagementObject other && this is ManagementObject own && other.Path.RelativePath.Length > 0 && other.Path.Path.Equals(own.Path.Path, StringComparison.OrdinalIgnoreCase));

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode((this as ManagementObject)?.Path.Path ?? string.Empty);

    protected virtual void GetObjectData(SerializationInfo info, StreamingContext context) => throw Refusals.Of("ManagementBaseObject.GetObjectData");

    void ISerializable.GetObjectData(SerializationInfo info, StreamingContext context) => GetObjectData(info, context);

    public object GetPropertyQualifierValue(string propertyName, string qualifierName) => throw Refusals.Of("ManagementBaseObject.GetPropertyQualifierValue");

    public object GetPropertyValue(string propertyName)
    {
        ArgumentNullException.ThrowIfNull(propertyName);
        return (propertyName.StartsWith("__", StringComparison.Ordinal) ? SystemProperties : Asked)[propertyName].Value;
    }

    public object GetQualifierValue(string qualifierName) => throw Refusals.Of("ManagementBaseObject.GetQualifierValue");

    public string GetText(TextFormat format) => throw Refusals.Of("ManagementBaseObject.GetText");

    public static explicit operator IntPtr(ManagementBaseObject managementObject) => throw Refusals.Of("ManagementBaseObject's handle");

    public void SetPropertyQualifierValue(string propertyName, string qualifierName, object qualifierValue) => throw Refusals.Of("ManagementBaseObject.SetPropertyQualifierValue");

    /// <summary>Kept with the object alone, as on Windows until it is written back, which nothing here does.</summary>
    public void SetPropertyValue(string propertyName, object propertyValue) => Asked[propertyName].Value = propertyValue;

    public void SetQualifierValue(string qualifierName, object qualifierValue) => throw Refusals.Of("ManagementBaseObject.SetQualifierValue");
}

/// <summary>One of the things a class is of: a disk, a program, the machine itself.</summary>
public partial class ManagementObject
{
    private ManagementPath path = new();

    public ManagementObject()
    {
    }

    public ManagementObject(ManagementPath path) : this(null, path, null)
    {
    }

    public ManagementObject(ManagementPath path, ObjectGetOptions options) : this(null, path, options)
    {
    }

    public ManagementObject(string path) : this(null, new ManagementPath(path), null)
    {
    }

    public ManagementObject(string path, ObjectGetOptions options) : this(null, new ManagementPath(path), options)
    {
    }

    public ManagementObject(string scopeString, string pathString, ObjectGetOptions options) : this(new ManagementScope(scopeString), new ManagementPath(pathString), options)
    {
    }

    public ManagementObject(ManagementScope scope, ManagementPath path, ObjectGetOptions options)
    {
        Scope = scope ?? new ManagementScope(path is { NamespacePath.Length: > 0 } ? path : ManagementPath.DefaultPath);
        Options = options ?? new ObjectGetOptions();
        this.path = path ?? new ManagementPath();
    }

    [Obsolete("Formatters aren't answered here.", DiagnosticId = "SYSLIB0051")]
    protected ManagementObject(SerializationInfo info, StreamingContext context) => throw Refusals.Of(nameof(ManagementObject));

    internal ManagementObject(ManagementScope scope, Question kind, ManagementPath path, PropertyDataCollection told) : this(scope, path, null) => (Kind, Told) = (kind, told);

    public override ManagementPath ClassPath => ManagementPath.Of(Kind?.Name ?? path.ClassName, string.Empty);

    public ObjectGetOptions Options { get; set; } = new();

    public virtual ManagementPath Path
    {
        get => path;
        set => (path, Kind, Told) = (value ?? new ManagementPath(), null, null);
    }

    public ManagementScope Scope { get; set; } = new();

    private protected override PropertyDataCollection Asked
    {
        get
        {
            if (Told is null)
            {
                Get();
            }
            return Told;
        }
    }

    public override object Clone() => new ManagementObject(Scope, Path.Clone(), Options);

    public new void Dispose() => base.Dispose();

    /// <summary>Asks for it by its path.</summary>
    public void Get()
    {
        Scope.Connect();
        path.Hold();
        Kind = Question.OfPath(path.ClassName);
        if (this is ManagementClass)
        {
            Told = new PropertyDataCollection(Kind.Name, [.. Kind.Properties.Select(each => new PropertyData(Kind.Name, each, null, null))]);
            return;
        }
        ManagementObject found = Kind.Ask(Scope, Kind.Reads(path.RelativePath), []).FirstOrDefault() ?? throw new ManagementException(ManagementStatus.NotFound, $"There is no {path.RelativePath}.");
        (Told, path) = (found.Told, found.path);
    }

    public override string ToString() => Path.Path;
}

/// <summary>A class of things: what there is of it is asked for.</summary>
public partial class ManagementClass
{
    public ManagementClass()
    {
    }

    public ManagementClass(ManagementPath path) : base(path)
    {
    }

    public ManagementClass(ManagementPath path, ObjectGetOptions options) : base(path, options)
    {
    }

    public ManagementClass(string path) : base(path)
    {
    }

    public ManagementClass(string path, ObjectGetOptions options) : base(path, options)
    {
    }

    public ManagementClass(string scope, string path, ObjectGetOptions options) : base(scope, path, options)
    {
    }

    public ManagementClass(ManagementScope scope, ManagementPath path, ObjectGetOptions options) : base(scope, path, options)
    {
    }

    [Obsolete("Formatters aren't answered here.", DiagnosticId = "SYSLIB0051")]
    protected ManagementClass(SerializationInfo info, StreamingContext context) => throw Refusals.Of(nameof(ManagementClass));

    public override ManagementPath Path { get => base.Path; set => base.Path = value; }

    public override object Clone() => new ManagementClass(Scope, Path.Clone(), Options);

    public ManagementObjectCollection GetInstances() => GetInstances(new EnumerationOptions());

    public ManagementObjectCollection GetInstances(EnumerationOptions options)
    {
        Scope.Connect();
        Path.Hold();
        return new ManagementObjectCollection(Question.OfPath(Path.ClassName).Ask(Scope, _ => true, []));
    }
}

/// <summary>What a question was answered with, to go through as often as one likes.</summary>
public partial class ManagementObjectCollection : ICollection, IDisposable
{
    private readonly ManagementObject[] all;

    internal ManagementObjectCollection(IEnumerable<ManagementObject> all) => this.all = [.. all];

    public int Count => all.Length;

    public bool IsSynchronized => false;

    public object SyncRoot => this;

    public void CopyTo(Array array, int index) => all.CopyTo(array, index);

    public void CopyTo(ManagementBaseObject[] objectCollection, int index) => all.CopyTo(objectCollection, index);

    public void Dispose() => GC.SuppressFinalize(this);

    public ManagementObjectEnumerator GetEnumerator() => new(all);

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public partial class ManagementObjectEnumerator : IEnumerator, IDisposable
    {
        private readonly ManagementObject[] all;
        private int at = -1;

        internal ManagementObjectEnumerator(ManagementObject[] all) => this.all = all;

        public ManagementBaseObject Current => at >= 0 && at < all.Length ? all[at] : throw new InvalidOperationException();

        object IEnumerator.Current => Current;

        public void Dispose() => GC.SuppressFinalize(this);

        public bool MoveNext() => ++at < all.Length;

        public void Reset() => at = -1;
    }
}

/// <summary>Asks a question, and is given all that answers it.</summary>
[ToolboxItem(false)]
public partial class ManagementObjectSearcher : Component
{
    public ManagementObjectSearcher() : this((ManagementScope)null, null, null)
    {
    }

    public ManagementObjectSearcher(string queryString) : this(null, new ObjectQuery(queryString), null)
    {
    }

    public ManagementObjectSearcher(string scope, string queryString) : this(new ManagementScope(scope), new ObjectQuery(queryString), null)
    {
    }

    public ManagementObjectSearcher(string scope, string queryString, EnumerationOptions options) : this(new ManagementScope(scope), new ObjectQuery(queryString), options)
    {
    }

    public ManagementObjectSearcher(ObjectQuery query) : this(null, query, null)
    {
    }

    public ManagementObjectSearcher(ManagementScope scope, ObjectQuery query) : this(scope, query, null)
    {
    }

    public ManagementObjectSearcher(ManagementScope scope, ObjectQuery query, EnumerationOptions options) => (Scope, Query, Options) = (scope ?? new ManagementScope(), query ?? new ObjectQuery(), options ?? new EnumerationOptions());

    public EnumerationOptions Options { get; set; }

    public ObjectQuery Query { get; set; }

    public ManagementScope Scope { get; set; }

    public ManagementObjectCollection Get()
    {
        Scope.Connect();
        WqlSelect asked = WqlSelect.Read(Query.QueryString ?? string.Empty);
        return new ManagementObjectCollection(Question.Of(asked.ClassName).Ask(Scope, asked.Holds, asked.Properties));
    }

    public void Get(ManagementOperationObserver watcher) => throw Refusals.Of("ManagementObjectSearcher.Get with an observer");
}

/// <summary>Would hear of what happens. Nothing here watches for that: to start it says so.</summary>
[ToolboxItem(false)]
public partial class ManagementEventWatcher : Component
{
    public ManagementEventWatcher() : this((ManagementScope)null, null, null)
    {
    }

    public ManagementEventWatcher(string query) : this(null, new EventQuery(query), null)
    {
    }

    public ManagementEventWatcher(string scope, string query) : this(new ManagementScope(scope), new EventQuery(query), null)
    {
    }

    public ManagementEventWatcher(string scope, string query, EventWatcherOptions options) : this(new ManagementScope(scope), new EventQuery(query), options)
    {
    }

    public ManagementEventWatcher(EventQuery query) : this(null, query, null)
    {
    }

    public ManagementEventWatcher(ManagementScope scope, EventQuery query) : this(scope, query, null)
    {
    }

    public ManagementEventWatcher(ManagementScope scope, EventQuery query, EventWatcherOptions options) => (Scope, Query, Options) = (scope ?? new ManagementScope(), query ?? new EventQuery(), options ?? new EventWatcherOptions());

    public EventWatcherOptions Options { get; set; }

    public EventQuery Query { get; set; }

    public ManagementScope Scope { get; set; }

    public event EventArrivedEventHandler EventArrived { add { } remove { } }

    public event StoppedEventHandler Stopped { add { } remove { } }

    public void Start() => throw Refusals.Of("ManagementEventWatcher.Start");

    /// <summary>It never started.</summary>
    public void Stop()
    {
    }

    public ManagementBaseObject WaitForNextEvent() => throw Refusals.Of("ManagementEventWatcher.WaitForNextEvent");
}
