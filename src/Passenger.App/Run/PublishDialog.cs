using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Containers;
using Passenger.App.Editors;
using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>What the Publish dialog asks to be saved: the profile's name and file (one there already, or where a new one
/// goes), the options, what the file said of them and whether they differ from it, whether a new profile takes the
/// place of a file of its name, and whether the project is of the format from before the SDK.</summary>
public sealed record PublishChoice(string Project, string Profile, string File, PublishOptions Options, PublishOptions? Before, IReadOnlyDictionary<string, string> Raw,
    bool MultiTargeted, bool Changed, bool Replacing, bool Older = false);

/// <summary>Publish for one project, to a folder or as its container image: a publish profile of the project's (its .pubxml
/// files, each read by MSBuild) or a new one, and what it publishes (configuration, framework, deployment, runtime, folder,
/// single-file, ReadyToRun, trimming; an image's name, tag and registry, the SDK's Container method; an older project's
/// version and certificate for ClickOnce), with the dotnet
/// publish command that does the same. Save writes the profile (asking before it changes a file there); Publish saves it
/// and closes with the publish to run. A profile that publishes elsewhere (Web Deploy, FTP, Azure) is listed and cannot be
/// chosen yet.</summary>
public sealed class PublishDialog : IdeWindow
{
    // Choices told apart by their places in their lists: the folder and what else the project publishes to (its image, or ClickOnce for an
    // older project), framework-dependent and self-contained, and a portable app's runtime first.
    private const int OtherTarget = 1;
    private const int SelfContainedMode = 1;
    private const int Portable = 0;
    private readonly ProjectModel project;
    private readonly string open;
    private readonly bool multi;

    /// <summary>Whether the project is of the format from before the SDK, which publishes its build or its pages to a folder, with
    /// nothing of the SDK's to choose: no runtime, deployment, single file or image.</summary>
    private readonly bool older;

    /// <summary>Whether an older project's profile chosen asks for what is in its folder to be deleted.</summary>
    private bool clears;
    private readonly Func<string?, string?, string?, string?, CancellationToken, Task<PublishProperties>> read;
    private readonly Func<PublishChoice, Task<Words?>> save;

    private readonly ComboBox profileBox = new FormDropDown();
    private readonly ComboBox targetBox = new FormDropDown();
    private readonly TextBox repositoryBox = new();
    private readonly TextBox tagBox = new() { [ShownWords.PlaceholderTextProperty] = LaunchWords.TagsPlaceholder };
    private readonly TextBox runtimesBox = new() { [ShownWords.PlaceholderTextProperty] = LaunchWords.PlatformsPlaceholder };
    private readonly TextBox registryBox = new() { [ShownWords.PlaceholderTextProperty] = LaunchWords.RegistryPlaceholder };
    private readonly TextBlock imageSaid = FormRows.Note();
    private readonly TextBox versionBox = new();
    private readonly TextBox certificateBox = new() { [ShownWords.PlaceholderTextProperty] = LaunchWords.CertificatePlaceholder };
    private readonly BrowseRow certificateRow;
    private readonly TextBlock certificateSaid = FormRows.Note();
    private readonly Control folderRows;
    private readonly Control imageRows;
    private readonly Control clickOnceRows;
    private readonly TextBox nameBox = new();
    private readonly Control nameRow;
    private readonly ComboBox configurationBox = new FormDropDown();
    private readonly ComboBox frameworkBox = new FormDropDown();
    private readonly ComboBox deploymentBox = new FormDropDown { ItemsSource = DropDown.Choices([LaunchWords.FrameworkDependent, LaunchWords.SelfContained]) };
    private readonly ComboBox runtimeBox = new FormDropDown();
    private readonly TextBox folderBox = new();
    private readonly TextBlock destination = FormRows.Note(path: true);
    private readonly TextBlock copied = FormRows.Note();
    private readonly BrowseRow folderRow;
    private readonly CheckBox singleFileBox = new() { [ShownWords.ContentProperty] = LaunchWords.SingleFile };
    private readonly CheckBox readyToRunBox = new() { [ShownWords.ContentProperty] = LaunchWords.ReadyToRun };
    private readonly CheckBox trimBox = new() { [ShownWords.ContentProperty] = LaunchWords.TrimUnused };

    /// <summary>Whether a publish offers the package that links a native AOT app on Windows, shown where its project has it not.</summary>
    private readonly CheckBox aotLinkerBox = new() { IsVisible = false, IsChecked = true, [ShownWords.ContentProperty] = LaunchWords.AotLinkerBox(AotLinkerPackage.Id) };

    /// <summary>Whether the project is published with native AOT, as MSBuild says with the profile chosen.</summary>
    private bool aot;
    private readonly TextBlock command = FormRows.Note();
    private readonly TextBlock problem = new WrappingWords { VerticalAlignment = VerticalAlignment.Center };
    private readonly MissingNativesNote natives;
    private readonly StackPanel beforehand = new() { Spacing = Gaps.Small, IsVisible = false };
    private readonly Button publish = DialogFooter.Default(LaunchWords.PublishButton);

    /// <summary>Whether the profile it opened on is still read, which nothing in it may answer meanwhile.</summary>
    private bool opening = true;
    private readonly Button saveButton = new() { [ShownWords.ContentProperty] = LaunchWords.SaveButton };

