using System.ComponentModel;

namespace FormsApp;

/// <summary>A form with an ActiveX control on it, as aximp and the designer write them, among controls of Windows Forms' own: made with it or given it later, where the app catches that it isn't there and where
/// it doesn't.</summary>
internal static class ActiveX
{
    /// <summary>What aximp makes of a control: its class by number, its interface taken as it is there, and a call of it refused while there is none.</summary>
    private sealed class AxPlayer(string which) : AxHost(which)
    {
        private object? ocx;

        public string Plays => ocx is null ? throw new InvalidActiveXStateException(nameof(Plays), ActiveXInvokeKind.PropertyGet) : "something";

        protected override void AttachInterfaces() => ocx = null;
    }

    private sealed class Hosting : Form
    {
        private AxPlayer? player;

        public Hosting(string which, bool isLater, bool catches)
        {
            Button button = new() { Text = "Press", Location = new Point(10, 10) };
            TextBox box = new() { Location = new Point(10, 50) };
            button.Click += (_, _) => Program.Say("pressed");
            SuspendLayout();
            Controls.Add(button);
            Controls.Add(box);
            if (!isLater)
            {
                Put(which, catches);
            }
            ClientSize = new Size(300, 260);
            ResumeLayout(false);
            Shown += (_, _) => BeginInvoke(() =>
            {
                Program.Say("shown");
                if (isLater)
                {
                    Put(which, catches);
                }
                button.PerformClick();
                box.Text = "typed";
                Program.Say($"{box.Text} beside {(player is { IsHandleCreated: true } held ? $"one that reads {held.AccessibilityObject.Name}" : "none")}");
                Calls();
                Shift();
                Close();
            });
            FormClosed += (_, _) => Program.Say("closed");
            Disposed += (_, _) => Program.Say("disposed");
        }

        /// <summary>Gives it another place and size, and then another parent.</summary>
        private void Shift()
        {
            if (player is not { IsHandleCreated: true } held)
            {
                return;
            }
            held.Bounds = new Rectangle(20, 100, 120, 60);
            Program.Say($"moved to {held.Bounds.X},{held.Bounds.Y} {held.Width}x{held.Height}");
            Panel panel = new() { Bounds = new Rectangle(0, 90, 300, 160) };
            Controls.Add(panel);
            panel.Controls.Add(held);
            Program.Say($"{(held.IsHandleCreated ? "stands" : "is gone")} on a panel");
        }

        private void Calls()
        {
            try
            {
                Program.Say($"plays {player?.Plays}");
            }
            catch (AxHost.InvalidActiveXStateException)
            {
                Program.Say("a call of it is refused");
            }
        }

        private void Put(string which, bool catches)
        {
            if (!catches)
            {
                Put(which);
                return;
            }
            try
            {
                Put(which);
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                Program.Say("caught by the app");
            }
        }

        private void Put(string which)
        {
            player = new AxPlayer(which);
            ((ISupportInitialize)player).BeginInit();
            player.Enabled = true;
            player.Location = new Point(10, 90);
            player.Size = new Size(200, 150);
            Controls.Add(player);
            ((ISupportInitialize)player).EndInit();
        }
    }

    /// <param name="how">Whether the control comes later, whether its form catches that it isn't there, and whether Main catches whatever there is.</param>
    public static void Run(string which, string how)
    {
        Program.Say(Type.GetTypeFromProgID("WMPlayer.OCX") is null ? "asked, it isn't there" : "asked, it is there");
        if (!how.Contains("main", StringComparison.Ordinal))
        {
            Application.Run(new Hosting(which, how.Contains("later", StringComparison.Ordinal), how.Contains("catches", StringComparison.Ordinal)));
            Program.Say("ends by itself");
            return;
        }
        try
        {
            Application.Run(new Hosting(which, isLater: false, catches: false));
            Program.Say("ends by itself");
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException or PlatformNotSupportedException)
        {
            Program.Say($"Main caught {e.GetType().Name}");
        }
    }
}
