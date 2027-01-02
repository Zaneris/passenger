using System.Text.Json;
using System.Xml;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Inspector;
using Passenger.Languages.WinForms;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Xaml;

namespace Passenger.App.LiveTree;

/// <summary>XAML Hot Reload for one inspected app: the XAML files edited since its launch, in the editor or written on disk
/// while not open, each with its text as the app holds it (the build's, read as it launched, else from before its first
/// edit; then the text last applied), applied through the app's inspector (<see cref="LiveApp.ReloadAsync"/>) as a save or
/// Apply Hot Reload Changes asks, and what that came to in Hot Reload's words, each problem at the editor's line. A UI-thread
/// object.</summary>
public sealed class XamlHotReload(LiveApp app, Func<string, TextSnapshot?> texts, Func<string, Task<XamlProject?>> projects)
{
    /// <summary>The text the app holds of each file edited since its launch.</summary>
    private readonly Dictionary<string, string> held = new(PathNames.Comparer);

    /// <summary>Where the lines of each file's text the app holds stand in it now: what the app tells of its XAML is in that text,
    /// the build's or the one last applied, where a debug session's lines stay the build's (#4277).</summary>
    private readonly BuiltLines lines = new(texts);

    /// <summary>The files edited since the app last took them, each with how many edits it has had.</summary>
    private readonly Dictionary<string, int> edited = new(PathNames.Comparer);

    /// <summary>The text each file was last heard written on disk with.</summary>
    private readonly Dictionary<string, string> written = new(PathNames.Comparer);

    /// <summary>The files whose edits the app took since its launch: a .NET MAUI app's go with each update of its code.</summary>
    private readonly HashSet<string> taken = new(PathNames.Comparer);

    /// <summary>How many edits each file had when its text went into a .NET MAUI app's update.</summary>
    private readonly Dictionary<string, int> sent = new(PathNames.Comparer);

    /// <summary>Whether it is a file of the app's framework: an Avalonia app's .axaml (or .xaml), a WPF, .NET MAUI or WinUI
    /// app's .xaml (a WinUI app's said never to reach it, <see cref="Compiled"/>), a Windows Forms app's designer code
    /// (.Designer.cs, .Designer.vb).</summary>
    public bool Takes(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".xaml" => app.Kind is LiveAppKind.Avalonia or LiveAppKind.Wpf or LiveAppKind.Maui or LiveAppKind.WinUI,
        ".axaml" or ".paml" => app.Kind == LiveAppKind.Avalonia,
        ".cs" or ".vb" => app.Kind == LiveAppKind.WinForms && IsDesigner(path),
        _ => false,
    };

    /// <summary>Whether a file's edits may reach an app through its inspector: XAML, or a Windows Forms form's designer code.</summary>
    public static bool Reaches(string path) => Xaml.XamlService.IsXaml(path) || IsDesigner(path);