    private IReadOnlyList<PublishProfileFile> profiles = [];
    private IReadOnlyDictionary<string, string> raw = new Dictionary<string, string>();
    private PublishOptions? loaded;
    private string? loadedDestination;

    /// <summary>What the profile or the project came to as it was read.</summary>
    private IReadOnlyDictionary<string, string> evaluated = new Dictionary<string, string>();

    /// <summary>The folder and version last looked for (<see cref="LookForVersionAsync"/>), and whether the folder has it.</summary>
    private ((string Folder, string Version) Of, bool There)? versionLookedFor;

    private bool versionLooking;

    /// <summary>The look once a folder's or version's typing rests.</summary>
    private readonly Debounce versionLook;

    /// <summary>Where Visual Studio copies the profile's app on to (a web profile's PublishUrl), which dotnet publish does not.</summary>
    private string? visualStudioCopy;

    /// <summary>Whether the folder is the profile's own (named in it, or typed here) rather than MSBuild's default.</summary>
    private bool folderNamed;

    /// <summary>The folder's text as the dialog last showed it itself.</summary>
    private string? shownFolder;

    /// <summary>What signs the profile's or the project's ClickOnce publish as it was read, a certificate in Windows by its thumbprint
    /// among them.</summary>
    private ClickOnceSigning? signing;
    private bool filling;
    private bool reading;
    private bool saving;

    /// <summary>Whether a package is being moved to the version with the library it lacks, which the publish waits for.</summary>
    private bool moving;
    private int generation;
    private CancellationTokenSource? reads;

