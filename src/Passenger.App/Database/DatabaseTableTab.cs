using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App.Containers;
using Passenger.App.Tables;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Database;

/// <summary>A table's or view's rows among the editors, read a page at a time, sorted and filtered on the server. Its cells
/// written, rows added (in the empty row last) and rows deleted are held as changes not yet written, marked as a diff marks
/// its lines, until Submit writes them in one transaction or Revert drops them; Undo and Redo step through them meanwhile.
/// A value that doesn't fit its column is marked as an error is, and Submit goes to the first.
/// A row is found again by its primary key, so a table without one, or a connection marked read-only, takes no change.</summary>
public sealed class DatabaseTableTab : IDatabaseTab
{
    private static readonly int[] PageSizes = [50, DatabaseClient.PageSize, 250, 500, 1000];

    /// <summary>The page box's least width, the room of a page of three digits.</summary>
    private const double LeastPageBox = 50;

    private readonly DatabaseController owner;
    private readonly ActionWork work;
    private readonly DatabaseSource connection;
    private readonly Action<string> request;
    private readonly Func<Words, Words, Words, Task<bool>> ask;
    private readonly Action<Words> tell;
    private readonly Action<Words> refuse;
    private (string Column, bool Descending)? sort;
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? operation;
    private DatabaseSchema? schema;
    private DatabaseRows? rows;
    private int pageSize = DatabaseClient.PageSize;
    private long? total;
    private PendingTable? shown;
    private DatabaseFilter? filter;
    private PendingEdits edits = PendingEdits.None;
    private readonly Stack<PendingEdits> done = new();
    private readonly Stack<PendingEdits> undone = new();
    private int added;
    private Words said = DatabaseWords.LoadingTable;
    private CellGrid? grid;
    private bool disposed;

    /// <summary>Reads the first page with the filter as typed, keeping the applied one until the read succeeds.</summary>
    private Func<Task>? applyFilter;

    /// <summary>Gives the filter's field the keys, in the bar, or in its popup where the bar has no room for it.</summary>
    private Action? toFilter;

    /// <summary>Empties the bar's filter's value.</summary>
    private Action? filterCleared;

    /// <param name="request">Runs one of the window's actions, as its button asks.</param>
    /// <param name="ask">Asks the person a question (its title, words and the answer that goes on), true where they agree.</param>
    /// <param name="tell">Says in the status bar what something it did of itself came to (changes reverted).</param>
    /// <param name="refuse">Says why what the person asked of it was refused, as the window says every refusal.</param>
    public DatabaseTableTab(DatabaseController owner, ActionWork work, DatabaseSource connection, string database, DatabaseTable table,
        Action<string> request, Func<Words, Words, Words, Task<bool>> ask, Action<Words> tell, Action<Words> refuse)
    {
        this.tell = tell;
        this.refuse = refuse;
        this.owner = owner;
        this.work = work;
        this.connection = connection;
        this.request = request;
        this.ask = ask;
        Database = database;
        Table = table;
        Document = OpenDocument.OfDatabase(this, connection.Folder, "table");
        owner.Changed += OnOwnerChanged;
    }

    public OpenDocument Document { get; }

    /// <summary>The connection it reads, by id.</summary>
    public Guid Connection => connection.Id;
    public DatabaseTable Table { get; }
    public string Database { get; }
    public Words Title => DatabaseWords.Apart(ContainerSecrets.InSaid(Table.Name), Now.Named);

    public Words ShownAs => DatabaseWords.ShownAsTable;

    /// <summary>The page last read.</summary>
    public DatabaseRows? Rows => rows;

    /// <summary>What its database said of the page last read beside its rows (a Redis key's type and time to live), which its
    /// header line shows; null for nothing.</summary>
    public Words? Header => rows?.About;

    /// <summary>The page shown with the changes not yet written over it.</summary>
    public PendingTable? Shown => shown;

    /// <summary>The changes not yet written.</summary>
    public PendingEdits Edits => edits;

    /// <summary>Whether it shows a collection's documents rather than a table's rows.</summary>
    public bool HoldsDocuments => connection.Engine.HoldsDocuments;

    /// <summary>What a row is, as its bar and menus name it (<see cref="DatabaseNouns"/>).</summary>
    public string Noun => connection.Engine.RowNoun;

    /// <summary>How many rows (a collection's documents) its changes change, delete and add, said in a line.</summary>
    public Words EditsSaid => edits.Pending(Noun);

    /// <summary>Whether a read or a write of it is under way.</summary>
    public bool Reading => operation is not null;

    /// <summary>What the tab's work last came to (what was read or written, or why not), which the status bar told, or
    /// that it reads now.</summary>
    public Words Said => operation is null ? said : DatabaseWords.ReadingTable;

    /// <summary>Pending changes over the grid. A store without a page selector shows its range here too.</summary>
    public Words? Summary
    {
        get
        {
            if (rows is not { } page || SqlPages)
            {
                return edits.IsEmpty ? null : EditsSaid;
            }
            Words range = (page.More ? (Func<double, double, Words>)DatabaseWords.RowsShownMore : DatabaseWords.RowsShown)(
                page.Offset + (page.RowCount > 0 ? 1 : 0), page.Offset + page.RowCount);
            return edits.IsEmpty ? range : DatabaseWords.StatusWithChanges(range, EditsSaid);
        }
    }

    private bool SqlPages => connection.Engine.SpeaksSql;
    private long PageNumber => (rows?.Offset ?? 0) / pageSize + 1;
    private long PageCount => total is > 0 ? (total.Value - 1) / pageSize + 1 : 0;

    /// <summary>The connection as it stands now, its mark too, opening the tab's database.</summary>
    private DatabaseSource Now => (owner.Find(connection.Id) ?? connection).In(Database);

    public bool Matches(DatabaseSource chosen, string database, DatabaseTable table) => connection.Id == chosen.Id && Database == database && Table == table;
    private bool Valid => !disposed && owner.Find(connection.Id) is { } now && now.Kind == connection.Kind && now.ConnectionString == connection.ConnectionString
        && now.Tunnel?.Host == connection.Tunnel?.Host && now.Tunnel?.Port == connection.Tunnel?.Port;
    private event EventHandler? Changed;

    /// <summary>Why the table takes no change: its connection marked read-only, or no primary key to find a row again by.</summary>
    public Words? WhyNotEdited => Now.Mark == DatabaseMark.ReadOnly ? Refusals.ReadOnlyConnection(Now.Named)
        : !Now.Engine.EditsRows ? Refusals.NoRowEdits(Now.Engine.Title)
        : schema is not null && !schema.Columns.Any(c => c.Primary) ? Refusals.NoPrimaryKey(Table.ToString()) : null;

    /// <summary>Whether its connection is to stay as it is: changes wait to be written, or something runs on it.</summary>
    public bool HoldsConnection => !edits.IsEmpty || operation is not null;

    private Words? Busy => operation is not null || !Valid ? Refusals.DatabaseBusy : null;

