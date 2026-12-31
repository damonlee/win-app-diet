using WinAppDiet.Core.Files;

namespace WinAppDiet.Core.Tests;

public class FolderGuardTests
{
    private static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private readonly FakeFileSystem _fs = new();

    private GuardResult Check(string? location, params InstalledApp[] others)
    {
        var target = Make.App(location);
        return new FolderGuard(_fs, FolderGuard.SystemFolders()).Check(target, [target, .. others]);
    }

    [Fact]
    public void Allows_an_ordinary_folder() => Assert.Equal(GuardResult.Allowed, Check(@"D:\Games\A\"));

    [Fact]
    public void Requires_an_explicit_location() => Assert.Equal(GuardResult.NotSpecified, Check(null));

    [Theory]
    [InlineData(@"Games\A")]
    [InlineData(@"\Games\A")]
    [InlineData(@"D:Games")]
    [InlineData(@"\\server\share\x")]
    [InlineData(@"\\?\D:\Games\A")]
    [InlineData(@"\\.\D:\Games\A")]
    [InlineData(@"D:\Games\A*")]
    [InlineData(@"D:\Games\A:stream")]
    [InlineData(@"D:\Games\LONGNA~1")]
    public void Rejects_paths_it_cannot_reason_about(string location) =>
        Assert.Equal(GuardResult.InvalidPath, Check(location));

    public static TheoryData<string> ProtectedPaths => new()
    {
        @"D:\", @"C:\", @"C:\Program Files", @"c:\program files\", @"C:/Program Files", @"C:\Program Files (x86)",
        @"C:\Program Files\A\..", @"C:\Program Files.", @"C:\Program Files\Common Files", @"C:\ProgramData", @"C:\Users", Profile,
        Path.Combine(Profile, "Downloads"),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
        Path.Combine(Profile, "AppData"),
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        Windows, Path.Combine(Windows, "System32", "X"), @"%windir%\Temp\X",
    };

    [Theory]
    [MemberData(nameof(ProtectedPaths))]
    public void Protects_system_folders(string location) => Assert.Equal(GuardResult.ProtectedFolder, Check(location));

    [Theory]
    [InlineData(@"d:\games\a\")]
    [InlineData(@"D:\Games\A\Tools")]
    [InlineData(@"D:\Games")]
    [InlineData(@"D:\Other\..\Games\A")]
    public void Protects_folders_of_other_apps(string other) =>
        Assert.Equal(GuardResult.UsedByOtherApp, Check(@"D:\Games\A", Make.App(other, name: "B")));

    [Fact]
    public void Protects_the_folder_of_another_apps_uninstaller() =>
        Assert.Equal(GuardResult.UsedByOtherApp, Check(@"D:\Games\A", Make.App(null, @"D:\Games\A\b\un.exe /S", name: "B")));

    [Fact]
    public void Does_not_confuse_sibling_prefixes() =>
        Assert.Equal(GuardResult.Allowed, Check(@"D:\Games\AB", Make.App(@"D:\Games\A", @"D:\Games\A\un.exe", name: "B")));

    [Theory]
    [InlineData(@"D:\Games\A")]
    [InlineData(@"D:\Games")]
    public void Rejects_links(string link)
    {
        _fs.ReparsePoints.Add(link);
        Assert.Equal(GuardResult.ReparsePoint, Check(@"D:\Games\A"));
    }
}
