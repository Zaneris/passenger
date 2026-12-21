using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Grpc.Core;
using Passenger.App.Aspire.Protocol;
using Passenger.App.Editors;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Aspire;

/// <summary>A native AppHost prompt. Server updates retain the interaction and editable field values.</summary>
public sealed class AspireInteractionDialog : IdeWindow
{
    /// <summary>The most inputs an AppHost's prompt may ask.</summary>
    private const int MostInputs = 100;

    /// <summary>The most files one input's upload takes.</summary>
    private const int MostFiles = 100;

    private readonly StackPanel fields = new() { Spacing = FormRows.Between };
    private readonly TextBlock message = new WrappingWords();

    /// <summary>Where the prompt's message stands: its words, or the blocks its Markdown draws.</summary>
    private readonly StackPanel said = new() { Spacing = Gaps.Small };
    private readonly TextBlock intent = new();
    private readonly Dictionary<string, InteractionInput> inputs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Control> controls = new(StringComparer.Ordinal);
    private readonly Func<WatchInteractionsRequestUpdate, Task> respond;
    private readonly Func<InteractionInput, string, Task<string>> upload;
    private readonly CancellationToken cancel;
    private WatchInteractionsResponseUpdate interaction;
    private bool applying;
    private bool sendingChanges;
    private bool changesPending;
    private bool completed;

    /// <summary>Whether Secondary dismisses the prompt, as no button of its own declines it.</summary>
    private bool dismisses;
    private bool busy;
    private int inputGeneration;

    public AspireInteractionDialog(WatchInteractionsResponseUpdate interaction,
        Func<WatchInteractionsRequestUpdate, Task> respond,
        Func<InteractionInput, string, Task<string>> upload, CancellationToken cancel)
    {
        UiThread.Check();
        FormRows.Scope(this);
        this.interaction = interaction;
        this.respond = respond;
        this.upload = upload;
        this.cancel = cancel;
        Width = DialogWidths.Form;
        MaxWidth = 640;
        MaxHeight = 700;
        MinWidth = 300;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Primary = DialogFooter.Default();
        Secondary = DialogFooter.Cancel(() => IdeErrors.Observe(RunActionAsync(() => dismisses ? DismissAsync() : AnswerAsync(false))));
        Problem = new WrappingWords();
        Primary.Click += (_, _) => IdeErrors.Observe(RunActionAsync(SubmitAsync));
        Opened += (_, _) => FirstKeys = controls.Values.FirstOrDefault(control => control.IsEnabled);
        Closing += (_, e) =>
        {
            if (completed || cancel.IsCancellationRequested)
            {
                return;
            }
            // Closed with the window or the IDE: kept open, it would keep the window, and so the AppHost, up.
            e.Cancel = e.CloseReason is not (WindowCloseReason.OwnerWindowClosing or WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown);
            if (this.interaction.PromptTerminal is not null)
            {
                IdeErrors.Observe(RunActionAsync(() => AnswerAsync(false)));
            }
            else if (this.interaction.ShowDismiss || dismisses)
            {
                IdeErrors.Observe(RunActionAsync(DismissAsync));
            }
        };
        Content = DialogFooter.Page(new ScrollViewer
        {
            Content = new StackPanel
            {
                [DialogFooter.InsetProperty] = true,
                Spacing = Gaps.Wide,
                Children = { intent, said, fields, Problem },
            },
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        }, DialogFooter.Bar(DialogFooter.Of(Primary, Secondary)));
        Apply(interaction);
    }

    public int InteractionId => interaction.InteractionId;
    public Button Primary { get; }
    public Button Secondary { get; }
    public TextBlock Problem { get; }
    public IReadOnlyDictionary<string, Control> InputControls => controls;

    public void Complete()
    {
        UiThread.Check();
        if (completed)
        {
            return;
        }
        completed = true;
        Close();
    }

