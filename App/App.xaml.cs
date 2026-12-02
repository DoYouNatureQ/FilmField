using System.Text;
using FilmField.Services;
using Microsoft.UI.Xaml;

namespace FilmField;

public partial class App : Application
{
    private MainWindow? _mainWindow;

    public App()
    {
        InitializeComponent();
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        UnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        BackgroundPowerService.Apply();
        _mainWindow = new MainWindow(GetLaunchVideos());
        _ = PlaybackService.Instance.Prepare();
        UpdateChecker.StartBackgroundCheck();
        _mainWindow.Activate();
    }

    private static string[] GetLaunchVideos()
    {
        var result = new List<string>();
        foreach (var arg in Environment.GetCommandLineArgs().Skip(1))
        {
            try
            {
                var path = Path.GetFullPath(arg);
                if (File.Exists(path) &&
                    MediaTypes.VideoExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()) &&
                    !result.Contains(path, StringComparer.OrdinalIgnoreCase))
                {
                    result.Add(path);
                }
            }
            catch
            {
            }
        }
        return [.. result];
    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        LogCrash($"XAML UnhandledException: {e.Message}\n{e.Exception}");
    }

    private void OnDomainUnhandledException(object? sender, System.UnhandledExceptionEventArgs e)
    {
        LogCrash($"AppDomain UnhandledException (terminating={e.IsTerminating}): {e.ExceptionObject}");
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        LogCrash($"UnobservedTaskException: {e.Exception}");
    }

    private static void LogCrash(string message)
    {
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FilmField");
            Directory.CreateDirectory(dir);
            File.AppendAllText(
                Path.Combine(dir, "crash.log"),
                $"[{DateTime.Now:HH:mm:ss.fff}] {message}\n\n");
        }
        catch
        {
        }
    }
}
