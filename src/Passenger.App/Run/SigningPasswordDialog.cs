using Avalonia.Controls;
using Passenger.App.Containers;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Run;

/// <summary>Asks for the password of the certificate file that signs what is published or built, typed unseen and tried on the file
/// before it closes; kept in the system's store of secrets only where the person says so. Closes with the
/// <see cref="SigningPassword"/>, or null for Cancel.</summary>
public sealed class SigningPasswordDialog : IdeWindow
{
    private readonly string file;
    private readonly TextBox password = new() { Name = "SigningPassword", PasswordChar = '•' };
    private readonly CheckBox keeps = new() { [ShownWords.ContentProperty] = LaunchWords.KeepSigningPassword };
    private readonly TextBlock problem = new WrappingWords { Classes = { StyleClasses.Error }, IsVisible = false };

    /// <summary>Whether the password typed is being tried on the file.</summary>
    private bool trying;

    public SigningPasswordDialog(string file, string project, bool publishes)
    {
        this.file = file;
        FormRows.Scope(this);
        List<TextBlock> notes = SystemCredentials.Kept ? [] : [FormRows.Note(LaunchWords.SigningPasswordForNow)];
        StackPanel fields = new() { Spacing = FormRows.Between, Children = { FormRows.Of(LaunchWords.SigningPasswordLabel, password, notes) } };
        if (SystemCredentials.Kept)
        {
            fields.Children.Add(FormRows.Of(null, keeps));
        }
        Button sign = DialogFooter.Default(publishes ? LaunchWords.PublishButton : LaunchWords.BuildSignedButton);
        sign.Click += (_, _) => IdeErrors.Observe(AcceptAsync());
        TypedText.Hear(password, () => Say(null));
        string shown = System.IO.Path.GetFileName(file);
        Words asked = publishes ? LaunchWords.SigningPasswordAsked(name: project, file: shown) : LaunchWords.BuildPasswordAsked(name: project, file: shown);
        DialogFooter.Question(this, LaunchWords.SigningPasswordTitle(shown), [DialogFooter.Paragraph(asked), fields, problem],
            DialogFooter.Of(sign, DialogFooter.Cancel(() => Close(null))));
        FirstKeys = password;
    }

    public string Password
    {
        get => password.Text ?? string.Empty;
        set => password.Text = value;
    }

    public bool Keeps
    {
        get => keeps.IsChecked == true;
        set => keeps.IsChecked = value;
    }

    /// <summary>Why the password typed is not taken; empty while nothing is wrong.</summary>
    public string Problem => problem.Text ?? string.Empty;

    /// <summary>Publish: closed with the password where the file opens with it, else why not.</summary>
    public async Task AcceptAsync()
    {
        if (trying)
        {
            return;
        }
        string typed = Password;
        // Masked from now on wherever it would be shown.
        ContainerSecrets.Mark(typed);
        trying = true;
        bool opens;
        try
        {
            opens = await BackgroundWork.Run(() => CertificateFile.Opens(file, typed));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            Say(RefusedException.Of(unread));
            return;
        }
        finally
        {
            trying = false;
        }
        if (opens)
        {
            Close(new SigningPassword(typed, Keeps));
            return;
        }
        Say(LaunchWords.SigningPasswordWrong(System.IO.Path.GetFileName(file)));
        password.SelectAll();
    }

    private void Say(Words? said)
    {
        ShownWords.Set(problem, TextBlock.TextProperty, said);
        problem.IsVisible = said is not null;
    }
}
