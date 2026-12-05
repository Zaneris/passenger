using System.Text.Json;

namespace Passenger.Tests;

/// <summary>A stand-in for WSL Containers' <c>wslc</c>, answering in the shapes its CLI writes in WSL's own source and the
/// outputs its own tests hold it to (microsoft/WSL, MIT: <c>src/windows/wslc</c>, <c>test/windows/wslc</c>): its info,
/// version, container and network lists, inspect (indented, <c>[]</c> where it finds none) and stats as its JSON, its
/// errors as it words them (a forced removal of what is gone answering nothing), one container and its session network
/// held in its folder until removed (no image or volume), its events while it is up, each call recorded a line a call
/// however many come at once, which <see cref="Refused"/> reads as wslc's parser does (<see cref="WslcArguments"/>), and
/// what the real one said with no WSL service under it (<see cref="Unregister"/>). A Windows .cmd, else a shell script
/// that stands in for the CLI's shape alone.</summary>
internal sealed class WslcStandIn
{
    /// <summary>The version of WSL it says it is: the client's in full, its session manager's in three parts.</summary>
    public const string Version = "3.0.5.0";

    private WslcStandIn(string folder, string cli, string id)
    {
        Folder = folder;
        Cli = cli;
        Id = id;
    }

    /// <summary>The folder it lives in, which a test puts first on the PATH.</summary>
    public string Folder { get; }

    /// <summary>The stand-in's program.</summary>
    public string Cli { get; }

    /// <summary>The whole id of the container it holds.</summary>
    public string Id { get; }

    /// <summary>Whether it still holds its container, which <c>rm</c> removes.</summary>
    public bool Holds => File.Exists(Path.Combine(Folder, "running"));

    /// <summary>Whether it still holds its session network, which <c>network rm</c> removes.</summary>
    public bool HoldsNetwork => File.Exists(Path.Combine(Folder, "network"));

