using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinAppDiet.App.Localization;
using WinAppDiet.App.Services;
using WinAppDiet.App.Settings;
using WinAppDiet.Core;
using WinAppDiet.Core.Registry;
using WinAppDiet.Core.Removal;

namespace WinAppDiet.App.ViewModels;

/// <summary>목록을 정렬할 열. 이름은 표의 열이 가리키는 행 속성과 같다.</summary>
public enum AppSort { Name, Location, Finding, Status, CanOpenFolder }

public sealed partial class MainViewModel : ObservableObject
{
    private static readonly IReadOnlySet<string> NoPaths = new HashSet<string>();
    private readonly IAppService _service;
    private readonly IDialogs _dialogs;
    private readonly Localizer _text;
    private readonly AppSettings _settings;
    private readonly Action<AppSettings> _saveSettings;
    private readonly Action<AppTheme> _applyTheme;
    private List<AppRowViewModel> _apps = [], _unlisted = [];
    private CancellationTokenSource? _stop;
    private bool _changingSelection;

    [ObservableProperty]
    private IReadOnlyList<AppRowViewModel> _rows = [];

    [ObservableProperty]
    private AppTabViewModel _selectedTab;

    [ObservableProperty]
    private string _searchText = "";

    [ObservableProperty]
    private AppRowViewModel? _focusedRow;

