using System.Management.Automation;

namespace Massokissed.PSHosting;

/// <summary>
/// What every runner shares: running a command in a session, and the rules
/// for when what a command wrote is its failure. A runner derives from it,
/// runs the commands of one area, such as a module's log commands, and
/// reads what they return into plain values with
/// <see cref="PSObjectExtensions"/>. View models take runners through their
/// constructor; tests replace their virtual members.
/// </summary>
public abstract class PowerShellCommandRunner
{
    /// <summary>
    /// A runner; it gets the session each command runs in
    /// from where it derives, such as a
    /// <see cref="SessionPool{TKey}"/>.
    /// </summary>
    protected PowerShellCommandRunner()
    {
    }

    /// <summary>
    /// Runs <paramref name="command"/> in <paramref name="session"/> with each
    /// parameter added by name, never as script text.
    /// <paramref name="failsOnlyByThrowing"/>: a command that can rightly
    /// return nothing while it silences errors of its own, so only an error
    /// it throws is its failure. <paramref name="failsByItsOwnErrors"/>: a
    /// command that returns nothing and reports a refused item as a
    /// non-terminating error of its own, so that error is its failure too
    /// (<see cref="ThrowIfCommandWroteError"/>).
    /// </summary>
    protected async Task<IReadOnlyList<PSObject>> InvokeAsync(
        PowerShellSession session, string command, IReadOnlyList<(string Name, object Value)> parameters, CancellationToken cancellationToken,
        bool failsOnlyByThrowing = false, bool failsByItsOwnErrors = false)
    {
        var (output, _) = await InvokeWithWarningsAsync(session, command, parameters, cancellationToken, failsOnlyByThrowing, failsByItsOwnErrors)
            .ConfigureAwait(false);
        return output;
    }

    /// <summary>As <see cref="InvokeAsync"/>, and also gives the warnings the command wrote, each as its text.</summary>
    protected async Task<(IReadOnlyList<PSObject> Output, IReadOnlyList<string> Warnings)> InvokeWithWarningsAsync(
        PowerShellSession session, string command, IReadOnlyList<(string Name, object Value)> parameters, CancellationToken cancellationToken,
        bool failsOnlyByThrowing = false, bool failsByItsOwnErrors = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        var result = await session.InvokeAsync(command, parameters, cancellationToken).ConfigureAwait(false);
        ThrowIfFailed(result.Output, result.Errors, failsOnlyByThrowing);
        if (failsByItsOwnErrors)
        {
            ThrowIfCommandWroteError(command, result.Errors);
        }
        return (result.Output, result.Warnings);
    }

    /// <summary>
    /// The parameters that have a value, such as a switch only when it is
    /// on: <c>("Force", force ? true : null)</c>.
    /// </summary>
    protected static IReadOnlyList<(string Name, object Value)> Present(params (string Name, object? Value)[] parameters)
    {
        return parameters.Where(parameter => parameter.Value is not null).Select(parameter => (parameter.Name, parameter.Value!)).ToList();
    }

    /// <summary>
    /// A terminating error already threw. Non-terminating errors count only
    /// when the command returned nothing: the error stream also holds errors a
    /// command silenced with -ErrorAction SilentlyContinue, and the module
    /// reports each VM's own failures in its Problems. A command that
    /// <paramref name="failsOnlyByThrowing"/> never fails here.
    /// </summary>
    internal static void ThrowIfFailed(IReadOnlyCollection<PSObject> output, IReadOnlyList<ErrorRecord> errors, bool failsOnlyByThrowing = false)
    {
        if (!failsOnlyByThrowing && output.Count == 0 && errors.Count > 0)
        {
            throw new InvalidOperationException(errors[0].ToString());
        }
    }

    /// <summary>
    /// The first error <paramref name="command"/> itself wrote, such as a
    /// refused Id, thrown with the module's reason. Errors of the calls it
    /// silenced inside the module reach the error stream too, and do not count.
    /// </summary>
    internal static void ThrowIfCommandWroteError(string command, IEnumerable<ErrorRecord> errors)
    {
        var own = errors.FirstOrDefault(error => string.Equals(error.InvocationInfo?.MyCommand?.Name, command, StringComparison.OrdinalIgnoreCase));
        if (own is not null)
        {
            throw new InvalidOperationException(own.ToString());
        }
    }
}