    /// <param name="read">The project evaluated with a profile, configuration, framework and runtime as global properties.</param>
    /// <param name="packages">The folder's packages, for those with no native library for the system chosen.</param>
    /// <param name="save">Writes a profile, asking first where it changes a file there: null once written (or nothing to write),
    /// else why not.</param>
    public PublishDialog(ProjectModel project, string open, string? chosen, Func<string?, string?, string?, string?, CancellationToken, Task<PublishProperties>> read,
        FolderPackages packages, Func<PublishChoice, Task<Words?>> save)
    {
        FormRows.Scope(this);
        this.project = project;
        this.open = open;
        this.read = read;
        this.save = save;
        multi = project.TargetFrameworks.Count > 1;
        older = project.Evaluated?.IsClassic == true;
        string name = System.IO.Path.GetFileNameWithoutExtension(project.Path);
        ShownWords.Set(this, TitleProperty, LaunchWords.PublishTitle(project.Apart is null ? name : project.Shown));
        repositoryBox.PlaceholderText = name.ToLowerInvariant().Replace(' ', '-');
        DialogWidths.Fix(this, DialogWidths.Form);
        problem.Classes.Add(StyleClasses.Error);

        publish.Click += (_, _) => IdeErrors.Observe(PublishAsync());
        saveButton.Click += (_, _) => IdeErrors.Observe(SaveAsync());
        folderRow = BrowseRow.Of(folderBox, BrowseAsync);
        copied.IsVisible = false;
        folderRows = FormRows.Of(LaunchWords.OutputFolderLabel, folderRow, [destination, copied]);
        imageRows = new StackPanel
        {
            Spacing = FormRows.Between,
            Children =
            {
                Row(LaunchWords.ImageLabel, repositoryBox), Row(LaunchWords.TagsLabel, tagBox), Row(LaunchWords.PlatformsLabel, runtimesBox),
                FormRows.Of(LaunchWords.RegistryLabel, registryBox, [imageSaid]),
            },
        };
        certificateRow = BrowseRow.Of(certificateBox, BrowseCertificateAsync);
        clickOnceRows = new StackPanel
        {
            Spacing = FormRows.Between,
            Children = { Row(LaunchWords.ClickOnceVersionLabel, versionBox), FormRows.Of(LaunchWords.CertificateLabel, certificateRow, [certificateSaid]) },
        };
        ComboBoxItem other = new() { [ShownWords.ContentProperty] = older ? LaunchWords.ClickOnceTarget : LaunchWords.ImageTarget };
        ToolButtons.Grey(other, older && !OperatingSystem.IsWindows() ? LaunchWords.ClickOnceOnWindows : null);
        targetBox.ItemsSource = (ComboBoxItem[])[new() { [ShownWords.ContentProperty] = LaunchWords.FolderTarget }, other];
        targetBox.SelectedIndex = 0;
        Closing += (_, _) =>
        {
            reads?.Cancel();
            versionLook?.Stop();
        };

        frameworkBox.ItemsSource = project.TargetFrameworks;
        nameRow = Row(LaunchWords.ProfileNameLabel, nameBox);
        StackPanel options = new() { Spacing = Gaps.Small, Children = { singleFileBox, readyToRunBox, trimBox, aotLinkerBox } };
        StackPanel fields = new()
        {
            Spacing = FormRows.Between,
            Children =
            {
                Row(LaunchWords.ProfileLabel, profileBox),
                nameRow,
                Row(LaunchWords.ConfigurationLabel, configurationBox),
            },
        };
        if (!older || !project.IsWebApplication)
        {
            fields.Children.Insert(fields.Children.Count - 1, Row(LaunchWords.TargetLabel, targetBox));
        }
        if (multi)
        {
            fields.Children.Add(Row(LaunchWords.TargetFrameworkLabel, frameworkBox));
        }
        if (!older)
        {
            fields.Children.Add(Row(LaunchWords.DeploymentLabel, deploymentBox));
            fields.Children.Add(Row(LaunchWords.TargetRuntimeLabel, runtimeBox));
        }
        natives = new MissingNativesNote(project, packages);
        versionLook = new Debounce(TypingPauses.PublishedVersion, LookForVersionAsync);
        natives.Moving += (_, move) =>
        {
            moving = move.UnderWay;
            Enable();
            Say(move.Ended is not { Done: false } failed ? null : failed.Failure(PackagesWords.ChangeFailed(failed.Name)) ?? PackagesWords.ChangeFailed(failed.Name));
        };
        Grid nativesRow = FormRows.Of(null, natives);
        nativesRow[!IsVisibleProperty] = natives[!IsVisibleProperty];
        fields.Children.Add(nativesRow);
        Grid beforehandRow = FormRows.Of(null, beforehand);
        beforehandRow[!IsVisibleProperty] = beforehand[!IsVisibleProperty];
        fields.Children.Add(beforehandRow);
        fields.Children.Add(folderRows);
        fields.Children.Add(imageRows);
        fields.Children.Add(clickOnceRows);
        if (!older)
        {
            fields.Children.Add(Row(LaunchWords.OptionsLabel, options, top: true));
        }
        ShowTarget();

        Content = DialogFooter.Headed(LaunchWords.PublishTitle(project.Apart is null ? name : project.Shown), command, fields, DialogFooter.OkCancel(publish, () => Close(null), problem, saveButton));
        FirstKeys = publish;
        ReadsAsItOpens = true;

        profileBox.SelectionChanged += (_, _) =>
        {
            if (!filling)
            {
                IdeErrors.Observe(LoadAsync(Chosen));
            }
        };
        TypedText.Hear(nameBox, () => Changed());
        targetBox.SelectionChanged += (_, _) =>
        {
            if (!filling)
            {
                // A new profile's offered name follows what it publishes, a name typed kept.
                if (Chosen is null && ((PublishKind[])[PublishKind.Folder, PublishKind.Container, PublishKind.ClickOnce]).Any(kind => ProfileName == PublishProfiles.NewName(profiles, kind)))
                {
                    TypedText.Set(nameBox, PublishProfiles.NewName(profiles, Kind));
                }
                ShowTarget();
                Changed();
            }
        };
        foreach (TextBox box in (TextBox[])[repositoryBox, tagBox, runtimesBox, registryBox, versionBox, certificateBox])
        {
            TypedText.Hear(box, () => Changed());
        }
        TypedText.Hear(versionBox, ShowDestination);
        configurationBox.SelectionChanged += (_, _) => Changed(evaluate: true);
        frameworkBox.SelectionChanged += (_, _) => Changed(evaluate: true);
        runtimeBox.SelectionChanged += (_, _) =>
        {
            if (!filling && runtimeBox.SelectedIndex == Portable && SelfContained)
            {
                // A self-contained app is one system's: going portable makes it framework-dependent.
                filling = true;
                SelfContained = false;
                filling = false;
            }
            Changed(evaluate: true);
        };
        deploymentBox.SelectionChanged += (_, _) =>
        {
            if (!filling && SelfContained && Runtime is null)
            {
                // A self-contained app carries one system's runtime: this machine's unless another is chosen.
                filling = true;
                Choose(runtimeBox, PublishProfiles.CommonRuntimes[0]);
                filling = false;
            }
            Changed(evaluate: true);
        };
        TypedText.Hear(folderBox, () =>
        {
            folderNamed = true;
            Changed();
        });
        foreach (CheckBox box in (CheckBox[])[singleFileBox, readyToRunBox, trimBox])
        {
            box.IsCheckedChanged += (_, _) => Changed();
        }
        ShownWords.Set(aotLinkerBox, ToolTip.TipProperty, LaunchWords.AotLinkerBoxTip);
        aotLinkerBox.IsCheckedChanged += (_, _) => GoWithoutAotLinker?.Invoke(aotLinkerBox.IsChecked != true);
        ListProfiles(chosen);
        IdeErrors.Observe(LoadAsync(Chosen));
    }

    /// <summary>Whether the project is published without that package, as the person chose before.</summary>
    public bool WithoutAotLinker
    {
        init => aotLinkerBox.IsChecked = !value;
    }

    /// <summary>Keeps that choice for the project.</summary>
    public Action<bool>? GoWithoutAotLinker { get; init; }

    /// <summary>Whether the choice of that package is there to be made.</summary>
    public CheckBox AotLinkerBox => aotLinkerBox;

    /// <summary>The project's profiles as the dialog found them.</summary>
    public IReadOnlyList<PublishProfileFile> Profiles => profiles;

    /// <summary>The profile chosen, or null for a new one.</summary>
    public PublishProfileFile? Chosen => (profileBox.SelectedItem as ComboBoxItem)?.Tag as PublishProfileFile;

    /// <summary>The name the profile is saved under: the one chosen, or the one typed for a new one.</summary>
    public string ProfileName
    {
        get => Chosen?.Name ?? (nameBox.Text ?? string.Empty).Trim();
        set => nameBox.Text = value;
    }

