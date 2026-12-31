using WinAppDiet.App.ViewModels;
using WinAppDiet.Core.Removal;

namespace WinAppDiet.App.Tests;

public class LogPanelViewModelTests
{
    private readonly FakeDialogs _dialogs = new();
    private readonly LogPanelViewModel _panel;

    public LogPanelViewModelTests() => _panel = new LogPanelViewModel(_dialogs, @"C:\Logs");

    private void Add(int count, int from = 0)
    {
        for (var i = from; i < from + count; i++)
        {
            _panel.Enqueue(new LogEntry(DateTime.Now, LogKind.Read, i.ToString()));
        }
    }

    private IEnumerable<int> Shown => _panel.Lines.Select(l => int.Parse(l.Detail));

    [Fact]
    public void Reveals_one_line_per_tick()
    {
        Add(3);
        Assert.Empty(_panel.Lines);
        _panel.Tick();
        Assert.Equal([0], Shown);
        _panel.Tick();
        _panel.Tick();
        _panel.Tick();
        Assert.Equal([0, 1, 2], Shown);
    }

    [Fact]
    public void Speeds_up_when_it_falls_behind()
    {
        Add(200);
        _panel.Tick();
        Assert.Single(_panel.Lines);
        Add(301, 200);
        _panel.Tick();
        Assert.Equal(6, _panel.Lines.Count);
    }

    [Fact]
    public void Skipping_shows_everything_in_order()
    {
        Add(50);
        _panel.ShowAllCommand.Execute(null);
        Assert.Equal(Enumerable.Range(0, 50), Shown);
    }

    [Fact]
    public void Keeps_the_newest_lines()
    {
        Add(5100);
        _panel.ShowAllCommand.Execute(null);
        Assert.Equal(5000, _panel.Lines.Count);
        Assert.Equal(100, Shown.First());
    }

    [Fact]
    public void Copies_lines_that_are_not_shown_yet()
    {
        Add(3);
        _panel.Tick();
        _panel.CopyCommand.Execute(null);
        Assert.Equal(3, _dialogs.Copied!.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public void Opens_the_log_folder()
    {
        _panel.OpenLogsCommand.Execute(null);
        Assert.Equal([@"C:\Logs"], _dialogs.Opened);
    }
}
