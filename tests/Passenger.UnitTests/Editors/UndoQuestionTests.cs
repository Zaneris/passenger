using Passenger.App.Editors;

namespace Passenger.UnitTests.Editors;

/// <summary>The question before Undo or Redo of a command of several files names all it does to them: the texts it changes,
/// each file it renames or moves back, and those it brings back or deletes, a copy said as one, by their names as they
/// stand now.</summary>
public sealed class UndoQuestionTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "shop");

    private static string At(params string[] names) => Path.Combine([Root, .. names]);

    [Fact]
    public void Undos_question_names_a_rename_or_a_move_as_what_it_puts_back() => Cases.All(
        ("Undo of a files rename with its type says the file is renamed back as well as changed", Undo_of_a_files_rename_with_its_type_says_the_file_is_renamed_back_as_well_as_changed),
        ("Redo of a rename says the file is renamed again not back", Redo_of_a_rename_says_the_file_is_renamed_again_not_back),
        ("A rename alone says only the rename", A_rename_alone_says_only_the_rename),
        ("A move to another folder names the folder it goes back to", A_move_to_another_folder_names_the_folder_it_goes_back_to));

    private void Undo_of_a_files_rename_with_its_type_says_the_file_is_renamed_back_as_well_as_changed()
    {
        string question = UndoQuestion.Of("Rename Widget to Gadget", redo: false, [At("Uses.cs"), At("Gadget.cs")], [(At("Gadget.cs"), At("Widget.cs"))], [], [], []).English;
        Assert.Equal("Undo Rename Widget to Gadget? It changes Uses.cs and Gadget.cs, and renames Gadget.cs back to Widget.cs.", question);
    }

    private void Redo_of_a_rename_says_the_file_is_renamed_again_not_back()
    {
        string question = UndoQuestion.Of("Rename Widget to Gadget", redo: true, [At("Uses.cs"), At("Widget.cs")], [(At("Widget.cs"), At("Gadget.cs"))], [], [], []).English;
        Assert.Equal("Redo Rename Widget to Gadget? It changes Uses.cs and Widget.cs, and renames Widget.cs to Gadget.cs.", question);
    }

    private void A_rename_alone_says_only_the_rename()
    {
        string question = UndoQuestion.Of("Rename Shapes.cs to Figures.cs", redo: false, [], [(At("Figures.cs"), At("Shapes.cs"))], [], [], []).English;
        Assert.Equal("Undo Rename Shapes.cs to Figures.cs? It renames Figures.cs back to Shapes.cs.", question);
    }

    private void A_move_to_another_folder_names_the_folder_it_goes_back_to()
    {
        string question = UndoQuestion.Of("Move Shop.cs to Model", redo: false, [], [(At("Model", "Shop.cs"), At("Src", "Shop.cs"))], [], [], []).English;
        Assert.Equal("Undo Move Shop.cs to Model? It moves Shop.cs back to Src/Shop.cs.", question);
    }

    [Fact]
    public void Undos_question_names_a_made_or_copied_file_and_every_change_in_turn() => Cases.All(
        ("A file the command made is said deleted by undo and brought back by redo never changed", A_file_the_command_made_is_said_deleted_by_undo_and_brought_back_by_redo_never_changed),
        ("A copy is said as a copy deleted by undo and brought back by redo apart from the file of its name it replaced", A_copy_is_said_as_a_copy_deleted_by_undo_and_brought_back_by_redo_apart_from_the_file_of_its_name_it_replaced),
        ("Every kind of change is said in turn with what else the command changes", Every_kind_of_change_is_said_in_turn_with_what_else_the_command_changes));

    private void A_file_the_command_made_is_said_deleted_by_undo_and_brought_back_by_redo_never_changed()
    {
        string undo = UndoQuestion.Of("Move to Another File", redo: false, [At("Shapes.cs"), At("Circle.cs")], [], [], [At("Circle.cs")], []).English;
        Assert.Equal("Undo Move to Another File? It changes Shapes.cs, and deletes Circle.cs.", undo);
        string redo = UndoQuestion.Of("Move to Another File", redo: true, [At("Shapes.cs"), At("Circle.cs")], [], [At("Circle.cs")], [], []).English;
        Assert.Equal("Redo Move to Another File? It changes Shapes.cs, and brings back Circle.cs.", redo);
    }

    private void A_copy_is_said_as_a_copy_deleted_by_undo_and_brought_back_by_redo_apart_from_the_file_of_its_name_it_replaced()
    {
        string copy = At("Catalog", "Order.cs");
        string undo = UndoQuestion.Of("Copy Order.cs to Catalog", redo: false, [], [], [copy], [], [], [copy]).English;
        Assert.Equal("Undo Copy Order.cs to Catalog? It brings back Order.cs, and deletes the copy Order.cs.", undo);
        string redo = UndoQuestion.Of("Copy Order.cs to Catalog", redo: true, [], [], [], [copy], [], [copy]).English;
        Assert.Equal("Redo Copy Order.cs to Catalog? It brings back the copy Order.cs, and deletes Order.cs.", redo);
        string both = UndoQuestion.Of("Copy Lines and Order.cs to Catalog", redo: false, [At("Shop.projitems")], [], [], [], [], [At("Catalog", "Lines"), copy]).English;
        Assert.Equal("Undo Copy Lines and Order.cs to Catalog? It changes Shop.projitems, and deletes the copies Lines and Order.cs.", both);
    }

    private void Every_kind_of_change_is_said_in_turn_with_what_else_the_command_changes()
    {
        string question = UndoQuestion.Of("Rename Old.cs to New.cs", redo: false, [At("Uses.cs")], [(At("New.cs"), At("Old.cs"))], [At("Taken.cs")], [At("Made.cs")],
            ["run configurations"]).English;
        Assert.Equal("Undo Rename Old.cs to New.cs? It changes Uses.cs and run configurations, renames New.cs back to Old.cs, brings back Taken.cs, and deletes Made.cs.", question);
    }
}