    private static bool IsDesigner(string path) => DesignerLanguage.Of(path) is { } language && path.EndsWith(language.DesignerExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>What the files' changes are called where Hot Reload says what they came to: design changes for designer code alone.</summary>
    private static string Changes(IEnumerable<string> files) => files.All(IsDesigner) ? "design" : "xaml";

    /// <summary>Whether its XAML reaches the app as code: a .NET MAUI app's, whose code MAUI's source generator writes, taken in
    /// with the program's C# update and patched into its open pages by MAUI's own XAML Incremental Hot Reload.</summary>
    public bool ThroughCode => app.Kind == LiveAppKind.Maui;

    /// <summary>Whether its build compiles its XAML into it, as a WinUI app's is: an edit reaches it only built and run again,
    /// which its apply says. A .NET MAUI app on Windows runs as a WinUI app, its XAML MAUI's, whose edits reach none there.</summary>
    private bool Compiled => app.Kind == LiveAppKind.WinUI;

    /// <summary>Whether a XAML file has been edited since the app last took it.</summary>
    public bool Changed => edited.Count > 0;

    /// <summary>The files that have.</summary>
    public IEnumerable<string> Files => edited.Keys;

    /// <summary>Whether a text of a file is the one the app holds, so the places the app tells of the file are the text's.</summary>
    public bool Holds(string path, string text) => held.TryGetValue(path, out string? holds) && holds == text;

    /// <summary>Whether this file has.</summary>
    public bool Has(string path) => edited.ContainsKey(path);


    /// <summary>Whether its edits wait for the program to run on: asked while it was paused, whose UI answers nothing.</summary>
    public bool Waiting { get; private set; }

    /// <summary>The texts the app's build read of the folder's XAML files of its framework, read off the window's thread as it
    /// launches, which it holds until it takes another: a file's first edit takes it from there, a file written on disk too.</summary>
    public async Task KeepBuiltAsync(IReadOnlyList<string> files)
    {
        UiThread.Check();
        List<string> taken = Compiled ? [] : [.. files.Where(Takes)];
        List<(string Path, string? Text)> read = await BackgroundWork.Run(() => taken.Select(f => (f, EditorArea.Read(f)?.ToString())).ToList());
        foreach ((string path, string? text) in read)
        {
            if (text is not null)
            {
                held.TryAdd(path, text);
            }
        }
    }

    /// <summary>A XAML file of its framework written on disk while it is not open (another editor's save, a checkout): an edit,
    /// from the text the app holds, unless it holds that text already, or the same write was heard before (the IDE's own,
    /// then the watcher's word of it), which is one edit. Whether it is one.</summary>
    public bool Written(string path, string? text)
    {
        UiThread.Check();
        if (!Takes(path) || app.State == LiveAppState.Ended || text is null || (held.TryGetValue(path, out string? holds) && holds == text)
            || (edited.ContainsKey(path) && written.GetValueOrDefault(path) == text))
        {
            return false;
        }
        written[path] = text;
        edited[path] = edited.GetValueOrDefault(path) + 1;
        if (held.TryGetValue(path, out string? from))
        {
            FollowFrom(path, from);
            lines.CarryTo(path, TextSnapshot.From(text));
        }
        return true;
    }

    /// <summary>A XAML file of its framework edited: its text from before is the one the app holds, if it took none since.</summary>
    public void Edited(string path, DocumentChangedEventArgs change)
    {
        UiThread.Check();
        if (!Takes(path) || app.State == LiveAppState.Ended)
        {
            return;
        }
        held.TryAdd(path, change.Before.ToString());
        edited[path] = edited.GetValueOrDefault(path) + 1;
        FollowFrom(path, held[path]);
        lines.Follow(path, change);
    }

    private void FollowFrom(string path, string from)
    {
        if (lines.Known(path) is null)
        {
            lines.BuiltFrom(path, TextSnapshot.From(from));
        }
    }

    /// <summary>The app holds this text of a file from now, which its lines are counted from, those edited since carried on.</summary>
    private void Holds(string path, TextSnapshot text)
    {
        held[path] = text.ToString();
        lines.BuiltFrom(path, text);
    }

    /// <summary>A place the app tells of its XAML as it is in the file's text now, counted as the app counts (<see cref="BuiltLines.InTextNow"/>).</summary>
    public SourcePlace InTextNow(SourcePlace place) => lines.InTextNow(place);

    /// <summary>A place in a file's text now (from zero) as the app tells of it: in the text it holds, as its compiler counts lines.</summary>
    public TextPosition InApp(string path, int line, int column) => lines.ToBuilt(path, line, column);

    /// <summary>Whether a line (from zero) of a file's text now is one of the text the app holds, rather than written since.</summary>
    public bool HoldsLine(string path, int line) => lines.IsBuilt(path, line);

    /// <summary>Applies the files edited (those of <paramref name="only"/>, when named) to the app, each as the editor has it
    /// now; null when none has been. A program paused under the debugger takes none until it runs on (<see cref="Waiting"/>).</summary>
    public async Task<HotReloadOutcome?> ApplyAsync(bool paused, IReadOnlyCollection<string>? only = null)
    {
        int asked = edited.Values.Sum();
        HotReloadOutcome? outcome = await ApplyOnceAsync(paused, only);
        unapplied = outcome is null or { Result: HotReloadResult.Applied or HotReloadResult.NothingToApply } ? null : (asked, outcome);
        return outcome;
    }

    /// <summary>The last apply the app refused, and how many edits it was asked for.</summary>
    private (int Edits, HotReloadOutcome Outcome)? unapplied;

    /// <summary>Why the edits still wait, where the app refused them and none has been made since.</summary>
    public Words? WhyWaiting => Changed && unapplied is { } last && last.Edits == edited.Values.Sum() ? last.Outcome.Said : null;

    /// <summary>Whether a save is to ask for the edits, as <see cref="HotReload.AsksAtSave"/> says of C#'s.</summary>
    public bool AsksAtSave => Changed && (WhyWaiting is null || unapplied?.Outcome.Result == HotReloadResult.Errors);

    private async Task<HotReloadOutcome?> ApplyOnceAsync(bool paused, IReadOnlyCollection<string>? only)
    {
        UiThread.Check();
        List<string> files = [.. edited.Keys.Where(f => only is null || only.Contains(f, PathNames.Comparer))];
        if (files.Count == 0)
        {
            return null;
        }
        Words named = Words.Names([.. files.Select(f => Path.GetFileName(f))]).Aggregate(Clauses.Beside);
        string changes = Changes(files);
        if (Compiled || app.MakesNoCode)
        {
            files.ForEach(f => edited.Remove(f));
            return new HotReloadOutcome(HotReloadResult.Failed,
                app.MakesNoCode ? Refusals.XamlMakesNoCode(named, app.Name)
                : app.Plan?.BuildsMaui == true ? Refusals.MauiXamlNotOnWindows(named, app.Name) : Refusals.XamlCompiledIntoApp(named, app.Name));
        }
        if (ThroughCode)
        {
            return new HotReloadOutcome(HotReloadResult.Failed, LiveTreeWords.ChangesThroughCode(changes, named, app.Name));
        }
        if (paused)
        {
            Waiting = true;
            return new HotReloadOutcome(HotReloadResult.NothingToApply, LiveTreeWords.ChangesApplyLater(changes, named));
        }
        Waiting = false;
        using IDisposable working = BackgroundWork.Scope();
        if (app.State != LiveAppState.Connected)
        {
            return new HotReloadOutcome(HotReloadResult.Failed, app.State switch
            {
                LiveAppState.Waiting => LiveTreeWords.ChangesWait(changes, named, app.Name),
                LiveAppState.Refused => LiveTreeWords.ChangesCannotReach(changes, named, app.Name, app.Problem ?? Words.Verbatim(string.Empty)),
                _ => LiveTreeWords.ChangesCannotReachEnded(changes, named, app.Name),
            });
        }
        List<(string File, XamlReloaded Reloaded, TextSnapshot Text, Words? Why)> done = [];
        foreach (string file in files)
        {
            if (await ReloadAsync(file) is { } reloaded)
            {
                done.Add(reloaded);
            }
        }
        return Outcome(done);
    }

    /// <summary>For a .NET MAUI app's update of its code: each XAML file it took edits of or has edits for, as the editor has
    /// it (as the app holds it while the program is <paramref name="paused"/>, whose pages take it once it runs on), with
    /// the text the app holds; the edits each has had are kept, so one made as the update is made is the next's.</summary>
    public IReadOnlyList<HotReloadMarkup> Markup(bool paused)
    {
        UiThread.Check();
        List<HotReloadMarkup> files = [];
        sent.Clear();
        foreach (string file in taken.Union(edited.Keys, PathNames.Comparer).Order(PathNames.Comparer))
        {
            if (texts(file) is { } text && held.GetValueOrDefault(file) is { } before)
            {
                files.Add(new HotReloadMarkup(file, paused ? before : text.ToString(), before));
                sent[file] = edited.GetValueOrDefault(file);
            }
        }
        return files;
    }

    /// <summary>How many updates MAUI's XAML Incremental Hot Reload has heard in the app, asked before one its XAML goes in;
    /// null where its inspector cannot say.</summary>
    public async Task<int?> UpdatesHeardAsync()
    {
        UiThread.Check();
        if (app.State != LiveAppState.Connected)
        {
            return null;
        }
        try
        {
            return await app.UpdatesHeardAsync();
        }
        catch (LiveAppException)
        {
            return null;
        }
    }

    /// <summary>What a .NET MAUI app's XAML edits came to once the update of its code (<paramref name="code"/>) was made of
    /// <paramref name="markup"/>: each file's open pages as MAUI patched them, said by its inspector from the update after the
    /// <paramref name="heard"/> ones; nothing to say where no file was edited or the update was not taken (its errors, the
    /// update's own, keep the edits for the next).</summary>
    public async Task<HotReloadOutcome?> UpdatedAsync(HotReloadOutcome code, IReadOnlyList<HotReloadMarkup> markup, int? heard, bool paused)
    {
        UiThread.Check();
        List<HotReloadMarkup> files = [.. markup.Where(m => edited.ContainsKey(m.Path))];
        if (files.Count == 0 || code.Result is not (HotReloadResult.Applied or HotReloadResult.NothingToApply))
        {
            return null;
        }
        Words named = Words.Names([.. files.Select(f => Path.GetFileName(f.Path))]).Aggregate(Clauses.Beside);
        Waiting = paused;
        if (paused)
        {
            // The update kept the XAML as the app holds it: the edits go in with the next, once the program runs on.
            return new HotReloadOutcome(HotReloadResult.NothingToApply, LiveTreeWords.ChangesApplyLater("xaml", named));
        }
        foreach (HotReloadMarkup file in markup)
        {
            Took(file);
        }
        if (code.Result == HotReloadResult.NothingToApply)
        {
            return null;
        }
        if (heard is not int before)
        {
            return new HotReloadOutcome(HotReloadResult.Failed, LiveTreeWords.MauiCannotSay(named, app.Name, app.Problem ?? LiveTreeWords.InspectorNotConnected));
        }
        // MAUI patches nothing of a change of comments or of the white space between tags alone, which shows as it is.
        List<HotReloadMarkup> patched = [.. files.Where(f => !ReadsSame(f.Before, f.Text))];
        if (patched.Count == 0)
        {
            return new HotReloadOutcome(HotReloadResult.NothingToApply, LiveTreeWords.ChangeNothingShown(named, app.Name)) { Files = [.. files.Select(f => f.Path)] };
        }
        List<(string File, XamlReloaded Reloaded, TextSnapshot Text, Words? Why)> done = [];
        foreach (HotReloadMarkup file in patched)
        {
            TextSnapshot text = new TextDocument(file.Text).Snapshot;
            XamlProject? project = await projects(file.Path);
            // As MAUI's loader reads it, its implicit namespaces declared.
            string declared = Passenger.Xaml.Features.MauiPreviewText.Declared(file.Text);
            // Its path in the project, by which MAUI's build names what it made of the file.
            string relative = project is null ? Path.GetFileName(file.Path) : PathNames.Relative(file.Path, project.Folder) ?? Path.GetFileName(file.Path);
            XamlChange change = new(file.Path, declared, Passenger.Xaml.Features.MauiPreviewText.Declared(file.Before), project?.AssemblyName ?? string.Empty, relative)
            {
                Heard = before,
                Class = XamlFile.ClassAttribute(Passenger.Xaml.Syntax.XmlTree.Parse(declared))?.Value,
                Whole = code.Remade.Contains(file.Path, PathNames.Comparer) || MarkupChanged(file.Before, file.Text) ? true : null,
            };
            try
            {
                done.Add((file.Path, await app.ReloadAsync(change), text, null));
            }
            catch (LiveAppException failed)
            {
                done.Add(Refusal(file.Path, text, LiveTreeWords.WentIntoCodeUnsaid(Path.GetFileName(file.Path), app.Name, failed.Why)));
            }
        }
        return Outcome(done);
    }

    /// <summary>Whether two texts of a .NET MAUI XAML file read the same as XML but for comments and the white space between
    /// tags, each element's attributes in any order; false for a text that does not read.</summary>
    private static bool ReadsSame(string before, string now)
    {
        try
        {
            using XmlReader was = MauiReader(before);
            using XmlReader read = MauiReader(now);
            while (true)
            {
                bool more = was.Read();
                if (more != read.Read())
                {
                    return false;
                }
                if (!more)
                {
                    return true;
                }
                if (was.NodeType != read.NodeType || was.Name != read.Name || was.Value != read.Value || !Attributes(was).SequenceEqual(Attributes(read)))
                {
                    return false;
                }
            }
        }
        catch (XmlException)
        {
            return false;
        }

        static XmlReader MauiReader(string text) => XmlReader.Create(new StringReader(Passenger.Xaml.Features.MauiPreviewText.Declared(text)),
            new XmlReaderSettings { IgnoreComments = true, IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Prohibit });

        static List<(string, string)> Attributes(XmlReader reader)
        {
            List<(string, string)> attributes = [];
            for (bool at = reader.MoveToFirstAttribute(); at; at = reader.MoveToNextAttribute())
            {
                attributes.Add((reader.Name, reader.Value));
            }
            reader.MoveToElement();
            return [.. attributes.OrderBy(a => a.Item1, StringComparer.Ordinal).ThenBy(a => a.Item2, StringComparer.Ordinal)];
        }
    }

    /// <summary>Whether a .NET MAUI XAML file's change reaches a markup extension, a C# expression or a property written as
    /// an element, any of which MAUI's patch of an open page may pass over without a word, so the page is made again.</summary>
    private static bool MarkupChanged(string before, string now)
    {
        try
        {
            return !Markup(before).SequenceEqual(Markup(now));
        }
        catch (XmlException)
        {
            return true;
        }

        static List<string> Markup(string text)
        {
            List<string> found = [];
            using XmlReader reader = XmlReader.Create(new StringReader(Passenger.Xaml.Features.MauiPreviewText.Declared(text)),
                new XmlReaderSettings { IgnoreComments = true, IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Prohibit });
            reader.MoveToContent();
            while (!reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName.Contains('.', StringComparison.Ordinal))
                {
                    found.Add(reader.ReadOuterXml());
                    continue;
                }
                if (reader.NodeType == XmlNodeType.Element)
                {
                    string element = reader.Name;
                    for (bool at = reader.MoveToFirstAttribute(); at; at = reader.MoveToNextAttribute())
                    {
                        if (reader.Value.TrimStart().StartsWith('{') && !reader.Value.TrimStart().StartsWith("{}", StringComparison.Ordinal))
                        {
                            found.Add($"{element} {reader.Name}={reader.Value}");
                        }
                    }
                    reader.MoveToElement();
                }
                reader.Read();
            }
            found.Sort(StringComparer.Ordinal);
            return found;
        }
    }

