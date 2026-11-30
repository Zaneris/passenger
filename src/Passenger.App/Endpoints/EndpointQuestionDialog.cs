using Avalonia.Controls;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Endpoints;

/// <summary>The question a request asks before it takes something from the person's computer to a host: the host, and
/// each environment variable (one not set said so, as it goes empty) and file outside the folder it reads. Allow (the
/// default) or Don't allow, and Always for this folder at the footer's left, which keeps an Allow in the folder's state
/// (never a no). Escape and closing answer no.</summary>
public sealed class EndpointQuestionDialog : IdeWindow
{
    public EndpointQuestionDialog(string request, string host, IReadOnlyList<EndpointRead> reads)
    {
        Reads = reads;
        AllowButton = new Button { [ShownWords.ContentProperty] = EndpointWords.Allow, IsDefault = true, Classes = { StyleClasses.Primary } };
        DontAllowButton = new Button { [ShownWords.ContentProperty] = EndpointWords.DontAllow, IsCancel = true };
        AllowButton.Click += (_, _) => Close(true);
        DontAllowButton.Click += (_, _) => Close(false);

        StackPanel listed = new() { Spacing = Gaps.Tight };
        foreach (EndpointRead read in reads)
        {
            listed.Children.Add(DialogFooter.Paragraph(EndpointWords.ReadListed(read.Said)));
        }
        DialogFooter.Question(this, EndpointWords.QuestionTitle(host),
        [
            DialogFooter.Paragraph(EndpointWords.SendsTo(request, host)),
            listed,
            DialogFooter.Paragraph(EndpointWords.QuestionNote(host)),
        ], DialogFooter.Answers(AllowButton, DontAllowButton), Always);
    }

    /// <summary>What the request reads, as the question lists it.</summary>
    public IReadOnlyList<EndpointRead> Reads { get; }

    public Button AllowButton { get; }

    public Button DontAllowButton { get; }

    /// <summary>Always for this folder, which keeps an Allow.</summary>
    public CheckBox Always { get; } = new() { [ShownWords.ContentProperty] = EndpointWords.AlwaysForFolder };
}
