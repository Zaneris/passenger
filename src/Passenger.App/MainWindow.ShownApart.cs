using Passenger.App.Editors;
using Passenger.App.Showing;
using Passenger.App.WinForms;
using Passenger.App.Workspace;
using Passenger.App.Xaml;
using Passenger.Core;

namespace Passenger.App;

/// <summary>A file's picture drawn apart from what the window shows (<see cref="ShownViews"/>), for an agent that names the
/// file: the same drawing whoever's window it is, and nothing of the window's moves, no tab opened or chosen, no caret, no
/// scroll, no pane.</summary>
public partial class MainWindow
{
    private readonly ShownViews apart = new();

    /// <summary>A XAML page's or a Windows Forms form's picture as its text stands, by any of its files; refused where nothing
    /// draws the file.</summary>
    public async Task<ShownPicture> DrawApartAsync(string path, ShownAs how, CancellationToken cancel)
    {
        UiThread.Check();
        if (XamlService.IsXaml(path))
        {
            (OpenDocument document, IDisposable hold) = Editors.Lend(path);
            if (session.Xaml.For(document) is not { IsLibrary: false } xaml)
            {
                hold.Dispose();
                throw new RefusedException(XamlWords.PreviewsFor);
            }
            bool taken = false;
            try
            {
                return await apart.DrawAsync((document, how), () =>
                {
                    taken = true;
                    return (new ShownPage(document, xaml, how, ProgramsRunning), hold);
                }, cancel);
            }
            finally
            {
                if (!taken)
                {
                    hold.Dispose();
                }
            }
        }
        OpenTexts texts = Editors.Texts();
        if (await BackgroundWork.Run(() => FormFiles.Of(path, texts.Text), cancel) is not { } files)
        {
            throw NotDrawn(Path.GetFileName(path));
        }
        if (how.Dark is not null || how.Size is not null)
        {
            throw new ArgumentException($"{Path.GetFileName(files.Code)} is a form, drawn in its own size and colors: its code sets both");
        }
        return await apart.DrawAsync((files, how), () => (new ShownForm(DesignOver(files, looks: true), how, file => Editors.Find(file) is { IsModified: true }), Nothing.ToHold), cancel);
    }

    [VerbatimWords(ShownViews.AgentsWords)]
    private static InvalidOperationException NotDrawn(string name) => new($"{name} is neither a XAML page nor a file of a Windows Forms form, which are what is drawn by its file");

    /// <summary>What holds no file open: a form's are read as they stand each time it is drawn.</summary>
    private sealed class Nothing : IDisposable
    {
        public static readonly Nothing ToHold = new();

        public void Dispose()
        {
        }
    }
}
