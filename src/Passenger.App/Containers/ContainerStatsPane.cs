using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Passenger.App.Charts;
using Passenger.App.Tables;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Containers;

/// <summary>One reading of <c>docker stats</c> for a container: CPU and memory as percentages, and memory, network and disk
/// in the engine's own words.</summary>
public sealed record ContainerStatsSample(string Name, double Cpu, double MemoryPercent, string Memory, string Network, string Disk, string Processes)
{
    /// <param name="names">The containers' names by the ids they were asked by (Docker's Container is the id asked, WSL
    /// Containers' ID).</param>
    internal static ContainerStatsSample? Read(JsonElement row, IReadOnlyDictionary<string, string>? names = null)
    {
        string? name = (JsonMembers.Scalar(row, "Container") ?? JsonMembers.Scalar(row, "ID")) is { } asked && names?.GetValueOrDefault(asked) is { } known
            ? known : JsonMembers.Scalar(row, "Name")?.TrimStart('/');
        if (name is null)
        {
            return null;
        }
        return new ContainerStatsSample(name, Percent(JsonMembers.Scalar(row, "CPUPerc")), Percent(JsonMembers.Scalar(row, "MemPerc")),
            JsonMembers.Scalar(row, "MemUsage") ?? string.Empty, JsonMembers.Scalar(row, "NetIO") ?? string.Empty,
            JsonMembers.Scalar(row, "BlockIO") ?? string.Empty, JsonMembers.Scalar(row, "PIDs") ?? string.Empty);
    }

    private static double Percent(string? said) =>
        double.TryParse(said?.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : 0;
}

/// <summary>A container's or a project's CPU, memory, network and disk over time, from <c>docker stats --format json</c>,
/// streamed only while the tab is shown: a table of a row a container with its latest numbers under their titles, the
/// project's sum first, and the CPU and memory of the last minutes drawn under them. A stream that ends while shown says why in their place, from what the
/// CLI said on its standard error, which is read as it comes so a CLI that says much never stalls the numbers.</summary>
public sealed class ContainerStatsPane : DockPanel
{
    /// <summary>A reading of Podman's own stats as one line of Docker's JSON.</summary>
    private const string PodmanLine =
        """{"Name":"{{.Name}}","CPUPerc":"{{.CPUPerc}}","MemPerc":"{{.MemPerc}}","MemUsage":"{{.MemUsage}}","NetIO":"{{.NetIO}}","BlockIO":"{{.BlockIO}}","PIDs":"{{.PIDS}}"}""";

    /// <summary>How many readings the lines keep: about two minutes of the engine's one a second or so.</summary>
    private const int Kept = 120;

    /// <summary>The columns' widths: a container's name and its memory, network and disk in the engine's words share what
    /// its CPU's and processes' numbers leave, each of those as wide as its title or the widest number the stream has read,
    /// a thousand percent on a machine of many processors (the grid's fitted columns).</summary>
    private const string Columns = "2*,0,2*,2*,2*,0";

    /// <summary>A line's cells: its name, CPU, memory, network, disk and processes, the numbers at their columns' right.</summary>
    private static readonly TableColumn<StatsLine>[] Cells =
    [
        new(ContainerWords.StatsContainer, line => line.Name),
        new(ContainerWords.StatsCpu, line => line.Cpu, Number: true),
        new(ContainerWords.StatsMemory, line => line.Memory),
        new(ContainerWords.StatsNetwork, line => line.Network),
        new(ContainerWords.StatsDisk, line => line.Disk),
        new(ContainerWords.StatsProcesses, line => line.Processes, Number: true),
    ];

    /// <summary>What the sum's line stands for, beside the containers' names.</summary>
    private static readonly object SumKey = new();