    public Words? WhyNotSubmit => Busy ?? (edits.IsEmpty ? Refusals.NoPendingChanges : WhyNotEdited);
    public Words? WhyNotRevert => Busy ?? (edits.IsEmpty ? Refusals.NoPendingChanges : null);
    public Words? WhyNotAddRow => Busy ?? WhyNotEdited ?? (schema is { RowsFixed: true } ? Refusals.RowsFixed : shown is null ? Refusals.DatabaseBusy : null);
    public Words? WhyNotDeleteRows => Busy ?? WhyNotEdited ?? (schema is { RowsFixed: true } ? Refusals.RowsFixed : ChosenRows().Count == 0 ? Refusals.NoRowChosen : null);
    /// <summary>Why a file's rows may not be imported into the table: its connection marked read-only, or its columns not read yet.</summary>
    public Words? WhyNotImport => DatabaseController.WhyNotImport(Now) ?? (schema is null ? Refusals.DatabaseBusy : null);

    /// <summary>The table's columns as last read, null until they are.</summary>
    public DatabaseSchema? Schema => schema;

    /// <summary>The connection as it stands now, opening the tab's database.</summary>
    public DatabaseSource Source => Now;

    public Words? WhyNotStep(bool redo) => Busy ?? ((redo ? undone : done).Count == 0 ? redo ? Refusals.NoPendingRedo : Refusals.NoPendingUndo : null);

    private void OnOwnerChanged(object? sender, EventArgs e)
    {
        if (!Valid)
        {
            operation?.Cancel();
            said = DatabaseWords.ConnectionChanged;
        }
        Follow();
        Document.TitleChanged();
    }

    /// <summary>Why another page may not be read now: a document database's changes not written, which stand by the page's
    /// own fields, as another page of its documents may hold others in another order.</summary>
    private Words? WhyNotLeavePage => !edits.IsEmpty && Now.Engine.HoldsDocuments ? Refusals.DocumentChangesPending : null;

    /// <summary>Why the rows may not be read again now (Read Again, a filter applied or cleared), each greying its action.</summary>
    public Words? WhyNotRead => Busy ?? WhyNotLeavePage;

    public Words? WhyNotPrevious => WhyNotRead ?? (rows?.Offset > 0 ? null : Refusals.NoPreviousPage);

    public Words? WhyNotNext => WhyNotRead ?? (rows?.More == true ? null : Refusals.NoNextPage);

    private Words? WhyNotSqlPage => !SqlPages ? Refusals.NotSql(connection.Engine.Title) : rows is null ? Refusals.DatabaseBusy : WhyNotRead;

    public Words? WhyNotFirst => WhyNotSqlPage ?? WhyNotPrevious;

    public Words? WhyNotCount => WhyNotSqlPage;

    public Words? WhyNotLast => WhyNotSqlPage ?? (total is null ? Refusals.CountRowsFirst : PageNumber >= PageCount ? Refusals.NoNextPage : null);

    public Words? WhyNotStop => operation is null ? Refusals.DatabaseNotReading : null;

    public Words? WhyNotFilter => WhyNotRead ?? (applyFilter is null ? Refusals.DatabaseBusy : null);

    /// <summary>The page shown read again, as filtered and sorted.</summary>
    public void ReadAgain() => IdeErrors.Observe(ReadAgainAsync());

    public void FirstPage() => IdeErrors.Observe(LoadAsync(0, filter));

    public void PreviousPage() => IdeErrors.Observe(LoadAsync(Math.Max(0, (rows?.Offset ?? 0) - pageSize), filter));

    public void NextPage() => IdeErrors.Observe(LoadAsync((rows?.Offset ?? 0) + pageSize, filter));

    public void LastPage()
    {
        if (WhyNotLast is null)
        {
            IdeErrors.Observe(LoadAsync((PageCount - 1) * pageSize, filter));
        }
    }

    /// <summary>Reads the page of that number, one past the last refused and the page shown kept.</summary>
    private void GoToPage(long number)
    {
        if (number < 1 || number > long.MaxValue / pageSize || total is not null && number > PageCount)
        {
            Say(Refusals.InvalidTablePage);
            return;
        }
        IdeErrors.Observe(LoadAsync((number - 1) * pageSize, filter));
    }

    public void CountRows()
    {
        if (WhyNotCount is not null || schema is not { } read || rows is not { } page)
        {
            return;
        }
        IdeErrors.Observe(RunAsync(AppActions.DatabaseTableCount, DatabaseWords.CountingRows(Table.ToString()), async cancel =>
        {
            DatabaseSource source = Now;
            DatabaseFilter? applied = filter;
            long count = await BackgroundWork.Run(() => DatabaseClient.CountAsync(source, read, applied, cancel), cancel);
            cancel.ThrowIfCancellationRequested();
            // A change on the server can put the displayed range past the end of the new count.
            if (!Fits(page, count))
            {
                page = await FetchAsync(source, read, page.Offset, pageSize, applied, sort, refresh: true, cancel);
                cancel.ThrowIfCancellationRequested();
                Show(page);
            }
            total = Fits(page, count) ? count : null;
            said = DatabaseWords.RowsCount(count);
        }));
    }

    private static bool Fits(DatabaseRows page, long count) =>
        page.More ? count > page.Offset + page.RowCount : count == page.Offset + page.RowCount;

    /// <summary>Stops the read or write under way.</summary>
    public void Stop() => operation?.Cancel();

    /// <summary>The first page read again through the bar's filter, none where it asks for rows holding nothing.</summary>
    public void ApplyFilter()
    {
        if (WhyNotRead is null && applyFilter is { } apply)
        {
            IdeErrors.Observe(apply());
        }
    }

    /// <summary>The filter's field given the keys, as Find's keys ask, its text chosen.</summary>
    public void ToFilter() => toFilter?.Invoke();

    /// <summary>The bar's filter emptied and the first page read again with none.</summary>
    public void ClearFilter()
    {
        filterCleared?.Invoke();
        IdeErrors.Observe(LoadAsync(0, null, pageSize, refresh: true));
    }

    /// <summary>Reads a page of the table, filtered and sorted as asked; refused where its changes may not leave the page shown.</summary>
    public Task LoadAsync(long offset = 0, DatabaseFilter? next = null) => LoadAsync(offset, next, pageSize);

    private Task LoadAsync(long offset, DatabaseFilter? next, int size, bool refresh = false)
    {
        if (WhyNotLeavePage is { } why)
        {
            Say(why);
            return Task.CompletedTask;
        }
        return Read(offset, next, size, refresh);
    }

    private Task<bool> Read(long offset, DatabaseFilter? next, int size, bool refresh) => RunAsync(AppActions.DatabaseOpenTable, DatabaseWords.ReadingTableNamed(Table.ToString()), async cancel =>
    {
        DatabaseSource source = Now;
        DatabaseSchema read = schema ?? await BackgroundWork.Run(() => DatabaseClient.SchemaAsync(source, Table, cancel), cancel);
        (string Column, bool Descending)? order = sort;
        DatabaseRows page = await FetchAsync(source, read, offset, size, next, order, refresh, cancel);
        cancel.ThrowIfCancellationRequested();
        long end = page.Offset + page.RowCount;
        if (refresh || next != filter || total is { } counted && !Fits(page, counted))
        {
            total = null;
        }
        if (SqlPages && offset > 0 && page.RowCount == 0 && !refresh)
        {
            throw new RefusedException(Refusals.InvalidTablePage);
        }
        schema = read;
        pageSize = size;
        Show(page);
        filter = next;
        said = (page.More ? (Func<Words, double, double, Words>)DatabaseWords.TablePageMore : DatabaseWords.TablePage)(Table.ToString(), page.Offset + (page.RowCount > 0 ? 1 : 0), end);
    });

