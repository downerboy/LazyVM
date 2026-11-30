using Microsoft.Win32;

using System.IO;
using System.Windows;

namespace LazyVM.UI.Wpf;

/// <summary>Starts the app: picks the theme, reads and checks the session
/// options, makes the PowerShell sessions and the runners, and opens the
/// main window.
/// </summary>
public partial class App : Application
{
    private SessionPool<Guid>? _Sessions;
    private WpfSecretClipboard? _Clipboard;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Resources.MergedDictionaries.Insert(0, new ResourceDictionary
        {
            Source = new Uri($"Themes/{ThemeName()}.xaml", UriKind.Relative),
        });

        if (TrustedSessionOptions() is not { } options)
        {
            Shutdown(1);
            return;
        }
        _Sessions = new SessionPool<Guid>(options);
        var runners = Runners.On(_Sessions, new RemovalLauncher(), new RestoreLauncher());
        var clipboard = _Clipboard = new WpfSecretClipboard(TimeProvider.System);
        var changes = new ListChanges();
        var starter = new BuildStarter(runners.Build, new BuildLauncher());
        var tools = new ToolWindows(runners, new WpfWindowTracker(), new WpfDialogs(), starter, clipboard, changes, TimeProvider.System);
        var main = new MainViewModel(runners.Dashboard, runners.Checks, runners.Help, tools, changes, TimeProvider.System);
        MainWindow = new MainWindow { DataContext = main };
        MainWindow.Show();
        _ = main.StartAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // A password copied less than three minutes ago goes now, if the clipboard still holds it (#469).
        _Clipboard?.ClearNow();
        _Sessions?.Dispose();
        base.OnExit(e);
    }

    /// <summary>
    /// The session options from appsettings.json, once the file and every
    /// module and folder it names are found locked to administrators (#594);
    /// otherwise null, after saying why the app will not start. The app runs
    /// elevated, so it must never load what a user could change.
    /// </summary>
    private static PowerShellSessionOptions? TrustedSessionOptions()
    {
        var file = SessionSettings.AppFile;
        try
        {
            var options = SessionSettings.Read(file);
            new SessionOptionsCheck(new WindowsPathTrustChecker()).ThrowIfUntrusted(file, options);
            return options;
        }
        catch (Exception failure) when (failure is UntrustedPathException or InvalidOperationException or InvalidDataException or IOException)
        {
            MessageBox.Show(
                $"LazyVM will not start.{Environment.NewLine}{Environment.NewLine}{failure.Message}{Environment.NewLine}{Environment.NewLine}Install LazyVM again, as an administrator, to fix this.",
                "LazyVM",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return null;
        }
    }

    /// <summary>High Contrast when it is on; otherwise the Windows light or dark app setting.</summary>
    private static string ThemeName()
    {
        if (SystemParameters.HighContrast)
        {
            return "HighContrast";
        }
        var light = Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
        return light is 0 ? "Dark" : "Light";
    }
}
