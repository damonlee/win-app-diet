using System.Windows.Controls;
using System.Windows.Input;
using WinAppDiet.App.ViewModels;

namespace WinAppDiet.App.Views;

public partial class AppTable : UserControl
{
    public AppTable() => InitializeComponent();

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
