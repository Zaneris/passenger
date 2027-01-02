using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Passenger.TestTables;

namespace Passenger.AotLinkerTests;

/// <summary>What the package links does what .NET promises of it, and stops what Windows' protections stop. Each fault these name once linked
/// without a word: only running the programs showed it (#3781).</summary>
public sealed partial class LinkedAppsTests(PublishedApps apps)
{
    /// <summary>How Windows ends a program that finds itself attacked (__fastfail), and .NET one whose managed stack was overrun.</summary>
    private const int Stopped = unchecked((int)0xC0000409), StoppedByDotnet = unchecked((int)0xC0000602);

    /// <summary>How Windows ends a program whose stack is full.</summary>
    private const int StackFull = unchecked((int)0xC00000FD);

    private const string Guarded = "<ControlFlowGuard>Guard</ControlFlowGuard>";

    [Fact]
    public void A_program_does_all_that_it_does_run_without_native_aot()
    {
        apps.Needed();
        Cases.Each(PublishedApps.Frameworks.SelectMany(f => (string[])["", Guarded], (f, p) => (Framework: f, Properties: p)), row =>
        {
            string program = Path.Combine(apps.Of("Checks", row.Framework, row.Properties), "Checks.exe");
            Ran ran = PublishedApps.Run(program, Checked);
            Assert.True(ran.Code == 0 && Ok().Count(ran.Said) == 10, $"exit {ran.Code}:\n{ran.Said}");
            Ran plain = PublishedApps.Run(Path.Combine(apps.WithoutAot("Checks", row.Framework), "Checks.exe"), Checked);
            Assert.Equal((plain.Code, plain.Said), (ran.Code, ran.Said));
            // What nobody catches ends it, with every method on the way named.
            Ran crashed = PublishedApps.Run(program, ["crash"]);
            Assert.True(crashed.Code == Stopped && crashed.Said.Contains("InvalidOperationException: meant", StringComparison.Ordinal) && Deep().Count(crashed.Said) == 4, $"exit {crashed.Code}:\n{crashed.Said}");
        });
    }

    /// <summary>What the program that checks itself is started with, and looks for.</summary>
    private static readonly string[] Checked = ["one", "zwei ü"];

    /// <summary>Containers of a Windows that has no C++ runtime, where the program is all that comes to it, with what a program that Microsoft's linker
    /// made can't do there either: the smallest Windows makes no certificate for a TLS talk.</summary>
    private static readonly (string Variable, string[] Fails)[] Bare = [("PASSENGER_AOT_SERVER_CORE", []), ("PASSENGER_AOT_NANO_SERVER", ["a TLS talk with itself"])];

    [Fact]
    public void A_program_runs_on_a_windows_that_has_no_cpp_runtime()
    {
        apps.Needed();
        Assert.SkipWhen(Bare.All(b => Image(b.Variable).Length == 0), $"{string.Join(" and ", Bare.Select(b => b.Variable))} name no image of a Windows without a C++ runtime");
        Cases.Each(PublishedApps.Frameworks.SelectMany(f => Bare, (f, b) => (Framework: f, b.Variable, b.Fails)), row =>
        {
            string image = Image(row.Variable), folder = apps.Of("Checks", row.Framework);
            Assert.True(image.Length > 0, $"{row.Variable} names no image");
            Ran InIt(params string[] command) => PublishedApps.Run("docker", ["run", "--rm", "-v", $@"{folder}:C:\app:ro", image, .. command], null, TimeSpan.FromMinutes(10));
            // The container's plain user is none this machine knows, and the folder lies among the user's own: everyone may read and run what is in it.
            Ran given = PublishedApps.Run("icacls", [folder, "/grant", "*S-1-1-0:(OI)(CI)RX", "/T", "/Q"]);
            Assert.True(given.Code == 0, $"{folder} was not given to the container's user, {given.Code}:\n{given.Said}");
            Ran runtime = InIt("cmd", "/c", @"copy /b C:\app\Checks.exe NUL && if exist C:\Windows\System32\vcruntime140.dll (echo has one) else (echo has none)");
            Assert.True(runtime.Code == 0 && runtime.Said.Contains("has none", StringComparison.Ordinal), $"The container could not read {folder}, or has a C++ runtime, {runtime.Code}:\n{runtime.Said}");
            Ran ran = InIt([@"C:\app\Checks.exe", .. Checked]);
            string[] failed = [.. Failed().Matches(ran.Said).Select(m => m.Groups["what"].Value)];
            Assert.True(ran.Code == row.Fails.Length && Ok().Count(ran.Said) == 10 - row.Fails.Length && failed.SequenceEqual(row.Fails), $"exit {ran.Code}:\n{ran.Said}");
        }, row => $"{row.Framework} {row.Variable}");
    }

