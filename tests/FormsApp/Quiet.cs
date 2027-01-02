namespace FormsApp;

/// <summary>A form that comes without the keys, as a program's own note to the person does.</summary>
internal sealed class Quiet : Form
{
    protected override bool ShowWithoutActivation => true;
}
