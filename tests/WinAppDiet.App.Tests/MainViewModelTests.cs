using System.Globalization;
using System.Windows.Threading;
using WinAppDiet.App.Localization;
using WinAppDiet.App.Services;
using WinAppDiet.App.Settings;
using WinAppDiet.App.ViewModels;
using WinAppDiet.Core;
using WinAppDiet.Core.Files;
using WinAppDiet.Core.Registry;
using WinAppDiet.Core.Removal;
using WinAppDiet.Core.Scanning;

namespace WinAppDiet.App.Tests;

public sealed class MainViewModelTests
{
    private readonly FakeService _service = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly Localizer _text = new();
    private readonly List<AppTheme> _themes = [];
    private readonly List<AppSettings> _saved = [];
    private readonly MainViewModel _vm;

    public MainViewModelTests()
    {
        _text.SetLanguage(AppLanguage.English, CultureInfo.InvariantCulture);
        _service.Scan = new ScanResult(
        [
            App("Astro", Verdict.MissingFiles, Reason.FolderAndUninstallerMissing),
            App("CarX", Verdict.MissingFiles, Reason.FolderAndUninstallerMissing),
            App("Whale", Verdict.Broken, Reason.UninstallerMissing),
            App("Tried", Verdict.Broken, Reason.UninstallFailed),
            App("Steam", Verdict.Normal, Reason.None),
            App("Usb", Verdict.Unknown, Reason.DriveUnavailable),
        ], [new UnlistedFolder(@"C:\Program Files\Disk", @"C:\Program Files\Disk\d.exe")]);
        _vm = new MainViewModel(_service, _dialogs, _text, new AppSettings(), _saved.Add, _themes.Add);
    }

    private static ScannedApp App(string name, Verdict verdict, Reason reason) =>
        new(new InstalledApp(new AppKey(Hive.LocalMachine32, name), name, $@"D:\Games\{name}", "u.exe", null, "F"), verdict, reason);

    private async Task<MainViewModel> Scanned(AppTab tab = AppTab.Missing)
    {
        await _vm.ScanCommand.ExecuteAsync(null);
        _vm.SelectedTab = _vm.Tabs.Single(t => t.Tab == tab);
        return _vm;
    }

    private AppRowViewModel Row(string name) => _vm.Rows.Single(r => r.Name == name);

    private string[] Names => [.. _vm.Rows.Select(r => r.Name)];

    [Fact]
    public async Task Nothing_is_selected_after_a_scan()
    {
        await Scanned();
        Assert.Equal(["Astro", "CarX"], Names);
        Assert.DoesNotContain(_vm.Rows, r => r.CanOpenFolder);
        Assert.DoesNotContain(_vm.Rows, r => r.IsSelected);
        Assert.False(_vm.PrimaryActionCommand.CanExecute(null));
    }

    [Fact]
    public async Task Tabs_show_counts_and_their_own_rows()
    {
        await Scanned();
        Assert.Equal([2, 2, 1, 6], _vm.Tabs.Select(t => t.Count));
        await Scanned(AppTab.Broken);
        Assert.Equal(["Tried", "Whale"], Names);
        await Scanned(AppTab.Unlisted);
        Assert.Equal(["Disk"], Names);
        await Scanned(AppTab.All);
        Assert.Equal(6, _vm.Rows.Count);
    }

    [Theory]
    [InlineData("astr", "Astro")]
    [InlineData(@"games\CARX", "CarX")]
    public async Task Search_ignores_case_in_name_and_path(string search, string expected)
    {
        await Scanned();
        _vm.SearchText = search;
        Assert.Equal([expected], Names);
    }

    [Fact]
    public async Task Only_suitable_rows_can_be_selected()
    {
        await Scanned(AppTab.All);
        Assert.Equal(["Steam", "Tried"], _vm.Rows.Where(r => r.CanSelect).Select(r => r.Name));

        Row("Usb").IsSelected = true;
        Assert.False(Row("Usb").IsSelected);

        await Scanned(AppTab.Unlisted);
        Assert.False(_vm.Rows[0].CanSelect);
    }

    [Theory]
    [InlineData(AppTab.Missing, "Astro", RemovalKind.RemoveEntry, "Remove from list", false)]
    [InlineData(AppTab.Broken, "Whale", RemovalKind.ForceRemove, "Force remove", true)]
    [InlineData(AppTab.All, "Steam", RemovalKind.Uninstall, "Uninstall", false)]
    public async Task The_main_button_follows_the_tab(AppTab tab, string name, RemovalKind kind, string label, bool dangerous)
    {
        await Scanned(tab);
        Assert.Equal((label, true, dangerous), (_vm.PrimaryActionText, _vm.HasPrimaryAction, _vm.IsPrimaryActionDangerous));
        Row(name).IsSelected = true;

        await _vm.PrimaryActionCommand.ExecuteAsync(null);

        var request = Assert.Single(_service.Requests);
        Assert.Equal((kind, name), (request.Kind, Assert.Single(request.Apps).App.DisplayName));
        Assert.Equal("Removed", Row(name).Status);
        Assert.False(Row(name).CanSelect);
        Assert.False(Row(name).IsSelected);
    }