    private static string Image(string variable) => Environment.GetEnvironmentVariable(variable) ?? string.Empty;

    /// <summary>Native code's own frames larger than a page, each of which the start-up code probes: with the room for it the program does as it should,
    /// and without it ends as any does whose stack is full. With a page left out it would end at another's memory (0xC0000005) either way.</summary>
    [Fact]
    public void Frames_larger_than_a_page_grow_the_stack_and_end_at_its_end()
    {
        apps.Needed();
        Cases.Each(PublishedApps.Frameworks, framework =>
        {
            string program = Path.Combine(apps.Of("Stack", framework), "Stack.exe");
            Ran ran = PublishedApps.Run(program, []), ended = PublishedApps.Run(program, ["ends"]);
            Assert.True(ran.Code == 0 && ran.Said.Contains("8 right", StringComparison.Ordinal), $"exit {ran.Code}:\n{ran.Said}");
            Assert.True(ended.Code == StackFull, $"exit {ended.Code}:\n{ended.Said}");
        });
    }

    [Fact]
    public void A_web_api_answers_with_the_server_garbage_collector_and_its_runtime_events_heard()
    {
        apps.Needed();
        Cases.Each(PublishedApps.Frameworks, framework =>
        {
            Ran ran = PublishedApps.Run(Path.Combine(apps.Of("Web", framework), "Web.exe"), []);
            Assert.True(ran.Code == 0 && ran.Said.Contains("server GC True", StringComparison.Ordinal) && ran.Said.Contains("wrong 0,", StringComparison.Ordinal), $"exit {ran.Code}:\n{ran.Said}");
            // Each thread's sampling starts from numbers of its own, made as the thread begins: none where that never runs.
            Assert.True(int.Parse(Sampled().Match(ran.Said).Groups[1].Value) > 100, ran.Said);
        });
    }

    [Fact]
    public void An_avalonia_app_opens_its_window_and_draws()
    {
        apps.Needed();
        Cases.Each(PublishedApps.Frameworks, framework =>
        {
            string folder = apps.Of("Window", framework), said = Path.Combine(folder, "said.txt");
            Ran ran = PublishedApps.Run(Path.Combine(folder, "Window.exe"), [said]);
            string told = File.Exists(said) ? File.ReadAllText(said) : ran.Said;
            Assert.True(ran.Code == 0 && told.Contains("clicks 3, box zwei ü!!!, rows drawn 8, last Row 4000", StringComparison.Ordinal), $"exit {ran.Code}: {told}");
        });
    }

    [Fact]
    public void A_library_works_in_another_program_on_threads_begun_before_it_came_and_after()
    {
        apps.Needed();
        Cases.Each(PublishedApps.Frameworks, InThisProgram);
    }

    private unsafe void InThisProgram(string framework)
    {
        using ManualResetEventSlim loaded = new();
        nint library = 0;
        int first = 0;
        // A thread's own count is 1 at its first call, wherever its storage was made.
        void Call()
        {
            loaded.Wait();
            if (((delegate* unmanaged[Cdecl]<int>)NativeLibrary.GetExport(library, "each_thread"))() == 1)
            {
                Interlocked.Increment(ref first);
            }
        }
        Thread[] threads = [.. Enumerable.Range(0, 16).Select(_ => new Thread(Call))];
        Array.ForEach(threads[..8], t => t.Start());
        library = NativeLibrary.Load(Path.Combine(apps.Of("Library", framework), "Library.dll"));
        loaded.Set();
        Array.ForEach(threads[8..], t => t.Start());
        Array.ForEach(threads, t => t.Join());
        Assert.Equal(16, first);
        Assert.Equal(42, ((delegate* unmanaged[Cdecl]<int, int, int>)NativeLibrary.GetExport(library, "add"))(20, 22));
        Assert.Equal(7, ((delegate* unmanaged[Cdecl]<int>)NativeLibrary.GetExport(library, "caught"))());
        Assert.Equal("3: zwei ü", Marshal.PtrToStringUTF8((nint)((delegate* unmanaged[Cdecl]<int, byte*>)NativeLibrary.GetExport(library, "text"))(3)));
    }