    /// <summary>A file's text in a .NET MAUI app's update the app took: what it holds from now, its edits since the next's.</summary>
    private void Took(HotReloadMarkup file)
    {
        Holds(file.Path, TextSnapshot.From(file.Text));
        taken.Add(file.Path);
        if (sent.TryGetValue(file.Path, out int edits) && edited.GetValueOrDefault(file.Path) == edits)
        {
            edited.Remove(file.Path);
        }
    }

    /// <summary>One file's text applied, or null when it is gone, is no XAML of a project Passenger reads, or is designer code
    /// whose edits changed no statement.</summary>
    private async Task<(string, XamlReloaded, TextSnapshot, Words?)?> ReloadAsync(string file)
    {
        int edits = edited[file];
        if (texts(file) is not { } text)
        {
            edited.Remove(file);
            return null;
        }
        if (IsDesigner(file))
        {
            return await DesignedAsync(file, text, edits);
        }
        if (await projects(file) is not { } project || project.UriOf(file) is not { } uri)
        {
            return Refusal(file, text, LiveTreeWords.InNoXamlProject(Path.GetFileName(file)));
        }
        string shown = text.ToString();
        XamlChange change = new(file, shown, held.GetValueOrDefault(file), project.AssemblyName, uri)
        {
            CompiledBindings = app.Kind == LiveAppKind.Avalonia ? project.CompilesBindings : null,
        };
        XamlReloaded reloaded;
        try
        {
            reloaded = await app.ReloadAsync(change);
        }
        catch (LiveAppException failed)
        {
            return Refusal(file, text, LiveTreeWords.CouldNotReachApp(Path.GetFileName(file), app.Name, failed.Why));
        }
        if (reloaded.Refused is null)
        {
            Holds(file, text);
            // An edit made while the app took it is the next one's.
            if (edited.GetValueOrDefault(file) == edits)
            {
                edited.Remove(file);
            }
        }
        return (file, reloaded, text, null);
    }

