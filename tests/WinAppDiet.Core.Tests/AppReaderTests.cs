using WinAppDiet.Core.Scanning;

namespace WinAppDiet.Core.Tests;

public class AppReaderTests
{
    [Fact]
    public void Reads_a_visible_app()
    {
        var node = Make.Node(("DisplayName", "Astro"), ("InstallLocation", " \"D:\\Games\\Astro\\\" "),
            ("UninstallString", "u.exe"), ("DisplayIcon", "\"D:\\a.ico\",-1"));

        var app = AppReader.Read(Make.Key(), node);

        Assert.Equal(new InstalledApp(Make.Key(), "Astro", @"D:\Games\Astro\", "u.exe", @"D:\a.ico", node.ComputeFingerprint()), app);
    }

    [Fact]
    public void Treats_blank_install_location_as_absent() =>
        Assert.Null(AppReader.Read(Make.Key(), Make.Node(("DisplayName", "A"), ("InstallLocation", " \"\" ")))!.InstallLocation);

    [Fact]
    public void Skips_entries_without_a_name() =>
        Assert.Null(AppReader.Read(Make.Key(), Make.Node(("UninstallString", "u.exe"))));

    [Fact]
    public void Skips_hidden_entries_unless_asked()
    {
        var system = Make.Node(("DisplayName", "A"), ("SystemComponent", 1));
        var child = Make.Node(("DisplayName", "A"), ("ParentKeyName", "Office"));

        Assert.Null(AppReader.Read(Make.Key(), system));
        Assert.Null(AppReader.Read(Make.Key(), child));
        Assert.NotNull(AppReader.Read(Make.Key(), system, includeHidden: true));
        Assert.NotNull(AppReader.Read(Make.Key(), Make.Node(("DisplayName", "A"), ("SystemComponent", 0))));
    }

    [Fact]
    public void Fingerprint_ignores_order_but_not_data()
    {
        var a = Make.Node(("X", "1"), ("Y", 2)).ComputeFingerprint();

        Assert.Equal(a, Make.Node(("Y", 2), ("X", "1")).ComputeFingerprint());
        Assert.NotEqual(a, Make.Node(("X", "1"), ("Y", 3)).ComputeFingerprint());
        Assert.NotEqual(a, Make.Node(("X", "1"), ("Y", "2")).ComputeFingerprint());
    }
}