    /// <summary>A refresh or a submission may find that the last page disappeared. A jump past the end, on the
    /// other hand, leaves the current page visible.</summary>
    private static Task<DatabaseRows> FetchAsync(DatabaseSource source, DatabaseSchema schema, long offset, int size, DatabaseFilter? filter,
        (string Column, bool Descending)? sort, bool refresh, CancellationToken cancel) => BackgroundWork.Run(async () =>
    {
        DatabaseRows page = await DatabaseClient.PageAsync(source, schema, offset, size, cancel, filter, sort);
        return refresh && offset > 0 && page.RowCount == 0 && source.Engine.SpeaksSql
            ? await DatabaseClient.PageAsync(source, schema, 0, size, cancel, filter, sort) : page;
    }, cancel);

    /// <summary>Reads the page shown again, as its filter and sort read it.</summary>
    public Task ReadAgainAsync() => LoadAsync(rows?.Offset ?? 0, filter, pageSize, refresh: true);

    /// <summary>The filter its rows are read through, in words, its value's secrets masked; null for none.</summary>
    private Words? FilterSaid => filter switch
    {
        null => null,
        { Operator: DatabaseFilters.Sql } => Words.Verbatim(ContainerSecrets.InSaid(filter.Value)),
        { Operator: DatabaseFilters.IsNull } => DatabaseWords.FilterIsNull(filter.Column),
        { Operator: DatabaseFilters.IsNotNull } => DatabaseWords.FilterIsNotNull(filter.Column),
        { Operator: DatabaseFilters.EqualTo } => DatabaseWords.FilterEquals(filter.Column, ContainerSecrets.InSaid(filter.Value)),
        _ => DatabaseWords.FilterHolds(filter.Column, ContainerSecrets.InSaid(filter.Value)),
    };

    /// <summary>The rows an export of the tab writes, every one of its table's as its filter and sort read them; null until
    /// its columns are read, and where its connection opens another database since.</summary>
    public ExportSource? Exported()
    {
        if (schema is not { } read || !Valid)
        {
            return null;
        }
        DatabaseSource source = Now;
        (string sql, List<(string Name, object? Value)> parameters) = DatabaseClient.Selecting(source, read, filter, sort);
        Words said = (FilterSaid, sort) switch
        {
            (null, null) => DatabaseWords.ExportsTable(Table.ToString(), source.Named),
            (null, { Descending: false } by) => DatabaseWords.ExportsTableSorted(Table.ToString(), by.Column, source.Named),
            (null, { } by) => DatabaseWords.ExportsTableSortedDescending(Table.ToString(), by.Column, source.Named),
            ({ } filtered, null) => DatabaseWords.ExportsFiltered(Table.ToString(), filtered, source.Named),
            ({ } filtered, { Descending: false } by) => DatabaseWords.ExportsFilteredSorted(Table.ToString(), filtered, by.Column, source.Named),
            ({ } filtered, { } by) => DatabaseWords.ExportsFilteredSortedDescending(Table.ToString(), filtered, by.Column, source.Named),
        };
        return new ExportSource(source, Table.ToString(), new InsertTarget(source.Kind, DatabaseClient.Full(source, Table)))
        {
            Sql = sql,
            Parameters = parameters,
            Said = said,
        };
    }

    /// <summary>The first value written that doesn't fit its column: its cell, null where that is on another page, and why with
    /// its place, and how many there are; null where all fit.</summary>
    private ((int Row, int Column)? Cell, Words Why, int Count)? FirstUnfit(PendingEdits writing)
    {
        if (shown is not { } table || writing.Unfit(table.Fits) is not { Count: > 0 } unfit)
        {
            return null;
        }
        (int Row, int Column)? cell = table.FirstUnfit();
        Words why = cell is { } at ? Refusals.UnfitAt(table.RowNumber(at.Row), table.WhyUnfit(at.Row, at.Column)!)
            : unfit[0].Key is { } key ? Refusals.UnfitAtKey(key.ToString(), unfit[0].Why) : unfit[0].Why;
        return (cell, why, unfit.Count);
    }

    /// <summary>Writes the changes in one transaction, then reads the page again, asking first on a connection marked production.
    /// A value that doesn't fit its column stops it there, gone to and told, as its database would refuse it; one that would
    /// keep it asks the person first.</summary>
    public async Task SubmitAsync()
    {
        UiThread.Check();
        if (WhyNotSubmit is { } why)
        {
            Say(why);
            return;
        }
        DatabaseSource source = Now;
        PendingEdits writing = edits;
        if (FirstUnfit(writing) is { } unfit && !(source.Engine.KeepsUnfitValues
            && await ask(DatabaseWords.UnfitTitle, DatabaseWords.SubmitUnfitAsked(unfit.Count, unfit.Why, source.Engine.Title), DatabaseWords.SubmitAnyway)))
        {
            if (unfit.Cell is { } cell)
            {
                grid?.Focus();
                grid?.Choose(cell, cell);
            }
            ActionWork.Tell(false, unfit.Why);
            Say(unfit.Why);
            return;
        }
        if (source.Mark == DatabaseMark.Production && !await ask(DatabaseWords.SubmitToProduction,
            DatabaseWords.SubmitToProductionAsked(source.Named, writing.Counted(Noun), Table.ToString()), DatabaseWords.Submit))
        {
            return;
        }
        DatabaseSchema read = schema!;
        DatabaseRows page = rows!;
        await RunAsync(AppActions.DatabaseSubmit, DatabaseWords.WritingTo(Table.ToString()), async cancel =>
        {
            if (!ReferenceEquals(writing, edits))
            {
                return;
            }
            try
            {
                await BackgroundWork.Run(() => DatabaseClient.SubmitAsync(source, read, page, writing, cancel), cancel);
            }
            catch (PartlyWritten partly)
            {
                // Those written are the database's now: the rest wait on the page as it was read, none written twice.
                edits = partly.Left;
                done.Clear();
                undone.Clear();
                said = DatabaseWords.PartlyWritten(partly.Why, writing.Besides(partly.Left, Noun), partly.Left.Pending(Noun));
                Show(page);
                return;
            }
            edits = PendingEdits.None;
            total = null;
            done.Clear();
            undone.Clear();
            Words written = writing.Written(Noun);
            said = DatabaseWords.Written(written);
            (string Column, bool Descending)? order = sort;
            try
            {
                Show(await FetchAsync(source, read, page.Offset, pageSize, filter, order, refresh: true, cancel));
            }
            catch (Exception unread) when (unread is OperationCanceledException || Fails(unread))
            {
                // The changes are the database's: they stay said written, the page as it was read until read again.
                bool stopped = cancel.IsCancellationRequested;
                Words why = stopped ? DatabaseWords.Stopped : DatabaseController.Failure(unread, source);
                said = stopped ? DatabaseWords.WrittenNotReadAgain(written) : DatabaseWords.WrittenNotRead(written, why);
                if (!stopped)
                {
                    IdeErrors.Write($"Database table read after its changes were written failed: {why.English}");
                }
                Show(page);
            }
        });
    }

    /// <summary>Drops the changes not yet written, as a step Undo takes back.</summary>
    public void Revert()
    {
        if (WhyNotRevert is { } why)
        {
            Say(why);
            return;
        }
        said = DatabaseWords.ChangesReverted;
        tell(said);
        Edit(PendingEdits.None);
    }

