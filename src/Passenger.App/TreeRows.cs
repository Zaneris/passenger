using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace Passenger.App;

/// <summary>A row of a tree a list draws as rows (<see cref="TreeRows{T}"/>, <see cref="TreeKeys"/>): how deep it sits,
/// whether rows go under it (or may, before they are asked for), and whether they are shown.</summary>
public interface ITreeRow
{
    int Depth { get; }

    bool Expands { get; }

    bool IsExpanded { get; }

    /// <summary>Whether the rows under it are read, for a tree that reads them only as the person asks (<see cref="TreeReach.WhatIsRead"/>).</summary>
    bool IsRead => true;
}

/// <summary>A tree's rows as a list draws them, the rows of every open row after it, one deeper. Opening or closing a row
/// moves only the rows under it, as one change, so the rest stay the same rows (chosen if they were) and a list draws
/// a class opened or closed once rather than once a row. A row closed keeps whether the rows under it were open, so it
/// opens again as it was left (<see cref="Shown"/>).</summary>
public sealed class TreeRows<T> : ObservableCollection<T>
    where T : class, ITreeRow
{
    /// <summary>A level's rows, each open one followed by its own, by <paramref name="children"/>, through every row open: the
    /// levels open are held on a stack of their own, so a row however deep costs one step and no frame of the thread's.</summary>
    public static IEnumerable<T> Shown(IEnumerable<T> level, Func<T, IEnumerable<T>?> children)
    {
        Stack<IEnumerator<T>> open = new();
        open.Push(level.GetEnumerator());
        try
        {
            while (open.TryPeek(out IEnumerator<T>? rows))
            {
                if (!rows.MoveNext())
                {
                    open.Pop().Dispose();
                    continue;
                }
                T row = rows.Current;
                yield return row;
                if (row.IsExpanded)
                {
                    open.Push((children(row) ?? []).GetEnumerator());
                }
            }
        }
        finally
        {
            while (open.TryPop(out IEnumerator<T>? left))
            {
                left.Dispose();
            }
        }
    }

    /// <summary>Puts the rows under an open row in after it, where it is shown.</summary>
    public void Open(T row, IEnumerable<T> below)
    {
        int at = IndexOf(row);
        if (at >= 0)
        {
            InsertRange(at + 1, below);
        }
    }

    /// <summary>Shows the rows under a row as it now stands: those <paramref name="below"/> gives after it where it is open,
    /// none where it is closed.</summary>
    public void Follow(T row, Func<IEnumerable<T>> below)
    {
        if (row.IsExpanded)
        {
            Open(row, below());
        }
        else
        {
            Close(row);
        }
    }

    /// <summary>Takes out the rows under a row, where it is shown.</summary>
    public void Close(T row)
    {
        int at = IndexOf(row);
        if (at >= 0)
        {
            RemoveRange(at + 1, End(at) - at - 1);
        }
    }

    /// <summary>The row a row sits under: the nearest above it, less deep; null for a top row.</summary>
    public T? Holder(T row)
    {
        for (int at = IndexOf(row) - 1; at >= 0; at--)
        {
            if (this[at].Depth < row.Depth)
            {
                return this[at];
            }
        }
        return null;
    }

    /// <summary>Where the rows under the row at an index end: the next row as shallow as it, or the end.</summary>
    private int End(int at)
    {
        int end = at + 1;
        while (end < Count && this[end].Depth > this[at].Depth)
        {
            end++;
        }
        return end;
    }

    public void InsertRange(int index, IEnumerable<T> rows)
    {
        List<T> added = [.. rows];
        if (added.Count == 0)
        {
            return;
        }
        CheckReentrancy();
        ((List<T>)Items).InsertRange(index, added);
        Changed(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, added, index));
    }

    public void RemoveRange(int index, int count)
    {
        if (count == 0)
        {
            return;
        }
        CheckReentrancy();
        List<T> removed = ((List<T>)Items).GetRange(index, count);
        ((List<T>)Items).RemoveRange(index, count);
        Changed(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removed, index));
    }

    /// <summary>Shows these rows: the runs of rows that went are taken out and the runs that came put in, so the rows that
    /// stay are the same rows, chosen if they were; rows that moved are shown again whole.</summary>
    public void Show(IReadOnlyList<T> wanted) => Show(0, Count, wanted);

    /// <summary>Shows these rows under a row, where it is shown, as <see cref="Show(IReadOnlyList{T})"/> shows them all:
    /// what the rest of the tree shows is left as it is, and costs nothing however many rows it holds.</summary>
    public void ShowUnder(T row, IReadOnlyList<T> wanted)
    {
        int at = IndexOf(row);
        if (at >= 0)
        {
            Show(at + 1, End(at), wanted);
        }
    }

    /// <summary>Shows these rows in place of those from one index to before another.</summary>
    private void Show(int from, int to, IReadOnlyList<T> wanted)
    {
        HashSet<T> keep = new(wanted, ReferenceEqualityComparer.Instance);
        List<T> shown = ((List<T>)Items).GetRange(from, to - from);
        HashSet<T> staying = new(shown.Where(keep.Contains), ReferenceEqualityComparer.Instance);
        if (!shown.Where(keep.Contains).SequenceEqual(wanted.Where(staying.Contains)))
        {
            if (from == 0 && to == Count)
            {
                CheckReentrancy();
                Items.Clear();
                ((List<T>)Items).AddRange(wanted);
                Changed(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
                return;
            }
            RemoveRange(from, to - from);
            InsertRange(from, wanted);
            return;
        }
        for (int at = to - 1; at >= from;)
        {
            if (keep.Contains(this[at]))
            {
                at--;
                continue;
            }
            int end = at;
            while (at >= from && !keep.Contains(this[at]))
            {
                at--;
            }
            RemoveRange(at + 1, end - at);
        }
        // What stays is now in the order wanted, so each run of new rows goes in where the next row staying is.
        for (int at = 0; at < wanted.Count;)
        {
            int end = at;
            while (end < wanted.Count && !staying.Contains(wanted[end]))
            {
                end++;
            }
            if (end > at)
            {
                InsertRange(from + at, wanted.Skip(at).Take(end - at));
            }
            at = end + 1;
        }
    }

    private void Changed(NotifyCollectionChangedEventArgs change)
    {
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(change);
    }
}

