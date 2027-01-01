using WinAppDiet.Core.Files;
using WinAppDiet.Core.Removal;

namespace WinAppDiet.Core.Tests;

public sealed class RemoveEntryTests : IDisposable
{
    private readonly RemovalFixture _f = new();

    public void Dispose() => _f.Dispose();

    [Fact]
    public async Task Backs_up_then_deletes_the_key()
    {
        var app = _f.Register();
        var node = _f.Registry.Nodes[app.App.Key];

        var result = await _f.RemoveEntry(app);

        Assert.Equal(new OperationResult(Outcome.Removed), result);
        Assert.False(_f.Has(app));
        Assert.Equal(node.ComputeFingerprint(), _f.Backups.Load(Assert.Single(_f.Backups.List()).Path).Node.ComputeFingerprint());
        Assert.Equal(
            [LogKind.Check, LogKind.Backup, LogKind.Read, LogKind.Read, LogKind.Read, LogKind.Delete, LogKind.Verify],
            _f.Log.Entries.Select(e => e.Kind));
        Assert.DoesNotContain(_f.Log.Entries, e => e.Failed);
        Assert.Contains(_f.Log.Entries, e => e.Detail == @"InstallLocation = D:\Games\A");
    }

    [Fact]
    public async Task Keeps_the_key_when_backup_fails()
    {
        var app = _f.Register();
        _f.BreakBackups();

        Assert.Equal(Outcome.Failed, (await _f.RemoveEntry(app)).Outcome);
        Assert.True(_f.Has(app));
    }

    [Fact]
    public async Task Skips_when_the_entry_changed_after_the_scan()
    {
        var app = _f.Register();
        _f.Registry.Nodes[app.App.Key] = Make.Node(("DisplayName", "A"), ("InstallLocation", @"D:\Games\A"), ("DisplayVersion", "2"));

        Assert.Equal(Outcome.Skipped, (await _f.RemoveEntry(app)).Outcome);
        Assert.True(_f.Has(app));
    }

    [Fact]
    public async Task Skips_when_the_files_came_back()
    {
        var app = _f.Register();
        _f.Files.Add(@"D:\Games\A\un.exe");

        Assert.Equal(Outcome.Skipped, (await _f.RemoveEntry(app)).Outcome);
        Assert.True(_f.Has(app));
    }

    [Fact]
    public async Task Skips_when_the_entry_is_already_gone()
    {
        var app = _f.Register();
        _f.Registry.Nodes.Clear();

        Assert.Equal(Outcome.Skipped, (await _f.RemoveEntry(app)).Outcome);
    }

    [Fact]
    public async Task Never_removes_an_entry_that_still_has_files()
    {
        _f.Files.Add(@"D:\Games\A\un.exe");
        var app = _f.Register();

        Assert.Equal(Outcome.Skipped, (await _f.RemoveEntry(app)).Outcome);
        Assert.True(_f.Has(app));
    }

    [Fact]
    public async Task Recycles_broken_shortcuts_except_excluded_ones()
    {
        var app = _f.Register();
        _f.Links.Add(new Shortcut(@"C:\Menu\A.lnk", @"D:\Games\A\a.exe", false));
        _f.Links.Add(new Shortcut(@"C:\Menu\Keep.lnk", @"D:\Games\A\a.exe", false));
        _f.Links.Add(new Shortcut(@"C:\Menu\Other.lnk", @"D:\Games\B\b.exe", false));

        var result = await _f.RemoveEntry(app, @"c:\menu\keep.lnk");

        Assert.Equal(Outcome.Removed, result.Outcome);
        Assert.Equal([@"C:\Menu\A.lnk"], _f.Bin.Sent);
    }

    [Fact]
    public async Task A_shortcut_failure_does_not_block_the_removal()
    {
        var app = _f.Register();
        _f.Links.Add(new Shortcut(@"C:\Menu\A.lnk", @"D:\Games\A\a.exe", false));
        _f.Bin.Fail = _ => new IOException("locked");

        Assert.Equal(Outcome.Removed, (await _f.RemoveEntry(app)).Outcome);
        Assert.False(_f.Has(app));
        Assert.Contains(_f.Log.Entries, e => e.Failed && e.Detail.Contains("A.lnk"));
    }

    [Fact]
    public async Task Local_actions_recheck_the_fingerprint()
    {
        var app = _f.Register();

        await Assert.ThrowsAnyAsync<IOException>(() => _f.Local.DeleteKeyAsync(app.App.Key, "stale", default));
        await Assert.ThrowsAnyAsync<IOException>(() => _f.Local.RecycleShortcutAsync(app.App.Key, app.App.Fingerprint, @"C:\Menu\Any.lnk", default));
        Assert.True(_f.Has(app));
        Assert.Empty(_f.Bin.Sent);
    }

    [Fact]
    public async Task Restore_brings_the_entry_back()
    {
        var app = _f.Register();
        await _f.RemoveEntry(app);
        var text = File.ReadAllText(Assert.Single(_f.Backups.List()).Path);

        await _f.Local.RestoreAsync(text, default);

        Assert.True(_f.Has(app));
        await Assert.ThrowsAnyAsync<IOException>(() => _f.Local.RestoreAsync(text, default));
    }

    [Fact]
    public async Task A_shortcut_the_user_did_not_see_is_never_recycled()
    {
        using var f = new RemovalFixture();
        f.Links.Add(new Shortcut(@"C:\Menu\A.lnk", @"D:\Games\A\a.exe", false));
        var app = f.Register();

        var result = await new RemoveEntryOperation(f.Services, RemovalFixture.Set([])).RunAsync(app, f.Log, default);

        Assert.Equal(Outcome.Removed, result.Outcome);
        Assert.Empty(f.Bin.Sent);
    }
}