    [Fact]
    public async Task Unlisted_folders_can_only_be_opened()
    {
        await Scanned(AppTab.Unlisted);
        Assert.False(_vm.HasPrimaryAction);
        Assert.True(_vm.Rows[0].CanOpenFolder);
        _vm.OpenFolderCommand.Execute(_vm.Rows[0]);
        Assert.Equal([@"C:\Program Files\Disk"], _dialogs.Opened);
    }

    [Fact]
    public async Task Hidden_selections_are_never_processed()
    {
        await Scanned();
        Row("Astro").IsSelected = true;
        Row("CarX").IsSelected = true;
        _vm.SearchText = "astro";
        Assert.Equal(1, _vm.SelectedCount);

        await _vm.PrimaryActionCommand.ExecuteAsync(null);

        Assert.Equal("Astro", Assert.Single(_service.Requests[0].Apps).App.DisplayName);
    }

    [Fact]
    public async Task Changing_tabs_clears_the_selection()
    {
        await Scanned(AppTab.Broken);
        Row("Tried").IsSelected = true;
        await Task.Yield();
        _vm.SelectedTab = _vm.Tabs.Single(t => t.Tab == AppTab.All);
        Assert.Equal(0, _vm.SelectedCount);
    }

    [Fact]
    public async Task Select_all_covers_selectable_rows_only()
    {
        await Scanned(AppTab.All);
        _vm.AllSelected = true;
        Assert.Equal(2, _vm.SelectedCount);
        _vm.AllSelected = false;
        Assert.Equal(0, _vm.SelectedCount);
    }

    [Fact]
    public async Task Declining_starts_nothing()
    {
        await Scanned();
        Row("Astro").IsSelected = true;
        _dialogs.Answer = _ => null;

        await _vm.PrimaryActionCommand.ExecuteAsync(null);

        Assert.Empty(_service.Requests);
        Assert.False(_vm.IsBusy);
        Assert.True(Row("Astro").IsSelected);
    }

    [Fact]
    public async Task Confirmation_shows_the_real_targets()
    {
        var link = new Shortcut(@"C:\Menu\A.lnk", @"D:\Games\Astro\a.exe", false);
        _service.Plan = new RemovalPlan([@"HKLM\A"], [@"D:\Games\Astro"], [link], []);
        _dialogs.Answer = _ => new ConfirmResult(new HashSet<string> { link.Path });
        await Scanned();
        Row("Astro").IsSelected = true;

        await _vm.PrimaryActionCommand.ExecuteAsync(null);

        var shown = Assert.Single(_dialogs.Requests);
        Assert.Equal([@"HKLM\A", @"D:\Games\Astro"], shown.Sections.SelectMany(s => s.Items));
        Assert.Equal([link], shown.Shortcuts);
        Assert.Equal([link.Path], _service.Requests[0].Shortcuts);
        Assert.Equal([@"D:\Games\Astro"], _service.Requests[0].Folders);
    }

    [Fact]
    public async Task Only_stop_is_available_while_working()
    {
        await Scanned();
        Row("Astro").IsSelected = true;
        _service.Gate = new TaskCompletionSource();
        Assert.False(_vm.StopCommand.CanExecute(null));

        var running = _vm.PrimaryActionCommand.ExecuteAsync(null);

        Assert.True(_vm.IsBusy);
        Assert.Equal("Working", Row("Astro").Status);
        Assert.False(_vm.ScanCommand.CanExecute(null));
        Assert.False(_vm.PrimaryActionCommand.CanExecute(null));
        Assert.False(_vm.RestoreCommand.CanExecute(null));
        Assert.True(_vm.StopCommand.CanExecute(null));
        Assert.True(_vm.Panel.IsExpanded);
        Assert.False(Row("CarX").CanSelect);

        _vm.StopCommand.Execute(null);
        Assert.True(_service.Stop.IsCancellationRequested);
        _service.Gate.SetResult();
        await running;
        Assert.False(_vm.IsBusy);
        Assert.True(_vm.ScanCommand.CanExecute(null));
        Assert.True(Row("CarX").CanSelect);
    }

