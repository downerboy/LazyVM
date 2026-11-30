namespace Massokissed.PSHosting.Tests;

/// <summary>
/// A default PowerShell session and one per key, such as per VM, so a
/// command about one never waits for another's. None of these tests run a
/// command, so none needs a module.
/// </summary>
public sealed class SessionPoolTests
{
    private static readonly PowerShellSessionOptions _OPTIONS = new();

    private static readonly Guid _DEV_BOX = Guid.Parse("4f2c9a1e-7b3d-4c8e-9a10-2d5e6f7a8b9c");
    private static readonly Guid _TEST_BOX = Guid.Parse("9b1d3e5f-2a4c-4e6a-8c0e-1f3a5b7d9e2c");
    private static readonly Guid _THIRD_BOX = Guid.Parse("c3e5a7b9-1d2f-4a6c-8e0b-5d7f9a1c3e4b");

    [Fact]
    public void For_TheSameId_GivesTheSameSession()
    {
        using var sessions = new SessionPool<Guid>(_OPTIONS);

        Assert.Equal(sessions.For(_DEV_BOX).InstanceId, sessions.For(_DEV_BOX).InstanceId);
    }

    [Fact]
    public void For_AnotherId_GivesAnotherSession()
    {
        using var sessions = new SessionPool<Guid>(_OPTIONS);

        Assert.NotEqual(sessions.For(_DEV_BOX).InstanceId, sessions.For(_TEST_BOX).InstanceId);
    }

    [Fact]
    public void Options_AreTheOnesThePoolWasMadeWith()
    {
        var options = new PowerShellSessionOptions { Modules = [@"C:\Program Files\Contoso\Modules\Contoso"] };
        using var sessions = new SessionPool<Guid>(options);

        Assert.Same(options, sessions.Options);
    }

    [Fact]
    public void Default_GivesTheSameSession_NotAKeys()
    {
        using var sessions = new SessionPool<Guid>(_OPTIONS);

        var host = sessions.Default();

        Assert.Equal(host.InstanceId, sessions.Default().InstanceId);
        Assert.NotEqual(host.InstanceId, sessions.For(_DEV_BOX).InstanceId);
    }