    public string Configuration
    {
        get => configurationBox.SelectedItem as string ?? "Release";
        set => Choose(configurationBox, value);
    }

    public string? Framework
    {
        get => multi ? frameworkBox.SelectedItem as string : null;
        set => frameworkBox.SelectedItem = value;
    }

    /// <summary>Whether it publishes the project's container image (the SDK's Container method) rather than to a folder.</summary>
    public bool Container
    {
        get => !older && targetBox.SelectedIndex == OtherTarget;
        set => targetBox.SelectedIndex = value ? OtherTarget : 0;
    }

    /// <summary>Whether it publishes an older project's app for ClickOnce to install.</summary>
    public bool ClickOnce
    {
        get => older && targetBox.SelectedIndex == OtherTarget;
        set => targetBox.SelectedIndex = value ? OtherTarget : 0;
    }

    private PublishKind Kind => Container ? PublishKind.Container : ClickOnce ? PublishKind.ClickOnce : PublishKind.Folder;

    /// <summary>The version ClickOnce installs it as, and the certificate file that signs it, each as typed.</summary>
    public string AppVersion
    {
        get => versionBox.Text ?? string.Empty;
        set => versionBox.Text = value;
    }

    public string Certificate
    {
        get => certificateBox.Text ?? string.Empty;
        set => certificateBox.Text = value;
    }

    /// <summary>A container profile's image name, tag and registry as typed, empty where it leaves them to the SDK.</summary>
    public string ImageName
    {
        get => repositoryBox.Text ?? string.Empty;
        set => repositoryBox.Text = value;
    }

    public string ImageTag
    {
        get => tagBox.Text ?? string.Empty;
        set => tagBox.Text = value;
    }

    public string Registry
    {
        get => registryBox.Text ?? string.Empty;
        set => registryBox.Text = value;
    }

    /// <summary>A container profile's runtimes as typed, several between semicolons; empty for the SDK's own.</summary>
    public string Runtimes
    {
        get => runtimesBox.Text ?? string.Empty;
        set => runtimesBox.Text = value;
    }

    /// <summary>What the dialog says under the registry of where the image goes.</summary>
    public string ImageSaid => imageSaid.Text ?? string.Empty;

    /// <summary>What it says of packages with no native library for the systems chosen.</summary>
    public MissingNativesNote Natives => natives;

    /// <summary>What is known not to work in the app once published, said and nothing more.</summary>
    public IReadOnlyList<Words> Beforehand
    {
        get;
        init
        {
            field = value;
            beforehand.Children.AddRange(value.Select(said => new WrappingWords { Classes = { StyleClasses.Warning }, [ShownWords.TextProperty] = said }));
            beforehand.IsVisible = value.Count > 0;
        }
    } = [];

    /// <summary>The runtime chosen, or null for a portable app.</summary>
    public string? Runtime
    {
        get => runtimeBox.SelectedIndex == Portable ? null : runtimeBox.SelectedItem as string;
        set => ChooseRuntime(value);
    }

    public bool SelfContained
    {
        get => deploymentBox.SelectedIndex == SelfContainedMode;
        set => deploymentBox.SelectedIndex = value ? SelfContainedMode : 0;
    }

    public bool SingleFile
    {
        get => singleFileBox.IsChecked == true && singleFileBox.IsEnabled;
        set => singleFileBox.IsChecked = value;
    }

    public bool ReadyToRun
    {
        get => readyToRunBox.IsChecked == true && readyToRunBox.IsEnabled;
        set => readyToRunBox.IsChecked = value;
    }

    public bool Trimmed
    {
        get => trimBox.IsChecked == true && trimBox.IsEnabled;
        set => trimBox.IsChecked = value;
    }

    /// <summary>The output folder as the profile names it.</summary>
    public string OutputFolder
    {
        get => folderBox.Text ?? string.Empty;
        set => folderBox.Text = value;
    }

    /// <summary>The folder the app lands in, in full, as MSBuild resolves it; null while it is being read.</summary>
    public string? Destination { get; private set; }

    /// <summary>What the dialog says under the folder of where the app lands.</summary>
    public string DestinationSaid => copied.IsVisible ? $"{destination.Text}\n{copied.Text}" : destination.Text ?? string.Empty;

    /// <summary>The dotnet publish command that publishes as the dialog does.</summary>
    public string Command => command.Text ?? string.Empty;

    /// <summary>Why the dialog cannot publish as it stands, or what it is reading; empty when neither.</summary>
    public string Problem => problem.Text ?? string.Empty;

    /// <summary>Whether a profile, or the folder it lands in, is being read.</summary>
    public bool IsReading => reading;

