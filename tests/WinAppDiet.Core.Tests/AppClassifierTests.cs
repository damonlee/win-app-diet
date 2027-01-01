using WinAppDiet.Core.Files;
using WinAppDiet.Core.Scanning;

namespace WinAppDiet.Core.Tests;

public sealed class AppClassifierTests : IDisposable
{
    private const string Code = "{11111111-2222-3333-4444-555555555555}";
    private readonly TempFolder _temp = new();
    private readonly FakeFileSystem _fs = new FakeFileSystem().Add(@"C:\", @"D:\Games", @"F:\");
    private readonly FakeMsiCatalog _msi = new();
    private readonly AttemptStore _attempts;

    public AppClassifierTests() => _attempts = new AttemptStore(_temp.File("attempts.json"));

    public void Dispose() => _temp.Dispose();

    private void Check(Verdict verdict, Reason reason, InstalledApp app)
    {
        var result = new AppClassifier(_fs, _msi, _attempts).Classify(app);
        Assert.Equal((verdict, reason), (result.Verdict, result.Reason));
    }

    [Fact]
    public void Folder_and_uninstaller_missing() =>
        Check(Verdict.MissingFiles, Reason.FolderAndUninstallerMissing, Make.App(@"D:\Games\A\", @"D:\Games\A\unins000.exe"));

    [Fact]
    public void Folder_missing_and_no_command() =>
        Check(Verdict.MissingFiles, Reason.FolderAndUninstallerMissing, Make.App(@"D:\Games\A\"));

    [Fact]
    public void Infers_folder_from_uninstaller() =>
        Check(Verdict.MissingFiles, Reason.FolderAndUninstallerMissing, Make.App(null, @"D:\Games\A\unins000.exe"));

    [Fact]
    public void Folder_exists_but_uninstaller_missing()
    {
        _fs.Add(@"D:\Games\A\game.exe");
        Check(Verdict.Broken, Reason.UninstallerMissing, Make.App(@"D:\Games\A\", @"D:\Games\A\unins000.exe"));
    }

    [Fact]
    public void Old_version_folder_gone_but_icon_exists()
    {
        _fs.Add(@"C:\Whale\App\icon.ico");
        Check(Verdict.Broken, Reason.UninstallerMissing, Make.App(null, @"C:\Whale\App\4.29\whale.exe --uninstall", @"C:\Whale\App\icon.ico"));
    }

    [Theory]
    [InlineData(PathState.DriveUnavailable, Reason.DriveUnavailable)]
    [InlineData(PathState.MissingOnExternalDrive, Reason.MissingOnExternalDrive)]
    [InlineData(PathState.AccessDenied, Reason.AccessDenied)]
    [InlineData(PathState.DiskError, Reason.DiskError)]
    public void An_icon_that_cannot_be_checked_is_not_taken_for_missing(PathState icon, Reason reason)
    {
        _fs.States[@"E:\App\app.ico"] = icon;
        Check(Verdict.Unknown, reason, Make.App(null, @"C:\App\1.0\un.exe", @"E:\App\app.ico"));
        Check(Verdict.Unknown, reason, Make.App(@"C:\App\1.0", null, @"E:\App\app.ico"));
    }

    [Fact]
    public void No_command_and_folder_gone_but_icon_exists()
    {
        _fs.Add(@"D:\Games\Real\game.exe");
        Check(Verdict.Broken, Reason.NoUninstallCommand, Make.App(@"D:\Games\?bad", null, @"D:\Games\Real\game.exe"));
    }

    [Fact]
    public void Unregistered_msi_on_an_external_drive()
    {
        _fs.States[@"F:\"] = PathState.MissingOnExternalDrive;
        Check(Verdict.Unknown, Reason.MissingOnExternalDrive, Make.App(@"F:\Games\A", "MsiExec.exe /X" + Code));
    }

    [Fact]
    public void A_folder_is_not_a_working_uninstaller()
    {
        _fs.Add(@"D:\Games\A 1.0\game.exe");
        Check(Verdict.Broken, Reason.UninstallerMissing, Make.App(null, "\"D:\\Games\\A 1.0\""));
    }

    [Fact]
    public void No_command_but_folder_exists()
    {
        _fs.Add(@"D:\Games\A\game.exe");
        Check(Verdict.Broken, Reason.NoUninstallCommand, Make.App(@"D:\Games\A"));
    }

    [Fact]
    public void No_command_and_no_location() => Check(Verdict.Broken, Reason.NoUninstallCommand, Make.App());

    [Fact]
    public void Garbled_location_with_working_uninstaller()
    {
        _fs.Add(@"C:\Steam\steam.exe");
        Check(Verdict.Normal, Reason.None, Make.App(@"D:\Steam\?띹", "\"C:\\Steam\\steam.exe\" steam://uninstall/1"));
    }

    [Fact]
    public void Command_found_on_path()
    {
        _fs.Commands["winget"] = @"C:\winget.exe";
        Check(Verdict.Normal, Reason.None, Make.App(null, "winget uninstall --id X"));
    }

    [Fact]
    public void Command_not_found_on_path() =>
        Check(Verdict.Unknown, Reason.UnparsableCommand, Make.App(@"D:\Games\A", "winget uninstall --id X"));

    [Fact]
    public void Drive_not_connected()
    {
        _fs.States[@"X:\"] = PathState.DriveUnavailable;
        Check(Verdict.Unknown, Reason.DriveUnavailable, Make.App(@"X:\Games\A", @"X:\Games\A\u.exe"));
        Check(Verdict.Unknown, Reason.DriveUnavailable, Make.App(null, @"X:\Games\A\u.exe"));
    }

    [Fact]
    public void Missing_on_external_drive()
    {
        _fs.States[@"F:\"] = PathState.MissingOnExternalDrive;
        Check(Verdict.Unknown, Reason.MissingOnExternalDrive, Make.App(@"F:\Games\A", @"F:\Games\A\u.exe"));
        Check(Verdict.Unknown, Reason.MissingOnExternalDrive, Make.App(@"F:\Games\A", @"D:\Games\A\u.exe"));
    }

    [Fact]
    public void Access_denied()
    {
        _fs.States[@"D:\Games\A"] = PathState.AccessDenied;
        Check(Verdict.Unknown, Reason.AccessDenied, Make.App(@"D:\Games\A", @"D:\Games\A\u.exe"));
    }

    [Fact]
    public void Registered_msi_is_normal_even_without_folder()
    {
        _msi.Registered.Add(Code);
        Check(Verdict.Normal, Reason.None, Make.App(@"D:\Games\A", "MsiExec.exe /I" + Code));
    }

    [Fact]
    public void Unregistered_msi() =>
        Check(Verdict.Broken, Reason.MsiNotRegistered, Make.App(null, "MsiExec.exe /X" + Code));

    [Fact]
    public void Still_present_after_uninstall_was_tried()
    {
        _fs.Add(@"D:\Games\A\u.exe");
        var app = Make.App(@"D:\Games\A", @"D:\Games\A\u.exe");
        _attempts.MarkTried(app);

        Check(Verdict.Broken, Reason.UninstallFailed, app);
        Check(Verdict.Normal, Reason.None, app with { Fingerprint = "reinstalled" });
    }

    [Fact]
    public async Task Scanner_classifies_visible_apps_and_prunes_attempts()
    {
        var registry = new FakeRegistry();
        registry.Nodes[Make.Key("A")] = Make.Node(("DisplayName", "A"), ("InstallLocation", @"D:\Games\A"));
        registry.Nodes[Make.Key("Hidden")] = Make.Node(("DisplayName", "H"), ("SystemComponent", 1));
        var gone = Make.App(name: "Gone");
        _attempts.MarkTried(gone);

        var result = await new AppScanner(registry, new AppClassifier(_fs, _msi, _attempts), _attempts).ScanAsync(default);

        Assert.Equal((Make.Key("A"), Verdict.MissingFiles), (Assert.Single(result).App.Key, result[0].Verdict));
        Assert.False(_attempts.WasTried(gone));
    }

    [Theory]
    [InlineData(@"D:\Bad\A", @"D:\Bad\A\un.exe", @"D:\Bad\A")]
    [InlineData(@"D:\Bad\A", @"D:\Bad\A\un.exe", @"D:\Bad\A\un.exe")]
    [InlineData(null, @"D:\Bad\A\un.exe", @"D:\Bad\A")]
    public void A_disk_error_is_never_taken_for_missing_files(string? location, string uninstall, string failing)
    {
        using var temp = new TempFolder();
        var fs = new FakeFileSystem();
        fs.States[failing] = PathState.DiskError;
        var result = new AppClassifier(fs, new FakeMsiCatalog(), new AttemptStore(temp.File("a.json"))).Classify(Make.App(location, uninstall));
        Assert.Equal((Verdict.Unknown, Reason.DiskError), (result.Verdict, result.Reason));
    }
}
