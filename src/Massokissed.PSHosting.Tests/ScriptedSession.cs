namespace Massokissed.PSHosting.Tests;

/// <summary>A session that answers each command with <see cref="Answer"/> instead of running it, and keeps the commands it was asked to run.</summary>
internal sealed class ScriptedSession() : PowerShellSession(new PowerShellSessionOptions())
{
    public PowerShellResult Answer { get; set; } = new([], [], []);

    public List<string> Commands { get; } = [];

    public override Task<PowerShellResult> InvokeAsync(
        string command, IReadOnlyList<(string Name, object Value)> parameters, CancellationToken cancellationToken)
    {
        Commands.Add(command);
        return Task.FromResult(Answer);
    }
}
