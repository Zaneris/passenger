using Passenger.Text;

namespace Passenger.UnitTests.Text;

/// <summary>A text held to one thread (<see cref="TextDocument.HoldToThread"/>), as the one an editor shows is to its
/// window's, refuses each way it changes asked on another, left as it was with its steps of undo, and takes them on its
/// own (#3150).</summary>
public class HeldTextTests
{
    [Fact]
    public void A_text_held_to_a_thread_refuses_every_change_asked_on_another() =>
        Cases.Each(new (string Way, Action<TextDocument> Change)[]
        {
            ("an edit", document => document.Edit([new TextEdit(0, 3, "1")], Caret, Caret)),
            ("a step that changes nothing", document => document.Unchanged(Caret, Caret)),
            ("a change kept beside the text", document => document.Perform([new TextEdit(0, 3, "1")], Caret, Caret, () => { }, () => { })),
            ("the whole text set", document => document.SetText("another", Caret)),
            ("output added", document => document.Append("more")),
            ("a stretch rewritten", document => document.Rewrite(0, 3, "1")),
            ("the text cleared", document => document.Clear()),
            ("undo", document => document.Undo()),
            ("redo", document => document.Redo()),
            ("steps joined", document => document.JoinUndoSince(0)),
        }, row =>
        {
            TextDocument document = new("one");
            document.Edit([new TextEdit(3, 0, " two")], Caret, Caret);
            document.BreakUndoGroup();
            document.Edit([new TextEdit(7, 0, " three")], Caret, Caret);
            document.BreakUndoGroup();
            document.Edit([new TextEdit(13, 0, " four")], Caret, Caret);
            document.Undo();
            document.HoldToThread();
            int told = 0;
            document.Changed += (_, _) => told++;
            (object? undo, object? redo, int version) = (document.NextUndo, document.NextRedo, document.Version);

            Exception? thrown = null;
            Thread other = new(() => thrown = Record.Exception(() => row.Change(document)));
            other.Start();
            other.Join();

            Assert.True(thrown is OffThreadChangeException, $"Asked on another thread, {row.Way} answered {thrown?.ToString() ?? "nothing"} where it is refused");
            Assert.True(document.Snapshot.ToString() == "one two three" && told == 0 && document.Version == version && ReferenceEquals(undo, document.NextUndo) && ReferenceEquals(redo, document.NextRedo),
                $"Refused, {row.Way} still left \"{document.Snapshot}\", told {told} changes of it, or moved its steps of undo");
            Assert.Null(Record.Exception(() => row.Change(document)));
        }, row => row.Way);

    private static SelectionSet Caret { get; } = SelectionSet.Single(0);
}
