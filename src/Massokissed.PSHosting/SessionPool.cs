namespace Massokissed.PSHosting;

/// <summary>
/// Gives each command the PowerShell session it runs in: a default one,
/// and one per key, made on first use and kept, so an app can work on
/// several things at once, such as one session per VM. Past a limit on keyed
/// sessions, the one of the key idle longest is closed to make room, never
/// one running a command, and opens again when its key is used. Use a key
/// that never changes, such as an Id rather than a name. An app makes one
/// pool when it starts and disposes it, with every session, when it exits.
/// </summary>
/// <typeparam name="TKey">What a keyed session is for, such as a VM's Id.</typeparam>
public class SessionPool<TKey> : IDisposable
    where TKey : notnull
{
    /// <summary>
    /// How many keyed sessions stay open. A session costs about 10 MB and
    /// 0.2 s to open with no modules, and more with modules such as Hyper-V.
    /// LazyVM is to set it from a measurement on a real host (#538).
    /// </summary>
    public const int DEFAULT_MAX_SESSIONS = 8;

    private readonly Lock _Gate = new();
    private readonly Dictionary<TKey, KeyedSession> _Keyed = [];
    private readonly int _MaxSessions;
    private PowerShellSession? _Default;
    private long _Clock;
    private bool _Disposed;

    /// <summary>A pool of sessions made with <paramref name="options"/>, that keeps <see cref="DEFAULT_MAX_SESSIONS"/> keyed sessions open.</summary>
    public SessionPool(PowerShellSessionOptions options)
        : this(options, DEFAULT_MAX_SESSIONS)
    {
    }

    /// <summary>
    /// A pool of sessions made with <paramref name="options"/>, that keeps at
    /// most <paramref name="maxSessions"/> keyed sessions open, closing the
    /// one idle longest to make room.
    /// </summary>
    public SessionPool(PowerShellSessionOptions options, int maxSessions)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSessions, 1);
        Options = options;
        _MaxSessions = maxSessions;
    }

    /// <summary>What each session of the pool imports, and where it finds modules.</summary>
    public PowerShellSessionOptions Options
    {
        get;
    }

    /// <summary>The session for commands about no key, or every key, such as a dashboard's. It is never closed to make room.</summary>
    public PowerShellSession Default()
    {
        lock (_Gate)
        {
            ObjectDisposedException.ThrowIf(_Disposed, this);
            return _Default ??= CreateSession();
        }
    }

    /// <summary>The session for commands about <paramref name="key"/>.</summary>
    public PowerShellSession For(TKey key)
    {
        List<PowerShellSession> evicted = [];
        PowerShellSession session;
        lock (_Gate)
        {
            ObjectDisposedException.ThrowIf(_Disposed, this);
            if (_Keyed.TryGetValue(key, out var entry))
            {
                entry.LastUsed = ++_Clock;
            }
            else
            {
                evicted = EvictForNewSession();
                entry = new KeyedSession(CreateSession(), ++_Clock);
                _Keyed.Add(key, entry);
            }
            session = entry.Session;
        }
        // A closed session opens again, quietly, the next time its key is used.
        evicted.ForEach(closing => closing.Dispose());
        return session;
    }

    /// <summary>Closes the session of <paramref name="key"/>, such as once what it is for is deleted. Nothing happens when it has none.</summary>
    public void Close(TKey key)
    {
        KeyedSession? closing;
        lock (_Gate)
        {
            _Keyed.Remove(key, out closing);
        }
        closing?.Session.Dispose();
    }

    /// <summary>Closes every session.</summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Closes every session when <paramref name="disposing"/>; a derived pool that holds more closes it too.</summary>
    protected virtual void Dispose(bool disposing)
    {
        List<PowerShellSession> closing;
        lock (_Gate)
        {
            if (_Disposed)
            {
                return;
            }
            _Disposed = true;
            closing = [.. _Keyed.Values.Select(entry => entry.Session), .. new[] { _Default }.OfType<PowerShellSession>()];
            _Keyed.Clear();
            _Default = null;
        }
        if (!disposing)
        {
            return;
        }
        foreach (var session in closing)
        {
            session.Dispose();
        }
    }

    /// <summary>A new session with <see cref="Options"/>, not started. Tests make sessions that answer without the modules.</summary>
    protected virtual PowerShellSession CreateSession()
    {
        return new PowerShellSession(Options);
    }

    /// <summary>
    /// Takes out the sessions of the keys idle longest until one more fits
    /// under the limit. A session running a command, or with one waiting, is
    /// never taken, so the limit can be passed while every session is busy.
    /// Call with the gate held; the caller disposes what this gives.
    /// </summary>
    private List<PowerShellSession> EvictForNewSession()
    {
        List<PowerShellSession> evicted = [];
        while (_Keyed.Count >= _MaxSessions
            && _Keyed.Where(pair => !pair.Value.Session.IsBusy)
                .OrderBy(pair => pair.Value.LastUsed)
                .Select(pair => (KeyValuePair<TKey, KeyedSession>?)pair)
                .FirstOrDefault() is { } idle)
        {
            _Keyed.Remove(idle.Key);
            evicted.Add(idle.Value.Session);
        }
        return evicted;
    }

    /// <summary>A key's session and when it was last asked for, by a counter, so the one idle longest has the lowest.</summary>
    private sealed class KeyedSession(PowerShellSession session, long lastUsed)
    {
        public PowerShellSession Session { get; } = session;

        public long LastUsed { get; set; } = lastUsed;
    }
}
