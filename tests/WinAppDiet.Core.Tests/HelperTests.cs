using System.IO.Pipes;
using System.Text;
using WinAppDiet.Core.Files;
using WinAppDiet.Core.Privileged;
using WinAppDiet.Core.Registry;
using WinAppDiet.Core.Removal;

namespace WinAppDiet.Core.Tests;

public sealed class RecordingActions : IPrivilegedActions
{
    public List<string> Calls { get; } = [];
    public Func<string, Exception?> Fail { get; set; } = _ => null;

    private Task Record(string call)
    {
        Calls.Add(call);
        return Fail(call) is { } e ? Task.FromException(e) : Task.CompletedTask;
    }

    public Task PrepareAsync(AppKey key, CancellationToken ct) => Record("prepare");
    public Task DeleteKeyAsync(AppKey key, string fingerprint, CancellationToken ct) => Record($"delete {key.Hive} {key.Name} {fingerprint}");
    public Task RecycleFolderAsync(AppKey key, string fingerprint, CancellationToken ct) => Record("recycle");
    public Task RecycleShortcutAsync(AppKey key, string fingerprint, string shortcutPath, CancellationToken ct) => Record($"shortcut {shortcutPath}");
    public Task RestoreAsync(string regText, CancellationToken ct) => Record("restore");
}

public sealed class HelperTests : IAsyncLifetime
{
    private static readonly AppKey Machine = Make.Key();
    private readonly string _pipe = "wad-test-" + Guid.NewGuid();
    private readonly RecordingActions _target = new();
    private NamedPipeServerStream _main = null!;
    private NamedPipeClientStream _helper = null!;
    private Task _server = Task.CompletedTask;
    private int _connections;

