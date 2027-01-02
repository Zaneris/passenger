// A window with a list, a box and a button, used by itself: what it drew is saved, and what it came to is written to the file named.
using Avalonia; using Avalonia.Controls; using Avalonia.Controls.ApplicationLifetimes; using Avalonia.Interactivity; using Avalonia.Media.Imaging; using Avalonia.Themes.Fluent; using Avalonia.Threading; using System.Diagnostics;
internal static class Program
{
    public static string[] Args = []; public static long Began = Stopwatch.GetTimestamp();
    [STAThread] public static int Main(string[] args) { Args = args; return AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args); }
}
internal sealed class App : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        IClassicDesktopStyleApplicationLifetime life = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!; int clicks = 0;
        TextBox box = new() { Text = "zwei ü" }; Button add = new() { Content = "Add" }; ListBox list = new() { Height = 300, ItemsSource = Enumerable.Range(0, 5000).Select(i => $"Row {i}").ToList() };
        add.Click += (_, _) => { clicks++; box.Text += "!"; };
        Window window = new() { Width = 500, Height = 420, ShowActivated = false, Title = "aot2", Content = new StackPanel { Children = { box, add, list } } };
        window.Opened += async (_, _) =>
        {
            double opened = Stopwatch.GetElapsedTime(Program.Began).TotalMilliseconds; int code = 0; string said;
            try
            {
                await Task.Delay(500); for (int i = 0; i < 3; i++) add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); list.ScrollIntoView(4000); await Task.Delay(500);
                RenderTargetBitmap drawn = new(new PixelSize(500, 420)); drawn.Render(window); drawn.Save(Program.Args[0] + ".png"); GC.Collect();
                said = $"opened after {opened:F0} ms, clicks {clicks}, box {box.Text}, rows drawn {list.GetRealizedContainers().Count()}, last {list.GetRealizedContainers().OfType<ListBoxItem>().LastOrDefault()?.Content}";
            }
            catch (Exception e) { said = e.ToString(); code = 1; }
            File.WriteAllText(Program.Args[0], said); life.Shutdown(code);
        };
        life.MainWindow = window; base.OnFrameworkInitializationCompleted();
    }
}
