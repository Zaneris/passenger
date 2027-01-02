using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Win32;

/// <summary>IAutoComplete2, its calls in their table's order.</summary>
[GeneratedComInterface, Guid("EAC04BC0-3791-11D2-BB95-0060977B464C")]
internal unsafe partial interface ICompleting
{
    [PreserveSig]
    int Init(nint box, nint strings, char* key, char* format);

    [PreserveSig]
    int Enable(int enabled);

    [PreserveSig]
    int SetOptions(uint options);

    [PreserveSig]
    int GetOptions(uint* options);
}

/// <summary>IEnumString, a program's words one after another.</summary>
[GeneratedComInterface, Guid("00000101-0000-0000-C000-000000000046")]
internal unsafe partial interface IWords
{
    [PreserveSig]
    int Next(uint count, char** words, uint* got);

    [PreserveSig]
    int Skip(uint count);

    [PreserveSig]
    int Reset();

    [PreserveSig]
    int Clone(nint* made);
}

/// <summary>What completes the text of a box by a program's own words (AutoCompleteMode), as Windows told tests/Win32Asks' completes: the rest of the first word that
/// begins with what is typed comes behind it, chosen, so the next letter takes its place, and a list of all that do opens under the box; or one of the two.</summary>
[GeneratedComClass]
internal sealed unsafe partial class Completing : ICompleting
{
    /// <summary>The class its list's window has, by which Windows Forms knows that the keys go there.</summary>
    public const string ClassName = "Auto-Suggest Dropdown";

    private const uint Lists = 0x1, Adds = 0x2;

    private const int RowHeight = 19, MostShown = 20, Edges = 2;

    private uint options;
    private bool isOff;
    private Window? box;
    private IWords? source;

    /// <summary>The words that begin with what was typed, and what that was.</summary>
    private string[] found = [];
    private string typed = string.Empty;

    /// <summary>Which of them the keys are at; none while what was typed itself is there.</summary>
    private int at = -1;

    private DropWindow? drop;
    private nint list;

    private EditBox? Field => Builtin.Of<EditBox>(box);

    /// <summary>The combo box it is the field of; its program hears of a word once, where a text box's hears of each step.</summary>
    private Window? Holder => box?.Parent is { } parent && Builtin.Of<ComboBox>(parent) is not null ? parent : null;

    private bool IsOpen => drop is not null && Desk.Mine.Input.Dropped == drop;

    public int Init(nint box, nint strings, char* key, char* format)
    {
        this.box = Desk.Of(box);
        source = ComCalls.Given<IWords>(strings);
        if (Field is not { } field || source is null)
        {
            return Results.Failed;
        }
        field.Completes?.End();
        field.Completes = this;
        Func<uint, int, bool>? before = field.KeysFirst;
        field.KeysFirst = (message, key) => (field.Completes == this && Key(message, key)) || before?.Invoke(message, key) == true;
        return Results.Ok;
    }

    public int Enable(int enabled)
    {
        isOff = enabled == 0;
        return Results.Ok;
    }

    public int SetOptions(uint options)
    {
        this.options = options;
        return Results.Ok;
    }

    public int GetOptions(uint* options)
    {
        *options = this.options;
        return Results.Ok;
    }

    /// <summary>The keys went elsewhere: its list goes, and what stands in the box stays.</summary>
    public void Rest()
    {
        drop?.Close();
        found = [];
    }

    /// <summary>It completes no more, as another does, the program wants none, or its box is gone.</summary>
    public void End()
    {
        Rest();
        if (drop is { } made)
        {
            WindowKeeper.Destroy(made.Window);
            drop = null;
        }
        isOff = true;
        if (Field is { } field && field.Completes == this)
        {
            field.Completes = null;
        }
    }