    [Fact]
    public async Task Close_DisposesTheKeysSession_AndTheNextForGivesANewOne()
    {
        using var sessions = new SessionPool<Guid>(_OPTIONS);
        var closed = sessions.For(_DEV_BOX);

        sessions.Close(_DEV_BOX);

        Assert.NotEqual(closed.InstanceId, sessions.For(_DEV_BOX).InstanceId);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => closed.InvokeAsync("Get-Date", [], CancellationToken.None));
    }

    [Fact]
    public void Close_LeavesTheOtherSessions()
    {
        using var sessions = new SessionPool<Guid>(_OPTIONS);
        var host = sessions.Default();
        var other = sessions.For(_TEST_BOX);
        sessions.For(_DEV_BOX);

        sessions.Close(_DEV_BOX);

        Assert.Equal(host.InstanceId, sessions.Default().InstanceId);
        Assert.Equal(other.InstanceId, sessions.For(_TEST_BOX).InstanceId);
    }

    [Fact]
    public void Close_AKeyWithNoSession_DoesNothing()
    {
        using var sessions = new SessionPool<Guid>(_OPTIONS);

        sessions.Close(_DEV_BOX);
    }

    [Fact]
    public async Task Dispose_DisposesEverySession()
    {
        var sessions = new SessionPool<Guid>(_OPTIONS);
        var host = sessions.Default();
        var vm = sessions.For(_DEV_BOX);

        sessions.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => host.InvokeAsync("Get-Date", [], CancellationToken.None));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => vm.InvokeAsync("Get-Date", [], CancellationToken.None));
    }

    [Fact]
    public void Dispose_ThenAskingForASession_Throws()
    {
        var sessions = new SessionPool<Guid>(_OPTIONS);

        sessions.Dispose();

        Assert.Throws<ObjectDisposedException>(sessions.Default);
        Assert.Throws<ObjectDisposedException>(() => sessions.For(_DEV_BOX));
    }

    [Fact]
    public void For_PastTheLimit_ClosesTheSessionOfTheKeyIdleLongest()
    {
        using var sessions = new LimitedSessions(2);
        var oldest = sessions.For(_DEV_BOX);
        var newer = sessions.For(_TEST_BOX);

        sessions.For(_THIRD_BOX);

        Assert.True(sessions.IsClosed(oldest));
        Assert.False(sessions.IsClosed(newer));
    }

    [Fact]
    public void For_AKeyUsedAgain_IsNotTheOneClosed()
    {
        using var sessions = new LimitedSessions(2);
        var first = sessions.For(_DEV_BOX);
        var second = sessions.For(_TEST_BOX);
        sessions.For(_DEV_BOX);

        sessions.For(_THIRD_BOX);

        Assert.False(sessions.IsClosed(first));
        Assert.True(sessions.IsClosed(second));
    }

    [Fact]
    public void For_AClosedKeyUsedAgain_GetsANewSession()
    {
        using var sessions = new LimitedSessions(1);
        var closed = sessions.For(_DEV_BOX);
        sessions.For(_TEST_BOX);

        var reopened = sessions.For(_DEV_BOX);

        Assert.NotEqual(closed.InstanceId, reopened.InstanceId);
        Assert.False(sessions.IsClosed(reopened));
    }

    [Fact]
    public void For_PastTheLimit_NeverClosesASessionRunningACommand()
    {
        using var sessions = new LimitedSessions(2);
        var busy = sessions.For(_DEV_BOX);
        var idle = sessions.For(_TEST_BOX);
        sessions.SetBusy(busy, true);

        sessions.For(_THIRD_BOX);

        Assert.False(sessions.IsClosed(busy));
        Assert.True(sessions.IsClosed(idle));
    }

    [Fact]
    public void For_PastTheLimit_WithEveryOtherSessionBusy_KeepsThemAll()
    {
        using var sessions = new LimitedSessions(1);
        var busy = sessions.For(_DEV_BOX);
        sessions.SetBusy(busy, true);

        var added = sessions.For(_TEST_BOX);

        Assert.False(sessions.IsClosed(busy));
        Assert.False(sessions.IsClosed(added));
    }

    [Fact]
    public void For_PastTheLimit_NeverClosesTheDefaultSession()
    {
        using var sessions = new LimitedSessions(1);
        var host = sessions.Default();
        sessions.For(_DEV_BOX);

        sessions.For(_TEST_BOX);

        Assert.False(sessions.IsClosed(host));
    }

    [Fact]
    public void For_DoesNotStartPowerShell()
    {
        // A fake runner, or a window before its first read, must not need the module.
        using var sessions = new SessionPool<Guid>(_OPTIONS);

        Assert.False(sessions.For(_DEV_BOX).IsStarted);
        Assert.False(sessions.Default().IsStarted);
    }

    /// <summary>A pool with a small limit, whose sessions say whether they are closed or busy without the module.</summary>
    private sealed class LimitedSessions(int limit) : SessionPool<Guid>(_OPTIONS, limit)
    {
        private readonly HashSet<Guid> _Busy = [];

        public bool IsClosed(PowerShellSession session)
        {
            return ((FakeSession)session).Closed;
        }

        public void SetBusy(PowerShellSession session, bool busy)
        {
            _ = busy ? _Busy.Add(session.InstanceId) : _Busy.Remove(session.InstanceId);
        }

        protected override PowerShellSession CreateSession()
        {
            return new FakeSession(this);
        }

        private sealed class FakeSession(LimitedSessions sessions) : PowerShellSession(_OPTIONS)
        {
            public bool Closed
            {
                get; private set;
            }

            internal override bool IsBusy => sessions._Busy.Contains(InstanceId);

            protected override void Dispose(bool disposing)
            {
                Closed = true;
                base.Dispose(disposing);
            }
        }
    }
}