    /// <summary>A form's designer code applied: what its edits since the app took it changed, run in the app's open forms of
    /// its class; null where they changed no statement.</summary>
    private async Task<(string, XamlReloaded, TextSnapshot, Words?)?> DesignedAsync(string file, TextSnapshot text, int edits)
    {
        string shown = text.ToString();
        if (held.GetValueOrDefault(file) is not { } before)
        {
            return Refusal(file, text, LiveTreeWords.BuiltUnknown(Path.GetFileName(file), app.Name));
        }
        IReadOnlyList<DesignerEdit> changed = await BackgroundWork.Run(() => DesignerCode.Changed(before, shown, DesignerLanguage.Of(file)));
        List<string> objects = [];
        List<XamlProblem> problems = [];
        if (changed.FirstOrDefault(e => e.Unapplied is not null) is { Unapplied: { } why })
        {
            return Refusal(file, text, LiveTreeWords.EditCannotReach(Path.GetFileName(file), app.Name, why));
        }
        foreach (DesignerEdit edit in changed)
        {
            DesignedChange change = new(file, edit.Class, [.. edit.Source.Usings, .. edit.Source.IsBasic ? SdkUsings.BasicForms : WinForms.FormDesign.ImplicitUsings],
                JsonSerializer.Serialize([.. edit.Statements], FormDesignWire.Statements), edit.Lines, edit.Gone,
                edit.Unhooked.Count == 0 ? null : JsonSerializer.Serialize([.. edit.Unhooked], FormDesignWire.Statements))
            {
                Rooted = edit.Source.IsBasic,
            };
            try
            {
                XamlReloaded taken = await app.DesignedAsync(change);
                objects.AddRange(taken.Objects);
                problems.AddRange(taken.Problems);
            }
            catch (LiveAppException failed)
            {
                return Refusal(file, text, LiveTreeWords.CouldNotReachApp(Path.GetFileName(file), app.Name, failed.Why));
            }
        }
        Holds(file, text);
        if (edited.GetValueOrDefault(file) == edits)
        {
            edited.Remove(file);
        }
        return changed.Count == 0 ? null : (file, new XamlReloaded(objects, null, problems), text, null);
    }

