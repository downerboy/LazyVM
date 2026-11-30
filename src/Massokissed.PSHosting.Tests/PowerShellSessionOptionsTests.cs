using System.IO;
using System.Management.Automation;

using Microsoft.PowerShell;

namespace Massokissed.PSHosting.Tests;

/// <summary>What a session imports, where it finds modules, and the execution policy it runs with.</summary>
public sealed class PowerShellSessionOptionsTests
{
    [Fact]
    public void New_ImportsNothing_TrustsNoFolder_AndIsRemoteSigned()
    {
        // RemoteSigned is what pwsh has on Windows by default; a hosted
        // runspace with no policy would be Restricted and load no module.
        var options = new PowerShellSessionOptions();

        Assert.Empty(options.Modules);
        Assert.Empty(options.TrustedModulePaths);
        Assert.Equal(ExecutionPolicy.RemoteSigned, options.ExecutionPolicy);
    }

    [Fact]
    public void ExpandKnownFolders_PutsInTheFoldersWindowsGives()
    {
        var options = new PowerShellSessionOptions
        {
            Modules = [@"{ProgramFiles}\Contoso\Modules\Contoso"],
            TrustedModulePaths = [@"{Windows}\System32\WindowsPowerShell\v1.0\Modules", @"{PSHome}\Modules"],
        };

        var expanded = options.ExpandKnownFolders();

        Assert.Equal(
            [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Contoso", "Modules", "Contoso")],
            expanded.Modules);
        Assert.Equal(
            [
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "WindowsPowerShell", "v1.0", "Modules"),
                Path.Combine(Path.GetDirectoryName(typeof(PSObject).Assembly.Location)!, "Modules"),
            ],
            expanded.TrustedModulePaths);
    }

    [Fact]
    public void ExpandKnownFolders_ReadsATokenInAnyCase()
    {
        var options = new PowerShellSessionOptions { Modules = [@"{programfiles}\Contoso"] };

        var expanded = options.ExpandKnownFolders();

        Assert.Equal([Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Contoso")], expanded.Modules);
    }

    [Fact]
    public void ExpandKnownFolders_NeverReadsAnEnvironmentVariable()
    {
        // A user can set %ProgramFiles% for their own processes, and the
        // elevated app would inherit it: a folder the user controls.
        var options = new PowerShellSessionOptions { Modules = [@"%ProgramFiles%\Contoso"] };

        var expanded = options.ExpandKnownFolders();

        Assert.Equal([@"%ProgramFiles%\Contoso"], expanded.Modules);
    }

    [Fact]
    public void ExpandKnownFolders_LeavesAnUnknownToken_SoThePathIsRefusedAsRelative()
    {
        var options = new PowerShellSessionOptions { TrustedModulePaths = [@"{Documents}\Modules"] };

        var expanded = options.ExpandKnownFolders();

        Assert.Equal([@"{Documents}\Modules"], expanded.TrustedModulePaths);
    }

    [Fact]
    public void ExpandKnownFolders_KeepsTheExecutionPolicy()
    {
        var options = new PowerShellSessionOptions { ExecutionPolicy = ExecutionPolicy.AllSigned };

        Assert.Equal(ExecutionPolicy.AllSigned, options.ExpandKnownFolders().ExecutionPolicy);
    }
}
