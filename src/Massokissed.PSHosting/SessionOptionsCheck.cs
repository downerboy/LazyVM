using System.IO;

namespace Massokissed.PSHosting;

/// <summary>
/// Checks, before the app makes a session, that its config file and every
/// module and module folder the options name are locked to administrators:
/// each a full path, not on a network share, and changeable, with the folder
/// that holds it, only by administrators. An app that runs elevated must
/// refuse to start otherwise, or a user could have it run their code.
/// </summary>
public sealed class SessionOptionsCheck
{
    private readonly PathTrustChecker _Checker;

    /// <summary>A check that asks <paramref name="checker"/> who can change each path.</summary>
    public SessionOptionsCheck(PathTrustChecker checker)
    {
        ArgumentNullException.ThrowIfNull(checker);
        _Checker = checker;
    }

    /// <summary>
    /// Each path of <paramref name="configFile"/> and <paramref name="options"/>,
    /// with its known folders already expanded, that is not locked to
    /// administrators, as a sentence that names it and says why; none when
    /// all are.
    /// </summary>
    public IReadOnlyList<string> FindProblems(string configFile, PowerShellSessionOptions options)
    {
        ArgumentNullException.ThrowIfNull(configFile);
        ArgumentNullException.ThrowIfNull(options);
        string[] named = [configFile, .. options.Modules, .. options.TrustedModulePaths];
        var notInFull = named.Where(path => !Path.IsPathFullyQualified(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => $"{path} is not a full path, such as C:\\Program Files\\App.");
        var untrusted = named.Where(Path.IsPathFullyQualified)
            .Select(Path.TrimEndingDirectorySeparator)
            .SelectMany(path => new[] { path, Path.GetDirectoryName(path) })
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => (Path: path, Trust: _Checker.Check(path)))
            .Where(checkedPath => checkedPath.Trust != PathTrust.Trusted)
            .Select(checkedPath => Describe(checkedPath.Path, checkedPath.Trust));
        return [.. notInFull, .. untrusted];
    }

    /// <summary>Throws <see cref="UntrustedPathException"/>, with every problem <see cref="FindProblems"/> finds, when there are any.</summary>
    public void ThrowIfUntrusted(string configFile, PowerShellSessionOptions options)
    {
        var problems = FindProblems(configFile, options);
        if (problems.Count > 0)
        {
            throw new UntrustedPathException(problems);
        }
    }

    private static string Describe(string path, PathTrust trust)
    {
        return trust switch
        {
            PathTrust.Missing => $"{path} was not found.",
            PathTrust.OnNetworkShare => $"{path} is on a network share.",
            _ => $"{path} can be changed by someone who is not an administrator.",
        };
    }
}
