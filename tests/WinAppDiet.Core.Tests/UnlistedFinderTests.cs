using WinAppDiet.Core.Scanning;

namespace WinAppDiet.Core.Tests;

public class UnlistedFinderTests
{
    private const string Root = @"C:\Program Files";
    private readonly FakeFileSystem _fs = new();

    private IEnumerable<string> Find(params InstalledApp[] apps) =>
        new UnlistedFinder(_fs, [Root]).Find(apps).Select(f => Path.GetFileName(f.Path));

    [Fact]
    public void Finds_a_folder_no_app_refers_to()
    {
        _fs.Add($@"{Root}\CrystalDiskMark8\DiskMark64.exe");

        var found = Assert.Single(new UnlistedFinder(_fs, [Root, @"X:\None"]).Find([Make.App(name: "Other")]));

        Assert.Equal(new UnlistedFolder($@"{Root}\CrystalDiskMark8", $@"{Root}\CrystalDiskMark8\DiskMark64.exe"), found);
    }

    public static TheoryData<InstalledApp> Related => new()
    {
        Make.App($@"{Root}\Tool\", name: "X"),
        Make.App($@"{Root}\tool\bin", name: "X"),
        Make.App(null, $"\"{Root}\\Tool\\un.exe\" /S", name: "X"),
        Make.App(icon: $@"{Root}\Tool\a.ico", name: "X"),
        Make.App(name: "My tool 2.0"),
    };

    [Theory]
    [MemberData(nameof(Related))]
    public void Skips_folders_an_app_refers_to(InstalledApp app)
    {
        _fs.Add($@"{Root}\Tool\a\tool.exe");
        Assert.Empty(Find(app));
    }

    [Fact]
    public void Skips_folders_without_programs()
    {
        _fs.Add($@"{Root}\Docs\a.txt", $@"{Root}\Deep\1\2\3\a.exe");
        Assert.Empty(Find());
    }

    [Theory]
    [InlineData("Windows Defender")]
    [InlineData("common files")]
    [InlineData("dotnet")]
    public void Skips_windows_components(string name)
    {
        _fs.Add($@"{Root}\{name}\a.exe");
        Assert.Empty(Find());
    }

    [Fact]
    public void Does_not_confuse_sibling_prefixes()
    {
        _fs.Add($@"{Root}\Abc\a.exe", $@"{Root}\Abcd\a.exe");
        Assert.Equal(["Abc"], Find(Make.App($@"{Root}\Abcd", name: "X")));
    }
}
