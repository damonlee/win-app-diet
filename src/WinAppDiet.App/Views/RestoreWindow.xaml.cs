using System.Windows;
using System.Windows.Controls;
using WinAppDiet.Core.Registry;

namespace WinAppDiet.App.Views;

public partial class RestoreWindow : Wpf.Ui.Controls.FluentWindow
{
    public RestoreWindow(IReadOnlyList<BackupInfo> backups)
    {
        InitializeComponent();
        Backups.ItemsSource = backups;
        Empty.Visibility = backups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public BackupInfo? Selected => Backups.SelectedItem as BackupInfo;

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => Proceed.IsEnabled = Selected is not null;

    private void OnProceed(object sender, RoutedEventArgs e) => DialogResult = true;
}
