using Avalonia.Controls;
using Avalonia.Threading;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Endpoints;

/// <summary>Name OpenAPI Document: where a web project's app serves the document its code names nowhere, a path or a URL on
/// this machine (<see cref="OpenApiAddresses.Named"/>), asked of the person; OK is pressable once what is typed is one. OK
/// closes it with <see cref="Document"/>; Cancel, Escape or a close, with none.</summary>
public sealed class OpenApiDocumentDialog : IdeWindow
{
    private readonly TextBlock why = new() { Classes = { StyleClasses.Muted, StyleClasses.Caption }, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    public OpenApiDocumentDialog(string project, string? named)
    {
        Address = new TextBox { Name = "OpenApiDocument", Text = named ?? string.Empty, PlaceholderText = OpenApiSources.Defaults[0] };
        Ok = DialogFooter.Default();
        Ok.Click += (_, _) => Accept();
        Button cancel = DialogFooter.Cancel(() => Close(false));
        TypedText.Hear(Address, Check);
        DialogFooter.Question(this, EndpointWords.NameDocumentTitle(project),
            [
                DialogFooter.Paragraph(EndpointWords.NameDocumentNote(project)),
                Address,
                why,
            ],
            DialogFooter.Of(Ok, cancel));
        Check();
        Opened += (_, _) => Dispatcher.UIThread.Post(() => Address.Focus(), DispatcherPriority.Loaded);
    }

    public TextBox Address { get; }

    public Button Ok { get; }

    /// <summary>The document named, once OK took it: null until then, and when it was declined.</summary>
    public string? Document { get; private set; }

    private void Check()
    {
        (string? document, Words? said) = OpenApiAddresses.Named(Address.Text);
        Ok.IsEnabled = document is not null;
        ShownWords.Set(why, TextBlock.TextProperty, (Address.Text ?? string.Empty).Trim().Length == 0 ? null : said);
    }

    private void Accept()
    {
        if (OpenApiAddresses.Named(Address.Text).Document is { } document)
        {
            Document = document;
            Close(true);
        }
    }
}
