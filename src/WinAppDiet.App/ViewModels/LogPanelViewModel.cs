using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinAppDiet.App.Services;
using WinAppDiet.Core.Removal;

namespace WinAppDiet.App.ViewModels;

/// <summary>작업은 기다리게 하지 않고 화면에만 한 줄씩 천천히 보여 준다.</summary>
public sealed partial class LogPanelViewModel(IDialogs dialogs, string logFolder) : ObservableObject
{
    private const int MaxLines = 5000, BusyThreshold = 200, BusyDivisor = 100;

    private readonly ConcurrentQueue<LogEntry> _pending = new();

    [ObservableProperty]
    private bool _isExpanded;

    [ObservableProperty]
    private string _registryText = "";

    [ObservableProperty]
    private int _selectedPage;

    public ObservableCollection<LogEntry> Lines { get; } = [];

    /// <summary>어느 스레드에서든 부를 수 있다.</summary>
    public void Enqueue(LogEntry entry) => _pending.Enqueue(entry);

    /// <summary>UI 스레드에서 일정한 간격으로 부른다.</summary>
    public void Tick() => Reveal(_pending.Count > BusyThreshold ? _pending.Count / BusyDivisor : 1);

    public void ShowLog()
    {
        IsExpanded = true;
        SelectedPage = 0;
    }

    [RelayCommand]
    private void ShowAll() => Reveal(_pending.Count);

    [RelayCommand]
    private void Copy() => dialogs.Copy(string.Concat(Lines.Concat(_pending).Select(l => l + "\r\n")));

    [RelayCommand]
    private void OpenLogs() => dialogs.OpenFolder(logFolder);

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;

    private void Reveal(int count)
    {
        for (; count > 0 && _pending.TryDequeue(out var entry); count--)
        {
            if (Lines.Count == MaxLines)
            {
                Lines.RemoveAt(0);
            }

            Lines.Add(entry);
        }
    }
}
