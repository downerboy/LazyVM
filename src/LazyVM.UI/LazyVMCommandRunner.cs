using System.IO;

namespace LazyVM.UI;

/// <summary>
/// What every LazyVM runner shares: the session a command about a VM runs
/// in, and the module's folder, for a run in a process of its own. Each
/// runner, such as <see cref="LazyVMLogRunner"/>, runs the module's commands
/// of one area and reads what they return into plain values.
/// </summary>
public abstract class LazyVMCommandRunner : PowerShellCommandRunner
{
    /// <summary>Runs commands in the sessions of <paramref name="sessions"/>, which the app makes once and disposes when it exits.</summary>
    protected LazyVMCommandRunner(SessionPool<Guid> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        Sessions = sessions;
    }

    /// <summary>The sessions commands run in: the host's, and one per VM, by its Hyper-V Id.</summary>
    protected SessionPool<Guid> Sessions
    {
        get;
    }

    /// <summary>
    /// The session for a command about the VM with the Hyper-V Id
    /// <paramref name="vmId"/>. A VM with no Id, one not built yet or a new
    /// one until its build creates it, uses the host's.
    /// </summary>
    protected PowerShellSession SessionFor(Guid? vmId)
    {
        return vmId is { } id ? Sessions.For(id) : Sessions.Default();
    }

    /// <summary>
    /// The folder the module was imported from, which holds the scripts a run
    /// in a process of its own starts with. The module is the first of the
    /// options' modules, the only one LazyVM's appsettings.json names. Throws
    /// when it is not loaded.
    /// </summary>
    protected async Task<string> ModuleFolderAsync(CancellationToken cancellationToken)
    {
        var name = ModuleName();
        var output = await InvokeAsync(Sessions.Default(), "Get-Module", [("Name", name)], cancellationToken).ConfigureAwait(false);
        return output.Select(module => module.PropertyText("ModuleBase")).FirstOrDefault(folder => folder.Length > 0)
            ?? throw new InvalidOperationException($"The {name} module is not loaded.");
    }

    /// <summary>
    /// Starts a run in a pwsh process of its own, with the module's folder,
    /// and waits for it to end. Never cancelled: a delete or restore stopped
    /// half way leaves more behind. Throws with the script's reason when the
    /// process could not start or did not complete.
    /// </summary>
    protected async Task RunInOwnProcessAsync(Func<string, StartedRun> start)
    {
        ArgumentNullException.ThrowIfNull(start);
        var started = start(await ModuleFolderAsync(CancellationToken.None).ConfigureAwait(false));
        var result = await started.Ended.ConfigureAwait(false);
        if (result.Outcome != RunResult.COMPLETED)
        {
            throw new InvalidOperationException(result.Message is { Length: > 0 } message ? message : $"The run ended with the outcome {result.Outcome}.");
        }
    }

    /// <summary>The module's name: the last part of its path, without .psd1 or .psm1.</summary>
    private string ModuleName()
    {
        var module = Sessions.Options.Modules.FirstOrDefault()
            ?? throw new InvalidOperationException("The session options name no module.");
        return Path.GetFileNameWithoutExtension(Path.TrimEndingDirectorySeparator(module));
    }
}
