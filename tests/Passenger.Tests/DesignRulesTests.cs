namespace Passenger.Tests;

/// <summary>What the previews, the designers and the inspectors of a running app share is written once: a previewer's or a
/// designer's process spoken to through PreviewerProcess, and the part and scale of an app's picture taken through the
/// inspectors' shared Serving. Read from the code as written, comments passed over.</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed class DesignRulesTests
{
    [Fact]
    public void Previewers_are_spoken_to_and_apps_pictured_only_through_their_one_way() => Cases.All(
        ("a previewers or a designers standard streams are taken only by PreviewerProcess", A_previewers_or_a_designers_standard_streams_are_taken_only_by_PreviewerProcess),
        ("an inspector reads the part and scale of a picture asked for only in Serving", An_inspector_reads_the_part_and_scale_of_a_picture_asked_for_only_in_Serving));

    /// <summary>No previewer or designer (src/Passenger.App/Xaml, src/Passenger.App/WinForms) but PreviewerProcess.cs writes a
    /// process's standard input or reads its output: one that does keeps its own way of starting, writing, reading and
    /// ending its peer, whose end then says less than a previewer's, or nothing.</summary>
    private static void A_previewers_or_a_designers_standard_streams_are_taken_only_by_PreviewerProcess()
    {
        List<string> found = SourceFiles.Lines(@"\bStandardInput\b|ChildProcesses\.OutputStream\b", ["src/Passenger.App/Xaml", "src/Passenger.App/WinForms"], ["src/Passenger.App/Xaml/PreviewerProcess.cs"]);
        Assert.True(found.Count == 0, "A previewer or designer speaks to its process by itself, so how it starts, writes, reads and ends is its own: start "
            + $"it through PreviewerProcess:\n{string.Join('\n', found)}");
    }

    /// <summary>No inspector (src/Passenger.Inspector*) but Serving.cs reads the scale a picture is asked at: one that does
    /// keeps a rule of its own for the part kept and its scale, so an agent's picture of its app differs from another
    /// framework's of the same window.</summary>
    private static void An_inspector_reads_the_part_and_scale_of_a_picture_asked_for_only_in_Serving()
    {
        List<string> found = SourceFiles.Lines(@"\.Scale\s*\?\?|\brequest\.Scale\b", ["src/Passenger.Inspector"], ["src/Passenger.Inspector/Serving.cs"]);
        Assert.True(found.Count == 0, "An inspector keeps the part and scale of a picture by a rule of its own: take them from Serving.PictureOf and "
            + $"Serving.PartOf:\n{string.Join('\n', found)}");
    }
}
