using System.IO;
using System.Management.Automation;

using Microsoft.PowerShell;

namespace Massokissed.PSHosting;

/// <summary>
/// What each <see cref="PowerShellSession"/> imports, where it finds the
/// modules it autoloads, and the execution policy it runs with. An app reads
/// them from a file only administrators can change, and checks them with
/// <see cref="SessionOptionsCheck"/> before it makes a session.
/// </summary>
/// <remarks>
/// A path may start with a token for a folder Windows knows, so the same
/// file works whatever drive Windows is on: <c>{ProgramFiles}</c>,
/// <c>{Windows}</c>, or <c>{PSHome}</c> for the folder of the PowerShell
/// the app hosts. <see cref="ExpandKnownFolders"/> puts the folders in.
/// Environment variables are never read: a user can set one, and an
/// elevated app inherits it.
/// </remarks>
public sealed record PowerShellSessionOptions
{
    private static readonly IReadOnlyList<(string Token, Func<string> Folder)> _KnownFolders =
    [
        ("{ProgramFiles}", () => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)),
        ("{Windows}", () => Environment.GetFolderPath(Environment.SpecialFolder.Windows)),
        ("{PSHome}", () => Path.GetDirectoryName(typeof(PSObject).Assembly.Location)!),
    ];

    /// <summary>The modules each session imports, in order, each by its full path: a module folder, or its .psd1 or .psm1 file.</summary>
    public IReadOnlyList<string> Modules { get; init; } = [];

    /// <summary>
    /// The folders a session finds the modules it autoloads in, in order,
    /// such as the Windows modules, and nothing else: PSModulePath is set to
    /// them, so a module in a folder the user can change never loads.
    /// </summary>
    public IReadOnlyList<string> TrustedModulePaths { get; init; } = [];

    /// <summary>
    /// The execution policy of each session. RemoteSigned by default, as pwsh
    /// has on Windows; a hosted session with none would be Restricted and
    /// load no script module. Group Policy still wins over it.
    /// </summary>
    public ExecutionPolicy ExecutionPolicy { get; init; } = ExecutionPolicy.RemoteSigned;

    /// <summary>
    /// These options, with each known-folder token in a path replaced by the
    /// folder Windows gives. An unknown token is left, so the path is not a
    /// full path and <see cref="SessionOptionsCheck"/> refuses it.
    /// </summary>
    public PowerShellSessionOptions ExpandKnownFolders()
    {
        return this with
        {
            Modules = [.. Modules.Select(Expand)],
            TrustedModulePaths = [.. TrustedModulePaths.Select(Expand)],
        };
    }

    private static string Expand(string path)
    {
        return _KnownFolders.Aggregate(path, (expanded, known) => expanded.Replace(known.Token, known.Folder(), StringComparison.OrdinalIgnoreCase));
    }
}
