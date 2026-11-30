using Microsoft.Win32;

using System.Windows;

namespace LazyVM.UI.Wpf;

/// <summary>Starts the app: picks the theme,
/// makes the PowerShell sessions and the runners, and opens the main
/// window.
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

        _Sessions = new SessionPool<Guid>(new PowerShellSessionOptions
        {
            Modules = [@"{ProgramFiles}\LazyVM\Modules\LazyVM"],
            TrustedModulePaths = [@"{ProgramFiles}\LazyVM\Modules", @"{Windows}\System32\WindowsPowerShell\v1.0\Modules", @"{PSHome}\Modules"],
        }.ExpandKnownFolders());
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
