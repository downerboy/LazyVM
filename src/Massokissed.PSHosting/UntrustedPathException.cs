namespace Massokissed.PSHosting;

/// <summary>
/// The app's config file, or a module or module folder it names, is where
/// a user who is not an administrator could change it, so the app must
/// not start. <see cref="Problems"/> says what and why.
/// </summary>
public sealed class UntrustedPathException : Exception
{
    /// <summary>An exception with no problems listed.</summary>
    public UntrustedPathException()
        : this([])
    {
    }

    /// <summary>An exception with <paramref name="message"/> as its message and no problems listed.</summary>
    public UntrustedPathException(string message)
        : base(message)
    {
        Problems = [];
    }

    /// <summary>An exception with <paramref name="message"/>, caused by <paramref name="innerException"/>, and no problems listed.</summary>
    public UntrustedPathException(string message, Exception innerException)
        : base(message, innerException)
    {
        Problems = [];
    }

    /// <summary>An exception for <paramref name="problems"/>, each one line of its message.</summary>
    public UntrustedPathException(IReadOnlyList<string> problems)
        : base(string.Join(Environment.NewLine, ["Only administrators may be able to change what the app loads, and:", .. problems]))
    {
        Problems = problems;
    }

    /// <summary>Each path that is not locked to administrators, with why.</summary>
    public IReadOnlyList<string> Problems
    {
        get;
    }
}