    /// <summary>What a key is to it before the box has it: the arrows go from word to word, and what types is looked at once the box has it.</summary>
    private bool Key(uint message, int key)
    {
        const char Backspace = '\b';
        if (isOff || box is null)
        {
            return false;
        }
        if (message == Wm.Char)
        {
            if (key >= ' ' || key == Backspace)
            {
                Desk.Mine.Tell(() => Look(adds: key != Backspace));
            }
            return false;
        }
        // A combo box closes its own list by the character.
        if (key is VirtualKey.Enter or VirtualKey.Escape && (Holder is not { } combo || Desk.Send(combo, Cb.GetDroppedState) == 0))
        {
            // Neither is a sign typed: nobody hears of the character it would be.
            Message sign;
            MessageCalls.PeekMessageW(&sign, box.Handle, Wm.Char, Wm.Char, 1);
            if (key == VirtualKey.Enter)
            {
                Desk.Send(box, Em.SetSel, 0, -1);
            }
        }
        switch (key)
        {
            case VirtualKey.Delete:
                Desk.Mine.Tell(() => Look(adds: false));
                return false;
            case VirtualKey.Up or VirtualKey.Down when found.Length > 0 && box.Text.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase) && (IsOpen || (options & Lists) == 0):
                Go(key == VirtualKey.Down ? 1 : -1);
                return true;
            case VirtualKey.Escape or VirtualKey.Enter when IsOpen:
                drop!.Close();
                return true;
            case VirtualKey.Left or VirtualKey.Right or VirtualKey.Home or VirtualKey.End when !IsOpen:
                found = [];
                return false;
            default:
                return false;
        }
    }

    /// <summary>Another word: with a list what was typed comes between its last and its first, without one the rest of it is put behind that.</summary>
    private void Go(int way)
    {
        if (!IsOpen)
        {
            at = (Math.Max(0, at) + way + found.Length) % found.Length;
            if (Holder is null)
            {
                Add(typed); // a text box's program hears of the rest of the one going, before that of the other comes
            }
            Add(found[at]);
            return;
        }
        int places = found.Length + 1;
        Light(((at + 1 + way + places) % places) - 1);
        Take(at < 0 ? typed : found[at]);
    }

    private void Light(int row)
    {
        at = row;
        Desk.Send(Desk.Of(list)!, Lb.SetCurSel, row);
    }

    /// <summary>The words that begin with what the box says now, each once whatever its case, in their alphabet's order.</summary>
    private void Look(bool adds)
    {
        if (isOff || box is null || box.Destroyed || Desk.Focus != box.Handle)
        {
            return;
        }
        (typed, at) = (box.Text, -1);
        found = typed.Length == 0 ? [] : [.. Words().Where(word => word.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase)).Order(StringComparer.Ordinal).DistinctBy(word => word, StringComparer.CurrentCultureIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase)];
        if ((options & Lists) != 0)
        {
            Show();
        }
        if ((options & Adds) != 0 && adds && found.Length > 0 && Chosen == (typed.Length, typed.Length))
        {
            at = IsOpen ? -1 : 0;
            Add(found[0]);
        }
    }

    private IEnumerable<string> Words()
    {
        List<string> words = [];
        source!.Reset();
        char* word;
        uint got;
        while (source.Next(1, &word, &got) >= 0 && got == 1)
        {
            words.Add(new string(word));
            Marshal.FreeCoTaskMem((nint)word);
        }
        return words;
    }

    private (int From, int To) Chosen
    {
        get
        {
            int from, to;
            Desk.Send(box!, Em.GetSel, (nint)(&from), (nint)(&to));
            return (from, to);
        }
    }

    /// <summary>What a word has beyond what was typed, which may be longer or shorter in it: an accent is a letter's own or one by itself.</summary>
    internal static string Rest(string word, string typed) =>
        System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IsPrefix(word, typed, System.Globalization.CompareOptions.IgnoreCase, out int length) ? word[length..] : string.Empty;

    /// <summary>The rest of a word behind what was typed, chosen.</summary>
    private void Add(string word)
    {
        fixed (char* rest = Rest(word, typed))
        {
            Desk.Send(box!, Em.SetSel, typed.Length, -1);
            Desk.Send(box!, Em.ReplaceSel, 1, (nint)rest);
        }
        Desk.Send(box!, Em.SetSel, typed.Length, -1);
    }

    /// <summary>A whole word in place of what was typed, the caret behind it. A combo box's program hears of it only as the row is chosen.</summary>
    private void Take(string word)
    {
        Window given = Holder ?? box!;
        fixed (char* text = word)
        {
            Desk.Send(given, Wm.SetText, 0, (nint)text);
        }
        Desk.Send(box!, Em.SetSel, word.Length, word.Length);
    }

    /// <summary>Its list under the box, or none where nothing begins so or the one word that does is there already.</summary>
    private void Show()
    {
        if (found.Length == 0 || (found.Length == 1 && string.Equals(found[0], typed, StringComparison.CurrentCultureIgnoreCase)))
        {
            drop?.Close();
            return;
        }
        if (drop is null || drop.Window.Destroyed)
        {
            Make();
        }
        if (drop is not { } under || Desk.Of(list) is not { } held)
        {
            return;
        }
        Desk.Send(held, Lb.ResetContent);
        foreach (string word in found)
        {
            fixed (char* text = word)
            {
                Desk.Send(held, Lb.InsertString, -1, (nint)text);
            }
        }
        (int width, int height) = (box!.Bounds.Width, (Math.Min(MostShown, found.Length) * RowHeight) + Edges);
        WindowKeeper.Put(held, 0, new Rect(0, 0, width, height), Place.NoZOrder | Place.NoActivate);
        under.Window.Owner = box.Top.Handle;
        under.Fit(box, width, height, 0);
        // Beside the box's edge, not beside its text.
        Rect stands = under.Window.Bounds;
        bool isBelow = stands.Top >= box.ClientCorner.Y;
        WindowKeeper.Put(under.Window, 0, stands.Offset(-box.Client.Left, isBelow ? box.Bounds.Height - box.Client.Bottom : -box.Client.Top), Place.NoZOrder | Place.NoActivate);
        if (!IsOpen)
        {
            under.Show(null, () => at = -1);
        }
    }

    private void Make()
    {
        const nint ListId = 1;
        if (DropWindow.Of(box!, ClassName) is not { } made)
        {
            return;
        }
        (drop, made.IsKept) = (made, true);
        list = Builtin.Part(made.Window, "ComboLBox", ListId, Style.Border | Style.VerticalScroll | ListStyle.HasStrings | ListStyle.NotWholeRows)?.Handle ?? 0;
        if (Desk.Of(list) is { } held && Builtin.Of<ListBox>(held) is { } rows)
        {
            Desk.Send(held, Wm.SetFont, Desk.Send(box!, Wm.GetFont));
            Desk.Send(held, Lb.SetItemHeight, 0, RowHeight);
            rows.Picked = row =>
            {
                string word = found[row];
                drop?.Close();
                Take(word);
                Desk.Send(box!, Em.SetSel, 0, -1);
            };
        }
    }
}
