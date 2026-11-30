using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Massokissed.PSHosting;

/// <summary>
/// Reads whether only administrators can change a file or folder from its
/// owner and permissions, as LazyVM's Install.ps1 does for the Start menu
/// folder: the owner, and everyone allowed to change it, must be
/// Administrators, SYSTEM or TrustedInstaller.
/// </summary>
/// <remarks>
/// Changing is creating files or folders in it (write or append data),
/// changing its permissions, taking ownership, or generic write or all;
/// deleting alone is not, as it puts nothing in its place. Unlike the
/// installer, a folder's rules for what is in it count too, as its files are
/// what a session loads. Only CREATOR OWNER's is left out: it goes to
/// whoever creates a file there, and only those already allowed to can.
/// </remarks>
public sealed class WindowsPathTrustChecker : PathTrustChecker
{
    private const FileSystemRights _CHANGE_RIGHTS = (FileSystemRights)0x500C0006;

    private static readonly SecurityIdentifier _CREATOR_OWNER = new(WellKnownSidType.CreatorOwnerSid, null);

    private static readonly HashSet<SecurityIdentifier> _ADMINISTRATORS =
    [
        new(WellKnownSidType.BuiltinAdministratorsSid, null),
        new(WellKnownSidType.LocalSystemSid, null),
        new("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464"),
    ];

    /// <inheritdoc/>
    public override PathTrust Check(string fullPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(fullPath);
        if (IsOnNetworkShare(fullPath))
        {
            return PathTrust.OnNetworkShare;
        }
        FileSystemSecurity security;
        if (Directory.Exists(fullPath))
        {
            security = new DirectoryInfo(fullPath).GetAccessControl();
        }
        else if (File.Exists(fullPath))
        {
            security = new FileInfo(fullPath).GetAccessControl();
        }
        else
        {
            return PathTrust.Missing;
        }
        return IsAdministrator(security.GetOwner(typeof(SecurityIdentifier))) && !AnyoneElseCanChange(security)
            ? PathTrust.Trusted
            : PathTrust.WritableByNonAdministrators;
    }

    /// <summary>A UNC path, or one on a mapped network drive.</summary>
    private static bool IsOnNetworkShare(string fullPath)
    {
        var isUnc = fullPath.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)
            || (fullPath.StartsWith(@"\\", StringComparison.Ordinal) && !fullPath.StartsWith(@"\\?\", StringComparison.Ordinal) && !fullPath.StartsWith(@"\\.\", StringComparison.Ordinal));
        if (isUnc)
        {
            return true;
        }
        var root = Path.GetPathRoot(fullPath);
        return root is { Length: > 0 } && new DriveInfo(root).DriveType == DriveType.Network;
    }

    private static bool IsAdministrator(IdentityReference? identity)
    {
        return identity is SecurityIdentifier sid && _ADMINISTRATORS.Contains(sid);
    }

    private static bool AnyoneElseCanChange(FileSystemSecurity security)
    {
        return security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Any(rule => rule.AccessControlType == AccessControlType.Allow
                && (rule.FileSystemRights & _CHANGE_RIGHTS) != 0
                && !IsAdministrator(rule.IdentityReference)
                && !(rule.IdentityReference.Equals(_CREATOR_OWNER) && rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly)));
    }
}
