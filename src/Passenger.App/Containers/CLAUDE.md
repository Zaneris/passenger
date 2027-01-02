# Containers

- **Containers are ended by label** (`ContainerLabels`, a Compose project's `ContainerLabels.Ours`), never by `down`
  or `--remove-orphans`, which take the person's own; Aspire's unlabelled DCP containers through
  `AspireContainerOwnership`; persistent ones and the person's never.
- **Containers.** The person's `docker` CLI and context only, never the Engine API or a Docker package; a service's
  name always after `--`; Podman both ways; downloaded tools SHA256-checked. A container's state reaches a person only
  through `ContainerStates.Said`, its health `HealthStates.Said`, never the engine's English; a container's page opens
  on an HTTP answer (`BrowserLaunch.AnsweringAsync`). A shared project (.shproj) and a .dcproj are never evaluated:
  their files are text (`SharedProjects`, `ComposeProjectFile`); items go into a project or `.projitems` only through
  `SharedProjects.AddTo` (`ExistingItems`). A run Detach let go of is the folder's, left to the person only through
  `ContainerLabels.LeaveToPersonAsync`. A container publish is judged by the SDK's "Pushed image" line;
  vulnerabilities only when asked. A Compose service is said to run no .NET beforehand only by `ComposeDotnet`, where
  its files leave no doubt. A service is held at its start by
  `ContainerStartHolds` (the startup hook's `KeptHold`, which ends by itself), .NET's own hold, which waits for good, only
  where the hook can't serve it; a held one is started only through its run (`ContainerRun.StartsByRun`). The toolbars of the windows listing a run's services (`IRunWindow`) grey through
  `MainWindow.GreyToolbar`.
- **Aspire and Docker.** A real AppHost's `--operation publish` without the CLI's backchannel runs every step, deploy
  included: never in a probe or a test; the CLI keeps running AppHosts in `$HOME/.aspire/cli/bch` whatever ASPIRE_HOME
  says; replicas share their names, so a start's resource is found by `service.instance.id` (`ServiceRun.KeyOf`).
  docker exec's end ends nothing it started, and a container's first process takes no SIGKILL from inside
  (`ManagedDebugger.Unending`).