    public async Task InitializeAsync()
    {
        _main = new NamedPipeServerStream(_pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        _helper = new NamedPipeClientStream(".", _pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
        await Task.WhenAll(_main.WaitForConnectionAsync(), _helper.ConnectAsync());
    }

    public async Task DisposeAsync()
    {
        await _main.DisposeAsync();
        await _server.WaitAsync(TimeSpan.FromSeconds(5));
        await _helper.DisposeAsync();
    }

    [Fact]
    public async Task A_permanent_deletion_is_told_apart_from_other_failures()
    {
        _target.Fail = _ => new PermanentlyDeletedException("x");
        await using var client = Client();
        await Assert.ThrowsAsync<PermanentlyDeletedException>(() => client.RecycleFolderAsync(Machine, "F", default));
    }

    private ElevatedPrivilegedActions Client(bool sameUser = true)
    {
        _server = HelperServer.RunAsync(_helper, _target, sameUser, default);
        return new ElevatedPrivilegedActions(_ =>
        {
            _connections++;
            return Task.FromResult<Stream>(_main);
        });
    }

    [Fact]
    public async Task Forwards_every_action_over_one_connection()
    {
        await using var client = Client();

        await client.PrepareAsync(Machine, default);
        await client.DeleteKeyAsync(Machine, "F", default);
        await client.RecycleFolderAsync(Machine, "F", default);
        await client.RecycleShortcutAsync(Machine, "F", @"C:\메뉴\A.lnk", default);

        Assert.Equal(["delete LocalMachine32 A F", "recycle", @"shortcut C:\메뉴\A.lnk"], _target.Calls);
        Assert.Equal(1, _connections);
    }

    private static readonly string Backup = RegFile.Write(Machine, Make.Node(("DisplayName", "앱")));

    /// <summary>되살린 항목을 근거로 폴더를 지우게 할 수 없어야 한다.</summary>
    [Fact]
    public async Task A_connection_that_restored_an_entry_does_nothing_else()
    {
        await using var client = Client();
        await client.RestoreAsync(Backup, default);

        await Assert.ThrowsAsync<IOException>(() => client.RecycleFolderAsync(Machine, "F", default));
        await Assert.ThrowsAsync<IOException>(() => client.DeleteKeyAsync(Machine, "F", default));
        await Assert.ThrowsAsync<IOException>(() => client.RestoreAsync(Backup, default));
        Assert.Equal(["restore"], _target.Calls);
    }

    [Fact]
    public async Task A_connection_that_removed_something_does_not_restore()
    {
        await using var client = Client();
        await client.DeleteKeyAsync(Machine, "F", default);

        await Assert.ThrowsAsync<IOException>(() => client.RestoreAsync(Backup, default));
        Assert.Equal(["delete LocalMachine32 A F"], _target.Calls);
    }

    [Fact]
    public async Task Keeps_the_kind_of_failure()
    {
        await using var client = Client();
        _target.Fail = call => call == "recycle" ? new UnauthorizedAccessException("no") : new IOException("changed");

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => client.RecycleFolderAsync(Machine, "F", default));
        Assert.Equal("changed", (await Assert.ThrowsAsync<IOException>(() => client.DeleteKeyAsync(Machine, "F", default))).Message);
    }

    [Theory]
    [InlineData(Hive.CurrentUser, "A")]
    [InlineData(Hive.LocalMachine64, @"A\B")]
    [InlineData(Hive.LocalMachine64, "")]
    public async Task Refuses_keys_outside_its_scope(Hive hive, string name)
    {
        await using var client = Client();

        await Assert.ThrowsAsync<IOException>(() => client.DeleteKeyAsync(new AppKey(hive, name), "F", default));
        await Assert.ThrowsAsync<IOException>(() => client.RecycleFolderAsync(new AppKey(hive, name), "F", default));
        Assert.Empty(_target.Calls);
    }

    [Fact]
    public async Task Refuses_restores_outside_its_scope()
    {
        await using var client = Client();
        var user = RegFile.Write(new AppKey(Hive.CurrentUser, "A"), Make.Node());

        await Assert.ThrowsAsync<IOException>(() => client.RestoreAsync(user, default));
        await Assert.ThrowsAsync<IOException>(() => client.RestoreAsync(
            "Windows Registry Editor Version 5.00\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Evil]\r\n", default));
        Assert.Empty(_target.Calls);
    }

    [Fact]
    public async Task Does_not_use_another_accounts_recycle_bin()
    {
        await using var client = Client(sameUser: false);

        await Assert.ThrowsAsync<IOException>(() => client.RecycleFolderAsync(Machine, "F", default));
        await Assert.ThrowsAsync<IOException>(() => client.RecycleShortcutAsync(Machine, "F", "x", default));
        await client.DeleteKeyAsync(Machine, "F", default);
        Assert.Equal(["delete LocalMachine32 A F"], _target.Calls);
    }

    [Theory]
    [InlineData("{\"id\":1,\"op\":\"format\",\"hive\":\"LocalMachine64\",\"name\":\"A\",\"fingerprint\":\"F\"}\n")]
    [InlineData("{\"id\":1,\"op\":\"delete\"}\n")]
    [InlineData("not json\n")]
    [InlineData("null\n")]
    public async Task Rejects_bad_messages(string message)
    {
        _server = HelperServer.RunAsync(_helper, _target, true, default);
        await _main.WriteAsync(Encoding.UTF8.GetBytes(message));

        var response = await new HelperChannel(_main).ReadAsync<HelperResponse>(default).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(response!.Ok);
        Assert.Empty(_target.Calls);
    }

    [Fact]
    public async Task Stops_reading_an_endless_line()
    {
        _server = HelperServer.RunAsync(_helper, _target, true, default);
        var response = new HelperChannel(_main).ReadAsync<HelperResponse>(default);
        // 도우미가 읽기를 멈추면 이 쓰기는 끝나지 않으므로 기다리지 않는다. 연결을 닫을 때 정리된다.
        var write = _main.WriteAsync(new byte[HelperChannel.MaxLineBytes + 1024 * 1024]).AsTask();
        _ = write.ContinueWith(t => t.Exception, TaskScheduler.Default);

        Assert.False((await response.WaitAsync(TimeSpan.FromSeconds(5)))!.Ok);
        Assert.Empty(_target.Calls);
    }

    [Fact]
    public async Task A_dead_helper_fails_fast_and_is_not_restarted()
    {
        await using var client = new ElevatedPrivilegedActions(_ =>
        {
            _connections++;
            return Task.FromResult<Stream>(_main);
        });
        var pending = client.DeleteKeyAsync(Machine, "F", default);
        await Task.Delay(50);
        await _helper.DisposeAsync();

        await Assert.ThrowsAnyAsync<IOException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5)));
        await Assert.ThrowsAnyAsync<IOException>(() => client.PrepareAsync(Machine, default));
        Assert.Equal(1, _connections);
    }

    [Fact]
    public async Task Declined_elevation_leaves_everything_untouched()
    {
        using var f = new RemovalFixture();
        var apps = new[] { f.Register("A"), f.Register("B", @"D:\Games\B", @"D:\Games\B\un.exe") };
        f.Links.Add(new Core.Files.Shortcut(@"C:\Menu\A.lnk", @"D:\Games\A\a.exe", false));
        var asked = 0;
        await using var elevated = new ElevatedPrivilegedActions(_ =>
        {
            asked++;
            return Task.FromException<Stream>(new OperationCanceledException());
        });
        f.Services = f.Services with { Actions = new RoutingPrivilegedActions(f.Local, elevated) };
        var outcomes = new List<Outcome>();
        var runner = new RemovalRunner();
        runner.Progress += (_, r) => { if (r is not null) { outcomes.Add(r.Outcome); } };

        await runner.RunAsync(apps, new RemoveEntryOperation(f.Services, new HashSet<string>()), f.Log, default);

        Assert.Equal([Outcome.Cancelled, Outcome.Cancelled], outcomes);
        Assert.All(apps, a => Assert.True(f.Has(a)));
        Assert.Empty(f.Bin.Sent);
        Assert.Equal(1, asked);
        Assert.Empty(f.Backups.List());
        Assert.Contains(f.Log.Entries, e => e.Kind == LogKind.Error && e.Failed);
    }
}