    /// <summary>What the attacked app is started with and how it ends: with the plain program, then with control flow guard. An overrun of 8 bytes harms
    /// nothing. A frame aligned to 64 lies elsewhere at each run, so its overrun goes far enough for all.</summary>
    private static readonly (string[] Arguments, int Plain, int Guarded)[] Attacks =
    [
        (["return", "48"], Stopped, Stopped),
        // An exception passes the frame, whose own end, which checks it, is never reached; the same frames whole let it by.
        (["throw", "0", "8"], 77, 77),
        (["throw", "0", "48"], Stopped, Stopped),
        (["throw", "1", "8"], 77, 77),
        (["throw", "1", "144"], Stopped, Stopped),
        (["throw", "2", "8"], 77, 77),
        (["throw", "2", "48"], Stopped, Stopped),
        (["throw", "3", "8"], 77, 77),
        (["throw", "3", "48"], Stopped, Stopped),
        // A pointer to code that is no function: a page made for it, and bytes of the program.
        (["call", "2"], 5, 5),
        (["call", "0"], 66, Stopped),
        (["call", "1"], 66, Stopped),
        (["managed-call"], 66, Stopped),
        (["managed-smash", "40"], StoppedByDotnet, StoppedByDotnet),
        // C's own jump out of a function, undoing what stands between.
        (["jump", "3"], 103, 103),
    ];

    [Fact]
    public void An_attacked_program_is_stopped_and_one_that_only_throws_is_not()
    {
        apps.Needed();
        Cases.Each(PublishedApps.Frameworks.SelectMany(f => Attacks, (f, a) => (Framework: f, Attack: a)), row =>
        {
            Assert.Equal(row.Attack.Plain, Attacked("", row.Framework, row.Attack.Arguments));
            Assert.Equal(row.Attack.Guarded, Attacked(Guarded, row.Framework, row.Attack.Arguments));
        }, row => $"{row.Framework} {string.Join(' ', row.Attack.Arguments)}");
    }

    [Fact]
    public void A_changed_return_address_is_stopped_where_the_processor_keeps_its_own()
    {
        apps.Needed();
        Assert.SkipUnless(PublishedApps.Processor == "x64" && IsUserCetAvailableInEnvironment(0), "This machine has no shadow stacks, without which no program is stopped at it");
        Cases.Each(PublishedApps.Frameworks, framework => Assert.Equal(Stopped, Attacked(Guarded, framework, ["changed"])));
    }

    [Fact]
    public void The_attacks_are_seen_where_the_check_while_an_exception_passes_is_left_out()
    {
        apps.Needed();
        string unchecked_ = Unchecked();
        Assert.Equal(77, Attacked(Guarded, PublishedApps.Frameworks[^1], ["throw", "0", "48"], unchecked_));
        Assert.Equal(Stopped, Attacked(Guarded, PublishedApps.Frameworks[^1], ["return", "48"], unchecked_));
    }