/// <summary>A filtered tree's rows opened for it, every filtered tree's one way: as a filter is first set the rows open then
/// are kept, each row holding a match is opened, and once the filter is cleared the rows open before are open again, and
/// only they. Rows are kept by <paramref name="key"/>, so a tree listing its rows anew meanwhile finds its own again; a row
/// that came since the filter was set stands as the tree's rows come, open where they <paramref name="comeOpen"/>.</summary>
public sealed class FilterOpenings<T, TKey>(Func<T, TKey> key, Func<T, bool> isOpen, Action<T, bool> open, bool comeOpen = false)
    where TKey : notnull
{
    private HashSet<TKey>? before;

    /// <summary>In a tree whose rows come open, those closed as the filter was set.</summary>
    private HashSet<TKey> shut = [];

    /// <summary>Whether a filter is set.</summary>
    public bool IsFiltered => before is not null;

    /// <summary>A filter set or changed: the rows open now kept where none was set, and those holding a match opened.</summary>
    public void Filter(IEnumerable<T> rows, IEnumerable<T> holdingMatches)
    {
        if (before is null)
        {
            before = [.. rows.Where(isOpen).Select(key)];
            shut = comeOpen ? [.. rows.Where(row => !isOpen(row)).Select(key)] : [];
        }
        foreach (T row in holdingMatches)
        {
            open(row, true);
        }
    }

    /// <summary>The filter cleared: each row open again as it was before it was set.</summary>
    public void Clear(IEnumerable<T> rows)
    {
        if (before is not { } kept)
        {
            return;
        }
        before = null;
        foreach (T row in rows)
        {
            open(row, comeOpen ? !shut.Contains(key(row)) : kept.Contains(key(row)));
        }
    }

    /// <summary>Whether a row stands open without the filter: as it was before it was set, else as it is.</summary>
    public bool OpenUnfiltered(T row) => before is null ? isOpen(row) : comeOpen ? !shut.Contains(key(row)) : before.Contains(key(row));

    /// <summary>What the filter found forgotten, as a tree shows other rows altogether.</summary>
    public void Forget() => before = null;
}