    [ObservableProperty]
    private string _message = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand), nameof(PrimaryActionCommand), nameof(RestoreCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StopCommand))]
    private bool _isRemoving;

    /// <summary>보여 줄 제거 결과가 있는지. 없으면 상태 열을 숨긴다.</summary>
    [ObservableProperty]
    private bool _hasStatus;

    [ObservableProperty]
    private int _progressDone;

    [ObservableProperty]
    private int _progressTotal;

    public MainViewModel(
        IAppService service, IDialogs dialogs, Localizer text,
        AppSettings settings, Action<AppSettings> saveSettings, Action<AppTheme> applyTheme)
    {
        (_service, _dialogs, _text) = (service, dialogs, text);
        (_settings, _saveSettings, _applyTheme) = (settings, saveSettings, applyTheme);
        Tabs = [.. Enum.GetValues<AppTab>().Select(t => new AppTabViewModel(t, text))];
        _selectedTab = Tabs[0];
        Panel = new LogPanelViewModel(dialogs, service.LogFolder);
    }

    public IReadOnlyList<AppTabViewModel> Tabs { get; }

    public LogPanelViewModel Panel { get; }

    public AppLanguage Language
    {
        get => _settings.Language;
        set
        {
            _settings.Language = value;
            _saveSettings(_settings);
            _text.SetLanguage(value, CultureInfo.CurrentUICulture);
            Message = "";
            OnPropertyChanged();
            OnPropertyChanged(nameof(PrimaryActionText));
            OnPropertyChanged(nameof(SelectionText));
            foreach (var tab in Tabs)
            {
                tab.Refresh();
            }

            foreach (var row in _apps.Concat(_unlisted))
            {
                row.Refresh();
            }
        }
    }

    public AppTheme Theme
    {
        get => _settings.Theme;
        set
        {
            _settings.Theme = value;
            _saveSettings(_settings);
            _applyTheme(value);
            OnPropertyChanged();
        }
    }

    public int SelectedCount => Rows.Count(r => r.IsSelected);

    public string SelectionText => HasPrimaryAction ? _text.Format("Selected_Count", SelectedCount) : "";

    public bool HasPrimaryAction => PrimaryKind is not null;

    public bool IsPrimaryActionDangerous => PrimaryKind == RemovalKind.ForceRemove;

    public string PrimaryActionText => PrimaryKind is { } kind ? _text[$"Action_{kind}"] : "";

    public AppSort Sort { get; private set; }

    public bool SortDescending { get; private set; }

    /// <summary>같은 열을 다시 고르면 순서를 뒤집는다. 탭을 바꾸거나 다시 검사해도 유지된다.</summary>
    public void SortBy(AppSort sort)
    {
        (SortDescending, Sort) = (sort == Sort && !SortDescending, sort);
        var focused = FocusedRow;
        RefreshRows();
        // 목록이 바뀌면 표가 선택한 행을 비운다.
        FocusedRow = focused;
    }

    public bool IsEmpty => !IsBusy && Rows.Count == 0;

    /// <summary>선택할 수 있는 행이 모두 선택되었는지.</summary>
    public bool AllSelected
    {
        get => Rows.Any(r => r.CanSelect) && Rows.Where(r => r.CanSelect).All(r => r.IsSelected);
        set => ChangeSelection(() =>
        {
            foreach (var row in Rows)
            {
                row.IsSelected = value;
            }
        });
    }

    private RemovalKind? PrimaryKind => SelectedTab.Tab switch
    {
        AppTab.Missing => RemovalKind.RemoveEntry,
        AppTab.Broken => RemovalKind.ForceRemove,
        AppTab.All => RemovalKind.Uninstall,
        _ => null,
    };

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ScanAsync() => WhileBusyAsync(async () =>
    {
        Message = _text["Scan_Running"];
        try
        {
            await LoadAsync();
            Message = "";
        }
        catch (Exception e)
        {
            Message = _text.Format("Scan_Failed", e.Message);
        }
    });

    [RelayCommand(CanExecute = nameof(CanRunPrimaryAction))]
    private Task PrimaryActionAsync() => WhileBusyAsync(async () =>
    {
        var kind = PrimaryKind!.Value;
        // 화면에 보이는 선택만 처리한다. 검색으로 가려진 항목은 확인할 수 없기 때문이다.
        var rows = Rows.Where(r => r.IsSelected).ToList();
        try
        {
            if (await ConfirmAsync(kind, rows) is not { } confirmed)
            {
                return;
            }

            await RunAsync(kind, rows, confirmed.Folders, confirmed.Shortcuts);
            var leftovers = rows.Where(r => r.Result?.Outcome == Outcome.NeedsEntryOnlyConfirmation).ToList();
            if (leftovers.Count > 0 && await ConfirmEntryOnlyAsync(leftovers) is not null)
            {
                await RunAsync(RemovalKind.ForceRemoveEntryOnly, leftovers, NoPaths, NoPaths);
            }
        }
        catch (Exception e)
        {
            Message = e.Message;
        }
    });

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task RestoreAsync() => WhileBusyAsync(async () =>
    {
        BackupInfo? backup = null;
        try
        {
            backup = await _dialogs.PickBackupAsync(await _service.ListBackupsAsync());
            if (backup is null)
            {
                return;
            }

            Panel.ShowLog();
            IsRestoring = true;
            try
            {
                await _service.RestoreAsync(backup, Panel.Enqueue);
            }
            finally
            {
                IsRestoring = false;
            }

            await LoadAsync();
            Message = _text.Format("Restore_Done", backup.DisplayName);
        }
        catch (OperationCanceledException)
        {
            Message = _text.Of(Outcome.Cancelled);
        }
        catch (Exception e)
        {
            Message = _text.Format("Restore_Failed", backup?.DisplayName ?? "", e.Message);
        }
    });

    [RelayCommand(CanExecute = nameof(IsRemoving))]
    private void Stop() => _stop?.Cancel();

    [RelayCommand]
    private void OpenFolder(AppRowViewModel row) => _dialogs.OpenFolder(row.Location);

    /// <summary>복원 도중에 창을 닫으면 항목이 반만 만들어질 수 있다.</summary>
    public bool IsRestoring { get; private set; }

    private bool IsIdle => !IsBusy;

    private bool CanRunPrimaryAction => IsIdle && HasPrimaryAction && SelectedCount > 0;

    partial void OnSelectedTabChanged(AppTabViewModel value)
    {
        ChangeSelection(() => _apps.ForEach(r => r.Deselect()));
        OnPropertyChanged(nameof(PrimaryActionText));
        OnPropertyChanged(nameof(HasPrimaryAction));
        OnPropertyChanged(nameof(IsPrimaryActionDangerous));
        RefreshRows();
    }

    partial void OnSearchTextChanged(string value) => RefreshRows();

    partial void OnIsBusyChanged(bool value)
    {
        RefreshSelectable();
        OnPropertyChanged(nameof(IsEmpty));
    }

    async partial void OnFocusedRowChanged(AppRowViewModel? value)
    {
        string? content = null;
        if (value?.App is { } app)
        {
            try
            {
                content = await _service.ReadRegistryTextAsync(app.App.Key);
            }
            catch (Exception e)
            {
                content = e.Message;
            }
        }

        // 읽는 동안 다른 행을 골랐으면 버린다.
        if (value == FocusedRow)
        {
            Panel.RegistryText = content ?? "";
        }
    }

    private async Task WhileBusyAsync(Func<Task> work)
    {
        IsBusy = true;
        try
        {
            await work();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadAsync()
    {
        var result = await _service.ScanAsync(CancellationToken.None);
        foreach (var old in _apps)
        {
            old.PropertyChanged -= OnRowChanged;
        }

        _apps = [.. result.Apps.Select(a => new AppRowViewModel(a, _text))];
        _unlisted = [.. result.Unlisted.Select(f => new AppRowViewModel(f, _text))];
        foreach (var row in _apps)
        {
            row.PropertyChanged += OnRowChanged;
        }

        HasStatus = false;
        if (Sort == AppSort.Status)
        {
            (Sort, SortDescending) = (AppSort.Name, false);
        }

        RefreshCounts();
        RefreshRows();
    }

    /// <summary>사용자가 실제로 보고 승인한 폴더와 바로가기만 돌려준다.</summary>
    private async Task<(IReadOnlySet<string> Folders, IReadOnlySet<string> Shortcuts)?> ConfirmAsync(RemovalKind kind, List<AppRowViewModel> rows)
    {
        var plan = await _service.PlanAsync(kind, [.. rows.Select(r => r.App!)]);
        ConfirmSection[] sections =
        [
            new(_text["Confirm_Commands"], plan.Commands),
            new(_text["Confirm_Keys"], plan.Keys),
            new(_text["Confirm_Folders"], plan.Folders),
        ];
        var result = await _dialogs.ConfirmAsync(new ConfirmRequest(
            _text.Format($"Confirm_{kind}", rows.Count),
            _text[kind == RemovalKind.Uninstall ? "Confirm_UninstallNote" : "Confirm_BackupNote"],
            PrimaryActionText,
            IsPrimaryActionDangerous,
            [.. sections.Where(s => s.Items.Count > 0)],
            plan.Shortcuts));
        return result is null ? null : (plan.Folders.ToHashSet(StringComparer.OrdinalIgnoreCase), result.ApprovedShortcuts);
    }

    private Task<ConfirmResult?> ConfirmEntryOnlyAsync(List<AppRowViewModel> rows) => _dialogs.ConfirmAsync(new ConfirmRequest(
        _text.Format("Confirm_EntryOnly", rows.Count),
        _text["Confirm_EntryOnlyNote"],
        _text["Action_RemoveEntry"],
        false,
        [new ConfirmSection(_text["Confirm_Keys"],
            [.. rows.Select(r => $"{r.Name} ({AppRowViewModel.DescribeDetail(r.Result!.Detail ?? "", _text)}): {r.Location}")])],
        []));

    private async Task RunAsync(
        RemovalKind kind, List<AppRowViewModel> rows, IReadOnlySet<string> folders, IReadOnlySet<string> shortcuts)
    {
        // 생성자에서는 화면 루프가 아직 시작되지 않아 값이 없으므로 명령이 실행될 때 읽는다.
        var ui = SynchronizationContext.Current;
        var byKey = rows.ToDictionary(r => r.App!.App.Key);
        rows.ForEach(r => r.SetState(RowState.Waiting));
        HasStatus = true;
        (ProgressDone, ProgressTotal) = (0, rows.Count);
        Message = "";
        Panel.ShowLog();
        _stop = new CancellationTokenSource();
        IsRemoving = true;
        try
        {
            await _service.RunAsync(
                new RemovalRequest(kind, [.. rows.Select(r => r.App!)], folders, shortcuts),
                (key, result) => On(ui, () =>
                {
                    byKey[key].SetState(result is null ? RowState.Running : RowState.Done, result);
                    ProgressDone += result is null ? 0 : 1;
                }),
                Panel.Enqueue,
                _stop.Token);
        }
        finally
        {
            IsRemoving = false;
            _stop.Dispose();
            _stop = null;
            foreach (var row in rows.Where(r => r.Result is null))
            {
                row.SetState(RowState.Idle);
            }

            var succeeded = rows.Count(r => r.Result?.Outcome is Outcome.Removed or Outcome.RestartRequired);
            Message = _text.Format("Progress_Summary", succeeded, rows.Count - succeeded);
            RefreshCounts();
        }
    }

    private static void On(SynchronizationContext? ui, Action action)
    {
        if (ui is null || SynchronizationContext.Current == ui)
        {
            action();
        }
        else
        {
            ui.Post(_ => action(), null);
        }
    }

    private void RefreshCounts()
    {
        foreach (var tab in Tabs)
        {
            tab.Count = tab.Tab == AppTab.Unlisted ? _unlisted.Count : _apps.Count(r => !r.IsRemoved && BelongsTo(r, tab.Tab));
        }
    }

    private void RefreshRows()
    {
        var source = SelectedTab.Tab == AppTab.Unlisted ? _unlisted : _apps.Where(r => BelongsTo(r, SelectedTab.Tab));
        var search = SearchText.Trim();
        Rows = [.. Sorted(source.Where(r => r.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
            || r.Location.Contains(search, StringComparison.OrdinalIgnoreCase)))];
        RefreshSelectable();
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>값이 없는 행은 방향과 관계없이 끝에 두고, 값이 같으면 이름순으로 둔다.</summary>
    private IEnumerable<AppRowViewModel> Sorted(IEnumerable<AppRowViewModel> rows)
    {
        Func<AppRowViewModel, string> value = Sort switch
        {
            AppSort.Location => r => r.Location.Replace('/', '\\').TrimEnd('\\'),
            AppSort.Finding => r => r.Finding,
            AppSort.Status => r => r.Status,
            // 처음 누르면 폴더를 열 수 있는 앱이 위로 온다.
            AppSort.CanOpenFolder => r => r.CanOpenFolder ? "1" : "2",
            _ => r => r.Name,
        };
        var filledFirst = rows.OrderBy(r => value(r).Length == 0);
        var comparer = StringComparer.CurrentCultureIgnoreCase;
        return (SortDescending ? filledFirst.ThenByDescending(value, comparer) : filledFirst.ThenBy(value, comparer))
            .ThenBy(r => r.Name, comparer);
    }

    private void RefreshSelectable() => ChangeSelection(() =>
        _apps.ForEach(r => r.SetSelectable(!r.IsRemoved && IsSuitable(r), IsBusy)));

    private bool IsSuitable(AppRowViewModel row) => SelectedTab.Tab switch
    {
        AppTab.Missing => row.App?.Verdict == Verdict.MissingFiles,
        AppTab.Broken => row.App?.Verdict == Verdict.Broken,
        AppTab.All => row.App is { Verdict: Verdict.Normal } or { Reason: Reason.UninstallFailed },
        _ => false,
    };

    private static bool BelongsTo(AppRowViewModel row, AppTab tab) => tab switch
    {
        AppTab.Missing => row.App?.Verdict == Verdict.MissingFiles,
        AppTab.Broken => row.App?.Verdict == Verdict.Broken,
        AppTab.All => true,
        _ => false,
    };

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppRowViewModel.IsSelected) && !_changingSelection)
        {
            RaiseSelectionChanged();
        }
    }

    private void ChangeSelection(Action change)
    {
        _changingSelection = true;
        change();
        _changingSelection = false;
        RaiseSelectionChanged();
    }

    private void RaiseSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(AllSelected));
        PrimaryActionCommand.NotifyCanExecuteChanged();
    }
}
