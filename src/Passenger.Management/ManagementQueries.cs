#nullable disable
using System.Collections.Specialized;

namespace System.Management;

/// <summary>What is asked, in Windows' language for it (WQL).</summary>
public abstract partial class ManagementQuery : ICloneable
{
    internal const string Wql = "WQL";

    internal ManagementQuery()
    {
    }

    public virtual string QueryLanguage { get; set; } = string.Empty;

    public virtual string QueryString { get; set; } = string.Empty;

    public abstract object Clone();

    protected internal virtual void ParseQuery(string query)
    {
    }
}

public partial class EventQuery : ManagementQuery
{
    public EventQuery()
    {
    }

    public EventQuery(string query) => QueryString = query;

    public EventQuery(string language, string query) => (QueryLanguage, QueryString) = (language, query);

    public override object Clone() => new EventQuery(QueryLanguage, QueryString);
}

public partial class ObjectQuery : ManagementQuery
{
    public ObjectQuery()
    {
    }

    public ObjectQuery(string query) => QueryString = query;

    public ObjectQuery(string language, string query) => (QueryLanguage, QueryString) = (language, query);

    public override object Clone() => new ObjectQuery(QueryLanguage, QueryString);
}

public partial class WqlObjectQuery : ObjectQuery
{
    public WqlObjectQuery()
    {
    }

    public WqlObjectQuery(string query) : base(query)
    {
    }

    public override string QueryLanguage => Wql;

    public override object Clone() => new WqlObjectQuery(QueryString);
}

/// <summary>A question put together of its parts, or taken apart into them.</summary>
public partial class SelectQuery : WqlObjectQuery
{
    private string whole;

    public SelectQuery()
    {
    }

    public SelectQuery(string queryOrClassName) => QueryString = queryOrClassName;

    public SelectQuery(string className, string condition) : this(className, condition, null)
    {
    }

    public SelectQuery(string className, string condition, string[] selectedProperties)
    {
        (ClassName, Condition) = (className, condition ?? string.Empty);
        SelectedProperties.AddRange(selectedProperties ?? []);
    }

    public SelectQuery(bool isSchemaQuery, string condition) => throw Refusals.Of(nameof(SelectQuery));

    public string ClassName { get; set; } = string.Empty;

    public string Condition { get; set; } = string.Empty;

    public bool IsSchemaQuery { get => false; set => _ = value ? throw Refusals.Of("SelectQuery.IsSchemaQuery") : value; }

    public StringCollection SelectedProperties { get; set; } = [];

    public override string QueryString
    {
        get
        {
            BuildQuery();
            return whole;
        }
        set => ParseQuery(value);
    }

    protected internal void BuildQuery() =>
        whole = ClassName.Length == 0 ? string.Empty : $"select {(SelectedProperties is { Count: > 0 } named ? string.Join(",", named.Cast<string>()) : "*")} from {ClassName}{(string.IsNullOrEmpty(Condition) ? string.Empty : " where " + Condition)}";

    protected internal override void ParseQuery(string query)
    {
        query = (query ?? string.Empty).Trim();
        SelectedProperties = [];
        if (!query.Contains(' ', StringComparison.Ordinal))
        {
            (ClassName, Condition) = (query, string.Empty);
            return;
        }
        WqlSelect read = WqlSelect.Read(query);
        (ClassName, Condition) = (read.ClassName, read.Condition);
        SelectedProperties.AddRange(read.Properties);
    }

    public override object Clone() => new SelectQuery(ClassName, Condition, [.. SelectedProperties.Cast<string>()]);
}

/// <summary>A question for what happens. Nothing here watches for that, so its parts are kept and refused as it is asked.</summary>
public partial class WqlEventQuery : EventQuery
{
    public WqlEventQuery()
    {
    }

    public WqlEventQuery(string queryOrEventClassName) => QueryString = queryOrEventClassName;

    public WqlEventQuery(string eventClassName, string condition) => (EventClassName, Condition) = (eventClassName, condition);

    public WqlEventQuery(string eventClassName, TimeSpan withinInterval) => (EventClassName, WithinInterval) = (eventClassName, withinInterval);

    public WqlEventQuery(string eventClassName, TimeSpan withinInterval, string condition) => (EventClassName, WithinInterval, Condition) = (eventClassName, withinInterval, condition);

    public WqlEventQuery(string eventClassName, string condition, TimeSpan groupWithinInterval) => (EventClassName, Condition, GroupWithinInterval) = (eventClassName, condition, groupWithinInterval);

    public WqlEventQuery(string eventClassName, string condition, TimeSpan groupWithinInterval, string[] groupByPropertyList) : this(eventClassName, condition, groupWithinInterval) => GroupByPropertyList.AddRange(groupByPropertyList ?? []);

    public WqlEventQuery(string eventClassName, TimeSpan withinInterval, string condition, TimeSpan groupWithinInterval, string[] groupByPropertyList, string havingCondition) : this(eventClassName, condition, groupWithinInterval, groupByPropertyList) =>
        (WithinInterval, HavingCondition) = (withinInterval, havingCondition);

    public string Condition { get; set; } = string.Empty;

    public string EventClassName { get; set; } = string.Empty;

    public StringCollection GroupByPropertyList { get; set; } = [];

    public TimeSpan GroupWithinInterval { get; set; }

    public string HavingCondition { get; set; } = string.Empty;

    public TimeSpan WithinInterval { get; set; }

    public override string QueryLanguage => Wql;

    public override string QueryString { get; set; } = string.Empty;

    protected internal void BuildQuery()
    {
    }

    public override object Clone() => MemberwiseClone();
}
