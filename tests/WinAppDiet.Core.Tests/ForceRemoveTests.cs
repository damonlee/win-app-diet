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

    [Fact]
    public async Task Refuses_when_the_app_was_started_while_waiting_for_approval()
    {
        var app = Broken();
        await using var elevated = new Privileged.ElevatedPrivilegedActions(_ =>
        {
            _f.Running.Add("game.exe");
            return Task.FromResult<Stream>(new MemoryStream());
        });
        _f.Services = _f.Services with { Actions = new Privileged.RoutingPrivilegedActions(_f.Local, elevated) };

        Assert.Equal(new OperationResult(Outcome.InUse, "game.exe"), await _f.Force(app));
        AssertUntouched(app);
        Assert.Empty(_f.Backups.List());
    }

    [Fact]
    public async Task The_folder_is_not_recycled_while_a_program_in_it_runs()
    {
        var app = Broken();
        _f.Running.Add("game.exe");

        await Assert.ThrowsAnyAsync<IOException>(() => _f.Local.RecycleFolderAsync(app.App.Key, app.App.Fingerprint, default));
        AssertUntouched(app);
    }

    [Fact]
    public async Task Declined_elevation_leaves_no_backup()
    {
        var app = Broken();
        await using var elevated = new Privileged.ElevatedPrivilegedActions(_ => Task.FromException<Stream>(new OperationCanceledException()));
        _f.Services = _f.Services with { Actions = new Privileged.RoutingPrivilegedActions(_f.Local, elevated) };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _f.Force(app));
        AssertUntouched(app);
        Assert.Empty(_f.Backups.List());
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

    [Fact]
    public async Task A_folder_the_user_did_not_see_is_never_recycled()
    {
        using var f = new RemovalFixture();
        f.Files.Add(@"D:\Vendor\b.txt");
        var a = f.Register("A", null, @"D:\Vendor\unA.exe");
        var b = f.Register("B", @"D:\Vendor", @"D:\Vendor\unB.exe");
        var results = new Dictionary<string, OperationResult?>();
        var runner = new RemovalRunner();
        runner.Progress += (key, result) => results[key.Name] = result;

        // 확인할 때는 B의 폴더를 A도 써서 목록에 나오지 않았다. A를 지우고 나면 그 이유가 사라진다.
        await runner.RunAsync([a, b], new ForceRemoveOperation(f.Services, RemovalFixture.Set([])), f.Log, default);

        Assert.Empty(f.Bin.Sent);
        Assert.Equal(Outcome.NeedsEntryOnlyConfirmation, results["B"]!.Outcome);
        Assert.True(f.Has(b));
    }

    [Fact]
    public async Task A_helper_that_never_connects_is_tried_once()
    {
        using var f = new RemovalFixture();
        var attempts = 0;
        await using var elevated = new Privileged.ElevatedPrivilegedActions(_ =>
        {
            attempts++;
            throw new IOException("no connection");
        });
        f.Services = f.Services with { Actions = new Privileged.RoutingPrivilegedActions(f.Local, elevated) };
        var apps = Enumerable.Range(0, 5).Select(i => f.Register($"A{i}", $@"D:\Games\A{i}", $@"D:\Games\A{i}\un.exe")).ToList();

        await new RemovalRunner().RunAsync(apps, new RemoveEntryOperation(f.Services, RemovalFixture.Set([])), f.Log, default);

        Assert.Equal(1, attempts);
        Assert.All(apps, a => Assert.True(f.Has(a)));
    }
}