    /// <summary>Drops the changes not yet written for good, as the tab closes without them.</summary>
    public void Discard()
    {
        edits = PendingEdits.None;
        done.Clear();
        undone.Clear();
        Follow();
        owner.TakeFile();
    }

    /// <summary>Takes back the last change not yet written, or makes again the last taken back.</summary>
    public void Step(bool redo)
    {
        if (WhyNotStep(redo) is { } why)
        {
            Say(why);
            return;
        }
        (redo ? done : undone).Push(edits);
        edits = (redo ? undone : done).Pop();
        Follow();
        owner.TakeFile();
    }

    /// <summary>Chooses the empty row's first cell that may be written and opens it for writing.</summary>
    public void AddRow()
    {
        if (WhyNotAddRow is { } why || grid is null || shown is null)
        {
            Say(WhyNotAddRow ?? Refusals.DatabaseBusy);
            return;
        }
        int row = shown.RowCount - 1;
        int column = Enumerable.Range(0, shown.ColumnCount).FirstOrDefault(c => shown.IsEditable(row, c));
        grid.Focus();
        grid.Choose((row, column), (row, column));
        grid.BeginWriting();
    }

    /// <summary>Deletes the rows chosen, as changes not yet written.</summary>
    public void DeleteRows()
    {
        if (WhyNotDeleteRows is { } why)
        {
            Say(why);
            return;
        }
        Delete(ChosenRows());
    }

    /// <summary>The rows chosen in the grid that a delete takes: rows read with a key and rows added.</summary>
    private List<int> ChosenRows()
    {
        if (grid is null || shown is null || !ReferenceEquals(grid.Table, shown))
        {
            return [];
        }
        (int top, _, int bottom, _) = grid.Chosen;
        return [.. Enumerable.Range(top, Math.Max(0, bottom - top + 1)).Where(r => r < shown.RowCount && !shown.IsNewRow(r) && (shown.AddedAt(r) is not null || shown.KeyOf(r) is not null))];
    }

    private void Delete(IReadOnlyList<int> chosen)
    {
        if (shown is null || chosen.Count == 0)
        {
            return;
        }
        PendingTable table = shown;
        Edit(edits.Delete([.. chosen.Where(table.IsRead).Select(r => (table.KeyOf(r)!, table.Page.Rows[r]))],
            [.. chosen.Select(table.AddedAt).OfType<AddedRow>().Select(a => a.Id)]));
    }

    private void Write(CellWrite write)
    {
        if (WhyNotEdited is { } refused)
        {
            Say(refused);
            return;
        }
        if (write.Table is not PendingTable table || !ReferenceEquals(table, shown) || write.Rows is not [int row])
        {
            return;
        }
        string? text;
        if (write.Clears)
        {
            text = table.Fits[write.Column].Cleared;
            if (table.Fits[write.Column].WhyNot(text) is { } neither)
            {
                Say(Refusals.UnfitAt(table.RowNumber(row), neither));
                return;
            }
        }
        // The box held the cell as shown, a secret in it masked: what the masks hid goes back where they still stand.
        else if (ContainerSecrets.Unmasked(table.Whole(row, write.Column), write.Text) is { } unmasked)
        {
            text = unmasked == "NULL" ? null : unmasked;
        }
        else
        {
            Say(Refusals.MaskedPartChanged);
            return;
        }
        if (table.IsNewRow(row))
        {
            Edit(edits.WriteAdded(++added, write.Column, text));
        }
        else if (table.AddedAt(row) is { } addedRow)
        {
            Edit(edits.WriteAdded(addedRow.Id, write.Column, text));
        }
        else if (table.KeyOf(row) is { } key)
        {
            object?[] read = table.Page.Rows[row];
            // A field the document lacks is written whatever is written in it, NULL adding it as null.
            Edit(edits.Write(key, read, write.Column, text, read[write.Column] is not AbsentField && text == (read[write.Column] is null ? null : table.Page.Text(row, write.Column))));
        }
        bool toldBefore = unfitTold;
        unfitTold = table.WhyUnfit(row, write.Column) is not null;
        if (unfitTold || toldBefore)
        {
            said = table.WhyUnfit(row, write.Column) is { } why ? Refusals.UnfitAt(table.RowNumber(row), why) : EditsSaid;
            tell(said);
        }
    }

    /// <summary>Whether the status bar was last told a value written doesn't fit, which the next that does takes back.</summary>
    private bool unfitTold;

    /// <summary>A change made, a step Undo takes back.</summary>
    private void Edit(PendingEdits next)
    {
        if (next == edits)
        {
            return;
        }
        done.Push(edits);
        undone.Clear();
        edits = next;
        Follow();
        owner.TakeFile();
    }

    /// <summary>Says why what the person asked was refused, as the window says every refusal.</summary>
    private void Say(Words why)
    {
        said = why;
        refuse(why);
        Follow();
    }

    /// <summary>A page read, shown with the changes over it.</summary>
    private void Show(DatabaseRows page)
    {
        rows = page;
        shown = new PendingTable(page, edits, editable: WhyNotEdited is null)
        {
            Noun = Noun,
            Fits = [.. page.Columns.Select(FitOf)],
        };

        ColumnFit FitOf(string name)
        {
            DatabaseColumn? column = page.Schema?.Columns.FirstOrDefault(c => c.Name == name);
            return new ColumnFit(connection.Kind, name, column?.Type ?? string.Empty, nullable: column?.Nullable != false);
        }
    }

    private void Follow()
    {
        if (shown is not null)
        {
            shown.Edits = edits;
            shown.Editable = WhyNotEdited is null;
        }
        Document.PendingChanged();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Whether an exception is a database's or its driver's way to fail at work on a table.</summary>
    private static bool Fails(Exception error) => error is System.Data.Common.DbException or InvalidOperationException or ArgumentException or FormatException
        or OverflowException or InvalidCastException or IOException or TimeoutException;

    private async Task<bool> RunAsync(string action, Words stage, Func<CancellationToken, Task> run)
    {
        UiThread.Check();
        // Another tab's read goes first, as one is under way at a time.
        while (action == AppActions.DatabaseOpenTable && Valid && operation is null && work.Of(action) is { } before)
        {
            await before.Ended;
        }
        if (!Valid || operation is not null || work.Begin(action, stage) is not { } started)
        {
            return false;
        }
        using Working working = started;
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, working.Stopping);
        operation = stop;
        Follow();
        try
        {
            await owner.HoldAsync(Now);
            await run(stop.Token);
            working.Tell(true, said);
            return true;
        }
        catch (OperationCanceledException)
        {
            said = DatabaseWords.TableOperationCancelled;
            working.Tell(false, said);
        }
        catch (System.Data.Common.DbException) when (stop.IsCancellationRequested)
        {
            said = DatabaseWords.TableOperationCancelled;
            working.Tell(false, said);
        }
        catch (Exception error) when (Fails(error))
        {
            said = DatabaseController.Failure(error, connection);
            IdeErrors.Write($"Database table operation failed: {said.English}");
            working.Tell(false, said);
        }
        finally
        {
            operation = null;
            Follow();
            owner.TakeFile();
        }
        return false;
    }

