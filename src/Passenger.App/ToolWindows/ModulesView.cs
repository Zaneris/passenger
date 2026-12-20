using Avalonia.Automation;
using Avalonia.Controls;
using Passenger.App.Debugging;
using Passenger.App.Tables;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>The Modules window: the modules the chosen debug session's program has loaded, in the order they loaded, each
/// with its version, whether its symbols are loaded (its own, or decompiled), Just My Code's verdict and its file, its tip
/// saying where its symbols came from, whether the runtime compiles it optimized and where its image lies, its rows the
/// table grid's (<see cref="CellGrid.Under"/>). Its titles sort, its filter narrows (Find's keys); a session whose debugger
/// tells of no modules says why in their place.</summary>
public sealed class ModulesView : DockPanel
{
    /// <summary>The columns' widths: the name's and the path's share what the version's, symbols' and verdict's leave.</summary>
    private const string Columns = "2*,96,96,80,3*";

    private readonly CellGrid grid;
    private readonly EmptyState placeholder;
    private readonly TextBox filter = SearchBox.Finding(ToolWindowWords.FilterModules);
    private readonly ColumnTitles titles;
    private readonly Panel table;
    private DebugSession? session;
    private bool listing;

    /// <summary>The column the rows are ordered by (none: the order they loaded in), and whether the last comes first.</summary>
    private (int? Column, bool Descending) order;

    public ModulesView()
    {
        TypedText.Hear(filter, List);
        Children.Add(ToolBars.Filter(filter));
        titles = ColumnTitles.Of(Columns, [ToolWindowWords.NameColumn, ToolWindowWords.VersionColumn, ToolWindowWords.SymbolsColumn, ToolWindowWords.UserCodeColumn,
            ToolWindowWords.PathColumn], ColumnTitles.OverList).Sorting(Sort);
        grid = CellGrid.Under(titles);
        ShownWords.Set(grid, AutomationProperties.NameProperty, ToolWindowTitles.Modules);
        ListFilter.Over(filter, grid);
        grid.RowMenu = () => Chosen is not [_, ..] chosen ? [] :
        [
            ListMenus.Item(SharedWords.CopyName, () => IdeErrors.Observe(ClipboardText.CopyAsync(this, Lines(chosen.Select(m => m.Name))))),
            ListMenus.Item(SharedWords.CopyPath, () => IdeErrors.Observe(ClipboardText.CopyAsync(this, Lines(chosen.Select(m => m.Path).OfType<string>()))),
                chosen.All(m => m.Path is null) ? Refusals.ModuleUnplaced : null),
        ];
        placeholder = new EmptyState();
        table = new DockPanel { Children = { titles, grid } };
        Children.Add(new Panel { Children = { table, placeholder } });
        List();
    }

    /// <summary>The rows listed, as the filter and the order leave them.</summary>
    public IReadOnlyList<DapModule> Rows => (grid.Table as ListedTable<DapModule>)?.Items ?? [];

    /// <summary>The grid the rows are drawn in.</summary>
    public CellGrid Grid => grid;

    /// <summary>The modules of the rows chosen, first to last; none while no row is.</summary>
    private IReadOnlyList<DapModule> Chosen => [.. grid.ChosenRows.Where(row => row < Rows.Count).Select(row => Rows[row])];

    /// <summary>The chosen modules' names or paths as Copy writes them, a line each.</summary>
    private static string Lines(IEnumerable<string> each) => string.Join(Environment.NewLine, each);

    /// <summary>What the window says in place of rows; null while it lists some.</summary>
    public string? Said => placeholder.IsVisible ? placeholder.Text : null;

    /// <summary>The filter's words.</summary>
    public string Filter
    {
        get => filter.Text ?? string.Empty;
        set => filter.Text = value;
    }

    /// <summary>Lists a session's modules from now on, as they load and unload; none while nothing is debugged.</summary>
    public void Show(DebugSession? shown)
    {
        UiThread.Check();
        if (session == shown)
        {
            return;
        }
        if (session is not null)
        {
            session.ModulesChanged -= OnModulesChanged;
        }
        session = shown;
        if (session is not null)
        {
            session.ModulesChanged += OnModulesChanged;
        }
        List();
    }

    /// <summary>Orders the rows by a column, as its title's click does: again by the same one the other way.</summary>
    public void Sort(int column)
    {
        order = (column, order.Column == column && !order.Descending);
        List();
    }

    /// <summary>A run of modules loading is listed once, after the last of the run the window's thread hears.</summary>
    private void OnModulesChanged(object? sender, EventArgs e)
    {
        if (!listing)
        {
            listing = true;
            UiThread.Post(() =>
            {
                listing = false;
                List();
            });
        }
    }

