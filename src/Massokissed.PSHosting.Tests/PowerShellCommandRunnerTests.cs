using System.Management.Automation;

namespace Massokissed.PSHosting.Tests;

/// <summary>What every runner shares: when what a command wrote is its failure.</summary>
[Collection(ProcessModulePath.NAME)]
public sealed class PowerShellCommandRunnerTests
{
    private readonly ScriptedSession _Session = new();

    [Fact]
    public async Task InvokeAsync_NothingReturnedAndAnError_ThrowsTheError()
    {
        _Session.Answer = new([], [Error("The LazyVM folder was not found.")], []);
        var runner = new ProbeRunner(_Session);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => runner.InvokeAsync("Get-LazyVMDashboard"));

        Assert.Equal("The LazyVM folder was not found.", failure.Message);
    }

    [Fact]
    public async Task InvokeWithWarningsAsync_GivesTheOutputAndTheWarnings()
    {
        _Session.Answer = new([PSObject.AsPSObject("written")], [], ["The file is not encrypted."]);
        var runner = new ProbeRunner(_Session);

        var (output, warnings) = await runner.InvokeWithWarningsAsync("Export-LazyVMRecoveryKey");

        Assert.Equal("written", Assert.Single(output).BaseObject);
        Assert.Equal(["The file is not encrypted."], warnings);
    }

    [Fact]
    public void ThrowIfFailed_IgnoresErrorsTheCommandSilenced_WhenItReturnedVMs()
    {
        // Get-LazyVM asks Hyper-V for each VM with -ErrorAction SilentlyContinue;
        // in a hosted runspace those errors still reach the error stream.
        var errors = new[] { Error("Hyper-V was unable to find a virtual machine with name 'NewBox'.") };

        PowerShellCommandRunner.ThrowIfFailed([PSObject.AsPSObject("an entry")], errors);
    }

    [Fact]
    public void ThrowIfFailed_WithErrorsAndNothingReturned_Throws()
    {
        var errors = new[] { Error("The LazyVM folder was not found.") };

        var failure = Assert.Throws<InvalidOperationException>(() => PowerShellCommandRunner.ThrowIfFailed([], errors));

        Assert.Equal("The LazyVM folder was not found.", failure.Message);
    }

    [Fact]
    public void ThrowIfFailed_WithNoVMsAndNoErrors_DoesNotThrow()
    {
        PowerShellCommandRunner.ThrowIfFailed([], []);
    }

    [Fact]
    public void ThrowIfFailed_ForACommandThatFailsOnlyByThrowing_IgnoresTheErrorsItSilenced()
    {
        // Remove-LazyVM returns nothing, and Get-LazyVMRestorePoint nothing
        // for a VM with no restore points; both ask for tasks or checkpoints
        // that may not be there with -ErrorAction SilentlyContinue: only an
        // error they throw is their failure.
        var errors = new[] { Error("No MSFT_ScheduledTask objects found.") };

        PowerShellCommandRunner.ThrowIfFailed([], errors, failsOnlyByThrowing: true);
    }

    [Fact]
    public void ThrowIfCommandWroteError_ARefusedId_ThrowsWithTheModulesReason_AndIgnoresWhatItSilenced()
    {
        // As Approve-LazyVMSecurityFinding refuses an Id: a helper throws, the
        // command catches it and writes it with its own $PSCmdlet, through a
        // simple function as Write-CommandItemError does. An error of a call
        // inside it reaches the error stream first, and must not count.
        using var shell = PowerShell.Create();
        shell.AddScript("""
            function Write-ItemError { param($Cmdlet, $ErrorRecord) $Cmdlet.WriteError($ErrorRecord) }
            function Get-Approvable { param($Id) throw "The finding $Id is not an open finding of the last scan." }
            function global:Approve-LazyVMSecurityFinding {
                [CmdletBinding()]
                param([string]$Id)
                $null = Get-Item -LiteralPath 'Z:\lazyvm-not-there'
                & { try { Get-Approvable -Id $Id } catch { Write-ItemError -Cmdlet $PSCmdlet -ErrorRecord $_ } }
            }
            """).Invoke();
        shell.Commands.Clear();
        shell.Streams.Error.Clear();
        shell.AddCommand("Approve-LazyVMSecurityFinding").AddParameter("Id", "Task:x:1").Invoke();
        Assert.Equal(2, shell.Streams.Error.Count);

        var failure = Assert.Throws<InvalidOperationException>(
            () => PowerShellCommandRunner.ThrowIfCommandWroteError("Approve-LazyVMSecurityFinding", shell.Streams.Error));

        Assert.Equal("The finding Task:x:1 is not an open finding of the last scan.", failure.Message);
    }

    [Fact]
    public void ThrowIfCommandWroteError_OnlyErrorsOfCallsInsideIt_DoesNotThrow()
    {
        // An error of a call inside the module, which it does not treat as a
        // failure, reaches the error stream named for that call, not the command.
        using var shell = PowerShell.Create();
        shell.AddScript("""
            function global:Revoke-LazyVMSecurityFinding {
                [CmdletBinding()]
                param()
                $null = Get-Item -LiteralPath 'Z:\lazyvm-not-there'
            }
            """).Invoke();
        shell.Commands.Clear();
        shell.Streams.Error.Clear();
        shell.AddCommand("Revoke-LazyVMSecurityFinding").Invoke();
        Assert.NotEmpty(shell.Streams.Error);

        PowerShellCommandRunner.ThrowIfCommandWroteError("Revoke-LazyVMSecurityFinding", shell.Streams.Error);
    }

    private static ErrorRecord Error(string message)
    {
        return new(new InvalidOperationException(message), "Test", ErrorCategory.NotSpecified, null);
    }

    [Fact]
    public void Present_KeepsOnlyTheParametersWithAValue()
    {
        var parameters = ProbeRunner.PresentOf(("Name", "DevBox"), ("Force", null));

        Assert.Equal([("Name", (object)"DevBox")], parameters);
    }

    /// <summary>A runner with no commands of its own, to reach what every runner shares.</summary>
    private sealed class ProbeRunner(PowerShellSession session) : PowerShellCommandRunner
    {
        public static IReadOnlyList<(string Name, object Value)> PresentOf(params (string Name, object? Value)[] parameters)
        {
            return Present(parameters);
        }

        public Task<IReadOnlyList<PSObject>> InvokeAsync(string command)
        {
            return InvokeAsync(session, command, [], CancellationToken.None);
        }

        public Task<(IReadOnlyList<PSObject> Output, IReadOnlyList<string> Warnings)> InvokeWithWarningsAsync(string command)
        {
            return InvokeWithWarningsAsync(session, command, [], CancellationToken.None, failsOnlyByThrowing: true);
        }
    }
}
