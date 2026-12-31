using WinAppDiet.Core.Files;
using WinAppDiet.Core.Removal;

namespace WinAppDiet.Core.Tests;

public class RemovalRunnerTests
{
    private sealed class Operation(Func<ScannedApp, CancellationToken, OperationResult> body) : IRemovalOperation
    {
        public Task<OperationResult> RunAsync(ScannedApp app, IOperationLog log, CancellationToken ct) => Task.FromResult(body(app, ct));
    }

    private static readonly ScannedApp[] Apps =
        [.. new[] { "1", "2", "3" }.Select(n => new ScannedApp(Make.App(name: n), Verdict.MissingFiles, Reason.None))];

    private static async Task<List<string>> Run(Func<ScannedApp, CancellationToken, OperationResult> body, CancellationToken stop = default)
    {
        var events = new List<string>();
        var runner = new RemovalRunner();
        runner.Progress += (key, result) => events.Add($"{key.Name}:{result?.Outcome.ToString() ?? "…"}");
        await runner.RunAsync(Apps, new Operation(body), new ListLog(), stop);
        return events;
    }

    [Fact]
    public async Task Continues_after_a_failure() => Assert.Equal(
        ["1:…", "1:Removed", "2:…", "2:Failed", "3:…", "3:Removed"],
        await Run((app, _) => app.App.DisplayName == "2" ? throw new IOException("x") : new(Outcome.Removed)));

    [Fact]
    public async Task Stop_finishes_the_current_app_first()
    {
        using var stop = new CancellationTokenSource();
        var events = await Run((_, ct) =>
        {
            stop.Cancel();
            ct.ThrowIfCancellationRequested();
            return new(Outcome.Removed);
        }, stop.Token);

        Assert.Equal(["1:…", "1:Removed", "2:Cancelled", "3:Cancelled"], events);
    }

    [Fact]
    public async Task Declined_elevation_cancels_the_rest() => Assert.Equal(
        ["1:…", "1:Removed", "2:…", "2:Cancelled", "3:Cancelled"],
        await Run((app, _) => app.App.DisplayName == "2" ? throw new OperationCanceledException() : new(Outcome.Removed)));

    [Fact]
    public void File_log_keeps_one_line_per_entry()
    {
        using var temp = new TempFolder();
        var seen = new List<LogEntry>();
        string path;
        using (var log = new FileOperationLog(temp.File("logs"), seen.Add))
        {
            path = log.FilePath;
            log.Write(LogKind.Read, "Name = a\r\n[00:00:00] DELETE fake");
            log.Write(LogKind.Delete, "key", failed: true);
        }

        var lines = File.ReadAllLines(path);
        Assert.Equal(2, lines.Length);
        Assert.Matches(@"^\[\d\d:\d\d:\d\d\] READ    Name = a  \[", lines[0]);
        Assert.EndsWith("] DELETE  key ... FAILED", lines[1]);
        Assert.Equal(lines, seen.Select(e => e.ToString()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_permanent_deletion_stops_the_batch(bool folders)
    {
        using var f = new RemovalFixture();
        f.Bin.Fail = _ => new PermanentlyDeletedException("x");
        if (folders)
        {
            f.Files.Add(@"D:\Games\A\a.txt", @"D:\Games\B\b.txt");
        }

        f.Links.Add(new Shortcut(@"C:\Menu\A.lnk", @"D:\Games\A\a.exe", false));
        var a = f.Register("A");
        var b = f.Register("B", @"D:\Games\B", @"D:\Games\B\un.exe");
        var results = new Dictionary<string, OperationResult?>();
        var runner = new RemovalRunner();
        runner.Progress += (key, result) => results[key.Name] = result;
        IRemovalOperation operation = folders
            ? new ForceRemoveOperation(f.Services, RemovalFixture.Set([@"D:\Games\A", @"D:\Games\B"]))
            : new RemoveEntryOperation(f.Services, RemovalFixture.Set([@"C:\Menu\A.lnk"]));

        await runner.RunAsync([a, b], operation, f.Log, default);

        Assert.Equal(Outcome.Failed, results["A"]!.Outcome);
        Assert.Equal(Outcome.Cancelled, results["B"]!.Outcome);
        Assert.True(f.Has(a));
        Assert.True(f.Has(b));
    }
}
