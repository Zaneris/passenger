using Avalonia.Controls;
using Passenger.Editor;

namespace Passenger.App.Run;

/// <summary>The question a run asks when what it starts serves HTTPS (a container run's services, an Aspire AppHost) and
/// this machine's ASP.NET Core development certificate is missing or not trusted: Create and Trust (the default), which has
/// <c>dotnet dev-certs https --trust</c> make and trust one (the system may ask too), or Run over HTTP, this run serving
/// HTTP where it would have served HTTPS. Escape and closing answer Run over HTTP.</summary>
public sealed class CertificateQuestionDialog : IdeWindow
{
    public CertificateQuestionDialog(string configuration, string services, bool missing)
    {
        CreateButton = new Button { [ShownWords.ContentProperty] = LaunchWords.CreateAndTrust, IsDefault = true, Classes = { StyleClasses.Primary } };
        HttpButton = new Button { [ShownWords.ContentProperty] = LaunchWords.RunOverHttp, IsCancel = true };
        CreateButton.Click += (_, _) => Close(true);
        HttpButton.Click += (_, _) => Close(false);
        string many = services.Contains(',', StringComparison.Ordinal) ? "many" : "one";
        DialogFooter.Question(this, missing ? LaunchWords.NoCertificate : LaunchWords.CertificateUntrusted,
        [
            DialogFooter.Paragraph(missing ? LaunchWords.ServesHttpsMissing(many, services, configuration) : LaunchWords.ServesHttpsUntrusted(many, services, configuration)),
            DialogFooter.Paragraph(LaunchWords.CertificateAnswers),
        ], DialogFooter.Answers(CreateButton, HttpButton));
    }

    public Button CreateButton { get; }

    public Button HttpButton { get; }
}
