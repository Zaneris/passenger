using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>The schemas a database's tables, procedures and triggers are in: how a name finds its own, and the statements that make, empty and drop one.</summary>
internal sealed partial class Session
{
    /// <summary>The schemas every database has, by their numbers. In but the first there is nothing here.</summary>
    public static readonly IReadOnlyList<(string Name, long Id)> Systems = [(InSchema.Usual, 1), ("guest", 2), (Information, 3), ("sys", 4), ("db_owner", 16384), ("db_accessadmin", 16385), ("db_securityadmin", 16386), ("db_ddladmin", 16387),
        ("db_backupoperator", 16389), ("db_datareader", 16390), ("db_datawriter", 16391), ("db_denydatareader", 16392), ("db_denydatawriter", 16393)];

    private const string Information = "INFORMATION_SCHEMA";

    private static bool IsSystems(string schema) => Systems.Any(each => each.Id > 1 && Is(each.Name, schema));

    private static bool Is(string name, string other) => name.Equals(other, StringComparison.OrdinalIgnoreCase);

    /// <summary>The store's name for what a statement names, which is in dbo where no schema is said; null in a schema that isn't there.</summary>
    public string? Kept(SchemaObjectName name) => name.SchemaIdentifier is null or { Value: "" } ? name.BaseIdentifier.Value : Catalog.Schema(name.SchemaIdentifier.Value) is { } schema ? InSchema.Of(schema, name.BaseIdentifier.Value) : null;

    private Table? Known(SchemaObjectName name) => Kept(name) is { } kept ? Catalog.Find(kept) : null;

    /// <summary>The store's name for what a statement is to make.</summary>
    private string Placed(SchemaObjectName name) => Kept(name) ?? (name.SchemaIdentifier.Value is var schema && IsSystems(schema) && !Is(schema, "sys") && !Is(schema, Information) ? throw Binder.No(name) : throw NoSchema(schema));

    private static SqlFault NoSchema(string schema) => new(2760, $"The specified schema name \"{schema}\" either does not exist or you do not have permission to use it.");

    /// <summary>Everything in a schema by the store's names, each table's rules after it.</summary>
    private IEnumerable<string> Within(string schema) => Catalog.Tables.SelectMany(each => (IEnumerable<string>)[each.Name, .. Rules(each).Select(rule => InSchema.Of(each.Schema, rule))]).Concat(Catalog.Procedures).Concat(Catalog.Triggers.Select(each => each.Name))
        .Where(each => Is(InSchema.Schema(each), schema));

    /// <summary>The names of a table's keys, checks and defaults, which are its schema's as its own is.</summary>
    private static IEnumerable<string> Rules(Table table) => table.Keys.Where(each => each.Kind is not (KeyKind.Index or KeyKind.UniqueIndex)).Select(each => each.Name).Concat(table.Columns.Select(each => each.Called).OfType<string>());

    private Action Made(CreateSchemaStatement create)
    {
        string name = create.Name?.Value ?? throw Binder.No(create);
        if (create.StatementList?.Statements.Count > 0 || create.Owner is { } owner && !Is(owner.Value, InSchema.Usual))
        {
            throw Binder.No(create);
        }
        if (Is(name, InSchema.Usual) || IsSystems(name))
        {
            throw Unmade(NoSchema(name));
        }
        return Catalog.Schema(name) is null ? () => Catalog.KeepSchema(name) : throw Unmade(IsThere(name));

        static SqlFault Unmade(SqlFault why) => new(why) { Then = [new SqlFault(2759, "CREATE SCHEMA failed due to previous errors.")] };
    }

    private Action Dropped(DropSchemaStatement drop)
    {
        string name = drop.Schema.BaseIdentifier.Value;
        if (Is(name, InSchema.Usual) || IsSystems(name))
        {
            throw new SqlFault(15150, $"Cannot drop the schema '{name}'.");
        }
        if (Catalog.Schema(name) is not { } known)
        {
            return drop.IsIfExists ? () => { } : throw new SqlFault(NoneThere, $"Cannot drop the schema '{name}', because it does not exist or you do not have permission.");
        }
        return Within(known).FirstOrDefault() is { } inside ? throw new SqlFault(3729, $"Cannot drop schema '{name}' because it is being referenced by object '{InSchema.Bare(inside)}'.") : () => Catalog.ForgetSchema(known);
    }

    private const int NoneThere = 15151;

    /// <summary>Has a table, with all that is its own, or a procedure be in another schema.</summary>
    private Action Moved(AlterSchemaStatement alter)
    {
        if (alter.ObjectKind is not (SecurityObjectKind.NotSpecified or SecurityObjectKind.Object) || !IsHere(alter.ObjectName))
        {
            throw Binder.No(alter);
        }
        string to = Catalog.Schema(alter.Name.Value) ?? throw new SqlFault(NoneThere, $"Cannot alter the schema '{alter.Name.Value}', because it does not exist or you do not have permission."), bare = alter.ObjectName.BaseIdentifier.Value;
        string? from = Kept(alter.ObjectName);
        Table? table = from is null ? null : Catalog.Find(from);
        string? text = from is null ? null : Catalog.Procedure(from);
        if (table is null && text is null)
        {
            throw new SqlFault(NoneThere, $"Cannot find the object '{bare}', because it does not exist or you do not have permission.");
        }
        if (Is(InSchema.Schema(from!), to))
        {
            return () => { };
        }
        string now = InSchema.Of(to, table?.Bare ?? bare);
        IEnumerable<string> all = table is null ? [bare] : [table.Bare, .. Rules(table), .. Catalog.Triggers.Where(each => Is(each.Table, table.Name)).Select(each => InSchema.Bare(each.Name))];
        if (all.FirstOrDefault(each => IsNamed(InSchema.Of(to, each))) is { } taken)
        {
            throw new SqlFault(15530, $"The object with name \"{taken}\" already exists.");
        }
        return () =>
        {
            if (table is null)
            {
                Catalog.ForgetProcedure(from!);
                Catalog.Keep(now, text!);
                return;
            }
            List<string> triggers = [.. Catalog.Triggers.Where(each => Is(each.Table, table.Name)).Select(each => each.Name)];
            Renamed(table, now);
            triggers.ForEach(each => Catalog.RenameTrigger(each, InSchema.Of(to, InSchema.Bare(each))));
        };
    }
}
