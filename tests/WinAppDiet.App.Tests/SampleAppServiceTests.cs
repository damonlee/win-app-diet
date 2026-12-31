#if DEBUG
using WinAppDiet.App.Design;
using WinAppDiet.App.Services;
using WinAppDiet.Core;
using WinAppDiet.Core.Registry;
using WinAppDiet.Core.Removal;

namespace WinAppDiet.App.Tests;

public class SampleAppServiceTests
{
    private static readonly IReadOnlySet<string> None = new HashSet<string>();
    private readonly SampleAppService _service = new(TimeSpan.Zero);
    private readonly Dictionary<string, OperationResult?> _results = [];
    private readonly List<LogEntry> _log = [];

    private async Task<List<ScannedApp>> Apps() => [.. (await _service.ScanAsync(default)).Apps];

    private async Task Run(CancellationToken stop, params string[] names) => await _service.RunAsync(
        new RemovalRequest(RemovalKind.RemoveEntry, [.. (await Apps()).Where(a => names.Contains(a.App.DisplayName))], None, None),
        (key, result) => _results[key.Name] = result, _log.Add, stop);

    [Fact]
    public async Task Removing_and_restoring_changes_only_the_sample_list()
    {
        await Run(default, "Old Game");
        Assert.Equal(Outcome.Removed, _results["Old Game"]!.Outcome);
        Assert.NotEmpty(_log);
        Assert.DoesNotContain(await Apps(), a => a.App.DisplayName == "Old Game");

        var backup = Assert.Single(await _service.ListBackupsAsync(), b => b.DisplayName == "Old Game");
        await _service.RestoreAsync(backup, _log.Add);
        Assert.Contains(await Apps(), a => a.App.DisplayName == "Old Game");
    }

    [Fact]
    public async Task Shows_an_app_that_is_in_use()
    {
        await Run(default, "Running App");
        Assert.Equal(Outcome.InUse, _results["Running App"]!.Outcome);
        Assert.Contains(await Apps(), a => a.App.DisplayName == "Running App");
    }

    [Fact]
    public async Task Stopping_cancels_the_rest()
    {
        await Run(new CancellationToken(canceled: true), "Old Game", "Old Tool");
        Assert.All(_results.Values, r => Assert.Equal(Outcome.Cancelled, r!.Outcome));
        Assert.Equal(2, _results.Count);
    }
}
#endif
