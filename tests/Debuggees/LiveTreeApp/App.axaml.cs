using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Markup.Xaml;

namespace LiveTreeApp;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Program.Ui = Avalonia.Threading.Dispatcher.UIThread;
        // A tap on a button, said on the app's output, as a person's click there would act on it.
        InputElement.TappedEvent.AddClassHandler<Button>((button, _) => Console.WriteLine($"Tapped {button.Name}"), handledEventsToo: true);
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
