using WinAppDiet.Core.Files;

namespace WinAppDiet.Core.Tests;

public class ShortcutFinderTests
{
    private sealed class Source(params Shortcut[] items) : IShortcutSource
    {
        public int Reads { get; private set; }

        public IReadOnlyList<Shortcut> List()
        {
            Reads++;
            return items;
        }
    }

    private readonly FakeFileSystem _fs = new();

    private IReadOnlyList<Shortcut> Find(string? location, string target, params InstalledApp[] others)
    {
        var app = Make.App(location);
        var guard = new FolderGuard(_fs, FolderGuard.SystemFolders());
        return new ShortcutFinder(new Source(new Shortcut(@"C:\Menu\A.lnk", target, true)), _fs, guard).FindBroken(app, [app, .. others]);
    }

    [Fact]
    public void Finds_a_shortcut_into_the_missing_folder() =>
        Assert.Equal(@"C:\Menu\A.lnk", Assert.Single(Find(@"D:\Games\A\", @"d:\games\a\bin\game.exe")).Path);

    [Fact]
    public void Ignores_a_working_shortcut()
    {
        _fs.Add(@"D:\Games\A\game.exe");
        Assert.Empty(Find(@"D:\Games\A", @"D:\Games\A\game.exe"));
    }

    [Theory]
    [InlineData(@"D:\Games\AB\game.exe")]
    [InlineData(@"D:\Games\A\..\B\game.exe")]
    [InlineData("")]
    public void Ignores_other_targets(string target) => Assert.Empty(Find(@"D:\Games\A", target));

    [Theory]
    [InlineData(PathState.DriveUnavailable)]
    [InlineData(PathState.MissingOnExternalDrive)]
    [InlineData(PathState.AccessDenied)]
    public void Ignores_targets_that_may_still_exist(PathState state)
    {
        _fs.States[@"D:\Games\A\game.exe"] = state;
        Assert.Empty(Find(@"D:\Games\A", @"D:\Games\A\game.exe"));
    }

    [Fact]
    public void Ignores_apps_without_a_safe_folder()
    {
        Assert.Empty(Find(null, @"D:\Games\A\game.exe"));
        Assert.Empty(Find(@"D:\", @"D:\Games\A\game.exe"));
        Assert.Empty(Find(@"D:\Games\A", @"D:\Games\A\game.exe", Make.App(@"D:\Games\A", name: "B")));
    }

    [Fact]
    public void Reads_the_shortcuts_once_for_many_apps()
    {
        var source = new Source(new Shortcut(@"C:\Menu\A.lnk", @"D:\Games\1\a.exe", false));
        var finder = new ShortcutFinder(new CachedShortcutSource(source), _fs, new FolderGuard(_fs, []));
        var apps = Enumerable.Range(0, 30).Select(i => Make.App($@"D:\Games\{i}", name: $"{i}")).ToList();

        Assert.Single(apps.SelectMany(a => finder.FindBroken(a, apps)));
        Assert.Equal(1, source.Reads);
    }

    [Fact]
    public void Reads_real_shortcuts_without_resolving_them()
    {
        using var temp = new TempFolder();
        var lnk = temp.File(@"sub\A.lnk");
        Directory.CreateDirectory(temp.File("sub"));
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        dynamic link = shell.CreateShortcut(lnk);
        link.TargetPath = temp.File(@"gone\game.exe");
        link.Save();
        File.WriteAllText(temp.File("broken.lnk"), "not a shortcut");

        var item = Assert.Single(new WindowsShortcutSource([(temp.Path, false)]).List());

        Assert.Equal(new Shortcut(lnk, temp.File(@"gone\game.exe"), false), item);
    }
}
