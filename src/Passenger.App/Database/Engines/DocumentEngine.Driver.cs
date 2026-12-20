using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>What it is through its driver: its connection strings, how it opens and reads, and its SSL.</summary>
public abstract partial class DocumentEngine
{
    internal override StoreClient? Store => StoreClient.Documents;

    /// <summary>The driver its documents are read through, by <see cref="DocumentClient"/>; another needs a client of its own.</summary>
    public virtual DocumentDriver Driver => DocumentDriver.MongoDb;

    /// <summary>The field a document is found again by.</summary>
    public virtual string KeyField => "id";

    /// <summary>Whether a field is one the store writes itself, which takes no change.</summary>
    public virtual bool WritesField(string name) => false;

    public override Words? OpensTableAs => DatabaseWords.OpenDocuments;

    public override (Words, Words) ColumnsGroup => (DatabaseWords.FieldsGroup, DatabaseWords.NoFields);
}
