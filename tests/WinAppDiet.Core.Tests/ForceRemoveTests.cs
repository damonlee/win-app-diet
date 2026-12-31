using WinAppDiet.Core.Files;
using WinAppDiet.Core.Removal;

namespace WinAppDiet.Core.Tests;

public sealed class ForceRemoveTests : IDisposable
{
    private readonly RemovalFixture _f = new();

    public void Dispose() => _f.Dispose();

    private ScannedApp Broken(Hive hive = Hive.LocalMachine32, string location = @"D:\Games\A")
    {
        _f.Files.Add($@"{location.TrimEnd('\\')}\game.exe");
        var app = _f.Register(location: location, uninstall: $@"{location.TrimEnd('\\')}\un.exe", hive: hive);
        Assert.Equal(Verdict.Broken, app.Verdict);
        return app;
    }

    private void AssertUntouched(ScannedApp app)
    {
        Assert.True(_f.Has(app));
        Assert.Empty(_f.Bin.Sent);
    }

    [Fact]
    public async Task Recycles_the_folder_then_deletes_the_key()
    {
        var app = Broken();

        Assert.Equal(Outcome.Removed, (await _f.Force(app)).Outcome);
        Assert.Equal([@"D:\Games\A"], _f.Bin.Sent);
        Assert.False(_f.Has(app));
        Assert.Single(_f.Backups.List());
    }

    [Fact]
    public async Task Keeps_the_key_when_recycling_fails()
    {
        var app = Broken();
        _f.Bin.Fail = _ => new IOException("too big");

        Assert.Equal(Outcome.Failed, (await _f.Force(app)).Outcome);
        Assert.True(_f.Has(app));
    }

    [Fact]
    public async Task Keeps_everything_when_backup_fails()
    {
        var app = Broken();
        _f.BreakBackups();

        Assert.Equal(Outcome.Failed, (await _f.Force(app)).Outcome);
        AssertUntouched(app);
    }

    [Fact]
    public async Task Refuses_while_the_app_is_running()
    {
        var app = Broken();
        _f.Running.Add("game.exe");

        Assert.Equal(new OperationResult(Outcome.InUse, "game.exe"), await _f.Force(app));
        AssertUntouched(app);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(@"D:\Games\Gone")]
    public async Task Deletes_only_the_key_when_there_is_no_folder(string? location)
    {
        _f.Files.Add(@"D:\Games\Other\x.exe");
        var app = _f.Register(location: location, uninstall: "MsiExec.exe /X{11111111-2222-3333-4444-555555555555}");
        Assert.Equal(Verdict.Broken, app.Verdict);

        Assert.Equal(Outcome.Removed, (await _f.Force(app)).Outcome);
        Assert.Empty(_f.Bin.Sent);
        Assert.False(_f.Has(app));
    }

    [Fact]
    public async Task Asks_before_leaving_a_protected_folder_behind()
    {
        var app = Broken(location: @"C:\Program Files");

        Assert.Equal(new OperationResult(Outcome.NeedsEntryOnlyConfirmation, nameof(GuardResult.ProtectedFolder)), await _f.Force(app));
        AssertUntouched(app);

        Assert.Equal(Outcome.Removed, (await _f.Force(app, entryOnly: true)).Outcome);
        Assert.Empty(_f.Bin.Sent);
        Assert.False(_f.Has(app));
    }

    [Fact]
    public async Task Hidden_entries_also_protect_their_folder()
    {
        var app = Broken();
        _f.Registry.Nodes[Make.Key("Hidden")] = Make.Node(("DisplayName", "H"), ("SystemComponent", 1), ("InstallLocation", @"D:\Games\A"));

        Assert.Equal(nameof(GuardResult.UsedByOtherApp), (await _f.Force(app)).Detail);
        AssertUntouched(app);
    }

    [Fact]
    public async Task Per_user_app_that_needs_admin_asks_for_entry_only()
    {
        var app = Broken(Hive.CurrentUser);
        _f.Bin.Fail = _ => new UnauthorizedAccessException();

        Assert.Equal(new OperationResult(Outcome.NeedsEntryOnlyConfirmation, nameof(Reason.AccessDenied)), await _f.Force(app));
        AssertUntouched(app);
    }

    [Fact]
    public async Task Skips_apps_that_are_not_broken_anymore()
    {
        var app = Broken();
        _f.Files.Add(@"D:\Games\A\un.exe");

        Assert.Equal(Outcome.Skipped, (await _f.Force(app)).Outcome);
        AssertUntouched(app);
    }
}
