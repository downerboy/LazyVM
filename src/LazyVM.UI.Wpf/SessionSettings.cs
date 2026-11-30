using System.IO;

using Microsoft.Extensions.Configuration;

namespace LazyVM.UI.Wpf;

/// <summary>
/// Reads what the app's PowerShell sessions import, and where they find
/// modules, from appsettings.json next to the exe (#594). Only that file:
/// never the user profile, environment variables, arguments or PSModulePath,
/// which a user who is not an administrator could change, while the app runs
/// elevated. <see cref="SessionOptionsCheck"/> checks the file and what it
/// names before the app makes a session.
/// </summary>
internal static class SessionSettings
{
    /// <summary>The file's name, in the app's folder.</summary>
    public const string FILE_NAME = "appsettings.json";

    /// <summary>The section of the file that holds the session options.</summary>
    public const string SECTION = "PowerShellSession";

    /// <summary>The file next to the exe.</summary>
    public static string AppFile => Path.Combine(AppContext.BaseDirectory, FILE_NAME);

    /// <summary>
    /// The session options in <paramref name="file"/>, with the known folders
    /// in their paths expanded. Throws when the file or its section is not there.
    /// </summary>
    public static PowerShellSessionOptions Read(string file)
    {
        if (!File.Exists(file))
        {
            throw new FileNotFoundException($"The app's settings file {file} was not found.", file);
        }
        // Built by hand, with the one JSON file and nothing else, read once:
        // a default host would add environment variables and arguments.
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(file, optional: false, reloadOnChange: false)
            .Build();
        var options = configuration.GetSection(SECTION).Get<PowerShellSessionOptions>()
            ?? throw new InvalidOperationException($"{file} has no {SECTION} section.");
        return options.ExpandKnownFolders();
    }
}