    private readonly Func<ContainerEngine> engine;
    /// <summary>The titles over the lines, the engine's words a cell's tight room apart, as they are long and the pane narrow;
    /// the grid holds a list's room at the table's ends and between CPU's numbers and Memory's words.</summary>
    private readonly ColumnTitles titles = ColumnTitles.Of(Columns, [.. Cells.Select(c => c.Title)], ColumnTitles.OverList, Gaps.Tight, numbersAt: at => Cells[at].Number)
        .Fitting(_ => { });
    private readonly CellGrid table;
    private readonly Panel tablePlace;
    private readonly Sparkline cpu;
    private readonly Sparkline memory;
    private readonly EmptyState waiting = new(ContainerWords.WaitingForReading);
    private readonly Dictionary<string, ContainerStatsSample> latest = new(StringComparer.Ordinal);
    private Process? streaming;

    /// <summary>Each stream asked for and each stop counted, so a start that lands after either is let go; and whether the
    /// last asked for is still starting.</summary>
    private int streams;
    private bool forking;
    private readonly HashSet<string> sinceLast = new(StringComparer.Ordinal);
    private string? key;

    /// <summary>A line of the table: a container's latest reading, or the sum of every container's (<see cref="StatsLine.Sum"/>).</summary>
    private sealed record StatsLine(string Name, string Cpu, string Memory, string Network, string Disk, string Processes, bool Sum = false);

    public ContainerStatsPane(Func<ContainerEngine> engine)
    {
        this.engine = engine;
        table = CellGrid.Under(titles);
        // The two lines side by side share their axis's column, so one moment stands at one place in each frame.
        AxisColumn axis = new();
        cpu = new Sparkline(Kept, fromZero: true, fromRight: false, TokenKeys.Link) { Unit = Share, AxisUnit = Bound, Column = axis };
        memory = new Sparkline(Kept, fromZero: true, fromRight: false, TokenKeys.Test_Passed) { Unit = Share, AxisUnit = Bound, Column = axis };
        ShownWords.Set(table, AutomationProperties.NameProperty, ContainerWords.StatsTable);
        // The charts' titles a row of their own, so the frames start level, its edges those of the table's words above.
        double side = ColumnTitles.RowWordsInset;
        Grid charts = new() { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,*"), Height = 72,
            Margin = new Thickness(side, 0, side, Gaps.Normal), [DockProperty] = Dock.Bottom };
        Chart(charts, ContainerWords.CpuChart, cpu, 0);
        Chart(charts, ContainerWords.MemoryChart, memory, 1);
        Children.Add(charts);
        tablePlace = new DockPanel { Children = { titles, table }, IsVisible = false };
        Children.Add(new Panel { Children = { tablePlace, waiting } });
        // Its lines' words and numbers, which a stopped container's no reading would write again.
        ShownWords.Follow(this, () =>
        {
            if (latest.Count > 0)
            {
                Lay();
            }
        });
    }

    /// <summary>The grid the lines are drawn in.</summary>
    public CellGrid Table => table;

    /// <summary>The latest reading of each container shown.</summary>
    public IReadOnlyList<ContainerStatsSample> Latest => [.. latest.Values];

    /// <summary>What the pane says in place of the numbers (waiting for the first reading, why the stream ended), or null
    /// while it shows them.</summary>
    public string? Said => waiting.IsVisible ? waiting.Text : null;

    /// <summary>How many readings the lines hold.</summary>
    public int Readings => cpu.Count;