    [Fact]
    public async Task Asks_again_before_leaving_a_folder_behind()
    {
        await Scanned(AppTab.Broken);
        Row("Whale").IsSelected = true;
        Row("Tried").IsSelected = true;
        _service.Result = (request, app) => request.Kind == RemovalKind.ForceRemove && app.App.DisplayName == "Whale"
            ? new(Outcome.NeedsEntryOnlyConfirmation, nameof(GuardResult.ProtectedFolder))
            : new(Outcome.Removed);

        await _vm.PrimaryActionCommand.ExecuteAsync(null);

        Assert.Equal(2, _dialogs.Requests.Count);
        Assert.Contains("Whale", _dialogs.Requests[1].Sections[0].Items[0]);
        Assert.Contains("System folder", _dialogs.Requests[1].Sections[0].Items[0]);
        Assert.Equal((RemovalKind.ForceRemoveEntryOnly, "Whale"), (_service.Requests[1].Kind, Assert.Single(_service.Requests[1].Apps).App.DisplayName));
        Assert.Equal("Removed", Row("Whale").Status);
    }

    [Fact]
    public async Task Failure_details_are_shown()
    {
        await Scanned(AppTab.Broken);
        Row("Whale").IsSelected = true;
        _service.Result = (_, _) => new(Outcome.InUse, "game.exe");
        await _vm.PrimaryActionCommand.ExecuteAsync(null);
        Assert.Equal("In use: game.exe", Row("Whale").Status);
        Assert.True(Row("Whale").CanSelect);
    }

    [Fact]
    public async Task A_failed_scan_is_reported_and_can_be_retried()
    {
        _service.ScanError = new IOException("boom");
        await _vm.ScanCommand.ExecuteAsync(null);
        Assert.Equal("The check failed: boom", _vm.Message);
        Assert.True(_vm.ScanCommand.CanExecute(null));
    }

    [Fact]
    public async Task Restores_the_chosen_backup_and_rescans()
    {
        await Scanned();
        var backup = new BackupInfo("p", new AppKey(Hive.LocalMachine32, "Old"), "Old", DateTime.Now);
        _service.Backups.Add(backup);
        _service.Scan = _service.Scan with { Apps = [App("Old", Verdict.Normal, Reason.None)] };

        await _vm.RestoreCommand.ExecuteAsync(null);

        Assert.Equal([backup], _service.Restored);
        Assert.Equal("Restored: Old", _vm.Message);
        Assert.Equal(1, _vm.Tabs.Single(t => t.Tab == AppTab.All).Count);

        _service.RestoreError = new IOException("exists");
        await _vm.RestoreCommand.ExecuteAsync(null);
        Assert.Equal("Could not restore Old: exists", _vm.Message);
    }

    [Fact]
    public async Task Focusing_a_row_shows_its_registry_entry()
    {
        await Scanned();
        _vm.FocusedRow = Row("Astro");
        await Task.Yield();
        Assert.Equal("REG Astro", _vm.Panel.RegistryText);
    }

