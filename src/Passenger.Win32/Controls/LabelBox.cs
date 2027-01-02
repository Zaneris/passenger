namespace Passenger.Win32;

/// <summary>The box a list view's or a tree view's label is written in, in its place: as wide as what it says, taken by Enter or as the keys go elsewhere, and
/// left as it was by Escape.</summary>
internal sealed unsafe class LabelBox
{
    /// <summary>The room it has beside its words, for a letter more to come.</summary>
    private const int Beside = 20;

    private readonly Window window;
    private readonly Face face;
    private readonly Action<string?> done;
    private bool isEnded;

    private LabelBox(Window window, Face face, Action<string?> done) => (this.window, this.face, this.done) = (window, face, done);

    public nint Handle => window.Handle;

    /// <summary>Makes one over a label, not shown yet. What was written goes to <paramref name="done"/>, or nothing where that is given up.</summary>
    public static LabelBox? Over(Window holder, nint font, string words, Rect label, Action<string?> done)
    {
        const nint LabelId = 1;
        if (Builtin.Part(holder, "Edit", LabelId, Style.Border | EditStyle.AutoScrollAcross, 0) is not { } made)
        {
            return null;
        }
        LabelBox box = new(made, (Handles.Of<GdiFont>(font) ?? Stock.System).Face, done);
        Desk.Send(made, Wm.SetFont, font);
        WindowKeeper.Show(made, false);
        fixed (char* text = words)
        {
            Desk.Send(made, Wm.SetText, 0, (nint)text);
        }
        WindowKeeper.Put(made, 0, label, Place.NoZOrder | Place.NoActivate);
        box.Fit();
        if (Builtin.Of<EditBox>(made) is { } field)
        {
            field.KeysFirst = box.Key;
        }
        return box;
    }

    public void Begin()
    {
        WindowKeeper.Show(window, true);
        InputCalls.SetFocus(window.Handle);
        Desk.Send(window, Em.SetSel, 0, -1);
    }

    /// <summary>What it tells the control it stands in (WM_COMMAND).</summary>
    public void Hear(int told)
    {
        if (told == EditStyle.Updated && !isEnded)
        {
            Fit();
        }
        else if (told == EditStyle.LostKeys)
        {
            End(taken: true);
        }
    }

    /// <summary>As wide as its words, as far as its holder is.</summary>
    private void Fit()
    {
        Rect at = window.Bounds;
        int wide = face.Width(window.Text, kerned: true), most = window.Parent!.Client.Width - at.Left;
        WindowKeeper.Put(window, 0, at with { Right = at.Left + Math.Min(Math.Max(1, most), wide + Beside) }, Place.NoZOrder | Place.NoActivate | Place.NoMove);
    }

    private bool Key(uint message, int key)
    {
        if (key is not (VirtualKey.Enter or VirtualKey.Escape) || message == Wm.SystemKeyDown)
        {
            return false;
        }
        if (message == Wm.KeyDown)
        {
            End(taken: key == VirtualKey.Enter);
        }
        return true;
    }

    public void End(bool taken)
    {
        if (isEnded)
        {
            return;
        }
        isEnded = true;
        string written = window.Text;
        Window holder = window.Parent!;
        bool had = Desk.Focus == window.Handle;
        done(taken ? written : null);
        if (had && !holder.Destroyed)
        {
            InputCalls.SetFocus(holder.Handle);
        }
        WindowKeeper.Destroy(window);
    }
}