    /// <summary>Streams a row's containers' stats, or nothing; the same row again leaves its stream as it is.</summary>
    public void Show(ContainerRow? row)
    {
        UiThread.Check();
        string[] running = row is null ? [] : [.. row.Containers.Where(c => c.IsRunning).Select(c => c.Id)];
        string? next = running.Length == 0 ? null : string.Join(',', running);
        if (next == key && (next is null || forking || streaming is { } stream && DotnetProcesses.Runs(stream)))
        {
            return;
        }
        Stop();
        key = next;
        waiting.Say(row is null ? Words.Verbatim(string.Empty) : running.Length == 0 ? Refusals.NotRunning(row.Name) : ContainerWords.WaitingForReading);
        waiting.IsVisible = true;
        if (next is null)
        {
            return;
        }
        // Each reading named by the container it was asked of: Docker's CLI on Podman's socket cuts a name's first letter.
        Dictionary<string, string> names = row!.Containers.Where(c => c.IsRunning).ToDictionary(c => c.Id, c => c.Name, StringComparer.Ordinal);
        ContainerEngine asked = engine();
        ProcessStartInfo Asked()
        {
            // Podman's own stats writes its JSON over several lines, under its own names: a line of Docker's names asked of it.
            ProcessStartInfo start = asked.Command(["stats", "--format", asked.Known is { PodmanCli: true } ? PodmanLine : "json", .. running]);
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            return start;
        }
        ProcessStartInfo start;
        try
        {
            start = Asked();
        }
        catch (FileNotFoundException failed)
        {
            waiting.Text = failed.Message;
            return;
        }
        // WSL Containers' stats answers once, where Docker's and Podman's stream.
        IdeErrors.Observe(StreamAsync(start, names, ++streams, asked.Known is { IsWslc: true } ? Asked : null));
    }

    /// <summary>How long a stats that answers once is let be before it is asked again: docker's stream's time between readings.</summary>
    private static readonly TimeSpan AskedAgain = TimeSpan.FromSeconds(1);

    /// <summary>Starts a stream, its fork off the window's thread (#441); one let go of as it started (another row chosen,
    /// the tab left) is ended as it comes. One that answers once and ends well is started <paramref name="again"/>.</summary>
    private async Task StreamAsync(ProcessStartInfo start, Dictionary<string, string> names, int stream, Func<ProcessStartInfo>? again = null)
    {
        Process process;
        forking = true;
        try
        {
            process = await ChildProcesses.StartAsync(start);
        }
        catch (Exception failed) when (ChildFailures.Of(failed))
        {
            if (stream == streams)
            {
                forking = false;
                waiting.Text = failed.Message;
            }
            return;
        }
        if (stream != streams)
        {
            ChildProcesses.Kill(process);
            process.Dispose();
            return;
        }
        forking = false;
        streaming = process;
        // Not background work: it streams for as long as the tab is shown, which no screenshot or settling test waits for.
        IdeErrors.Observe(BackgroundWork.Unheld(async () =>
        {
            try
            {
                string? last = null;
                Task errors = ChildProcesses.Hear(process, errors: line =>
                {
                    if (line.Trim() is { Length: > 0 } said)
                    {
                        last = said;
                    }
                });
                await ChildProcesses.Hear(process, line =>
                {
                    ContainerStatsSample[] read = [.. ContainerEngine.JsonLines(line).Select(r => ContainerStatsSample.Read(r, names)).OfType<ContainerStatsSample>()];
                    if (read.Length > 0)
                    {
                        UiThread.Post(() => Take(process, read));
                    }
                });
                await process.WaitForExitAsync();
                if (again is not null && process.ExitCode == 0)
                {
                    await Task.Delay(AskedAgain);
                    UiThread.Post(() => AskAgain(process, names, stream, again));
                    return;
                }
                // What it said last, unless something it left holds its errors open.
                string? said = await Task.WhenAny(errors, Task.Delay(TimeSpan.FromSeconds(2))) == errors ? last : null;
                Words why = said is null ? ContainerWords.StatsEndedWith(ExitCodes.Words(process.ExitCode)) : ContainerWords.StatsEnded(Words.Verbatim(ContainerSecrets.InSaid(said)));
                UiThread.Post(() => Ended(process, why));
            }
            catch (Exception ended) when (ended is IOException or ObjectDisposedException or InvalidOperationException)
            {
                // Stopped meanwhile, its process let go of.
            }
        }));
    }

    /// <summary>A stats that answers once asked again, while what it answered is still the pane's.</summary>
    private void AskAgain(Process from, Dictionary<string, string> names, int stream, Func<ProcessStartInfo> again)
    {
        if (streaming != from || stream != streams)
        {
            return;
        }
        ProcessStartInfo start;
        try
        {
            start = again();
        }
        catch (FileNotFoundException failed)
        {
            Ended(from, RefusedException.Of(failed));
            return;
        }
        streaming = null;
        from.Dispose();
        IdeErrors.Observe(StreamAsync(start, names, stream, again));
    }