    public void Apply(WatchInteractionsResponseUpdate update)
    {
        UiThread.Check();
        if (update.InteractionId != InteractionId)
        {
            throw new System.Diagnostics.UnreachableException("The interaction ID changed during an update, which its connection gives only the dialog of its ID.");
        }
        inputGeneration++;
        applying = true;
        try
        {
            string? focused = controls.FirstOrDefault(pair => pair.Value.IsKeyboardFocusWithin).Key;
            TextBox? editing = focused is not null && controls[focused] is TextBox text ? text : null;
            int selectionStart = editing?.SelectionStart ?? 0;
            int selectionEnd = editing?.SelectionEnd ?? 0;
            Dictionary<string, InteractionInput> previous = new(inputs, StringComparer.Ordinal);
            interaction = update.Clone();
            Title = update.Title;
            ShownWords.Set(message, TextBlock.TextProperty, update.PromptTerminal is not null ? AspireWords.TerminalUnsupported : Words.Verbatim(update.Message));
            AutomationProperties.SetName(message, message.Text);
            said.Children.Clear();
            if (update.EnableMessageMarkdown && update.PromptTerminal is null)
            {
                Markdown.Render(Markdown.Parse(update.Message), said, Browse);
            }
            else
            {
                said.Children.Add(message);
            }
            MessageIntent severity = update.MessageBox?.Intent ?? update.Notification?.Intent ?? MessageIntent.None;
            ShownWords.Set(intent, TextBlock.TextProperty, AspireWords.InteractionIntent(severity.ToString()));
            intent.IsVisible = severity != MessageIntent.None;
            bool notificationConfirmation = update.Notification?.Intent == MessageIntent.Confirmation;
            Primary.IsCancel = update.PromptTerminal is not null;
            ShownWords.Set(Primary, ContentProperty, string.IsNullOrEmpty(update.PrimaryButtonText) ? SharedWords.Ok : Words.Verbatim(update.PrimaryButtonText));
            Primary.IsVisible = (update.PromptProgress is null || !string.IsNullOrEmpty(update.PrimaryButtonText))
                && (update.Notification is null || !string.IsNullOrEmpty(update.PrimaryButtonText) || notificationConfirmation);
            ShownWords.Set(Secondary, ContentProperty, string.IsNullOrEmpty(update.SecondaryButtonText) ? SharedWords.Cancel : Words.Verbatim(update.SecondaryButtonText));
            Secondary.IsVisible = update.ShowSecondaryButton && update.PromptProgress is null
                && (update.Notification is null || !string.IsNullOrEmpty(update.SecondaryButtonText) || notificationConfirmation);
            if (update.PromptTerminal is not null)
            {
                ShownWords.Set(Primary, ContentProperty, SharedWords.Close);
                Primary.IsVisible = true;
                Secondary.IsVisible = false;
            }
            // A prompt no button declines (a notification of none, a question of one) closes, dismissed as the dashboard's dismiss does.
            dismisses = !Secondary.IsVisible && update.PromptTerminal is null && update.PromptProgress is null && (update.ShowDismiss || update.Notification is not null);
            if (dismisses)
            {
                ShownWords.Set(Secondary, ContentProperty, SharedWords.Close);
                Secondary.IsVisible = true;
            }
            fields.Children.Clear();
            inputs.Clear();
            controls.Clear();
            if (interaction.InputsDialog is { } form)
            {
                if (form.InputItems.Count > MostInputs)
                {
                    throw new AspireDataException(AspireWords.PromptTooManyInputs(MostInputs));
                }
                foreach (InteractionInput input in form.InputItems)
                {
                    if (string.IsNullOrWhiteSpace(input.Name) || !inputs.TryAdd(input.Name, input))
                    {
                        throw new AspireDataException(AspireWords.PromptInputsUnnamed);
                    }
                    if (previous.TryGetValue(input.Name, out InteractionInput? old)
                        && old.InputType == input.InputType && !old.Disabled && !input.Disabled && !(old.Loading && !input.Loading))
                    {
                        input.Value = old.Value;
                    }
                    AddInput(input);
                }
            }
            if (update.PromptProgress is not null)
            {
                fields.Children.Add(new ProgressBar { IsIndeterminate = true });
            }
            if (update.Notification is { LinkUrl.Length: > 0 } notification)
            {
                Button link = new() { [ShownWords.ContentProperty] = string.IsNullOrEmpty(notification.LinkText) ? AspireWords.OpenLink : Words.Verbatim(notification.LinkText) };
                link.Click += (_, _) => IdeErrors.Observe(RunActionAsync(() =>
                {
                    if (!Uri.TryCreate(notification.LinkUrl, UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("https" or "http"))
                    {
                        throw new AspireDataException(AspireWords.LinkNotWeb);
                    }
                    if (Owner is not MainWindow window)
                    {
                        throw new System.Diagnostics.UnreachableException("The notification has no Passenger window to open a link from, where its connection shows it over one.");
                    }
                    window.Browse(uri);
                    return Task.CompletedTask;
                }));
                fields.Children.Add(link);
            }
            ShownWords.Set(Problem, TextBlock.TextProperty, Words.Verbatim(string.Join(Environment.NewLine, inputs.Values.SelectMany(input => input.ValidationErrors))));
            SetEnabled();
            if (focused is not null && controls.TryGetValue(focused, out Control? replacement) && replacement.IsEnabled)
            {
                replacement.Focus();
                if (replacement is TextBox restored)
                {
                    restored.SelectionStart = Math.Min(selectionStart, restored.Text?.Length ?? 0);
                    restored.SelectionEnd = Math.Min(selectionEnd, restored.Text?.Length ?? 0);
                }
            }
        }
        finally
        {
            applying = false;
        }
    }

    public async Task SubmitAsync()
    {
        UiThread.Check();
        cancel.ThrowIfCancellationRequested();
        if (interaction.InputsDialog is null)
        {
            await AnswerAsync(interaction.PromptProgress is null);
            return;
        }
        List<string> errors = [];
        foreach (InteractionInput input in inputs.Values)
        {
            if (input.Required && input.InputType != InputType.Boolean && string.IsNullOrWhiteSpace(input.Value))
            {
                errors.Add($"{input.Label} is required.");
            }
            if (input.InputType == InputType.Number && !string.IsNullOrWhiteSpace(input.Value)
                && (!double.TryParse(input.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number)))
            {
                errors.Add($"{input.Label} must be a finite number.");
            }
            if (input.InputType == InputType.Choice && !input.AllowCustomChoice && input.Value.Length > 0 && !input.Options.ContainsKey(input.Value))
            {
                errors.Add($"Choose an advertised option for {input.Label}.");
            }
            if (input.MaxLength > 0 && input.Value.Length > input.MaxLength)
            {
                errors.Add($"{input.Label} exceeds its maximum length.");
            }
        }
        ShownWords.Set(Problem, TextBlock.TextProperty, Words.Verbatim(string.Join(Environment.NewLine, errors)));
        if (errors.Count == 0 && !inputs.Values.Any(input => input.Loading))
        {
            await respond(InputResponse(false));
        }
    }

    private void AddInput(InteractionInput input)
    {
        string label = input.Label + (input.Required ? " *" : string.Empty);
        List<TextBlock> notes = [];
        Control control;
        switch (input.InputType)
        {
            case InputType.Boolean:
                CheckBox check = new() { Content = label, IsChecked = bool.TryParse(input.Value, out bool value) && value };
                input.Value = check.IsChecked == true ? "true" : "false";
                check.IsCheckedChanged += (_, _) => Changed(input, check.IsChecked == true ? "true" : "false");
                control = check;
                break;
            case InputType.Choice when !input.AllowCustomChoice:
                KeyValuePair<string, string>[] options = input.Options.ToArray();
                if (input.Value.Length == 0 && input.Placeholder.Length == 0 && options.Length > 0)
                {
                    input.Value = options[0].Key;
                }
                FormDropDown choice = new()
                {
                    ItemsSource = options.Select(option => option.Value).ToArray(),
                    SelectedIndex = Array.FindIndex(options, option => option.Key == input.Value),
                    PlaceholderText = input.Placeholder,
                };
                choice.SelectionChanged += (_, _) => Changed(input, choice.SelectedIndex >= 0 ? options[choice.SelectedIndex].Key : string.Empty);
                control = choice;
                break;
            case InputType.Choice:
            case InputType.Text:
            case InputType.SecretText:
            case InputType.Number:
                TextBox text = new()
                {
                    Text = input.Value,
                    PlaceholderText = input.Placeholder,
                    PasswordChar = input.InputType == InputType.SecretText ? '●' : '\0',
                    MaxLength = input.MaxLength > 0 ? input.MaxLength : int.MaxValue,
                };
                TypedText.Hear(text, () => Changed(input, text.Text ?? string.Empty));
                control = text;
                if (input.InputType == InputType.Choice && input.Options.Count > 0)
                {
                    notes.Add(FormRows.Note(string.Join(", ", input.Options.Select(option => $"{option.Key}: {option.Value}"))));
                }
                break;
            case InputType.File:
                Button file = new() { [ShownWords.ContentProperty] = input.Value.Length == 0 ? AspireWords.ChooseFile : AspireWords.ReplaceUploadedFile };
                file.Click += (_, _) => IdeErrors.Observe(RunActionAsync(async () =>
                {
                    int version = inputGeneration;
                    if (!ReferenceEquals(CurrentUploadInput(input.Name, version), input))
                    {
                        throw new RefusedException(AspireWords.FileInputChanged);
                    }
                    // The window's own picker, which tests answer for.
                    MainWindow window = Owner as MainWindow ?? throw new System.Diagnostics.UnreachableException("The AppHost's prompt has no Passenger window to choose a file in, where its connection shows it over one.");
                    IReadOnlyList<string> selected = await window.PickFiles(input.Label, FileFilters(input.FileFilter), input.AllowMultipleFiles);
                    if (selected.Count > 0)
                    {
                        await UploadFilesCoreAsync(input.Name, selected, version);
                    }
                }));
                control = file;
                break;
            default:
                throw new AspireUnsupportedException(AspireWords.InputTypeUnsupported(Words.Named(input.InputType)));
        }
        control.IsEnabled = !input.Disabled && !input.Loading;
        AutomationProperties.SetName(control, label);
        controls.Add(input.Name, control);
        if (input.Description.Length > 0)
        {
            notes.Add(input.EnableDescriptionMarkdown ? Note(input.Description) : FormRows.Note(input.Description));
        }
        if (input.Loading)
        {
            notes.Add(FormRows.Note(AspireWords.LoadingOptions));
        }
        fields.Children.Add(FormRows.Of(input.InputType == InputType.Boolean ? null : label, control, notes));
    }

    private async Task UploadFilesCoreAsync(string inputName, IReadOnlyList<string> files, int version)
    {
        InteractionInput input = CurrentUploadInput(inputName, version);
        if (input.Disabled || input.Loading || files.Count > MostFiles || (!input.AllowMultipleFiles && files.Count > 1))
        {
            throw new RefusedException(AspireWords.FilesNotAllowed);
        }
        if (files.Count == 0)
        {
            return;
        }
        List<object> references = [];
        foreach (string file in files)
        {
            string id = await upload(CurrentUploadInput(inputName, version), file);
            CurrentUploadInput(inputName, version);
            references.Add(new { Id = id, Name = Path.GetFileName(file) });
        }
        InteractionInput latest = CurrentUploadInput(inputName, version);
        Changed(latest, JsonSerializer.Serialize(references));
        if (controls[latest.Name] is Button currentFile)
        {
            ShownWords.Set(currentFile, ContentProperty, AspireWords.FilesUploaded(files.Count));
        }
    }

    private InteractionInput CurrentUploadInput(string name, int version)
    {
        cancel.ThrowIfCancellationRequested();
        if (completed || inputGeneration != version || !inputs.TryGetValue(name, out InteractionInput? current)
            || current.InputType != InputType.File || current.Disabled || current.Loading)
        {
            throw new RefusedException(AspireWords.FileInputChanged);
        }
        return current;
    }

    private static IReadOnlyList<FilePickerFileType>? FileFilters(string filter)
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            return null;
        }
        string[] parts = filter.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return [Pickers.Type(AspireWords.AppHostFiles, parts.Where(part => part.StartsWith('.')).Select(part => "*" + part), parts.Where(part => part.Contains('/')))];
    }

    private void Changed(InteractionInput input, string value)
    {
        input.Value = value;
        if (!applying && input.UpdateStateOnChange && !completed)
        {
            changesPending = true;
            if (!sendingChanges)
            {
                IdeErrors.Observe(SendChangesAsync());
            }
        }
    }

    private async Task SendChangesAsync()
    {
        sendingChanges = true;
        try
        {
            while (changesPending && !completed && !cancel.IsCancellationRequested)
            {
                changesPending = false;
                await RunActionAsync(() => respond(InputResponse(true)), disableControls: false);
            }
        }
        finally
        {
            sendingChanges = false;
        }
    }

    private WatchInteractionsRequestUpdate InputResponse(bool update) => new()
    {
        InteractionId = InteractionId,
        InputsDialog = interaction.InputsDialog.Clone(),
        ResponseUpdate = update,
    };

    /// <summary>An input's note written in Markdown, as a form's note draws words, its links opening in the browser.</summary>
    private MarkdownText Note(string markdown)
    {
        MarkdownText note = MarkdownText.Of(Markdown.Inlines(markdown), new MarkdownPage(Browse), StyleClasses.Caption);
        note.Classes.Add(StyleClasses.Muted);
        return note;
    }

    /// <summary>A link of the prompt's Markdown opened, through the window it is shown over.</summary>
    private void Browse(Uri link)
    {
        if (Owner is MainWindow window)
        {
            window.Browse(link);
        }
    }

    /// <summary>The prompt dismissed: its interaction completed with no answer.</summary>
    private Task DismissAsync() => respond(new WatchInteractionsRequestUpdate { InteractionId = InteractionId, Complete = new InteractionComplete() });

    private Task AnswerAsync(bool answer)
    {
        WatchInteractionsRequestUpdate response = new() { InteractionId = InteractionId };
        if (interaction.MessageBox is not null)
        {
            response.MessageBox = new InteractionMessageBox { Result = answer };
        }
        else if (interaction.Notification is not null)
        {
            response.Notification = new InteractionNotification { Result = answer };
        }
        else if (interaction.PromptProgress is not null)
        {
            response.PromptProgress = new InteractionPromptProgress { Result = false };
        }
        else if (interaction.PromptTerminal is not null)
        {
            response.PromptTerminal = new InteractionPromptTerminal
            {
                TerminalId = interaction.PromptTerminal.TerminalId,
                Result = false,
            };
        }
        else
        {
            response.Complete = new InteractionComplete();
        }
        return respond(response);
    }

    private async Task RunActionAsync(Func<Task> action, bool disableControls = true)
    {
        if (completed || cancel.IsCancellationRequested)
        {
            return;
        }
        using IDisposable held = BackgroundWork.Scope();
        if (disableControls)
        {
            busy = true;
            SetEnabled();
        }
        try
        {
            await action();
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            Complete();
        }
        catch (RpcException)
        {
            ShownWords.Set(Problem, TextBlock.TextProperty, AspireWords.InteractionFailed);
        }
        catch (Exception refused) when (refused is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            ShownWords.Set(Problem, TextBlock.TextProperty, RefusedException.Of(refused));
        }
        finally
        {
            if (disableControls)
            {
                busy = false;
                SetEnabled();
            }
        }
    }

    private void SetEnabled()
    {
        Primary.IsEnabled = !busy && !inputs.Values.Any(input => input.Loading);
        Secondary.IsEnabled = !busy;
        foreach ((string name, Control control) in controls)
        {
            control.IsEnabled = !busy && !inputs[name].Disabled && !inputs[name].Loading;
        }
    }
}
