using System.Runtime.InteropServices;
using Passenger.Core;

namespace Passenger.Tests.Forms;

/// <summary>An app's dialogs for files on a Linux desktop whose portal doesn't answer: one that can't start, and one that stops once it is to show a dialog. GTK's comes in its place, and the app goes on.</summary>
[Collection(Beside.Name)]
public sealed class FilesPortalTests
{
    private const string App = "Forms app";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_dialog_for_files_comes_where_the_desktops_portal_answers_nothing(bool startsWell)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() && NativeLibrary.TryLoad("libgtk-3.so.0", out _), "GTK's dialogs are Linux's");
        await using StandInPortal? portal = await StandInPortal.StartAsync();
        Assert.SkipWhen(portal is null, "dbus-daemon is not installed, so no bus of the test's own can be made");
        (portal.IsSilent, portal.IsSilentOnceAsked) = (!startsWell, startsWell);
        FormsAppRun.Bus.Value = portal.Address;
        await using FormsAppRun? app = await FormsAppRun.StartAsync(seen: true);
        Assert.SkipWhen(app is null, "Xvfb is not installed, so no X server draws to memory here");
        await app.SaysAsync("there");
        XHands hands = (XHands)app.Hands;
        string folder = PathNames.Canonical(TestFolders.Create("forms-portal-"));
        foreach ((string asks, string says) in new[] { ($"open {folder}", "open said Cancel"), ($"save-as {folder} csv 1 asks", "save-as said Cancel"), ($"folder {folder}", "folder said Cancel") })
        {
            portal.IsSilent = !startsWell;
            await app.AskAsync(asks);
            string dialog = string.Empty;
            // GTK's alone is a window of the app's: what a portal shows is the portal's.
            await FormsWindowsTests.UntilAsync(async () => (dialog = (await hands.WindowsAsync()).Select(each => each.Title).FirstOrDefault(title => title != App) ?? string.Empty).Length > 0, $"no dialog came for: {asks}");
            Assert.True(!startsWell || portal.IsSilent, "the portal wasn't asked for the dialog though it answered");
            hands.Front(dialog);
            hands.PressTogether("Escape");
            await app.SaysAsync(says);
            await FormsWindowsTests.UntilAsync(async () => (await hands.WindowsAsync()).All(each => each.Title == App), $"the dialog stays after: {asks}");
        }
        // The app takes what is done to it again.
        await app.AskAsync("where");
        await app.SaysAsync("form at ");
    }
}
