using Passenger.App.State;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>Where MSBuild reaches none of the processes it starts, as where Passenger runs in a sandbox, the banner over the
/// window's middle says what is slower or fails for it and what a person can do, until the banners' one Hide hides it.</summary>
public partial class MainWindow
{
    private void AddNodes()
    {
        Action unreached = () => UiThread.Post(ShowNodes);
        NodesBanner.Link(ActionTitles.ShowLog(FileManager.Name), ShowLog);
        HideLink(NodesBanner, () => NodesSaid is { } said ? NodesKey(said) : null, ShowNodes);
        ProjectHosts.NodesUnreached += unreached;
        Closed += (_, _) => ProjectHosts.NodesUnreached -= unreached;
        ShowNodes();
    }

    private static string NodesKey(Words said) => HiddenBanner.Key(HiddenBanner.Nodes, said.English);

    /// <summary>What is said of the hosts' nodes as they stand; null while MSBuild reaches them.</summary>
    private static Words? NodesSaid => ProjectHosts.Nodes switch
    {
        NodeReach.Restricted => WindowWords.NodesRestricted,
        NodeReach.OtherRights => WindowWords.NodesOtherRights,
        NodeReach.Unreached => WindowWords.NodesUnreached,
        _ => null,
    };

    private void ShowNodes()
    {
        UiThread.Check();
        NodesBanner.Say(NodesSaid is { } said && !BannerHidden(NodesKey(said)) ? said : null);
    }
}