    /// <summary>The stream ended while still the pane's: its numbers, which no longer change, give way to why.</summary>
    private void Ended(Process from, Words why)
    {
        if (streaming != from)
        {
            return;
        }
        latest.Clear();
        sinceLast.Clear();
        ClearTable();
        waiting.Say(why);
        waiting.IsVisible = true;
    }

    private void ClearTable()
    {
        table.Table = null;
        tablePlace.IsVisible = false;
    }

    /// <summary>Stops the stream, the readings let go.</summary>
    public void Stop()
    {
        streams++;
        forking = false;
        if (streaming is { } process)
        {
            streaming = null;
            ChildProcesses.Kill(process);
            process.Dispose();
        }
        key = null;
        latest.Clear();
        sinceLast.Clear();
        cpu.Clear();
        memory.Clear();
        ClearTable();
    }

    private void Take(Process from, ContainerStatsSample[] read)
    {
        if (streaming != from)
        {
            return;
        }
        foreach (ContainerStatsSample sample in read)
        {
            // A name read again begins the next reading; the lines take the sum of the one before.
            if (!sinceLast.Add(sample.Name))
            {
                cpu.Add(latest.Values.Sum(s => s.Cpu));
                memory.Add(latest.Values.Sum(s => s.MemoryPercent));
                sinceLast.Clear();
                sinceLast.Add(sample.Name);
            }
            latest[sample.Name] = sample;
        }
        waiting.IsVisible = false;
        tablePlace.IsVisible = true;
        Lay();
    }

    /// <summary>The table's lines: the sum's when there are several containers, then each container's in name order, the
    /// chosen one kept chosen as the readings come.</summary>
    private void Lay()
    {
        List<StatsLine> shown = [];
        if (latest.Count > 1)
        {
            shown.Add(new StatsLine(ContainerWords.StatsAll.Shown, Percent(latest.Values.Sum(s => s.Cpu)), Percent(latest.Values.Sum(s => s.MemoryPercent)), string.Empty,
                string.Empty, Numbers.Words(latest.Values.Sum(s => int.TryParse(s.Processes, CultureInfo.InvariantCulture, out int n) ? n : 0)).Shown, Sum: true));
        }
        foreach (string name in latest.Keys.Order(StringComparer.Ordinal))
        {
            ContainerStatsSample sample = latest[name];
            shown.Add(new StatsLine(name, Percent(sample.Cpu), ContainerWords.MemoryAndShare(Words.Verbatim(sample.Memory), Numbers.Percent(sample.MemoryPercent, 2)).Shown,
                sample.Network, sample.Disk, sample.Processes));
        }
        table.Table = new ListedTable<StatsLine>(Cells, shown, key: line => line.Sum ? SumKey : line.Name, strong: line => line.Sum);
    }

    private static string Percent(double value) => Share(value).Shown;

    /// <summary>A share of the processors or the memory, as the table and the charts' tips say it.</summary>
    private static Words Share(double value) => Numbers.Percent(value, 2);

    /// <summary>A share as the charts' axis writes a bound, plainly.</summary>
    private static Words Bound(double value) => Numbers.PercentAtMost(value, 2);

    /// <summary>A chart in its column of <paramref name="charts"/>: its title over its framed line.</summary>
    private static void Chart(Grid charts, Words title, Sparkline line, int column)
    {
        Thickness side = new(column == 0 ? 0 : Gaps.Tight, 0, column == 0 ? Gaps.Tight : 0, 0);
        TextBlock name = MutedText.Caption(title);
        name.Margin = side;
        ShownWords.Set(line, AutomationProperties.NameProperty, title);
        Border frame = new() { Classes = { StyleClasses.Framed }, Child = line, Margin = side };
        Grid.SetColumn(name, column);
        Grid.SetColumn(frame, column);
        Grid.SetRow(frame, 1);
        charts.Children.Add(name);
        charts.Children.Add(frame);
    }
}
