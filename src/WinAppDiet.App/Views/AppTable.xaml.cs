using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using WinAppDiet.App.ViewModels;

namespace WinAppDiet.App.Views;

public partial class AppTable : UserControl
{
    public AppTable()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old)
            {
                old.PropertyChanged -= OnModelChanged;
            }

            if (e.NewValue is MainViewModel model)
            {
                model.PropertyChanged += OnModelChanged;
                ShowStatus(model);
            }
        };
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.HasStatus))
        {
            ShowStatus((MainViewModel)sender!);
        }
    }

    // 표의 열은 화면 트리에 없어서 바인딩할 수 없다.
    private void ShowStatus(MainViewModel model) => StatusColumn.Visibility = model.HasStatus ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>표의 기본 정렬은 목록이 바뀔 때마다 풀리므로 ViewModel이 정렬한다.</summary>
    private void OnSorting(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        if (DataContext is MainViewModel model && Enum.TryParse<AppSort>(e.Column.SortMemberPath, out var sort))
        {
            model.SortBy(sort);
        }
    }

    private void OnRowsUpdated(object? sender, DataTransferEventArgs e)
    {
        if (e.Property != ItemsControl.ItemsSourceProperty || DataContext is not MainViewModel model)
        {
            return;
        }

        foreach (var column in Table.Columns)
        {
            column.SortDirection = column.SortMemberPath != model.Sort.ToString() ? null
                : model.SortDescending ? ListSortDirection.Descending
                : ListSortDirection.Ascending;
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && e.OriginalSource is not CheckBox and not Button
            && DataContext is MainViewModel { FocusedRow: { } row })
        {
            row.IsSelected = !row.IsSelected;
            e.Handled = true;
        }
    }
}
