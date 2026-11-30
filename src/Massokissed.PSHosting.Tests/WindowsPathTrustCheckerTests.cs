using System.IO;

namespace Massokissed.PSHosting.Tests;

/// <summary>Whether only administrators can change a file or folder, read from its owner and its permissions.</summary>
public sealed class WindowsPathTrustCheckerTests : IDisposable
{
    private readonly string _Folder = Directory.CreateTempSubdirectory("PSHostingTrust-").FullName;
    private readonly WindowsPathTrustChecker _Checker = new();

    public void Dispose()
    {
        Directory.Delete(_Folder, recursive: true);
    }

    [Fact]
    public void Check_AWindowsFolder_IsTrusted()
    {
        Assert.Equal(PathTrust.Trusted, _Checker.Check(Environment.GetFolderPath(Environment.SpecialFolder.System)));
    }

    [Fact]
    public void Check_AWindowsFile_IsTrusted()
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe");

        Assert.Equal(PathTrust.Trusted, _Checker.Check(file));
    }

    [Fact]
    public void Check_AFolderInTheUsersProfile_IsWritableByNonAdministrators()
    {
        // The user owns their temporary folder and can write to it.
        Assert.Equal(PathTrust.WritableByNonAdministrators, _Checker.Check(_Folder));
    }

    [Fact]
    public void Check_AFileInTheUsersProfile_IsWritableByNonAdministrators()
    {
        var file = Path.Combine(_Folder, "appsettings.json");
        File.WriteAllText(file, "{}");

        Assert.Equal(PathTrust.WritableByNonAdministrators, _Checker.Check(file));
    }

    [Fact]
    public void Check_APathThatIsNotThere_IsMissing()
    {
        Assert.Equal(PathTrust.Missing, _Checker.Check(Path.Combine(_Folder, "Missing")));
    }

    [Theory]
    [InlineData(@"\\fileserver\share\Modules")]
    [InlineData(@"\\?\UNC\fileserver\share\Modules")]
    public void Check_AShare_IsOnANetworkShare_WithoutReachingIt(string path)
    {
        Assert.Equal(PathTrust.OnNetworkShare, _Checker.Check(path));
    }
}