    /// <summary>The modules the filter leaves, in the order chosen, the row chosen kept chosen.</summary>
    private void List()
    {
        string[] words = Filter.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        IReadOnlyList<DapModule> all = session?.Modules ?? [];
        IEnumerable<DapModule> fitting = all.Where(m => words.All(w => m.Name.Contains(w, StringComparison.OrdinalIgnoreCase)
            || m.Path?.Contains(w, StringComparison.OrdinalIgnoreCase) == true));
        List<DapModule> rows = [.. order.Column is int column ? Ordered(fitting, column) : order.Descending ? fitting.Reverse() : fitting];
        // The row chosen stays chosen by its module's id.
        grid.Table = new ListedTable<DapModule>(Cells, rows, Tip, module => module.Id);
        placeholder.Say(session is null ? ToolWindowWords.ModulesShownHere
            : session.ModulesUnlisted ?? (all.Count == 0 ? ToolWindowWords.NoModuleYet : ToolWindowWords.NoModuleFits));
        placeholder.IsVisible = rows.Count == 0;
        table.IsVisible = rows.Count > 0;
    }

    /// <summary>The modules in a column's order, by what it shows: a name or a path as written, a version by its numbers, and
    /// the words of symbols and Just My Code as the person's language sorts them.</summary>
    private IEnumerable<DapModule> Ordered(IEnumerable<DapModule> modules, int column)
    {
        Func<DapModule, string> key = column switch
        {
            1 => m => m.Version ?? string.Empty,
            2 => m => SymbolsWords(m)?.Shown ?? string.Empty,
            3 => m => UserCodeWords(m).Shown,
            4 => m => m.Path ?? string.Empty,
            _ => m => m.Name,
        };
        IComparer<string> comparer = column switch
        {
            1 => VersionOrder.Instance,
            2 or 3 => Collation.Shown,
            4 => PathNames.Comparer,
            _ => StringComparer.OrdinalIgnoreCase,
        };
        return order.Descending ? modules.OrderByDescending(key, comparer) : modules.OrderBy(key, comparer);
    }

    /// <summary>Just My Code's verdict on a module in a word, as its row says it.</summary>
    private static Words UserCodeWords(DapModule module) => module.IsUserCode == true ? ToolWindowWords.Yes : ToolWindowWords.No;

    /// <summary>A module's symbols as its row says them, the debugger's own words where they are none of these.</summary>
    private static Words? SymbolsWords(DapModule module) => module.SymbolStatus switch
    {
        null => null,
        DapSymbolStatus.Loaded => ToolWindowWords.SymbolsLoaded,
        DapSymbolStatus.Decompiled => ToolWindowWords.SymbolsDecompiled,
        DapSymbolStatus.None => ToolWindowWords.SymbolsNotLoaded,
        { } other => Words.Verbatim(other),
    };

    /// <summary>A module's tip: its file, where its symbols came from, how the runtime compiles it and where its image lies.</summary>
    private static Words Tip(DapModule module)
    {
        Words symbols = module.SymbolStatus == DapSymbolStatus.Decompiled ? ToolWindowWords.SymbolsDecompiledTip : ToolWindowWords.SymbolsLoadedTip;
        Words?[] lines =
        [
            module.Path is { } file ? Words.Verbatim(file) : module.IsDynamic == true ? ToolWindowWords.DynamicModule(module.Name) : Words.Verbatim(module.Name),
            module.SymbolStatus == DapSymbolStatus.None ? ToolWindowWords.NoSymbolsTip
                : module.SymbolFilePath is not { } from ? symbols
                : Path.IsPathRooted(from) ? ToolWindowWords.SymbolsFrom(symbols, from) : ToolWindowWords.SymbolsBy(symbols, from),
            module.IsUserCode == true ? ToolWindowWords.UserCodeTip : ToolWindowWords.NotUserCodeTip,
            module.IsOptimized == true ? ToolWindowWords.OptimizedTip : ToolWindowWords.UnoptimizedTip,
            module.AddressRange is { } address ? ToolWindowWords.LoadedAt(address) : null,
        ];
        return lines.OfType<Words>().Aggregate(ToolWindowWords.LinesApart);
    }

    /// <summary>A module's cells: its name, version, symbols, verdict and path, each cut short where the window is narrow, its
    /// path muted, its symbols where none are loaded and its verdict where it is no user code.</summary>
    private static readonly TableColumn<DapModule>[] Cells =
    [
        new(ToolWindowWords.NameColumn, module => module.Name),
        new(ToolWindowWords.VersionColumn, module => module.Version ?? string.Empty),
        new(ToolWindowWords.SymbolsColumn, module => SymbolsWords(module)?.Shown ?? string.Empty, Muted: module => module.SymbolStatus == DapSymbolStatus.None),
        new(ToolWindowWords.UserCodeColumn, module => UserCodeWords(module).Shown, Muted: module => module.IsUserCode != true),
        new(ToolWindowWords.PathColumn, module => module.Path ?? string.Empty, Muted: _ => true),
    ];
}
