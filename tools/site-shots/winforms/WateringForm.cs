namespace GreenhouseDesk;

/// <summary>This morning's watering round: the plants that are thirsty, how long each pot is watered, and the rain tank.</summary>
public partial class WateringForm : Form
{
    public WateringForm()
    {
        InitializeComponent();
    }

    private void OnWater(object sender, EventArgs e)
    {
        string from = TankFirst.Checked ? "the rain tank" : "the mains";
        StatusLabel.Text = $"Watering {PlantList.Items.Count} plants from {from}, {Minutes.Value} minutes a pot";
    }

    private void OnSkip(object sender, EventArgs e)
    {
        StatusLabel.Text = "This morning's round skipped";
    }

    private void OnForecast(object sender, LinkLabelLinkClickedEventArgs e)
    {
        StatusLabel.Text = $"The rain tank lasts {41 / Spray.Value} days at this spray";
    }
}