public class RoutingTests
{
    private readonly RecordingActions _local = new(), _elevated = new();
    private static readonly AppKey User = new(Hive.CurrentUser, "A"), Machine = new(Hive.LocalMachine64, "A");

    private RoutingPrivilegedActions Routing => new(_local, _elevated);

    [Fact]
    public async Task Per_user_changes_stay_local()
    {
        await Routing.PrepareAsync(User, default);
        await Routing.DeleteKeyAsync(User, "F", default);
        await Routing.RestoreAsync(RegFile.Write(User, Make.Node()), default);

        Assert.Equal(["prepare", "delete CurrentUser A F", "restore"], _local.Calls);
        Assert.Empty(_elevated.Calls);
    }

    [Fact]
    public async Task Machine_changes_are_elevated()
    {
        await Routing.PrepareAsync(Machine, default);
        await Routing.DeleteKeyAsync(Machine, "F", default);
        await Routing.RestoreAsync(RegFile.Write(Machine, Make.Node()), default);

        Assert.Equal(["prepare", "delete LocalMachine64 A F", "restore"], _elevated.Calls);
        Assert.Empty(_local.Calls);
    }

    [Fact]
    public async Task Files_are_elevated_only_when_needed()
    {
        await Routing.RecycleFolderAsync(Machine, "F", default);
        await Routing.RecycleShortcutAsync(Machine, "F", "x", default);
        Assert.Empty(_elevated.Calls);

        _local.Fail = _ => new UnauthorizedAccessException();
        await Routing.RecycleFolderAsync(Machine, "F", default);
        await Routing.RecycleShortcutAsync(Machine, "F", "x", default);
        Assert.Equal(["recycle", "shortcut x"], _elevated.Calls);
    }

    [Fact]
    public async Task Per_user_files_are_never_elevated()
    {
        _local.Fail = _ => new UnauthorizedAccessException();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Routing.RecycleFolderAsync(User, "F", default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Routing.RecycleShortcutAsync(User, "F", "x", default));
        Assert.Empty(_elevated.Calls);
    }
}