    /// <summary>Chooses a profile by name, or a new one for null, and reads it.</summary>
    public void ChooseProfile(string? name)
    {
        profileBox.SelectedItem = profileBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (i.Tag as PublishProfileFile)?.Name == name || name is null && i.Tag is null);
    }

    /// <summary>Why a publish cannot start now (another build runs), which keeps the dialog open saying so; null when it can.</summary>
    public Func<Words?>? Busy { get; init; }

    /// <summary>Publish: the profile saved, then the dialog closed with the publish to run. Null once closed, else why not.</summary>
    public async Task<string?> PublishAsync()
    {
        if (Busy?.Invoke() is { } busy)
        {
            Say(busy);
            return busy.Shown;
        }
        if (await SaveProfileAsync() is { } refused)
        {
            return refused.Shown;
        }
        PublishOptions options = Options();
        Close(new PublishRequest(project.Path, ProfileName, options.Configuration, multi ? options.Framework : null));
        return null;
    }

    /// <summary>Save: the profile written, the dialog left open on it. Null once saved, else why not.</summary>
    public async Task<string?> SaveAsync()
    {
        if (await SaveProfileAsync() is { } refused)
        {
            return refused.Shown;
        }
        string saved = ProfileName;
        ListProfiles(saved);
        await LoadAsync(Chosen);
        return null;
    }

    private async Task<Words?> SaveProfileAsync()
    {
        if (saving)
        {
            return LaunchWords.SavingAlready;
        }
        if (WhyNot() is { } why)
        {
            Say(why);
            return why;
        }
        string name = ProfileName;
        PublishProfileFile? there = Chosen ?? profiles.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        string file = there?.Path ?? System.IO.Path.Combine(PublishProfiles.Folder(project), $"{name}.pubxml");
        PublishOptions options = Options();
        PublishChoice choice = new(project.Path, there?.Name ?? name, file, options, loaded, Chosen is null ? new Dictionary<string, string>() : raw, multi,
            Chosen is null || options != loaded, Chosen is null && there is not null, older);
        saving = true;
        Enable();
        Words? refused;
        // Not background work: the save may wait on the person's answer, which nothing settling waits for.
        try
        {
            refused = await save(choice);
        }
        finally
        {
            saving = false;
        }
        Enable();
        Say(refused);
        return refused;
    }

    /// <summary>The options as the dialog shows them, the folder null while it is MSBuild's default or an image's.</summary>
    private PublishOptions Options() => new(Configuration, Framework, Runtime, SelfContained && Runtime is not null, !Container && SingleFile, ReadyToRun, Trimmed,
        !Container && folderNamed && OutputFolder.Trim() is { Length: > 0 } folder ? folder : null,
        Container ? new ContainerImage(ImageName.Trim(), Several(ImageTag), Registry.Trim() is { Length: > 0 } registry ? registry : null, Several(Runtimes)) : null,
        ClickOnce ? new ClickOnceApp(AppVersion.Trim(), Certificate.Trim() is { Length: > 0 } key ? key : null) { Counts = loaded?.ClickOnce?.Counts == true } : null);

    /// <summary>A field's values between semicolons as the SDK reads them: trimmed, none empty.</summary>
    private static string Several(string typed) => string.Join(';', typed.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    private Words? WhyNot()
    {
        if (reading)
        {
            return LaunchWords.ReadingProfile;
        }
        if (loaded is null)
        {
            return ShownWords.Of(problem, TextBlock.TextProperty) ?? LaunchWords.ProfileUnread;
        }
        if (Chosen is null)
        {
            string name = ProfileName;
            if (name.Length == 0)
            {
                return LaunchWords.ProfileNeedsName;
            }
            if (name.IndexOfAny([.. System.IO.Path.GetInvalidFileNameChars(), '/', '\\', ';', '%', '$']) >= 0 || name.StartsWith('.'))
            {
                return LaunchWords.ProfileNameRefused(name);
            }
        }
        if (!Container && folderNamed && OutputFolder.Trim().Length == 0)
        {
            return Refusals.NoOutputFolder;
        }
        if (ClickOnce)
        {
            return !ClickOnceApp.Takes(AppVersion.Trim()) ? LaunchWords.ClickOnceVersionRefused
                : Certificate.Trim().Length == 0 && signing?.Thumbprint is null ? LaunchWords.ClickOnceNeedsCertificate : null;
        }
        if (Container && (ImageName.Trim().Contains(' ', StringComparison.Ordinal) || Several(ImageTag).Contains(' ', StringComparison.Ordinal)
            || Several(Runtimes).Contains(' ', StringComparison.Ordinal) || Registry.Trim().Contains(' ', StringComparison.Ordinal)))
        {
            return LaunchWords.ImageTakesNoSpaces;
        }
        return Options().Image?.WhyNotPlatform();
    }

    /// <summary>The profiles in the project's folder for them, then New profile; the one named chosen, else the first that
    /// publishes here, else New profile.</summary>
    private void ListProfiles(string? chosen)
    {
        filling = true;
        try
        {
            profiles = PublishProfiles.Find(PublishProfiles.Folder(project));
            List<ComboBoxItem> items = [];
            foreach (PublishProfileFile each in profiles)
            {
                ComboBoxItem item = new() { [ShownWords.ContentProperty] = each.Remote is null ? Words.Verbatim(each.Name) : LaunchWords.ProfileBy(each.Name, each.Remote), Tag = each };
                ToolButtons.Grey(item, each.WhyNot(older));
                items.Add(item);
            }
            items.Add(new ComboBoxItem { [ShownWords.ContentProperty] = LaunchWords.NewProfile });
            profileBox.ItemsSource = items;
            profileBox.SelectedItem = items.FirstOrDefault(i => i.Tag is PublishProfileFile p && string.Equals(p.Name, chosen, StringComparison.OrdinalIgnoreCase) && p.WhyNot(older) is null)
                ?? items.FirstOrDefault(i => i.Tag is PublishProfileFile p && p.WhyNot(older) is null)
                ?? items[^1];
            TypedText.Set(nameBox, PublishProfiles.NewName(profiles, Kind));
        }
        finally
        {
            filling = false;
        }
    }

    /// <summary>Reads a profile (or the project's defaults, for a new one) through MSBuild and shows what it publishes.</summary>
    private async Task LoadAsync(PublishProfileFile? profile)
    {
        reads?.Cancel();
        CancellationTokenSource cancel = reads = new CancellationTokenSource();
        int mine = ++generation;
        reading = true;
        loaded = null;
        Destination = null;
        nameRow.IsVisible = profile is null;
        bool startsHere = false;
        // Said where the folder will be, muted: reading is no problem.
        Say(null);
        visualStudioCopy = null;
        copied.IsVisible = false;
        ShownWords.Set(destination, TextBlock.TextProperty, profile is null ? LaunchWords.ReadingHowPublishes(project.Shown) : LaunchWords.ReadingProfileNamed(profile.Name));
        Enable();
        using IDisposable held = BackgroundWork.Scope();
        IReadOnlyDictionary<string, string> said;
        try
        {
            said = profile is null ? new Dictionary<string, string>() : PubXml.Read(await File.ReadAllTextAsync(profile.Path, cancel.Token));
        }
        catch (Exception error) when (error is System.Xml.XmlException or IOException or UnauthorizedAccessException)
        {
            Landed(LaunchWords.ProfileDoesNotRead(profile!.Name, RefusedException.Of(error)));
            return;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        string? framework = multi ? said.GetValueOrDefault(MSBuildNames.TargetFramework) is { Length: > 0 } named ? named : project.RunFramework : null;
        IReadOnlyList<string> declared = PublishProfiles.DeclaredConfigurations(project);
        string? configuration = profile is null || !said.ContainsKey(MSBuildNames.Configuration)
            ? said.GetValueOrDefault(MSBuildNames.LastUsedBuildConfiguration) ?? PublishProfiles.ReleaseOf(declared) : null;
        PublishProperties answer;
        try
        {
            answer = await read(profile?.Name, configuration, framework, null, cancel.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (mine != generation)
        {
            return;
        }
        if (answer.Problem is { } failed)
        {
            Landed(failed);
            return;
        }
        raw = said;
        PublishOptions options = PublishProfiles.Options(answer.Values, said, framework, older);
        loaded = options;
        loadedDestination = PublishProfiles.FolderOf(project.Path, answer.Values);
        visualStudioCopy = PublishProfiles.VisualStudioCopy(project.Path, answer.Values);
        clears = older && PublishProfiles.Clears(answer.Values);
        aot = string.Equals(answer.Values.GetValueOrDefault(MSBuildNames.PublishAot), "true", StringComparison.OrdinalIgnoreCase);
        signing = ClickOnceSigning.Of(project.Path, answer.Values);
        evaluated = answer.Values;
        versionLookedFor = null;
        // Off Windows a Windows Forms app is a program its person opens only as published for one system: a new profile begins with this one.
        startsHere = profile is null && options.Runtime is null && !OperatingSystem.IsWindows() && project.HasFormsPackage;
        filling = true;
        try
        {
            List<string> configurations = [.. declared];
            if (!configurations.Contains(options.Configuration, StringComparer.OrdinalIgnoreCase))
            {
                configurations.Add(options.Configuration);
            }
            configurationBox.ItemsSource = configurations;
            Choose(configurationBox, options.Configuration);
            frameworkBox.SelectedItem = options.Framework;
            List<string> runtimes = [];
            foreach (string runtime in (answer.Values.GetValueOrDefault(MSBuildNames.RuntimeIdentifiers) ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Concat(PublishProfiles.RuntimesOf(project)).Concat(options.Runtime is { } own ? [own] : []))
            {
                if (!runtimes.Contains(runtime, StringComparer.OrdinalIgnoreCase))
                {
                    runtimes.Add(runtime);
                }
            }
            runtimeBox.ItemsSource = (object[])[.. DropDown.Choices([LaunchWords.PortableRuntime]), .. runtimes];
            ChooseRuntime(startsHere ? PublishProfiles.CommonRuntimes[0] : options.Runtime);
            SelfContained = options.SelfContained;
            singleFileBox.IsChecked = options.SingleFile;
            readyToRunBox.IsChecked = options.ReadyToRun;
            trimBox.IsChecked = options.Trimmed;
            folderNamed = options.Folder is not null;
            ShowFolder(options.Folder ?? (loadedDestination is { } at ? PublishProfiles.Named(project.Path, at, open) : string.Empty));
            Destination = loadedDestination;
            // A profile's target is its own; a new one's is the one chosen.
            if (profile is not null)
            {
                targetBox.SelectedIndex = options.Image is not null || options.ClickOnce is not null ? OtherTarget : 0;
            }
            TypedText.Set(versionBox, options.ClickOnce?.Version ?? string.Empty);
            TypedText.Set(certificateBox, options.ClickOnce?.KeyFile ?? string.Empty);
            TypedText.Set(repositoryBox, options.Image?.Repository ?? string.Empty);
            TypedText.Set(tagBox, options.Image?.Tag ?? string.Empty);
            TypedText.Set(runtimesBox, options.Image?.Runtimes ?? string.Empty);
            TypedText.Set(registryBox, options.Image?.Registry ?? string.Empty);
            if (answer.Values.GetValueOrDefault(MSBuildNames.AssemblyName) is { Length: > 0 } assembly)
            {
                repositoryBox.PlaceholderText = assembly.ToLowerInvariant().Replace(' ', '-');
            }
            ShowTarget();
        }
        finally
        {
            filling = false;
        }
        Landed(null);

        void Landed(Words? why)
        {
            if (mine != generation)
            {
                return;
            }
            reading = false;
            opening = false;
            Say(why);
            Enable();
            Changed(evaluate: startsHere);
            ReadsAsItOpens = false;
        }
    }

    /// <summary>The options changed: what can be chosen follows, the command says them, and where the app lands is worked out
    /// again by MSBuild when it is its default (a configuration or runtime of its own).</summary>
    private void Changed(bool evaluate = false)
    {
        if (filling)
        {
            return;
        }
        Enable();
        PublishOptions options = Options();
        PublishRequest request = new(project.Path, ProfileName.Length > 0 ? ProfileName : null, options.Configuration, options.Framework)
        {
            Kind = Kind,
        };
        string repository = ImageName.Trim() is { Length: > 0 } named ? named : repositoryBox.PlaceholderText ?? string.Empty;
        string[] tags = Several(ImageTag) is { Length: > 0 } given ? given.Split(';') : ["latest"];
        string[] platforms = Several(Runtimes) is { Length: > 0 } runtimes ? runtimes.Split(';') : [];
        natives.Follow(platforms.Length > 0 && Container ? platforms : Runtime is { } chosen ? [chosen] : Container ? [PublishProfiles.ImageRuntime] : [], Framework);
        Words images = Plural.Listed(Words.Names(tags.Select(tag => $"{repository}:{tag}")));
        Words made = platforms.Length > 0 ? BuildWords.ImagesFor(images, Plural.Listed(Words.Names(platforms))) : images;
        ShownWords.Set(imageSaid, TextBlock.TextProperty, Registry.Trim() is { Length: > 0 } registry
            ? RegistryLogins.GivenLogin() is { } login ? BuildWords.PushesWithLogin(RegistryLogins.HostOf(registry), made, login.User, login.Password)
            : BuildWords.PushesWithDockerLogin(RegistryLogins.HostOf(registry), made)
            : BuildWords.MakesInEngine(made));
        ShownWords.Set(command, TextBlock.TextProperty,
            Words.Verbatim($"dotnet publish {ChildProcesses.Quote(System.IO.Path.GetRelativePath(open, project.Path))} {string.Join(' ', request.Command().Select(ChildProcesses.Quote))}"));
        ShownWords.Set(certificateSaid, TextBlock.TextProperty, Certificate.Trim().Length > 0 ? LaunchWords.CertificateFileSaid
            : signing?.Thumbprint is { } thumbprint ? LaunchWords.CertificateInWindows(thumbprint) : LaunchWords.CertificateWanted);
        if (folderNamed)
        {
            Destination = loaded is not null && options.Folder == loaded.Folder ? loadedDestination
                : OutputFolder.Trim() is { Length: > 0 } typed && !typed.Contains("$(", StringComparison.Ordinal) ? PublishProfiles.Full(project.Path, typed) : null;
        }
        else if (evaluate && loaded is not null && !reading)
        {
            IdeErrors.Observe(DefaultFolderAsync());
        }
        ShowDestination();
        aotLinkerBox.IsVisible = aot && OperatingSystem.IsWindows() && !Container && !AotLinkerPackage.IsIn(project)
            && AotLinkerPackage.Links(Framework ?? project.RunFramework ?? string.Empty, Runtime ?? RuntimeInformation.RuntimeIdentifier);
        if (!reading && !saving)
        {
            Say(WhyNot());
        }
    }

    /// <summary>MSBuild's default folder for the options as they stand, shown once worked out.</summary>
    private async Task DefaultFolderAsync()
    {
        int mine = ++generation;
        CancellationToken cancel = (reads ??= new CancellationTokenSource()).Token;
        using IDisposable held = BackgroundWork.Scope();
        PublishProperties answer;
        try
        {
            answer = await read(Chosen?.Name, Configuration, Framework, Runtime, cancel);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (mine != generation || folderNamed || folderBox.Text != shownFolder || answer.Problem is not null || PublishProfiles.FolderOf(project.Path, answer.Values) is not { } at)
        {
            return;
        }
        ShowFolder(PublishProfiles.Named(project.Path, at, open));
        Destination = at;
        ShowDestination();
    }

    /// <summary>Where the app lands, said under the folder, and under that where Visual Studio copies it on to for a web
    /// profile of its, which dotnet publish leaves where it landed; or, for an older project whose profile asks for what is there
    /// to be deleted, what goes and what stays.</summary>
    private void ShowDestination()
    {
        ShownWords.Set(destination, TextBlock.TextProperty, Destination is { } at ? LaunchWords.PublishesTo(at) : null);
        // Said before it is made: what is installed from there updates to a higher version alone.
        (string Folder, string Version)? installs = ClickOnce && Destination is { } there && ClickOnceApp.Takes(AppVersion.Trim()) ? (there, AppVersion.Trim()) : null;
        if (installs is not null && versionLookedFor?.Of != installs)
        {
            versionLook.Restart();
        }
        Words? also = ClickOnce ? installs is { } asked && versionLookedFor == (asked, true) ? LaunchWords.ClickOnceVersionThere(asked.Version) : LaunchWords.ClickOnceInstalls
            : clears ? LaunchWords.PublishClears : visualStudioCopy is { } copy ? LaunchWords.VisualStudioCopies(copy) : null;
        ShownWords.Set(copied, TextBlock.TextProperty, also);
        copied.IsVisible = also is not null && Destination is not null;
    }

    /// <summary>Looks whether the folder has the version typed already, off the window's thread, as the folder may be a share that
    /// is away: one look at a time, what it found shown only while it is of the folder and version in force, else looked for
    /// again.</summary>
    private async Task LookForVersionAsync()
    {
        if (versionLooking || !ClickOnce || Destination is not { } folder)
        {
            return;
        }
        (string Folder, string Version) of = (folder, AppVersion.Trim());
        IReadOnlyDictionary<string, string> read = evaluated;
        versionLooking = true;
        bool there = await BackgroundWork.Run(() => PublishProfiles.HasVersion(of.Folder, read, of.Version));
        versionLooking = false;
        // Read again meanwhile, the app may have another name.
        versionLookedFor = ReferenceEquals(read, evaluated) ? (of, there) : null;
        ShowDestination();
    }

    /// <summary>What can be chosen now: nothing while reading or saving; single-file and ReadyToRun with a runtime;
    /// trimming for a self-contained app; the target for a new profile alone.</summary>
    private void Enable()
    {
        bool idle = !reading && !saving && !moving && loaded is not null;
        foreach (Control control in (Control[])[configurationBox, frameworkBox, deploymentBox, runtimeBox, folderBox, folderRow.Browse, nameBox, repositoryBox, tagBox, runtimesBox, registryBox, versionBox, certificateBox,
            certificateRow.Browse])
        {
            control.IsEnabled = idle;
        }
        ToolButtons.Grey(targetBox, Chosen is null ? null : LaunchWords.ProfileTargetFixed);
        targetBox.IsEnabled &= idle;
        ToolButtons.Grey(profileBox, saving ? LaunchWords.SavingAlready : reading && opening ? LaunchWords.ReadingProfile : null);
        bool runtime = Runtime is not null;
        ToolButtons.Grey(singleFileBox, runtime ? null : LaunchWords.SingleFileNeedsRuntime);
        ToolButtons.Grey(readyToRunBox, runtime ? null : LaunchWords.ReadyToRunNeedsRuntime);
        ToolButtons.Grey(trimBox, runtime && SelfContained ? null : LaunchWords.TrimNeedsSelfContained);
        foreach (CheckBox box in (CheckBox[])[singleFileBox, readyToRunBox, trimBox])
        {
            box.IsEnabled &= idle;
        }
        publish.IsEnabled = idle && WhyNot() is null;
        saveButton.IsEnabled = publish.IsEnabled;
    }

    private void Say(Words? said) => ShownWords.Set(problem, TextBlock.TextProperty, said);

    /// <summary>The rows of what it publishes to: a folder's, with ClickOnce's where it installs from there, or an image's (which
    /// takes no single file, the SDK's own layout).</summary>
    private void ShowTarget()
    {
        folderRows.IsVisible = !Container;
        imageRows.IsVisible = Container;
        clickOnceRows.IsVisible = ClickOnce;
        singleFileBox.IsVisible = !Container;
    }

    /// <summary>Shows a folder the dialog worked out (the profile's, or MSBuild's default), which is not one typed.</summary>
    private void ShowFolder(string folder)
    {
        shownFolder = folder;
        TypedText.Set(folderBox, folder);
    }

    private static void Choose(ComboBox box, string value) =>
        box.SelectedItem = box.Items.OfType<string>().FirstOrDefault(i => string.Equals(i, value, StringComparison.OrdinalIgnoreCase)) ?? box.SelectedItem;

    /// <summary>A runtime chosen in its list, a portable app's for none.</summary>
    private void ChooseRuntime(string? runtime)
    {
        if (runtime is null)
        {
            runtimeBox.SelectedIndex = Portable;
            return;
        }
        Choose(runtimeBox, runtime);
    }

    private async Task BrowseAsync()
    {
        if (await Pickers.FolderAsync(this, LaunchWords.FolderToPublishTo) is { } path)
        {
            OutputFolder = PublishProfiles.Named(project.Path, PathNames.Canonical(path), open);
        }
    }

    private async Task BrowseCertificateAsync()
    {
        string folder = System.IO.Path.GetDirectoryName(project.Path)!;
        if (await Pickers.FileAsync(this, LaunchWords.CertificateToSignWith, folder, [Pickers.Type(LaunchWords.CertificateFiles, ["*.pfx", "*.p12"])]) is { } path)
        {
            string full = PathNames.Canonical(path);
            Certificate = PathNames.IsUnder(full, open) ? System.IO.Path.GetRelativePath(folder, full) : full;
        }
    }

    private static Control Row(Words label, Control editor, bool top = false) => FormRows.Of(label, editor, top);
}
