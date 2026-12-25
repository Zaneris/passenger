using System.Reflection;
using Avalonia.Platform.Storage;
using Passenger.App;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>The system's panel for a file to save in, with a stand-in for it that closes on the names a test types and then adds an
/// extension as Avalonia's own do on Linux, by Avalonia's own code, so one that does it otherwise is found here.</summary>
public sealed class PickersTests
{
    private static readonly FilePickerFileType Csv = new("CSV") { Patterns = ["*.csv"] }, Texts = new("Text") { Patterns = ["*.txt", "*.md"] }, All = new("All") { Patterns = ["*"] };

    /// <summary>A stand-in for a Linux panel: what it is asked with is kept, and what a person types in it told in turn.</summary>
    public class LinuxPanel : DispatchProxy
    {
        public Queue<(string Typed, int? Kind)> Types { get; } = [];

        public List<FilePickerSaveOptions> Asked { get; } = [];

        protected override object? Invoke(MethodInfo? method, object?[]? arguments)
        {
            switch (method!.Name)
            {
                case nameof(IStorageProvider.SaveFilePickerWithResultAsync):
                    FilePickerSaveOptions options = (FilePickerSaveOptions)arguments![0]!;
                    Asked.Add(options);
                    (string typed, int? at) = Types.Dequeue();
                    FilePickerFileType? kind = at is { } place ? options.FileTypeChoices![place] : null;
                    Type helpers = typeof(IStorageProvider).Assembly.GetType("Avalonia.Platform.Storage.FileIO.StorageProviderHelpers", throwOnError: true)!;
                    string named = (string)helpers.GetMethod("NameWithExtension", BindingFlags.Static | BindingFlags.Public)!.Invoke(null, [typed, options.DefaultExtension, kind])!;
                    return Task.FromResult(new SaveFilePickerResult { File = typed.Length == 0 ? null : FileOf(named), SelectedFileType = kind });
                case nameof(IStorageProvider.TryGetFolderFromPathAsync):
                    return Task.FromResult<IStorageFolder?>(null);
                default:
                    throw new NotSupportedException(method.Name);
            }
        }
    }

    /// <summary>A file of the panel's answer, which has only its path.</summary>
    public class PickedFile : DispatchProxy
    {
        public string At { get; set; } = string.Empty;

        protected override object? Invoke(MethodInfo? method, object?[]? arguments) => method!.Name == "get_Path" ? new Uri("file://" + Uri.EscapeDataString(At).Replace("%2F", "/", StringComparison.Ordinal)) : throw new NotSupportedException(method.Name);
    }

    private static IStorageFile FileOf(string path)
    {
        IStorageFile file = DispatchProxy.Create<IStorageFile, PickedFile>();
        ((PickedFile)file).At = path;
        return file;
    }

    /// <summary>What was typed with no extension is asked about by the name it is saved as, once, and going back opens the panel again; a
    /// name typed whole was asked about by the panel.</summary>
    [Fact]
    public async Task A_file_is_replaced_only_once_the_person_was_asked_about_its_very_name()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' own panel adds the extension before it asks");
        string folder = PathNames.Canonical(TestFolders.Create("picked-")), there = Path.Combine(folder, "list.csv");
        await File.WriteAllTextAsync(there, "kept", TestContext.Current.CancellationToken);
        List<string> asked = [];
        async Task<string?> SaveAsync(bool agrees, params string[] types)
        {
            IStorageProvider panel = DispatchProxy.Create<IStorageProvider, LinuxPanel>();
            LinuxPanel person = (LinuxPanel)panel;
            Array.ForEach(types, typed => person.Types.Enqueue((typed.Length == 0 ? typed : Path.Combine(folder, typed), 0)));
            asked.Clear();
            string? saved = await Pickers.SaveAsync(panel, new FilePickerSaveOptions { DefaultExtension = "csv", FileTypeChoices = [Csv], ShowOverwritePrompt = true }, addsLate: true, file =>
            {
                asked.Add(file);
                return Task.FromResult(agrees);
            });
            Assert.True(person.Types.Count == 0, "the panel did not open again for a person who went back");
            Assert.All(person.Asked, options => Assert.True(options.ShowOverwritePrompt, "GTK's panel is not told to ask before a file is replaced"));
            return saved;
        }

        Assert.Equal(there, await SaveAsync(agrees: true, "list"));
        Assert.Equal([there], asked);
        Assert.Equal(Path.Combine(folder, "other.csv"), await SaveAsync(agrees: false, "list", "other"));
        Assert.Equal([there], asked);
        Assert.Null(await SaveAsync(agrees: false, "list", ""));
        Assert.Equal(there, await SaveAsync(agrees: false, "list.csv"));
        Assert.True(asked.Count == 0, "the panel asked about this very name, and the person is asked again");
        Assert.Equal(Path.Combine(folder, "new.csv"), await SaveAsync(agrees: false, "new"));
        Assert.True(asked.Count == 0, "the person is asked about a file that isn't there");
    }

    /// <summary>Whichever kind was chosen, and with none, the name comes back as it was typed, and the kind as it was given.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(null)]
    public async Task A_name_comes_back_from_the_panel_as_it_was_typed(int? kind)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' own panel adds the extension itself");
        FilePickerFileType[] kinds = [Csv, Texts, All];
        foreach (string typed in new[] { "/somewhere/list", "/somewhere/list.txt", "/somewhere.d/list", "/somewhere/list of 2.5" })
        {
            IStorageProvider panel = DispatchProxy.Create<IStorageProvider, LinuxPanel>();
            ((LinuxPanel)panel).Types.Enqueue((typed, kind));
            (string? path, FilePickerFileType? chosen) = await SavePanel.AskAsync(panel, new FilePickerSaveOptions { DefaultExtension = "csv", FileTypeChoices = kinds, SuggestedFileType = Texts }, addsLate: true);
            Assert.Equal(typed, path);
            Assert.Same(kind is { } at ? kinds[at] : null, chosen);
            FilePickerSaveOptions asked = ((LinuxPanel)panel).Asked.Single();
            Assert.Same(asked.FileTypeChoices![1], asked.SuggestedFileType);
        }
    }
}
