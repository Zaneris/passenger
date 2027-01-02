using Passenger.App.WebForms;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Pages;

namespace Passenger.App;

/// <summary>A Web Forms page's designer file, written again as the page is saved, as Visual Studio does.</summary>
public partial class MainWindow
{
    private void AddPageDesigners() => Editors.Opened += (_, document) =>
    {
        if (PageChecks.IsPage(document))
        {
            document.Saved += (_, _) => Editors.MakesOnSave(WritePageDesignerAsync(document));
        }
    };

    /// <summary>The page's designer file given its controls' fields (<see cref="PageDesigner"/>), no command of Undo's, as it follows the
    /// page; left as it is where a page has none, or where not all its controls are known. Why it couldn't be is said.</summary>
    private async Task WritePageDesignerAsync(OpenDocument document)
    {
        ProjectSession asked = session;
        Func<string, string?> texts = Editors.Texts().Text;
        string path = document.Path;
        if (await BackgroundWork.Run(() => PageDesigner.FileOf(path)) is not { } designer || await asked.Pages.ReadAsync(document) is not { Controls: { } controls } read
            || await BackgroundWork.Run(() => PageDesigner.Made(read.Page, controls, path, read.Root, designer, texts)) is not { } made || session != asked)
        {
            return;
        }
        Words? refused = await ChangeFileAsync([designer], () =>
        {
            if (FileText.Load(designer) is { } now && now.Text == made.From)
            {
                _ = FileText.SaveOver(designer, now, made.Text);
            }
            return null;
        }, null);
        if (refused is not null)
        {
            status.Text = refused;
        }
    }
}