    /// <summary>The calls made of it so far, a line each, as given.</summary>
    public IReadOnlyList<string> Calls => File.Exists(Path.Combine(Folder, "calls"))
        ? [.. Ui.Shared(Path.Combine(Folder, "calls")).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)] : [];

    /// <summary>Each call so far that wslc's own parser refuses, with the words it says, as a test names it.</summary>
    public IReadOnlyList<string> Refused =>
        [.. Calls.Select(call => (call, WslcArguments.Refusal(WslcArguments.Words(call)))).Where(c => c.Item2 is not null).Select(c => $"wslc {c.call}: {c.Item2}")];

    /// <summary>Ends its events, as its session ending would.</summary>
    public void Down() => File.Delete(Path.Combine(Folder, "up"));

    /// <summary>Answers from then on as WSL's own wslc 3.0.5.0 answered on a machine without WSL's service: its version
    /// alone, every other command failing with the words it wrote there.</summary>
    public void Unregister() => File.WriteAllText(Path.Combine(Folder, "unregistered"), "unregistered");

    /// <summary>A stand-in holding one running container of that id and name, of an AppHost's orchestrator (DCP's labels),
    /// on a session network of that name.</summary>
    public static WslcStandIn Write(string folder, string id, string name, string network)
    {
        string manager = Version[..Version.LastIndexOf('.')];
        string info = $$$"""{"Client":{"Version":"{{{Version}}}","KernelVersion":"6.18.58.1-1","Direct3DVersion":"1.611.1-81528511","DxCoreVersion":"10.0.26100.1-240331-1435.ge-release","WindowsVersion":"10.0.26100.7171","SettingsFile":"C:\\Users\\person\\AppData\\Local\\wslc\\settings.yaml"},"Server":{"SessionManagerVersion":"{{{manager}}}","Sessions":[{"ID":1,"CreatorPid":4242,"Name":"wslc-cli-person"}]}}""";
        string version = $$$"""{"Client":{"Version":"{{{Version}}}"}}""";
        const string NotFound = "Error code: WSLC_E_CONTAINER_NOT_FOUND";
        const string Unexpected = "If this error was unexpected, please consider searching for existing issues or filing a new issue at https://github.com/microsoft/WSL/issues.";
        string labels = $"com.microsoft.developer.usvc-dev.creatorProcessId=4242,com.microsoft.developer.usvc-dev.persistent=false,com.microsoft.developer.usvc-dev.uid={name}";
        string labelled = $$"""{"com.microsoft.developer.usvc-dev.creatorProcessId":"4242","com.microsoft.developer.usvc-dev.persistent":"false","com.microsoft.developer.usvc-dev.uid":"{{name}}"}""";
        string Listed(string shownId) =>
            $$"""{"Command":"redis-server","CreatedAt":"2026-11-27 10:00:00 +0000 UTC","HealthStatus":"","ID":"{{shownId}}","Image":"docker.io/library/redis:8.0","Labels":"{{labels}}","LocalVolumes":"0","Mounts":"","Names":"{{name}}","Networks":"{{network}}","Platform":{"architecture":"amd64","os":"linux"},"Ports":"","RunningFor":"2 minutes ago","Size":"0B","State":"running","Status":"Up 2 minutes"}""";
        string networkListed = $$"""{"CreatedAt":"2026-11-27 10:00:00 +0000 UTC","Driver":"bridge","ID":"5e5510aa0001","IPv4":"true","IPv6":"false","Internal":"false","Labels":"com.microsoft.developer.usvc-dev.creatorProcessId=4242,com.microsoft.developer.usvc-dev.persistent=false","Name":"{{network}}","Scope":"local"}""";
        string inspected = """[{"Id":"@id","Name":"/@name","Created":"2026-11-27T10:00:00.000000000Z","Image":"sha256:5a5d","State":{"Status":"running","Running":true,"ExitCode":0,"StartedAt":"2026-11-27T10:00:01.000000000Z","FinishedAt":"0001-01-01T00:00:00Z"},"RestartCount":0,"HostConfig":{"NetworkMode":"@network","Memory":0,"NanoCpus":0,"Ulimits":[],"RestartPolicy":{"Name":"no","MaximumRetryCount":0},"CapAdd":[],"CapDrop":[]},"Config":{"Image":"docker.io/library/redis:8.0","Env":["PATH=/usr/local/bin:/usr/bin"],"Cmd":["redis-server"],"User":"","WorkingDir":"/data","Labels":@labels},"Ports":{"6379/tcp":[{"HostIp":"127.0.0.1","HostPort":"50379"}]},"Mounts":[],"Labels":@labels,"NetworkSettings":{"Networks":{"@network":{"IPAddress":"172.18.0.2","Gateway":"172.18.0.1","MacAddress":"","IPPrefixLen":16,"Aliases":[],"Links":[],"DriverOpts":{}}}}}]"""
            .Replace("@id", id, StringComparison.Ordinal).Replace("@name", name, StringComparison.Ordinal).Replace("@network", network, StringComparison.Ordinal)
            .Replace("@labels", labelled, StringComparison.Ordinal);
        // wslc indents an inspect's document unless asked for its compact JSON, as its tests hold it to.
        string[] indented = JsonSerializer.Serialize(JsonDocument.Parse(inspected).RootElement, new JsonSerializerOptions { WriteIndented = true })
            .Split('\n').Select(line => line.TrimEnd('\r')).ToArray();
        string stats = $$"""{"ID":"{{id}}","Name":"/{{name}}","CPUPerc":"1.50%","MemUsage":"10MiB / 1GiB","MemPerc":"0.98%","NetIO":"1.2kB / 3.4kB","BlockIO":"0B / 0B","PIDs":4}""";
        foreach (string state in (string[])["up", "running", "network"])
        {
            File.WriteAllText(Path.Combine(folder, state), state);
        }
        string here = OperatingSystem.IsWindows() ? "%~dp0" : "$here/";
        string cli = TestFolders.StandIn(folder, "wslc",
            string.Join("\r\n", (string[])[
                // cmd's >> refuses a file another call holds open: written until it lands, its refusals unsaid.
                ":record",
                $"(echo %*>>\"{here}calls\") 2>nul || goto record",
                "set first=%~1",
                "set second=%~2",
                "set last=",
                "for %%a in (%*) do set \"last=%%~a\"",
                "set force=",
                "echo %*| findstr /c:\" -f\" /c:\"--force\" >nul && set force=1",
                $"if exist \"{here}unregistered\" if not \"%first%\"==\"--version\" if not \"%first%\"==\"version\" ((echo Class not registered& echo.& echo Error code: REGDB_E_CLASSNOTREG& echo {Unexpected})1>&2& exit /b 1)",
                "if \"%first%\"==\"container\" (set first=%~2& set second=%~3)",
                "if \"%first%\"==\"system\" (set first=%~2& set second=%~3)",
                "if \"%first%\"==\"info\" (echo " + info + "& exit /b 0)",
                "if \"%first%\"==\"version\" (echo " + version + "& exit /b 0)",
                "if \"%first%\"==\"events\" goto events",
                "if \"%first%\"==\"network\" goto network",
                "if \"%first%\"==\"images\" exit /b 0",
                "if \"%first%\"==\"image\" exit /b 0",
                "if \"%first%\"==\"volume\" exit /b 0",
                "if \"%first%\"==\"ps\" goto list",
                "if \"%first%\"==\"list\" goto list",
                "if \"%first%\"==\"ls\" goto list",
                "if \"%first%\"==\"inspect\" goto inspect",
                "if \"%first%\"==\"rm\" goto remove",
                "if \"%first%\"==\"remove\" goto remove",
                "if \"%first%\"==\"delete\" goto remove",
                "for %%c in (stats logs stop start restart kill exec) do if \"%first%\"==\"%%c\" goto held",
                "(echo Unrecognized command: '%first%'& echo.& echo Usage:  wslc [global-options] [^<command^>] [options]& echo.& echo Run 'wslc --help' for more information.)1>&2",
                "exit /b 1",
                ":held",
                $"if not exist \"{here}running\" ((echo Container '%last%' not found.& echo {NotFound}& echo {Unexpected})1>&2& exit /b 1)",
                "if \"%first%\"==\"stats\" (echo " + stats.Replace("%", "%%", StringComparison.Ordinal) + "& exit /b 0)",
                "if \"%first%\"==\"logs\" (echo hello from the stand-in wslc& exit /b 0)",
                "if \"%first%\"==\"exec\" exit /b 0",
                "echo %last%",
                "exit /b 0",
                ":remove",
                $"if not exist \"{here}running\" (if defined force exit /b 0)",
                $"if not exist \"{here}running\" ((echo Container '%last%' not found.& echo {NotFound}& echo {Unexpected})1>&2& exit /b 1)",
                $"del \"{here}running\"",
                "echo %last%",
                "exit /b 0",
                ":inspect",
                $"if not exist \"{here}running\" (echo []& echo Container '%last%' not found.1>&2& exit /b 1)",
                .. indented.Select(line => "echo " + (line.Length == 0 ? "." : line)),
                "exit /b 0",
                ":list",
                $"if not exist \"{here}running\" exit /b 0",
                "echo %*| findstr /c:\"--no-trunc\" >nul && (echo " + Listed(id) + "& exit /b 0)",
                "echo " + Listed(id[..12]),
                "exit /b 0",
                ":network",
                "if \"%second%\"==\"rm\" goto networkremove",
                "if \"%second%\"==\"remove\" goto networkremove",
                "if \"%second%\"==\"delete\" goto networkremove",
                $"if exist \"{here}network\" echo " + networkListed,
                "exit /b 0",
                ":networkremove",
                $"if not exist \"{here}network\" (if defined force exit /b 0)",
                $"if not exist \"{here}network\" (echo Network not found: '%last%'1>&2& exit /b 1)",
                $"del \"{here}network\"",
                "echo %last%",
                "exit /b 0",
                ":events",
                $"if not exist \"{here}up\" exit /b 0",
                "ping -n 2 127.0.0.1 >nul",
                "goto events",
            ]),
            string.Join("\n", (string[])[
                "here=$(dirname \"$0\")",
                "line=",
                "for word in \"$@\"; do case \"$word\" in *' '*|'') word=\"\\\"$word\\\"\" ;; esac; line=\"${line:+$line }$word\"; done",
                "printf '%s\\n' \"$line\" >> \"$here/calls\"",
                "last=; force=; for word in \"$@\"; do last=$word; case \"$word\" in -f|--force) force=1 ;; esac; done",
                "case \"$1\" in --version|version) ;; *) [ -f \"$here/unregistered\" ] && { printf '%s\\n' 'Class not registered' '' 'Error code: REGDB_E_CLASSNOTREG' '" + Unexpected + "' >&2; exit 1; } ;; esac",
                "case \"$1\" in container|system) shift ;; esac",
                "notfound() { printf '%s\\n' \"Container '$last' not found.\" '" + NotFound + "' '" + Unexpected + "' >&2; exit 1; }",
                "case \"$1\" in",
                $"  info) printf '%s\\n' '{info}'; exit 0 ;;",
                $"  version) printf '%s\\n' '{version}'; exit 0 ;;",
                "  events) while [ -f \"$here/up\" ]; do sleep 0.2; done; exit 0 ;;",
                "  network) case \"$2\" in",
                "      rm|remove|delete) if [ -f \"$here/network\" ]; then rm -f \"$here/network\"; echo \"$last\"; exit 0; fi",
                "        [ -n \"$force\" ] && exit 0; echo \"Network not found: '$last'\" >&2; exit 1 ;;",
                $"      ls|list) [ -f \"$here/network\" ] && printf '%s\\n' '{networkListed}'; exit 0 ;;",
                "    esac; exit 1 ;;",
                "  images|image|volume) exit 0 ;;",
                "  ps|list|ls) [ -f \"$here/running\" ] || exit 0",
                $"    case \" $* \" in *' --no-trunc '*) printf '%s\\n' '{Listed(id)}' ;; *) printf '%s\\n' '{Listed(id[..12])}' ;; esac; exit 0 ;;",
                "  inspect) if [ ! -f \"$here/running\" ]; then echo '[]'; echo \"Container '$last' not found.\" >&2; exit 1; fi",
                $"    printf '%s\\n' {string.Join(' ', indented.Select(line => $"'{line}'"))}; exit 0 ;;",
                "  rm|remove|delete) if [ ! -f \"$here/running\" ]; then [ -n \"$force\" ] && exit 0; notfound; fi",
                "    rm -f \"$here/running\"; echo \"$last\"; exit 0 ;;",
                "  stats|logs|stop|start|restart|kill|exec) [ -f \"$here/running\" ] || notfound ;;",
                "  *) printf '%s\\n' \"Unrecognized command: '$1'\" '' 'Usage:  wslc [global-options] [<command>] [options]' '' \"Run 'wslc --help' for more information.\" >&2; exit 1 ;;",
                "esac",
                "case \"$1\" in",
                $"  stats) printf '%s\\n' '{stats}' ;;",
                "  logs) echo 'hello from the stand-in wslc' ;;",
                "  exec) ;;",
                "  *) echo \"$last\" ;;",
                "esac",
            ]));
        return new WslcStandIn(folder, cli, id);
    }
}
