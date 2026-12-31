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
}
