namespace Massokissed.PSHosting;

/// <summary>Whether only administrators can change a file or folder, and if not, why.</summary>
public enum PathTrust
{
    /// <summary>Only administrators, SYSTEM and TrustedInstaller can change it.</summary>
    Trusted,

    /// <summary>It is not there, so anyone who can write to the folder above could put it there.</summary>
    Missing,

    /// <summary>Its owner, or someone its permissions let change it, is not an administrator.</summary>
    WritableByNonAdministrators,

    /// <summary>It is on a network share, whose permissions another computer decides.</summary>
    OnNetworkShare,
}
