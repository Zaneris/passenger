using Passenger.Core;
using Passenger.Workspace.WinForms;

namespace Passenger.UnitTests.Forms;

/// <summary>A copy of several controls of a form's code pasted into a form.</summary>
public sealed class FormPasteTests
{
    private static DesignerValue Name(string name) => new(DesignerValueKinds.Name) { Name = name };

    private static DesignerStatement Set(string target, string member, DesignerValue value) => new(DesignerAct.Assign, target, member, 0) { Value = value, Section = target };

    private static DesignerStatement Call(string target, string member, params DesignerValue[] arguments) => new(DesignerAct.Call, target, member, 0) { Arguments = arguments };

    /// <summary>A form's code holding controls: its brackets, each control made and set, then the form's Controls.</summary>
    private static FormModel Form(bool bracketed, (string Name, int X, int Tab, (string Member, string Of)[] Says)[] controls, params string[] besides) => new(
        [
            .. controls.Select(c => new DesignerStatement(DesignerAct.Create, c.Name, null, 0) { Value = new DesignerValue(DesignerValueKinds.New) { Type = "Button" } }),
            .. bracketed ? [Call(string.Empty, "SuspendLayout")] : Array.Empty<DesignerStatement>(),
            .. controls.SelectMany(c => (DesignerStatement[])[Set(c.Name, "Location", FormModel.Pair("Point", c.X, 10)), .. c.Says.Select(s => Set(c.Name, s.Member, Name(s.Of))),
                Set(c.Name, "Size", FormModel.Pair("Size", 50, 20)), Set(c.Name, "TabIndex", FormModel.Number(c.Tab))]),
            .. controls.Select(c => Call(string.Empty, "Controls.Add", Name(c.Name))),
            .. bracketed ? [Call(string.Empty, "ResumeLayout", new DesignerValue(DesignerValueKinds.Literal) { Type = "bool", Text = "false" })] : Array.Empty<DesignerStatement>(),
        ],
        [.. controls.Select(c => c.Name).Concat(besides).Select(n => new DesignerField(n, "Button"))], qualified: false);

    [Fact]
    public void What_one_of_a_group_says_of_another_follows_the_copy_and_what_it_says_of_a_component_the_form_lacks_stays_behind()
    {
        FormModel copy = Form(false, [("ok", 100, 5, [("Partner", "cancel"), ("Menu", "menu")]), ("cancel", 160, 4, [("Partner", "ok")])], "menu");
        string Pasted(FormModel model)
        {
            FormPaste paste = FormEdits.Pasting(model, copy, string.Empty, (400, 300))!;
            return string.Join("\n", FormEdits.PasteTurn(model, paste, string.Empty).SelectMany(top => FormEdits.Pasted(model, copy, paste, top, string.Empty)!).Select(c => c.Text)
                .Where(t => t is not null && (t.Contains(".Partner", StringComparison.Ordinal) || t.Contains(".Menu", StringComparison.Ordinal) || t.Contains("Location", StringComparison.Ordinal) || t.Contains("TabIndex", StringComparison.Ordinal))));
        }
        // Into the form it is of, which has the names: new ones, and the menu named as it was.
        Assert.Equal("""
            button2.Location = new Point(205, 140);
            button2.Partner = button1;
            button2.TabIndex = 6;
            button1.Location = new Point(145, 140);
            button1.Partner = button2;
            button1.Menu = menu;
            button1.TabIndex = 7;
            """.ReplaceLineEndings("\n"), Pasted(Form(true, [("ok", 100, 5, []), ("cancel", 160, 4, []), ("menu", 0, 3, [])])));
        // Into one with neither: their own names, no menu named.
        Assert.Equal("""
            cancel.Location = new Point(205, 140);
            cancel.Partner = ok;
            cancel.TabIndex = 0;
            ok.Location = new Point(145, 140);
            ok.Partner = cancel;
            ok.TabIndex = 1;
            """.ReplaceLineEndings("\n"), Pasted(Form(true, [])));
    }

    [Fact]
    public void A_group_too_wide_for_its_holder_starts_at_its_corner_and_one_pasted_on_itself_is_moved_off_it()
    {
        FormModel copy = Form(false, [("ok", 100, 0, []), ("cancel", 160, 1, [])]);
        Assert.Equal((0, 0), At(FormEdits.Pasting(Form(true, []), copy, string.Empty, (80, 20))!));
        Assert.Equal((153, 18), At(FormEdits.Pasting(Form(true, [("ok", 145, 0, [])]), copy, string.Empty, (400, 40))!));

        static (int, int) At(FormPaste paste) => (paste.Places["ok"].X, paste.Places["ok"].Y);
    }
}