    /// <summary>The package's tools with the start-up code built once more, without that check.</summary>
    private string Unchecked()
    {
        string tools = Path.Combine(Path.GetDirectoryName(apps.Tools)!, "unchecked") + Path.DirectorySeparatorChar, crate = Path.Combine(Root(), "src", "Passenger.AotLinker"), builds = Path.Combine(tools, "crate");
        foreach (string file in Directory.EnumerateFiles(apps.Tools, "*", SearchOption.AllDirectories))
        {
            string to = Path.Combine(tools, Path.GetRelativePath(apps.Tools, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to, overwrite: true);
        }
        string triple = (PublishedApps.Processor == "x64" ? "x86_64" : "aarch64") + "-pc-windows-msvc";
        Ran built = PublishedApps.Run("cargo", ["build", "--release", "--locked", "--offline", "--features", "unchecked", "--target", triple, "--target-dir", builds], crate, null, ("RUSTFLAGS", "-C control-flow-guard=checks -C target-feature=+crt-static"));
        Assert.True(built.Code == 0, built.Said);
        Ran taken = PublishedApps.Run("dotnet", [Path.Combine(tools, "Passenger.AotLinker.Build.dll"), "start", Path.Combine(builds, triple, "release", "passenger_aot_start.lib"), Path.Combine(tools, PublishedApps.Processor, "start.obj")]);
        Assert.True(taken.Code == 0, taken.Said);
        return tools;
    }

    private int? Attacked(string properties, string framework, string[] arguments, string? instead = null) =>
        PublishedApps.Run(Path.Combine(apps.Of("Attack", framework, properties, instead), "Attack.exe"), arguments).Code;

    [Fact]
    public void A_program_carries_the_marks_of_its_protections_and_asks_for_no_runtime_beside_it()
    {
        apps.Needed();
        Cases.Each(PublishedApps.Frameworks, framework =>
        {
            using PEReader plain = Read(apps.Of("Checks", framework)), guarded = Read(apps.Of("Checks", framework, Guarded));
            const DllCharacteristics Always = DllCharacteristics.HighEntropyVirtualAddressSpace | DllCharacteristics.DynamicBase | DllCharacteristics.NxCompatible;
            Assert.Equal(Always, plain.PEHeaders.PEHeader!.DllCharacteristics & Always);
            Assert.True(guarded.PEHeaders.PEHeader!.DllCharacteristics.HasFlag(DllCharacteristics.ControlFlowGuard));
            Assert.DoesNotContain(ImportedLibraries.Of(plain), l => l.Library.StartsWith("vcruntime", StringComparison.OrdinalIgnoreCase) || l.Library.StartsWith("msvcp", StringComparison.OrdinalIgnoreCase));
        });

        static PEReader Read(string folder) => new(new MemoryStream(File.ReadAllBytes(Path.Combine(folder, "Checks.exe"))));
    }

    [Fact]
    public void An_apps_own_cpp_that_needs_microsofts_library_is_refused_by_its_file()
    {
        apps.Needed();
        Ran ran = apps.Publish("Cpp", PublishedApps.Frameworks[^1], PublishedApps.Runtime, "").Ran;
        Assert.True(ran.Code is not 0 and not null && ran.Said.Contains("PAL0002", StringComparison.Ordinal) && ran.Said.Contains("native.obj", StringComparison.Ordinal), $"exit {ran.Code}:\n{ran.Said}");
    }

    /// <summary>What the package says it can't link, by the code of its refusal.</summary>
    private static readonly (string App, string Runtime, string Properties, string Code)[] Refused =
    [
        ("Checks", "win-x86", "", "PAL1001"),
        ("Checks", PublishedApps.Runtime, "</PropertyGroup><ItemGroup><LinkerArg Include=\"/DELAYLOAD:user32.dll\" /></ItemGroup><PropertyGroup>", "PAL0003"),
        ("Checks", PublishedApps.Runtime, "</PropertyGroup><ItemGroup><LinkerArg Include=\"/guard:cf\" /></ItemGroup><PropertyGroup>", "PAL0006"),
    ];

    [Fact]
    public void What_it_cant_link_is_refused_by_name_before_the_link()
    {
        apps.Needed();
        Cases.Each(Refused, row =>
        {
            Ran ran = apps.Publish(row.App, PublishedApps.Frameworks[^1], row.Runtime, row.Properties).Ran;
            Assert.True(ran.Code is not 0 and not null && ran.Said.Contains(row.Code, StringComparison.Ordinal), $"exit {ran.Code}:\n{ran.Said}");
        });
    }

    internal static string Root()
    {
        string? at = AppContext.BaseDirectory;
        while (at is not null && !File.Exists(Path.Combine(at, "Passenger.slnx")))
        {
            at = Path.GetDirectoryName(at);
        }
        return at ?? throw new Xunit.Sdk.XunitException("The tests run outside Passenger's repository, whose start-up code one of them builds");
    }

    [DllImport("kernel32")]
    private static extern bool IsUserCetAvailableInEnvironment(uint environment);

    [GeneratedRegex("^ok ", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Ok();

    [GeneratedRegex("^FAIL (?<what>[^:\r\n]+)", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Failed();

    [GeneratedRegex(@"at Program\..*Deep", RegexOptions.CultureInvariant)]
    private static partial Regex Deep();

    [GeneratedRegex(@"sampled allocations (\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex Sampled();
}
