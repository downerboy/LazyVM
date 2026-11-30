using System.IO;
using System.Management.Automation;

using Microsoft.PowerShell;

namespace Massokissed.PSHosting.Tests;

/// <summary>What a session imports, where it finds modules, and the policy it runs with: all from its options.</summary>
[Collection(ProcessModulePath.NAME)]
public sealed class PowerShellSessionTests : IDisposable
{
    private readonly string _Folder = Directory.CreateTempSubdirectory("PSHostingTests-").FullName;

    private static string BuiltInModules => Path.Combine(Path.GetDirectoryName(typeof(PSObject).Assembly.Location)!, "Modules");

    public void Dispose()
    {
        Directory.Delete(_Folder, recursive: true);
    }

    [Fact]
    public async Task OnceASessionHasOpened_TheProcessFindsModulesOnlyInTheTrustedFolders()
    {
        // Opening a runspace puts the user's own module folders back in front (#528).
        var options = new PowerShellSessionOptions { TrustedModulePaths = [BuiltInModules, _Folder] };
        using var session = new PowerShellSession(options);

        await session.InvokeAsync("Get-Date", [], CancellationToken.None);

        Assert.Equal(string.Join(Path.PathSeparator, BuiltInModules, _Folder), Environment.GetEnvironmentVariable("PSModulePath"));
    }

    [Fact]
    public async Task InvokeAsync_RunsACommandOfTheModuleTheOptionsName()
    {
        var module = WriteModule("function Get-Greeting { 'hello' }");
        using var session = new PowerShellSession(new PowerShellSessionOptions { Modules = [module], TrustedModulePaths = [BuiltInModules] });

        var result = await session.InvokeAsync("Get-Greeting", [], CancellationToken.None);

        Assert.Equal("hello", Assert.Single(result.Output).BaseObject);
    }

    [Fact]
    public async Task InvokeAsync_AModuleThatIsNotThere_ThrowsWhyTheImportFailed()
    {
        var missing = Path.Combine(_Folder, "Missing", "Missing.psm1");
        using var session = new PowerShellSession(new PowerShellSessionOptions { Modules = [missing], TrustedModulePaths = [BuiltInModules] });

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => session.InvokeAsync("Get-Date", [], CancellationToken.None));

        Assert.Contains("Missing", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_UnderTheOptionsExecutionPolicy_ARestrictedSessionLoadsNoScriptModule()
    {
        var module = WriteModule("function Get-Greeting { 'hello' }");
        var options = new PowerShellSessionOptions { Modules = [module], TrustedModulePaths = [BuiltInModules], ExecutionPolicy = ExecutionPolicy.Restricted };
        using var session = new PowerShellSession(options);

        var failure = await Assert.ThrowsAnyAsync<RuntimeException>(() => session.InvokeAsync("Get-Greeting", [], CancellationToken.None));

        Assert.IsType<PSSecurityException>(failure.InnerException);
    }

    /// <summary>A script module, Greeting.psm1, in a folder of its own; gives its full path.</summary>
    private string WriteModule(string script)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_Folder, "Greeting")).FullName;
        var path = Path.Combine(folder, "Greeting.psm1");
        File.WriteAllText(path, script);
        return path;
    }
}
