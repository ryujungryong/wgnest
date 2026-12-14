using Microsoft.UI.Xaml;

namespace Wgnest.App;

public partial class App : Application
{
    private Window? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, args) => LogException("XAML", args.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, args) => LogException(
            "AppDomain",
            args.ExceptionObject as Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            _window = new MainWindow();
            _window.Activate();
        }
        catch (Exception exception)
        {
            LogException("OnLaunched", exception);
            throw;
        }
    }

    private static void LogException(string source, Exception? exception)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Wgnest");
            Directory.CreateDirectory(directory);
            File.AppendAllText(
                Path.Combine(directory, "app.log"),
                $"{DateTimeOffset.Now:O} [{source}]{Environment.NewLine}" +
                $"{exception}{Environment.NewLine}");
        }
        catch
        {
        }
    }
}
