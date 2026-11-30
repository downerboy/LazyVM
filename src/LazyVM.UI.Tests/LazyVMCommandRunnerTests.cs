using static LazyVM.UI.Tests.PSObjects;

namespace LazyVM.UI.Tests;

/// <summary>What every LazyVM runner shares: the session of a VM's commands, and the module's folder.</summary>
public sealed class LazyVMCommandRunnerTests
{
    private static readonly Guid _DEV_BOX = Guid.Parse("4f2c9a1e-7b3d-4c8e-9a10-2d5e6f7a8b9c");

    [Fact]
    public void SessionFor_AVMsId_IsThatVMsSession()
    {
        using var sessions = new ScriptedSessions();
        var runner = new ProbeRunner(sessions);

        Assert.Same(sessions.For(_DEV_BOX), runner.SessionOf(_DEV_BOX));
    }

    [Fact]
    public void SessionFor_NoId_IsTheHostSession()
    {
        // A VM not built yet has no Hyper-V Id, and neither does a new VM
        // until its build creates it: its commands run with the host's.
        using var sessions = new ScriptedSessions();
        var runner = new ProbeRunner(sessions);

        Assert.Same(sessions.Default(), runner.SessionOf(null));
    }

    [Theory]
    [InlineData(@"C:\Program Files\LazyVM\Modules\LazyVM", "LazyVM")]
    [InlineData(@"C:\Program Files\Contoso\Modules\Contoso\", "Contoso")]
    [InlineData(@"C:\Program Files\Contoso\Modules\Contoso\Contoso.psd1", "Contoso")]
    public async Task ModuleFolderAsync_AsksForTheModuleTheOptionsName(string module, string name)
    {
        using var sessions = new ScriptedSessions(new PowerShellSessionOptions { Modules = [module] })
        {
            Answer = ScriptedSessions.Output(Entry(("ModuleBase", @"C:\Program Files\Contoso\Modules\Contoso\1.0.0"))),
        };

        var folder = await new ProbeRunner(sessions).ModuleFolderAsync();

        Assert.Equal(@"C:\Program Files\Contoso\Modules\Contoso\1.0.0", folder);
        Assert.Equal("Get-Module", sessions.Call.Command);
        Assert.Equal(name, sessions.Call.Parameters["Name"]);
        Assert.Same(sessions.Default(), sessions.Call.Session);
    }

    [Fact]
    public async Task ModuleFolderAsync_TheModuleNotLoaded_Throws()
    {
        using var sessions = new ScriptedSessions();

        await Assert.ThrowsAsync<InvalidOperationException>(() => new ProbeRunner(sessions).ModuleFolderAsync());
    }

    /// <summary>A runner with no commands of its own, to reach what every LazyVM runner shares.</summary>
    private sealed class ProbeRunner(SessionPool<Guid> sessions) : LazyVMCommandRunner(sessions)
    {
        public PowerShellSession SessionOf(Guid? vmId)
        {
            return SessionFor(vmId);
        }

        public Task<string> ModuleFolderAsync()
        {
            return ModuleFolderAsync(CancellationToken.None);
        }
    }
}
