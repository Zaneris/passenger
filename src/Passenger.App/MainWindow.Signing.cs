using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.App;

/// <summary>The password of the certificate that signs what ClickOnce installs, asked as a publish needs it.</summary>
public partial class MainWindow
{
    /// <summary>The question for a certificate file's password, while the window asks it; null once answered.</summary>
    public SigningPasswordDialog? SigningQuestion { get; private set; }

    /// <summary>Asks the person for the password of the certificate file that signs a project's publish, the question closed
    /// unanswered once <paramref name="stop"/> is canceled. A secret is the person's alone to give: an agent's publish is
    /// refused, saying so.</summary>
    private async Task<(SigningPassword? Given, Words? Unasked)> AskSigningPasswordAsync(string file, string project, CancellationToken stop)
    {
        if (AgentActs)
        {
            return (null, Refusals.SigningPasswordByThePerson);
        }
        SigningPasswordDialog question = new(file, project);
        SigningQuestion = question;
        using CancellationTokenRegistration closing = stop.Register(() => UiThread.Post(() =>
        {
            if (question.IsVisible)
            {
                question.Close(null);
            }
        }));
        try
        {
            return (await question.ShowDialog<SigningPassword?>(this), null);
        }
        finally
        {
            SigningQuestion = SigningQuestion == question ? null : SigningQuestion;
        }
    }
}
