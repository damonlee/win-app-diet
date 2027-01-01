using WinAppDiet.Core.Files;

namespace WinAppDiet.Core.Tests;

public sealed class WindowsFileSystemTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("win-app-diet-tests-").FullName;
    private readonly WindowsFileSystem _fs = new();

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Reports_existing_and_missing_paths()
    {
        var file = Path.Combine(_root, "a.txt");
        File.WriteAllText(file, "");

        Assert.Equal(PathState.Exists, _fs.GetState(_root));
        Assert.Equal(PathState.Exists, _fs.GetState(file));
        Assert.Equal(PathState.Missing, _fs.GetState(Path.Combine(_root, "none", "b.txt")));
    }

    [Fact]
    public void Treats_illegal_characters_as_missing() =>
        Assert.Equal(PathState.Missing, _fs.GetState(Path.Combine(_root, "?bad?")));

    [Fact]
    public void Reports_a_drive_that_is_not_connected()
    {
        var used = DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])).ToHashSet();
        var free = Enumerable.Range('A', 26).Select(c => (char)c).Last(c => !used.Contains(c));

        Assert.Equal(PathState.DriveUnavailable, _fs.GetState($@"{free}:\Games\A"));
    }

    [Theory]
    [InlineData("//localhost/win-app-diet-no-share/a")]
    [InlineData(@"\\localhost\win-app-diet-no-share\a")]
    [InlineData(@"\??\C:\win-app-diet-none\a")]
    public void A_path_without_a_drive_letter_is_never_taken_for_missing(string path) =>
        Assert.Equal(PathState.MissingOnExternalDrive, _fs.GetState(path));

    [Fact]
    public void A_path_that_cannot_be_read_counts_as_a_link()
    {
        Assert.True(_fs.IsReparsePoint(Path.Combine(_root, "?bad?")));
        Assert.False(_fs.IsReparsePoint(_root));
        Assert.False(_fs.IsReparsePoint(Path.Combine(_root, "none", "x")));
    }

    [Fact]
    public void Finds_commands_on_path()
    {
        Assert.EndsWith(@"\cmd.exe", _fs.FindCommand("cmd"), StringComparison.OrdinalIgnoreCase);
        Assert.Null(_fs.FindCommand("win-app-diet-no-such-command"));
    }

    [Fact]
    public void Finds_exe_within_depth()
    {
        var deep = Directory.CreateDirectory(Path.Combine(_root, "1", "2", "3")).FullName;
        File.WriteAllText(Path.Combine(deep, "deep.exe"), "");

        Assert.Null(_fs.FindExe(_root, 2));
        Assert.Equal(Path.Combine(deep, "deep.exe"), _fs.FindExe(_root, 3));
    }

    [Fact]
    public void Follows_links_to_the_real_folder()
    {
        var real = Directory.CreateDirectory(Path.Combine(_root, "real", "B")).FullName;
        var link = Path.Combine(_root, "link");
        using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            "cmd.exe", $"/c mklink /J \"{link}\" \"{Path.Combine(_root, "real")}\"") { CreateNoWindow = true })!)
        {
            mklink.WaitForExit();
        }

        try
        {
            var expected = _fs.ResolveLinks(real);
            Assert.EndsWith(@"\real\B", expected);
            Assert.Equal(expected, _fs.ResolveLinks(Path.Combine(link, "B")));
            // 없는 하위 폴더도 있는 상위 폴더까지는 따라간다.
            Assert.Equal(expected + @"\none\x", _fs.ResolveLinks(Path.Combine(link, "B", "none", "x")));
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    [Theory]
    [InlineData(2, PathState.Missing)] // 파일 없음
    [InlineData(3, PathState.Missing)] // 경로 없음
    [InlineData(123, PathState.Missing)] // 잘못된 이름
    [InlineData(23, PathState.DiskError)] // 데이터 오류(CRC)
    [InlineData(1117, PathState.DiskError)] // 입출력 장치 오류
    [InlineData(1392, PathState.DiskError)] // 손상된 파일이나 폴더
    [InlineData(21, PathState.DiskError)] // 장치가 준비되지 않음
    public void Only_a_real_not_found_counts_as_missing(int error, PathState expected) =>
        Assert.Equal(expected, WindowsFileSystem.StateOf(error, isExternal: false));

    [Fact]
    public void Not_found_on_an_external_drive_is_kept_apart() =>
        Assert.Equal(PathState.MissingOnExternalDrive, WindowsFileSystem.StateOf(2, isExternal: true));
}
