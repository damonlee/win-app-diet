using WinAppDiet.Core.Files;
using WinAppDiet.Core.Registry;

namespace WinAppDiet.Core.Tests;

public class FolderGuesserTests
{
    private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private readonly FakeFileSystem _fs = new();

    private string? Guess(InstalledApp target, params InstalledApp[] others)
    {
        foreach (var file in new[] { target.UninstallString, target.DisplayIcon }.OfType<string>())
        {
            _fs.Add(file);
        }

        return new FolderGuesser(_fs, FolderGuard.SystemFolders()).Guess([target, .. others]).GetValueOrDefault(target.Key);
    }

    [Theory]
    [InlineData(@"D:\App\un.exe", null, @"D:\App")]
    [InlineData(null, @"D:\App\a.exe", @"D:\App")]
    [InlineData(@"D:\App\un.exe", @"D:\App\bin\a.exe", @"D:\App")] // 바깥 폴더가 앱 폴더다.
    [InlineData(@"D:\App\setup\un.exe", @"D:\App\a.exe", @"D:\App")]
    [InlineData(@"D:\Setup\un.exe", @"D:\App\a.exe", @"D:\App")] // 서로 다르면 아이콘이 실제 앱에 가깝다.
    public void Uses_the_uninstaller_and_the_icon(string? uninstall, string? icon, string expected) =>
        Assert.Equal(expected, Guess(Make.App(null, uninstall, icon)));

    [Fact]
    public void Never_replaces_a_registered_location() => Assert.Null(Guess(Make.App(@"D:\Real", @"D:\App\un.exe")));

    [Fact]
    public void Skips_folders_that_belong_to_windows_or_an_installer()
    {
        Assert.Null(Guess(Make.App(null, Windows + @"\System32\msiexec.exe")));
        Assert.Null(Guess(Make.App(null, @"C:\Program Files\un.exe")));
        Assert.Null(Guess(Make.App(null, @"D:\un.exe")));
        Assert.Null(Guess(Make.App(null, @"C:\ProgramData\Package Cache\{1}\setup.exe")));
        Assert.Null(Guess(Make.App(null, @"C:\Program Files (x86)\InstallShield Installation Information\{1}\setup.exe")));
        Assert.Equal(@"D:\App", Guess(Make.App(null, @"C:\ProgramData\Package Cache\{1}\setup.exe", @"D:\App\a.exe")));
    }

    [Fact]
    public void Skips_the_icon_folder_of_a_browser_app() =>
        Assert.Null(Guess(Make.App(null, null, @"D:\Chrome\User Data\Default\Web Applications\_crx_abc\Mail.ico")));

    [Fact]
    public void Skips_a_folder_that_another_app_also_uses()
    {
        var game = Make.App(null, @"D:\Steam\steam.exe", @"D:\Steam\games\1.ico", name: "Game");
        Assert.Null(Guess(game, Make.App(null, @"D:\Steam\un.exe", name: "Steam")));
        Assert.Null(Guess(game, Make.App(@"D:\Steam", name: "Steam")));
        Assert.Equal(@"D:\Steam", Guess(game, Make.App(@"D:\Other", name: "Other")));
    }

    [Fact]
    public void An_app_registered_twice_does_not_compete_with_itself() =>
        Assert.Equal(@"D:\App", Guess(Make.App(null, @"D:\App\un.exe"), Make.App(null, @"D:\App\un.exe", hive: Hive.LocalMachine64)));

    [Fact]
    public void Skips_a_folder_that_does_not_exist() =>
        Assert.Empty(new FolderGuesser(_fs, []).Guess([Make.App(null, @"D:\App\un.exe")]));
}
