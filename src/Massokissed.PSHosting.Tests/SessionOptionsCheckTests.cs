namespace Massokissed.PSHosting.Tests;

/// <summary>
/// The app refuses to start when the config file, a module or a trusted
/// module folder is where a user who is not an administrator could change
/// it: the app runs elevated, so what it loads must be locked to administrators.
/// </summary>
public sealed class SessionOptionsCheckTests
{
    private const string _CONFIG = @"C:\Program Files\Contoso\App\appsettings.json";
    private const string _MODULE = @"C:\Program Files\Contoso\Modules\Contoso";
    private const string _TRUSTED = @"C:\Program Files\Contoso\Modules";

    private static readonly PowerShellSessionOptions _OPTIONS = new() { Modules = [_MODULE], TrustedModulePaths = [_TRUSTED] };

    private readonly FakeTrustChecker _Checker = new();

    [Fact]
    public void FindProblems_EverythingLocked_FindsNone()
    {
        Assert.Empty(new SessionOptionsCheck(_Checker).FindProblems(_CONFIG, _OPTIONS));
    }

    [Fact]
    public void FindProblems_ChecksEachPathAndTheFolderThatHoldsIt()
    {
        // Whoever can change the folder can replace what is in it.
        new SessionOptionsCheck(_Checker).FindProblems(_CONFIG, _OPTIONS);

        Assert.Equivalent(
            new[] { _CONFIG, @"C:\Program Files\Contoso\App", _MODULE, _TRUSTED, @"C:\Program Files\Contoso" },
            _Checker.Checked,
            strict: true);
    }

    [Fact]
    public void FindProblems_ChecksAPathOnce_WhenTwoNameIt()
    {
        // The module's folder is also the trusted module folder.
        new SessionOptionsCheck(_Checker).FindProblems(_CONFIG, _OPTIONS);

        Assert.Single(_Checker.Checked, path => path == _TRUSTED);
    }

    [Theory]
    [InlineData(@"Modules\Contoso")]
    [InlineData(@"C:Modules\Contoso")]
    [InlineData(@"\Modules\Contoso")]
    [InlineData(@"{Documents}\Modules")]
    public void FindProblems_APathThatIsNotInFull_IsAProblem_AndIsNotChecked(string path)
    {
        // A relative path is read from the folder the app was started in, which the user chooses.
        var options = _OPTIONS with { TrustedModulePaths = [path] };

        var problem = Assert.Single(new SessionOptionsCheck(_Checker).FindProblems(_CONFIG, options));

        Assert.Contains(path, problem, StringComparison.Ordinal);
        Assert.Contains("full path", problem, StringComparison.Ordinal);
        Assert.DoesNotContain(path, _Checker.Checked);
    }

    [Fact]
    public void FindProblems_AConfigFileThatIsNotInFull_IsAProblem()
    {
        var problem = Assert.Single(new SessionOptionsCheck(_Checker).FindProblems("appsettings.json", _OPTIONS));

        Assert.Contains("appsettings.json", problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PathTrust.WritableByNonAdministrators, "administrator")]
    [InlineData(PathTrust.OnNetworkShare, "network")]
    [InlineData(PathTrust.Missing, "not found")]
    public void FindProblems_AModuleNotLockedToAdministrators_SaysWhy(PathTrust trust, string reason)
    {
        _Checker.Trust[_MODULE] = trust;

        var problem = Assert.Single(new SessionOptionsCheck(_Checker).FindProblems(_CONFIG, _OPTIONS));

        Assert.Contains(_MODULE, problem, StringComparison.Ordinal);
        Assert.Contains(reason, problem, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void FindProblems_AConfigFolderUsersCanChange_IsAProblem()
    {
        _Checker.Trust[@"C:\Program Files\Contoso\App"] = PathTrust.WritableByNonAdministrators;

        var problem = Assert.Single(new SessionOptionsCheck(_Checker).FindProblems(_CONFIG, _OPTIONS));

        Assert.Contains(@"C:\Program Files\Contoso\App", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void FindProblems_AFolderSharedByTwoPaths_IsNamedOnce()
    {
        _Checker.Trust[_TRUSTED] = PathTrust.WritableByNonAdministrators;

        var problems = new SessionOptionsCheck(_Checker).FindProblems(_CONFIG, _OPTIONS);

        Assert.Single(problems, problem => problem.Contains($"{_TRUSTED} ", StringComparison.Ordinal));
    }

    [Fact]
    public void ThrowIfUntrusted_WithProblems_ThrowsWithEachOne()
    {
        _Checker.Trust[_CONFIG] = PathTrust.WritableByNonAdministrators;
        _Checker.Trust[_MODULE] = PathTrust.OnNetworkShare;

        var failure = Assert.Throws<UntrustedPathException>(() => new SessionOptionsCheck(_Checker).ThrowIfUntrusted(_CONFIG, _OPTIONS));

        Assert.Equal(2, failure.Problems.Count);
        Assert.All(failure.Problems, problem => Assert.Contains(problem, failure.Message, StringComparison.Ordinal));
    }

    [Fact]
    public void ThrowIfUntrusted_EverythingLocked_DoesNotThrow()
    {
        new SessionOptionsCheck(_Checker).ThrowIfUntrusted(_CONFIG, _OPTIONS);
    }

    /// <summary>Says every path is locked to administrators, unless a test says otherwise, and keeps the paths it was asked about.</summary>
    private sealed class FakeTrustChecker : PathTrustChecker
    {
        public Dictionary<string, PathTrust> Trust { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Checked { get; } = [];

        public override PathTrust Check(string fullPath)
        {
            Checked.Add(fullPath);
            return Trust.GetValueOrDefault(fullPath, PathTrust.Trusted);
        }
    }
}
