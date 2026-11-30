using System.IO;

namespace LazyVM.UI.Tests;

/// <summary>The session options the tests make sessions with: LazyVM's module, as the app's appsettings.json names it.</summary>
internal static class TestSessionOptions
{
    public static PowerShellSessionOptions LazyVM { get; } = new()
    {
        Modules = [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "LazyVM", "Modules", "LazyVM")],
    };
}