    /// <summary>The tab's view: its rows' grid, filter, toolbar and summary, each button made and named on lines of its own,
    /// alike only in shape, each a different action's, so kept apart.</summary>
    public Control Make()
    {
        CellGrid cells = new() { Name = "DatabaseTabResults" };
        ShownWords.SetName(cells, Title);
        grid = cells;
        ToolDropDown columns = new() { Name = "DatabaseFilterColumn", [ShownWords.NameProperty] = DatabaseWords.FilterColumnName, [ShownWords.TipProperty] = DatabaseWords.FilterColumnName };
        ComboBoxItem[] comparisons = [.. new[] { (DatabaseFilters.Contains, DatabaseWords.FilterContains), (DatabaseFilters.EqualTo, DatabaseWords.FilterEqualsChoice),
            (DatabaseFilters.IsNull, DatabaseWords.FilterIsNullChoice), (DatabaseFilters.IsNotNull, DatabaseWords.FilterIsNotNullChoice) }
            .Select(c => new ComboBoxItem { [ShownWords.ContentProperty] = c.Item2, Tag = c.Item1 })];
        ToolDropDown comparison = new()
        {
            Name = "DatabaseFilterOperator", ItemsSource = comparisons,
            [ShownWords.NameProperty] = DatabaseWords.FilterComparisonName, [ShownWords.TipProperty] = DatabaseWords.FilterComparisonName,
        };
        comparison.SelectedItem = comparisons.FirstOrDefault(c => Equals(c.Tag, filter?.Operator)) ?? comparisons[0];
        TextBox value = SearchBox.Of(DatabaseWords.FilterValue, DatabaseWords.FilterValueName);
        value.Name = "DatabaseFilterValue";
        bool withSql = filter?.Operator == DatabaseFilters.Sql;
        value.Text = withSql ? string.Empty : filter?.Value ?? string.Empty;
        ToolDropDown mode = new()
        {
            Name = "DatabaseFilterMode", ItemsSource = DropDown.Choices([DatabaseWords.FilterSimple, DatabaseWords.FilterSql]),
            [ShownWords.NameProperty] = DatabaseWords.FilterMode, [ShownWords.TipProperty] = DatabaseWords.FilterMode,
            SelectedIndex = withSql ? 1 : 0,
        };
        TableFilterFields inputs = new(columns, comparison, value, connection.Kind, () => schema?.Columns ?? []);
        TextBox sql = inputs.Sql;
        sql.Text = withSql ? filter!.Value : string.Empty;
        TextBlock filterError = new WrappingWords
        {
            Name = "DatabaseFilterError", IsVisible = false, Classes = { StyleClasses.Error }, Margin = new Thickness(Gaps.Normal, Gaps.Tight),
        };
        TextBlock summary = MutedText.Summary();
        summary.Name = "DatabaseTabSummary";
        Banner marked = new() { Name = "DatabaseTabMark" };
        MarkNotice markGone = new(owner, "DatabaseTabMarkGone");
        TextBlock header = MutedText.Wrapped(string.Empty);
        header.Name = "DatabaseTabHeader";
        header.Margin = new Thickness(Gaps.Normal, Gaps.Tight);
        Button apply = ToolButtons.Of(AppActions.DatabaseTableFilter, IconKeys.Filter, ActionTitles.DatabaseTableFilter, request);
        apply.Name = "DatabaseApplyFilter";
        Button clear = ToolButtons.Of(AppActions.DatabaseTableClearFilter, IconKeys.Close, ActionTitles.DatabaseTableClearFilter, request);
        clear.Name = "DatabaseClearFilter";
        Button refresh = ToolButtons.Of(AppActions.DatabaseTableReadAgain, IconKeys.Rerun, ActionTitles.DatabaseTableReadAgain, request);
        refresh.Name = "DatabaseReadAgain";
        Button previous = ToolButtons.Of(AppActions.DatabaseTablePreviousPage, IconKeys.PreviousPage, ActionTitles.DatabaseTablePreviousPage, request);
        previous.Name = "DatabasePreviousPage";
        Button next = ToolButtons.Of(AppActions.DatabaseTableNextPage, IconKeys.NextPage, ActionTitles.DatabaseTableNextPage, request);
        next.Name = "DatabaseNextPage";
        Button cancel = ToolButtons.Of(AppActions.DatabaseTableStop, IconKeys.Stop, ActionTitles.DatabaseTableStop, request);
        cancel.Name = "DatabaseTableCancel";
        Button add = ToolButtons.Of(AppActions.DatabaseAddRow, IconKeys.Add, ActionTitles.DatabaseAddNamedRow(Noun), request);
        Button delete = ToolButtons.Of(AppActions.DatabaseDeleteRows, IconKeys.Clear, ActionTitles.DatabaseDeleteNamedRows(Noun), request);
        Button submit = ToolButtons.Of(AppActions.DatabaseSubmit, IconKeys.Commit, ActionTitles.DatabaseSubmit, request);
        Button revert = ToolButtons.Of(AppActions.DatabaseRevert, IconKeys.Rollback, ActionTitles.DatabaseRevert, request);
        Button export = ToolButtons.Of(AppActions.DatabaseExport, IconKeys.Export, ActionTitles.DatabaseExport, request);
        add.Name = "DatabaseAddRow";
        delete.Name = "DatabaseDeleteRows";
        submit.Name = "DatabaseSubmit";
        revert.Name = "DatabaseRevert";
        export.Name = "DatabaseExport";
        value.KeyDown += ApplyOnEnter;
        sql.KeyDown += ApplyOnEnter;
        void ApplyOnEnter(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                request(AppActions.DatabaseTableFilter);
                e.Handled = true;
            }
        }
        cells.CellWritten += (_, write) => Write(write);
        cells.RowsDeleted += (_, write) => Delete([.. write.Rows]);
        cells.WriteRefused += (_, why) => Say(WhyNotEdited ?? why ?? Refusals.CellNotWritten);
        cells.SortRequested += (_, wanted) =>
        {
            if (WhyNotLeavePage is { } why)
            {
                Say(why);
                return;
            }
            sort = wanted is { } by && rows is { } read ? (read.Columns[by.Column], by.Descending) : null;
            IdeErrors.Observe(LoadAsync(0, filter));
        };
        Button more = ToolButtons.Of(IconKeys.More, DatabaseWords.MoreTableActions);
        more.Name = "DatabaseTableMore";
        Action? paintPages = null;
        Action filterFromMenu;
        // The filter's fields move together, so a column chooser never stands alone, into a popup once the bar lets them go.
        ShrinkingRow.SetKeepsWidth(mode, true);
        ShrinkingRow chosen = new() { Spacing = Gaps.Tight, Children = { inputs } };
        if (SqlPages)
        {
            chosen.Children.Insert(0, mode);
        }
        ShrinkingRow.SetKeepsWidth(apply, true);
        ShrinkingRow.SetKeepsWidth(clear, true);
        ShrinkingRow fields = new() { Spacing = Gaps.Tight, Children = { chosen, apply, clear } };
        Panel slot = new() { Name = "DatabaseFilterPlace", Children = { fields } };
        ShrinkingRow.SetHandsBack(slot, true);
        // In the fields' place where they have no room, pressed while a filter is in force.
        ToggleButton filterButton = ToolButtons.Toggle(IconKeys.Filter, DatabaseWords.ApplyFilterAsked);
        filterButton.Name = "DatabaseFilterButton";
        ShrinkingRow.SetStandsInFor(filterButton, slot);
        ShrinkingRow.SetKeepsWidth(filterButton, true);
        Control rowsRule = ToolBars.Rule();
        Control filterRule = ToolBars.Rule();
        ShrinkingRow.SetGoesWith(rowsRule, add);
        ShrinkingRow.SetGoesWith(filterRule, slot);
        foreach (Control whole in (Control[])[cancel, submit, revert])
        {
            ShrinkingRow.SetKeepsWidth(whole, true);
        }
        // The bar gives way from its end back: pager's ends, page size, count, filter's fields, rows' tools, Submit and Revert, Stop, Read Again.
        ShrinkingRow bar = new() { Name = "DatabaseTableBar", Margin = new Thickness(Gaps.Normal, Gaps.Hair), Spacing = Gaps.Small, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        Control[] steps = SqlPages ? Array.Empty<Control>() : new Control[] { previous, next };
        Control[] pager = SqlPages ? Paging(previous, next, out paintPages) : Array.Empty<Control>();
        foreach (Control part in (Control[])[refresh, .. steps, cancel, submit, revert, add, delete, export, slot])
        {
            ShrinkingRow.SetGoesWhole(part, true);
        }
        foreach (Control part in (Control[])[refresh, .. steps, cancel, submit, revert, rowsRule, add, delete, export, filterRule, slot, filterButton, more, .. pager])
        {
            bar.Children.Add(part);
        }
        Border frame = new() { Classes = { StyleClasses.Popup }, Padding = PopupFrame.Inset, Width = SqlPages ? PopupFrame.Wide : PopupFrame.Medium };
        PopupFrame.HoldKeys(frame);
        Popup filterPopup = new() { Child = frame, PlacementTarget = filterButton, Placement = PlacementMode.BottomEdgeAlignedLeft, IsLightDismissEnabled = true };
        Button applyAsked = PopupFrame.Action(SharedWords.Apply, () => request(AppActions.DatabaseTableFilter));
        Button clearAsked = PopupFrame.Action(DatabaseWords.ClearFilter, () => request(AppActions.DatabaseTableClearFilter));
        ShrinkingRow asked = new() { Spacing = Gaps.Tight, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, Children = { applyAsked, clearAsked } };
        ShrinkingRow inPopup = new() { Spacing = Gaps.Tight, Children = { asked } };
        TextBlock popupError = new WrappingWords { IsVisible = false, Classes = { StyleClasses.Error } };
        frame.Child = new StackPanel { Spacing = Gaps.Small, Children = { inPopup, popupError } };
        IInputElement? keyedBefore = null;
        applyFilter = async () =>
        {
            DatabaseFilter? next;
            if (withSql)
            {
                string text = (sql.Text ?? string.Empty).Trim();
                next = text.Length == 0 ? null : new DatabaseFilter(string.Empty, text, DatabaseFilters.Sql);
            }
            else if (columns.SelectedItem is string column && comparison.SelectedItem is ComboBoxItem { Tag: string op })
            {
                string text = value.Text ?? string.Empty;
                next = op == DatabaseFilters.Contains && text.Length == 0 ? null : new DatabaseFilter(column, text, op);
            }
            else
            {
                return;
            }
            HideError();
            if (await Read(0, next, pageSize, refresh: true))
            {
                // The person goes on in the rows, unless they went elsewhere as the rows were read: the popup's greyed field hands the keys back by itself.
                bool went = TopLevel.GetTopLevel(cells)?.FocusManager?.GetFocusedElement() is Visual keyed and not TopLevel
                    && keyed != keyedBefore && !bar.IsVisualAncestorOf(keyed) && !frame.IsVisualAncestorOf(keyed);
                filterPopup.IsOpen = false;
                if (!went)
                {
                    cells.Focus();
                }
            }
            else if (Said != DatabaseWords.TableOperationCancelled)
            {
                TextBlock error = filterPopup.IsOpen ? popupError : filterError;
                ShownWords.Set(error, TextBlock.TextProperty, Said);
                error.IsVisible = true;
                (withSql ? sql : value).Focus();
            }
        };
        filterCleared = () =>
        {
            HideError();
            value.Text = sql.Text = string.Empty;
            filterPopup.IsOpen = false;
        };
        void HideError() => filterError.IsVisible = popupError.IsVisible = false;
        TypedText.Hear(sql, HideError);
        TypedText.Hear(value, HideError);
        inputs.ShowSql(withSql);
        mode.SelectionChanged += (_, _) =>
        {
            HideError();
            withSql = mode.SelectedIndex == 1;
            inputs.ShowSql(withSql);
            (withSql ? sql : value).Focus();
        };
        frame.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                filterPopup.IsOpen = false;
                e.Handled = true;
            }
        };
        filterPopup.Opened += (_, _) =>
        {
            // Both modes get the room left beside the popup's actions.
            inPopup.Measure(Size.Infinity);
            double room = frame.Width - frame.Padding.Left - frame.Padding.Right - frame.BorderThickness.Left - frame.BorderThickness.Right;
            inputs.Width = Math.Max(ShrinkingRow.GetLeast(inputs), inputs.DesiredSize.Width + room - inPopup.DesiredSize.Width);
            Avalonia.Threading.Dispatcher.UIThread.Post(() => KeysRule.GiveAsItOpens(frame), Avalonia.Threading.DispatcherPriority.Loaded);
        };
        filterPopup.Closed += (_, _) =>
        {
            inPopup.Children.Remove(chosen);
            fields.Children.Insert(0, chosen);
            fields.IsVisible = true;
            inputs.Width = double.NaN;
            slot.Width = double.NaN;
            ShrinkingRow.SetKeepsWidth(slot, false);
        };
        filterFromMenu = () =>
        {
            if (ShrinkingRow.HasGone(slot))
            {
                OpenFilter();
            }
            else
            {
                request(AppActions.DatabaseTableFilter);
            }
        };
        filterButton.Click += (_, _) =>
        {
            // A click toggles the button itself; what it shows is whether a filter is in force.
            filterButton.IsChecked = filter is not null;
            OpenFilter();
        };
        toFilter = () =>
        {
            if (ShrinkingRow.HasGone(slot))
            {
                OpenFilter();
            }
            SearchBox.TakeKeys(withSql ? sql : value);
        };
        void OpenFilter()
        {
            if (filterPopup.IsOpen)
            {
                return;
            }
            keyedBefore = TopLevel.GetTopLevel(cells)?.FocusManager?.GetFocusedElement();
            // The same fields, so what was chosen stays; the slot, last measured in no room, keeps wanting its whole, so the button stays.
            slot.Measure(Size.Infinity);
            slot.Width = slot.DesiredSize.Width;
            ShrinkingRow.SetKeepsWidth(slot, true);
            fields.IsVisible = false;
            fields.Children.Remove(chosen);
            inPopup.Children.Insert(0, chosen);
            filterPopup.IsOpen = true;
            (withSql ? sql : value).Focus();
        }
        more.Click += (_, _) => MoreMenu().ShowAt(more);
        // Before its first page, what the tab's work came to in the grid's place: that it reads, or why it could not.
        GridPlace place = new(cells) { Name = "DatabaseTabPlace" };
        Control body = place;
        if (connection.Engine.HoldsDocuments)
        {
            // A collection's documents: the grid of their fields, and the chosen one whole beside it.
            DocumentTree tree = new() { Name = "DatabaseTabDocument" };
            void FollowChoice() => tree.Show(shown is { } now && now.IsRead(cells.Caret.Row) && cells.Caret.Row < now.Page.Documents.Length
                ? now.Page.Documents[cells.Caret.Row] : null);
            cells.CaretMoved += (_, _) => FollowChoice();
            cells.TableChanged += (_, _) => FollowChoice();
            body = new PaneSplit(place, tree, "3*,1,2*");
        }
        // A filter in force said where the changes waiting are, its × clearing it.
        FilterChip chip = new(ActionTitles.DatabaseTableClearFilter) { Name = "DatabaseTabFilter", Margin = new Thickness(0, 0, Gaps.Small, 0), [DockPanel.DockProperty] = Dock.Left };
        chip.Cleared += (_, _) => request(AppActions.DatabaseTableClearFilter);
        DockPanel said = new() { Margin = summary.Margin, Children = { chip, summary } };
        summary.Margin = default;
        DockPanel page = TablePage.Of(body, TablePage.Bar(bar), filterError, header, marked, markGone.Banner, said);
        page.Children.Insert(0, filterPopup);
        EventHandler following = (_, _) => Paint();
        page.AttachedToVisualTree += (_, _) =>
        {
            Changed += following;
            Paint();
        };
        page.DetachedFromVisualTree += (_, _) => Changed -= following;
        Paint();
        return page;

        // Every part of the bar as an item, so what a narrow bar lets go of is still a click away.
        MenuFlyout MoreMenu()
        {
            MenuFlyout menu = new() { Placement = Avalonia.Controls.PlacementMode.BottomEdgeAlignedRight };
            // Where its rows read in SQL, its first and last pages, its count and its page size, in the pager's order.
            Control[] before = SqlPages
                ? new Control[] { ListMenus.Keyed(ActionTitles.DatabaseTableFirstPage, AppActions.DatabaseTableFirstPage, () => request(AppActions.DatabaseTableFirstPage), WhyNotFirst) }
                : [];
            Control[] after = SqlPages
                ? new Control[]
                {
                    ListMenus.Keyed(ActionTitles.DatabaseTableLastPage, AppActions.DatabaseTableLastPage, () => request(AppActions.DatabaseTableLastPage), WhyNotLast),
                    ListMenus.Keyed(ActionTitles.DatabaseTableCount, AppActions.DatabaseTableCount, () => request(AppActions.DatabaseTableCount), WhyNotCount),
                    ListMenus.Sub(DatabaseWords.RowsPerPage, PageSizes.Select(size => ListMenus.Toggle(DatabaseWords.PerPage(size), size == pageSize, _ => ResizePage(size), WhyNotRead))),
                }
                : [];
            foreach (Control item in (Control[])
            [
                ListMenus.Keyed(ActionTitles.DatabaseTableReadAgain, AppActions.DatabaseTableReadAgain, () => request(AppActions.DatabaseTableReadAgain), WhyNotRead),
                .. before,
                ListMenus.Keyed(ActionTitles.DatabaseTablePreviousPage, AppActions.DatabaseTablePreviousPage, () => request(AppActions.DatabaseTablePreviousPage), WhyNotPrevious),
                ListMenus.Keyed(ActionTitles.DatabaseTableNextPage, AppActions.DatabaseTableNextPage, () => request(AppActions.DatabaseTableNextPage), WhyNotNext),
                .. after,
                ListMenus.Keyed(ActionTitles.DatabaseTableStop, AppActions.DatabaseTableStop, () => request(AppActions.DatabaseTableStop), WhyNotStop),
                ListMenus.Keyed(ActionTitles.DatabaseExport, AppActions.DatabaseExport, () => request(AppActions.DatabaseExport), schema is null ? Refusals.DatabaseBusy : null),
                ListMenus.Keyed(ActionTitles.DatabaseImport, AppActions.DatabaseImport, () => request(AppActions.DatabaseImport), WhyNotImport),
                new Separator(),
                ListMenus.Keyed(ActionTitles.DatabaseAddNamedRow(Noun), AppActions.DatabaseAddRow, () => request(AppActions.DatabaseAddRow), WhyNotAddRow),
                ListMenus.Keyed(ActionTitles.DatabaseDeleteNamedRows(Noun), AppActions.DatabaseDeleteRows, () => request(AppActions.DatabaseDeleteRows), WhyNotDeleteRows),
                ListMenus.Keyed(ActionTitles.DatabaseSubmit, AppActions.DatabaseSubmit, () => request(AppActions.DatabaseSubmit), WhyNotSubmit),
                ListMenus.Keyed(ActionTitles.DatabaseRevert, AppActions.DatabaseRevert, () => request(AppActions.DatabaseRevert), WhyNotRevert),
                new Separator(),
                ListMenus.Keyed(ShrinkingRow.HasGone(slot) ? DatabaseWords.ApplyFilterAsked : ActionTitles.DatabaseTableFilter, AppActions.DatabaseTableFilter, filterFromMenu, WhyNotFilter),
                ListMenus.Keyed(ActionTitles.DatabaseTableClearFilter, AppActions.DatabaseTableClearFilter, () => request(AppActions.DatabaseTableClearFilter), WhyNotFilter),
            ])
            {
                menu.Items.Add(item);
            }
            return menu;
        }

        void Paint()
        {
            bool idle = operation is null && Valid;
            if (!Valid)
            {
                filterPopup.IsOpen = false;
            }
            string? chosen = columns.SelectedItem as string ?? filter?.Column;
            columns.ItemsSource = schema?.Columns.Select(c => c.Name).ToArray() ?? [];
            columns.SelectedItem = chosen is not null && schema?.Columns.Any(c => c.Name == chosen) == true ? chosen : schema?.Columns.FirstOrDefault()?.Name;
            foreach (Control control in new Control[] { mode, columns, comparison, value, sql, applyAsked, clearAsked, cells })
            {
                control.IsEnabled = idle;
            }
            ToolButtons.Grey(refresh, WhyNotRead, ActionTips.Of(refresh));
            ToolButtons.Grey(previous, WhyNotPrevious, ActionTips.Of(previous));
            ToolButtons.Grey(next, WhyNotNext, ActionTips.Of(next));
            ToolButtons.Grey(cancel, WhyNotStop, ActionTips.Of(cancel));
            ToolButtons.Grey(apply, WhyNotFilter, ActionTips.Of(apply));
            ToolButtons.Grey(clear, WhyNotFilter, ActionTips.Of(clear));
            ToolButtons.Grey(filterButton, WhyNotFilter, DatabaseWords.ApplyFilterAsked);
            filterButton.IsChecked = filter is not null;
            ToolButtons.Grey(add, WhyNotAddRow, ActionTips.Of(add));
            ToolButtons.Grey(delete, Busy ?? WhyNotEdited, ActionTips.Of(delete));
            ToolButtons.Grey(submit, WhyNotSubmit, ActionTips.Of(submit));
            ToolButtons.Grey(revert, WhyNotRevert, ActionTips.Of(revert));
            cells.Table = shown;
            place.Show(shown is not null, Said);
            DatabaseSource now = Now;
            marked.Say(now.Mark switch
            {
                DatabaseMark.Production => DatabaseWords.ProductionTable(now.Named),
                DatabaseMark.ReadOnly => Refusals.ReadOnlyConnection(now.Named),
                _ => null,
            });
            markGone.Show(now);
            MutedText.Say(summary, Summary);
            chip.Words = FilterSaid;
            said.IsVisible = chip.IsVisible || summary.IsVisible;
            // Submit and Revert stay on the bar while changes wait, going last of all while none does.
            if (ShrinkingRow.GetGoesWhole(submit) != edits.IsEmpty)
            {
                ShrinkingRow.SetGoesWhole(submit, edits.IsEmpty);
                ShrinkingRow.SetGoesWhole(revert, edits.IsEmpty);
                bar.InvalidateMeasure();
            }
            paintPages?.Invoke();
            ShownWords.Set(header, TextBlock.TextProperty, Header is { } read ? Containers.ContainerSecrets.InSaid(read) : Words.Verbatim(string.Empty));
            header.IsVisible = Header is not null;
        }
    }

    private void ResizePage(int size)
    {
        if (size != pageSize && rows is { } page && WhyNotRead is null)
        {
            // Keep the first visible row in the new page.
            IdeErrors.Observe(LoadAsync(page.Offset / size * size, filter, size));
        }
    }

    /// <summary>The pager's parts, which stand at the bar's end: Count rows, the page size, and the pages, the first and the
    /// last going first, then the page size and Count rows, each still in More.</summary>
    private Control[] Paging(Button previous, Button next, out Action paint)
    {
        Button first = ToolButtons.Of(AppActions.DatabaseTableFirstPage, IconKeys.FirstPage, ActionTitles.DatabaseTableFirstPage, request);
        first.Name = "DatabaseFirstPage";
        Button last = ToolButtons.Of(AppActions.DatabaseTableLastPage, IconKeys.LastPage, ActionTitles.DatabaseTableLastPage, request);
        last.Name = "DatabaseLastPage";
        Button count = new() { Name = "DatabaseCountRows", Classes = { StyleClasses.Link, StyleClasses.Caption }, Margin = new Thickness(0, 0, Gaps.Tight, 0) };
        ActionTips.Set(count, AppActions.DatabaseTableCount, ActionTitles.DatabaseTableCount);
        ActionButtons.Mark(count, AppActions.DatabaseTableCount);
        count.Click += (_, _) => request(AppActions.DatabaseTableCount);
        ToolDropDown sizes = new()
        {
            Name = "DatabasePageSize", ItemsSource = DropDown.Choices(PageSizes.Select(size => DatabaseWords.PerPage(size))),
            [ShownWords.NameProperty] = DatabaseWords.PageSize,
        };
        sizes.SelectionChanged += (_, _) =>
        {
            if (sizes.SelectedIndex >= 0)
            {
                ResizePage(PageSizes[sizes.SelectedIndex]);
            }
        };
        NumericUpDown number = NumberBoxes.Counting(new NumericUpDown
        {
            Name = "DatabasePageNumber", Minimum = 1, ClipValueToMinMax = true, ShowButtonSpinner = false, AllowSpin = false, Width = LeastPageBox, MinWidth = 0,
            TextAlignment = Avalonia.Media.TextAlignment.Center,
            [ShownWords.NameProperty] = DatabaseWords.GoToPage, [ShownWords.TipProperty] = DatabaseWords.GoToPage,
        });
        // The page shown and the most there are, set here alone, so a value the person gave is told from them.
        bool showing = false;
        void ShowPage(bool anew = false)
        {
            showing = true;
            number.Maximum = total is null ? long.MaxValue / pageSize : Math.Max(1, PageCount);
            if (anew)
            {
                number.Value = null;
            }
            if (number.Value != PageNumber)
            {
                number.Value = PageNumber;
            }
            showing = false;
        }
        number.ValueChanged += (_, e) =>
        {
            if (!showing && e.NewValue is { } asked && asked != PageNumber)
            {
                GoToPage(decimal.ToInt64(decimal.Truncate(asked)));
            }
        };
        number.GotFocus += (_, e) => (e.Source as TextBox)?.SelectAll();
        number.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                // Nothing, or the page shown once kept to the bounds, reads as the page shown again.
                if (number.Value is not { } asked || asked == PageNumber)
                {
                    ShowPage(anew: true);
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                ShowPage(anew: true);
                grid?.Focus();
                e.Handled = true;
            }
        };
        TextBlock pages = MutedText.Of(Words.Verbatim(string.Empty));
        pages.Name = "DatabasePageCount";
        pages.Margin = new Thickness(Gaps.Hair, 0);
        Control[] parts = [count, sizes, first, previous, number, pages, next, last];
        ShrinkingRow.SetAtEnd(count, true);
        ShrinkingRow.SetGoesWhole(count, true);
        ShrinkingRow.SetGoesWhole(sizes, true);
        ShrinkingRow.SetGoesWhole(last, true);
        ShrinkingRow.SetGoesWith(first, last);
        ShrinkingRow.SetKeepsWidth(previous, true);
        ShrinkingRow.SetKeepsWidth(next, true);
        ShrinkingRow.SetKeepsWidth(pages, true);
        string? fitted = null;
        paint = () =>
        {
            foreach (Control part in parts)
            {
                part.IsVisible = rows is not null && (part != pages || PageCount > 0);
            }
            ShownWords.Set(count, ContentControl.ContentProperty, total is { } matched ? DatabaseWords.RowsCount(matched) : DatabaseWords.CountRows);
            ShownWords.Set(pages, TextBlock.TextProperty, PageCount > 0 ? DatabaseWords.PageTotal(PageCount) : null);
            // While Submit and Revert stay, how many pages there are gives them its room.
            ShrinkingRow.SetGoesWhole(pages, !edits.IsEmpty);
            // As wide as the most pages there are, or the page shown while they are uncounted, written in its own font.
            string widest = Math.Max(PageNumber, PageCount).ToString(number.FormatString, number.NumberFormat);
            if (widest != fitted)
            {
                fitted = widest;
                using Avalonia.Media.TextFormatting.TextLayout laid = new(widest, new Avalonia.Media.Typeface(Avalonia.Controls.Documents.TextElement.GetFontFamily(number),
                    Avalonia.Controls.Documents.TextElement.GetFontStyle(number), Avalonia.Controls.Documents.TextElement.GetFontWeight(number)),
                    Avalonia.Controls.Documents.TextElement.GetFontSize(number), null);
                number.Width = Math.Max(LeastPageBox, Math.Ceiling(laid.Width) + number.Padding.Left + number.Padding.Right + number.BorderThickness.Left + number.BorderThickness.Right);
            }
            if (!Reading)
            {
                sizes.SelectedIndex = Array.IndexOf(PageSizes, pageSize);
            }
            ShowPage();
            ToolButtons.Grey(number, WhyNotRead);
            ToolButtons.Grey(sizes, WhyNotRead);
            ToolButtons.Grey(first, WhyNotFirst, ActionTips.Of(first));
            ToolButtons.Grey(last, WhyNotLast, ActionTips.Of(last));
            ToolButtons.Grey(count, WhyNotCount, ActionTips.Of(count));
        };
        return parts;
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        lifetime.Cancel();
        owner.Changed -= OnOwnerChanged;
    }
}