    [Fact]
    public void Progress_from_the_background_changes_rows_only_on_the_ui_thread()
    {
        // 앱은 화면 루프가 시작되기 전에 ViewModel을 만든다. 그때는 SynchronizationContext가 아직 없다.
        var strays = new List<string?>();
        string? status = null;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            var ui = Environment.CurrentManagedThreadId;
            _service.ReportsFromBackground = true;
            var vm = new MainViewModel(_service, _dialogs, _text, new AppSettings(), _ => { }, _ => { });
            var dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    await vm.ScanCommand.ExecuteAsync(null);
                    var row = vm.Rows[0];
                    row.PropertyChanged += (_, e) =>
                    {
                        if (Environment.CurrentManagedThreadId != ui)
                        {
                            lock (strays)
                            {
                                strays.Add(e.PropertyName);
                            }
                        }
                    };
                    row.IsSelected = true;
                    await vm.PrimaryActionCommand.ExecuteAsync(null);
                    status = row.Status;
                }
                catch (Exception e)
                {
                    error = e;
                }
                finally
                {
                    dispatcher.InvokeShutdown();
                }
            });
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        Assert.Null(error);
        Assert.Empty(strays);
        Assert.Equal("Removed", status);
    }

    private static ScannedApp AppAt(string name, string? location) =>
        new(new InstalledApp(new AppKey(Hive.LocalMachine32, name), name, location, "u.exe", null, "F"), Verdict.Normal, Reason.None);

    [Fact]
    public async Task Sorts_by_folder_with_unknown_folders_last()
    {
        _service.Scan = new ScanResult(
            [AppAt("A", null), AppAt("B", @"D:\games\z"), AppAt("C", @"C:\Apps"), AppAt("E", @"D:\Games\a\"), AppAt("D", @"D:\Games\a")], []);
        await Scanned(AppTab.All);
        Assert.Equal((AppSort.Name, false), (_vm.Sort, _vm.SortDescending));
        Assert.Equal(["A", "B", "C", "D", "E"], Names);

        _vm.SortBy(AppSort.Location);
        Assert.Equal(["C", "D", "E", "B", "A"], Names);

        _vm.SortBy(AppSort.Location);
        Assert.True(_vm.SortDescending);
        Assert.Equal(["B", "D", "E", "C", "A"], Names);

        _vm.SortBy(AppSort.Name);
        Assert.False(_vm.SortDescending);
        Assert.Equal(["A", "B", "C", "D", "E"], Names);
    }

    [Fact]
    public async Task Status_is_shown_only_from_a_removal_until_the_next_scan()
    {
        await Scanned();
        Assert.False(_vm.HasStatus);

        Row("Astro").IsSelected = true;
        await _vm.PrimaryActionCommand.ExecuteAsync(null);
        Assert.True(_vm.HasStatus);

        // 숨은 열로 정렬된 채 남지 않는다.
        _vm.SortBy(AppSort.Status);
        await Scanned();
        Assert.False(_vm.HasStatus);
        Assert.Equal((AppSort.Name, false), (_vm.Sort, _vm.SortDescending));
    }

    [Fact]
    public async Task Status_stays_hidden_when_the_removal_is_declined()
    {
        await Scanned();
        Row("Astro").IsSelected = true;
        _dialogs.Answer = _ => null;
        await _vm.PrimaryActionCommand.ExecuteAsync(null);
        Assert.False(_vm.HasStatus);
    }

    [Fact]
    public async Task Sorts_by_whether_the_folder_can_be_opened()
    {
        _service.Scan = new ScanResult([AppAt("A", null), AppAt("B", @"D:\B"), AppAt("C", null), AppAt("D", @"D:\D")], []);
        await Scanned(AppTab.All);

        _vm.SortBy(AppSort.CanOpenFolder);
        Assert.Equal(["B", "D", "A", "C"], Names);

        _vm.SortBy(AppSort.CanOpenFolder);
        Assert.Equal(["A", "C", "B", "D"], Names);
    }

    [Fact]
    public async Task Sorting_survives_a_search_a_tab_change_and_a_rescan()
    {
        _service.Scan = new ScanResult([AppAt("A", @"D:\2"), AppAt("B", @"D:\1")], []);
        await Scanned(AppTab.All);
        _vm.SortBy(AppSort.Location);

        _vm.SearchText = "D:";
        Assert.Equal(["B", "A"], Names);
        await Scanned(AppTab.Missing);
        await Scanned(AppTab.All);
        Assert.Equal(["B", "A"], Names);
    }

    [Fact]
    public async Task Sorting_keeps_the_selection_and_the_focused_row()
    {
        await Scanned();
        Row("CarX").IsSelected = true;
        _vm.FocusedRow = Row("Astro");

        _vm.SortBy(AppSort.Name);

        Assert.Equal(["CarX", "Astro"], Names);
        Assert.True(Row("CarX").IsSelected);
        Assert.Equal("Astro", _vm.FocusedRow?.Name);
    }

    [Fact]
    public async Task A_guessed_folder_is_marked_and_can_only_be_opened()
    {
        var guessed = AppAt("G", null) with { GuessedFolder = @"D:\Guess" };
        _service.Scan = new ScanResult([guessed, AppAt("N", null), AppAt("R", @"D:\Real")], []);
        _vm.Language = AppLanguage.Korean;
        await Scanned(AppTab.All);

        Assert.Equal(@"추정: D:\Guess", Row("G").LocationText);
        Assert.Equal(@"D:\Real", Row("R").LocationText);
        Assert.Equal("", Row("N").LocationText);
        Assert.False(Row("N").CanOpenFolder);
        Assert.True(Row("G").CanOpenFolder);
        _vm.OpenFolderCommand.Execute(Row("G"));
        Assert.Equal([@"D:\Guess"], _dialogs.Opened);

        // 삭제 쪽이 읽는 값은 비어 있어야 한다.
        Assert.Null(Row("G").App!.App.InstallLocation);

        _vm.Language = AppLanguage.English;
        Assert.Equal(@"Guess: D:\Guess", Row("G").LocationText);
    }

    [Fact]
    public void Switching_theme_applies_and_saves_it()
    {
        Assert.Equal(AppTheme.Dark, _vm.Theme);
        _vm.Theme = AppTheme.Light;
        Assert.Equal([AppTheme.Light], _themes);
        Assert.Equal(AppTheme.Light, Assert.Single(_saved).Theme);
    }

    [Fact]
    public async Task Switching_language_updates_everything()
    {
        await Scanned();
        _vm.Language = AppLanguage.Korean;
        Assert.Equal("폴더와 제거 프로그램 없음", Row("Astro").Finding);
        Assert.Equal("목록에서 제거", _vm.PrimaryActionText);
        Assert.Equal("파일 없음", _vm.Tabs[0].Title);
    }
}
