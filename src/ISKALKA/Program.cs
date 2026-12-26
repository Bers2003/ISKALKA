using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Iskalka.Core;
namespace Iskalka;

internal static class Program
{
    [STAThread] public static void Main(string[] args) { AppDomain.CurrentDomain.UnhandledException += (_,e)=>{if(e.ExceptionObject is Exception ex)CrashLog.Write(ex);}; AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args); }
}
public sealed class App : Application
{
    public override void Initialize() => GraphiteTheme.Apply(this);
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            try
            {
                var store = new CatalogStore(Path.Combine(AppContext.BaseDirectory, "data"));
                desktop.MainWindow = new MainWindow(store);
                desktop.Exit += (_, _) => store.Dispose();
            }
            catch (Exception e)
            {
                var error = new Window { Title = "ISKALKA — ошибка запуска", Width = 560, Height = 240, Content = new TextBlock
                { Margin = new Thickness(24), TextWrapping = Avalonia.Media.TextWrapping.Wrap, Text = "Не удалось открыть каталог. Проверь, что папка программы доступна для записи и другая копия ISKALKA не открыта.\n\n" + e.Message } };
                WindowChrome.Configure(error);
                desktop.MainWindow = error;
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
