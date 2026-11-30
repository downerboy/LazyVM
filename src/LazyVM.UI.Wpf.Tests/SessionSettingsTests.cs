using System.IO;
using System.Management.Automation;

using LazyVM.UI.Wpf;

using Microsoft.PowerShell;

namespace LazyVM.UI.Wpf.Tests;

/// <summary>
/// The app reads what its PowerShell sessions import, and where they find
/// modules, from appsettings.json next to it, and only from there.
/// </summary>
public sealed class SessionSettingsTests : IDisposable
{
    private readonly string _Folder = Directory.CreateTempSubdirectory("LazyVMSettings-").FullName;

    private static string ProgramFiles => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

    private static string ShippedFile => Path.Combine(AppContext.BaseDirectory, SessionSettings.FILE_NAME);

    public void Dispose()
    {
        Directory.Delete(_Folder, recursive: true);
    }

    [Fact]
    public void Read_TheShippedFile_ImportsTheInstalledModule()
    {
        var options = SessionSettings.Read(ShippedFile);

        Assert.Equal([Path.Combine(ProgramFiles, "LazyVM", "Modules", "LazyVM")], options.Modules);
        Assert.Equal(ExecutionPolicy.RemoteSigned, options.ExecutionPolicy);
    }

    [Fact]
    public void Read_TheShippedFile_FindsModulesOnlyInFoldersAdministratorsControl()
    {
        // The app runs elevated: a module autoloaded from a folder the user can
        // write to, such as Documents\PowerShell\Modules, would run as administrator.
        // LazyVM's folder comes first, then the Windows modules (Hyper-V,
        // ScheduledTasks), then the modules of the PowerShell the app hosts.
        var options = SessionSettings.Read(ShippedFile);

        Assert.Equal(
            [
                Path.Combine(ProgramFiles, "LazyVM", "Modules"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "WindowsPowerShell", "v1.0", "Modules"),
                Path.Combine(Path.GetDirectoryName(typeof(PSObject).Assembly.Location)!, "Modules"),
            ],
            options.TrustedModulePaths);
    }

    [Fact]
    public void Read_NeverTakesAValueFromAnEnvironmentVariable()
    {
        var name = $"{SessionSettings.SECTION}__Modules__0";
        Environment.SetEnvironmentVariable(name, @"C:\Users\Public\Evil");
        try
        {
            var options = SessionSettings.Read(ShippedFile);

            Assert.DoesNotContain(@"C:\Users\Public\Evil", options.Modules);
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    [Fact]
    public void Read_AFileWithNoSessionSection_Throws()
    {
        var file = Path.Combine(_Folder, SessionSettings.FILE_NAME);
        File.WriteAllText(file, "{}");

        var failure = Assert.Throws<InvalidOperationException>(() => SessionSettings.Read(file));

        Assert.Contains(SessionSettings.SECTION, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_AFileThatIsNotThere_Throws()
    {
        Assert.Throws<FileNotFoundException>(() => SessionSettings.Read(Path.Combine(_Folder, SessionSettings.FILE_NAME)));
    }
}