    /// <summary>What the files came to, said as one: refused (with an error the XAML's own, else a change only a build makes),
    /// applied, or made into nothing open.</summary>
    private HotReloadOutcome Outcome(List<(string File, XamlReloaded Reloaded, TextSnapshot Text, Words? Why)> done)
    {
        List<Problem> problems = [.. done.SelectMany(d => d.Reloaded.Problems.Select(p => ProblemOf(d.File, d.Text, p)))];
        List<Words> refused = [.. done.Where(d => d.Reloaded.Refused is not null).Select(Placed)];
        List<Words> applied = [.. done.Where(d => d.Reloaded.Refused is null && d.Reloaded.Objects.Count > 0)
            .Select(d => LiveTreeWords.FileAndMade(Path.GetFileName(d.File), Plural.Listed(Words.Names(d.Reloaded.Objects.Distinct()))))];
        List<string> unmade = [.. done.Where(d => d.Reloaded.Refused is null && d.Reloaded.Objects.Count == 0).Select(d => Path.GetFileName(d.File))];
        List<Words> said = [];
        if (applied.Count > 0)
        {
            said.Add(LiveTreeWords.ChangesApplied(Changes(done.Select(d => d.File)), applied.Aggregate(Clauses.Beside)));
        }
        if (unmade.Count > 0)
        {
            said.Add(LiveTreeWords.NothingMadeFrom(app.Name, Plural.Listed(Words.Names(unmade)), unmade.Count));
        }
        said.AddRange(refused);
        HotReloadResult result = refused.Count == 0 ? (applied.Count > 0 ? HotReloadResult.Applied : HotReloadResult.NothingToApply)
            : problems.Any(p => p.Severity == ProblemSeverity.Error) ? HotReloadResult.Errors
            : HotReloadResult.RestartNeeded;
        return new HotReloadOutcome(result, said.Count == 0 ? Words.Verbatim(string.Empty) : said.Aggregate(Clauses.Then))
        {
            Problems = problems,
            Files = [.. done.Where(d => d.Reloaded.Refused is null).Select(d => d.File)],
        };
    }

