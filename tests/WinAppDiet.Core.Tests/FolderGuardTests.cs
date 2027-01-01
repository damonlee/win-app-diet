using WinAppDiet.Core.Files;
using WinAppDiet.Core.Registry;

namespace WinAppDiet.Core.Tests;

public class FolderGuardTests
{
    private static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private static readonly string OtherProfile = Path.Combine(Path.GetDirectoryName(Profile)!, "win-app-diet-other-user");
    private static readonly string Public = Path.Combine(Path.GetDirectoryName(Profile)!, "Public");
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
        OtherProfile, Path.Combine(OtherProfile, "Documents"), Public,
    };

    [Theory]
    [MemberData(nameof(ProtectedPaths))]
    public void Protects_system_folders(string location) => Assert.Equal(GuardResult.ProtectedFolder, Check(location));

    [Fact]
    public void Allows_app_folders_in_the_own_and_the_public_profile()
    {
        Assert.Equal(GuardResult.Allowed, Check(Path.Combine(Profile, "Games", "A")));
        Assert.Equal(GuardResult.Allowed, Check(Path.Combine(Public, "Games", "A")));
    }

    /// <summary>SUBST 드라이브는 링크로 표시되지 않고, 경로를 풀어야만 실제 폴더가 나온다.</summary>
    [Fact]
    public void Rejects_a_folder_on_a_substituted_drive()
    {
        _fs.Links["Z:"] = @"D:\Shared";
        Assert.Equal(GuardResult.ReparsePoint, Check(@"Z:\Suite"));
        Assert.Equal(GuardResult.ReparsePoint, Check(@"Z:\Suite", Make.App(@"D:\Shared\Suite", name: "B")));
    }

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

    [Fact]
    public void An_app_known_only_by_its_icon_is_protected()
    {
        var other = Make.App(null, "MsiExec.exe /X{11111111-1111-1111-1111-111111111111}", @"D:\Vendor\B\b.exe", "B");
        Assert.Equal(GuardResult.UsedByOtherApp, new FolderGuard(_fs, []).Check(Make.App(@"D:\Vendor"), [other]));
    }

    [Fact]
    public void An_entry_without_a_name_is_protected()
    {
        var registry = new FakeRegistry();
        registry.Nodes[Make.Key("B")] = Make.Node(("InstallLocation", @"D:\Vendor\B"));
        Assert.Equal(GuardResult.UsedByOtherApp, new FolderGuard(_fs, []).Check(Make.App(@"D:\Vendor"), registry.ReadAllApps()));
    }

    [Fact]
    public void An_unreadable_entry_blocks_folder_removal()
    {
        var registry = new FakeRegistry();
        registry.Unreadable.Add(Make.Key("B"));
        Assert.Equal(GuardResult.UnreadableApp, new FolderGuard(_fs, []).Check(Make.App(@"D:\Vendor"), registry.ReadAllApps()));
    }

    [Fact]
    public void The_downloads_folder_is_found_where_windows_keeps_it()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders");
        var expected = key?.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        Assert.Equal(expected.TrimEnd('\\'), KnownFolders.Downloads()?.TrimEnd('\\'), ignoreCase: true);
        Assert.Contains(KnownFolders.Downloads(), FolderGuard.SystemFolders());
    }

    [Fact]
    public void Another_app_reached_through_a_link_is_protected()
    {
        _fs.Links[@"C:\link"] = @"D:\Games";
        var guard = new FolderGuard(_fs, []);
        Assert.Equal(GuardResult.UsedByOtherApp, guard.Check(Make.App(@"D:\Games\B"), [Make.App(@"C:\link\B", name: "B")]));
        Assert.Equal(GuardResult.UsedByOtherApp, guard.Check(Make.App(@"D:\Games\B"), [Make.App(null, @"C:\link\B\un.exe", name: "B")]));
        Assert.Equal(GuardResult.Allowed, guard.Check(Make.App(@"D:\Games\C"), [Make.App(@"C:\link\B", name: "B")]));
    }

    [Fact]
    public void Checking_many_apps_against_one_list_resolves_each_path_once()
    {
        var apps = Enumerable.Range(0, 30).Select(i => Make.App($@"D:\Games\{i}", name: $"{i}")).ToList();
        var guard = new FolderGuard(_fs, []);
        Assert.All(apps, a => Assert.Equal(GuardResult.Allowed, guard.Check(a, apps)));
        Assert.Equal(30, _fs.Resolved);

        // 목록을 다시 읽었으면 이전 결과를 쓰지 않는다.
        guard.Check(apps[0], [.. apps]);
        Assert.Equal(60, _fs.Resolved);
    }
}
