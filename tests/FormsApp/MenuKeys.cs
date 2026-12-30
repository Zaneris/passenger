using System.ComponentModel;

namespace FormsApp;

/// <summary>A form whose menu stands open with shortcuts of every kind, which says how each is written as it is drawn, whether it has the room its words take, and what Keys' own converter
/// makes of one.</summary>
internal sealed class MenuKeys : Form
{
    private readonly ToolStripMenuItem opens = new("&Keys");
    private readonly HashSet<string> said = [];

    public MenuKeys()
    {
        (Text, StartPosition, Location, ClientSize) = ("Menu keys", FormStartPosition.Manual, new Point(600, 200), new Size(360, 260));
        opens.DropDownItems.AddRange([Item("&New", Keys.Control | Keys.N), Item("Save &all", Keys.Control | Keys.Shift | Keys.S), Item("Settings", Keys.Control | Keys.Alt | Keys.Oemcomma), Item("Refresh", Keys.F5),
            Item("Next page", Keys.Control | Keys.Tab), Item("Clear", Keys.Control | Keys.Delete), Item("Own", Keys.Control | Keys.O)]);
        ((ToolStripMenuItem)opens.DropDownItems[^1]!).ShortcutKeyDisplayString = "Ctrl+Own";
        MenuStrip menu = new() { Items = { opens } };
        Controls.Add(menu);
        MainMenuStrip = menu;
        opens.DropDown.Renderer = new ToolStripProfessionalRenderer();
        opens.DropDown.Renderer.RenderItemText += (_, e) =>
        {
            // Each item draws its words, and its keys after them.
            if (e.Item is ToolStripMenuItem item && e.Text != item.Text && e.Text is { Length: > 0 } keys && said.Add(item.Text!))
            {
                Program.Say($"keys of {item.Text!.Replace("&", "")}: {keys} {(TextRenderer.MeasureText(keys, e.TextFont).Width <= e.TextRectangle.Width ? "whole" : "cut")}");
                if (said.Count == opens.DropDownItems.Count)
                {
                    Program.Say($"keys drawn, and Keys says {TypeDescriptor.GetConverter(typeof(Keys)).ConvertToString(Keys.Control | Keys.N)}");
                }
            }
        };
    }

    private static ToolStripMenuItem Item(string text, Keys keys) => new(text) { ShortcutKeys = keys };

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        opens.ShowDropDown();
    }
}
