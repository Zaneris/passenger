using Passenger.App.Showing;
using Passenger.Text;
using Passenger.Xaml.Features;

namespace Passenger.UnitTests.Forms;

/// <summary>Files changed in a draft while they are typed in: what the draft comes to is never put over what it did not read.</summary>
public sealed class DraftTextsTests
{
    private readonly Dictionary<string, TextSnapshot> texts = new() { ["Form.cs"] = TextSnapshot.From("class Form\n"), ["Form.Designer.cs"] = TextSnapshot.From("partial\n") };

    [Fact]
    public void A_file_typed_in_since_the_draft_read_it_refuses_the_drafts_change_of_it()
    {
        DraftTexts draft = new(path => texts.GetValueOrDefault(path));
        draft.Begin();
        draft.Take([Ending("Form.cs", "handler\n")]);
        // Typed after the draft's first change of it, then changed in the draft once more.
        Type("Form.cs", "typed\n");
        draft.Take([Ending("Form.cs", "another\n")]);
        XamlFileChange change = Assert.Single(draft.Changes());
        Assert.Empty(change.Edits!(texts["Form.cs"].ToString()));
        // As it began it is made whole.
        Assert.Equal("class Form\nhandler\nanother\n", TextEdit.Applied("class Form\n", change.Edits("class Form\n")));
    }

    [Fact]
    public void A_draft_reads_each_file_as_it_first_did_until_it_is_let_go_of()
    {
        DraftTexts draft = new(path => texts.GetValueOrDefault(path));
        draft.Begin();
        Assert.Equal("partial\n", draft.Of("Form.Designer.cs")!.ToString());
        Type("Form.Designer.cs", "typed\n");
        // Read, and only then changed in the draft: of the text it read.
        draft.Take([Ending("Form.Designer.cs", "button\n")]);
        Assert.Equal("partial\nbutton\n", draft.Of("Form.Designer.cs")!.ToString());
        Assert.Empty(Assert.Single(draft.Changes()).Edits!(texts["Form.Designer.cs"].ToString()));
        draft.LetGo();
        Assert.Equal("partial\ntyped\n", draft.Of("Form.Designer.cs")!.ToString());
        // A file that is not there is made, which is refused where one came meanwhile.
        draft.Begin();
        draft.Take([new XamlFileChange("Form.resx", null, "<root/>")]);
        Assert.Equal("<root/>", Assert.Single(draft.Changes()).Made);
    }

    private void Type(string path, string typed) => texts[path] = TextSnapshot.From(texts[path] + typed);

    private static XamlFileChange Ending(string path, string added) => new(path, now => [new TextEdit(now.Length, 0, added)]);
}
