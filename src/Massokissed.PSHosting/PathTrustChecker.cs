namespace Massokissed.PSHosting;

/// <summary>
/// Tells whether only administrators can change a file or folder.
/// <see cref="WindowsPathTrustChecker"/> reads its owner and permissions;
/// tests use one that answers without them.
/// </summary>
public abstract class PathTrustChecker
{
    /// <summary>A checker.</summary>
    protected PathTrustChecker()
    {
    }

    /// <summary>Whether only administrators can change <paramref name="fullPath"/>, a file or folder given in full.</summary>
    public abstract PathTrust Check(string fullPath);
}