    /// <summary>Why a file did not apply, in Passenger's words where it refused it, else the app's, with the editor's line of its
    /// first error that names one.</summary>
    private static Words Placed((string File, XamlReloaded Reloaded, TextSnapshot Text, Words? Why) done) =>
        done.Reloaded.Problems.FirstOrDefault(p => p.Error && p.Line is not null) is { Line: int line } first
            ? LiveTreeWords.RefusedAtLine(done.Why ?? Words.Verbatim(done.Reloaded.Refused!), AppPlaces.PositionOf(done.File, line, first.Column ?? 1, done.Text).Line + 1)
            : done.Why ?? Words.Verbatim(done.Reloaded.Refused!);

    /// <summary>A file Passenger refused before the app took it: its refusal's English as the app's answer would carry it, and
    /// its words.</summary>
    private static (string File, XamlReloaded Reloaded, TextSnapshot Text, Words? Why) Refusal(string file, TextSnapshot text, Words why) => (file, new XamlReloaded([], why.English, []), text, why);

    /// <summary>A problem the app's XAML compiler named, at the editor's line of the text it was given.</summary>
    private static Problem ProblemOf(string file, TextSnapshot text, XamlProblem problem) => new(
        problem.Error ? ProblemSeverity.Error : ProblemSeverity.Warning,
        problem.Message,
        null,
        file,
        problem.Line is int line ? AppPlaces.PositionOf(file, line, problem.Column ?? 1, text) : new TextPosition(0, 0),
        null);
}
