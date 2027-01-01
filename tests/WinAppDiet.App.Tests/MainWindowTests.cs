using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using WinAppDiet.App.Localization;
using WinAppDiet.App.Settings;
using WinAppDiet.App.ViewModels;
using WinAppDiet.App.Views;

namespace WinAppDiet.App.Tests;

public class MainWindowTests
{
    /// <summary>창을 띄우지 않고 배치만 계산한 뒤, 구분선을 키보드로 움직인 것처럼 옮긴다.</summary>
    [Fact]
    public void The_splitter_resizes_the_list_and_not_the_buttons() => RunSta(() =>
    {
        new App().InitializeComponent();
        var text = new Localizer();
        text.SetLanguage(AppLanguage.English, CultureInfo.InvariantCulture);
        var model = new MainViewModel(new FakeService(), new FakeDialogs(), text, new AppSettings(), _ => { }, _ => { });
        var window = new MainWindow(model, new AppSettings(), _ => { }, _ => { });
        model.Panel.IsExpanded = true;
        var root = (Grid)window.Content;
        Arrange(root);
        var table = root.Descendants().OfType<AppTable>().Single();
        var button = root.Descendants().OfType<Wpf.Ui.Controls.Button>().Single(b => b.Command == model.RestoreCommand);
        var panel = root.Descendants().OfType<BottomPanel>().Single();
        var before = (Table: table.ActualHeight, Button: button.ActualHeight, Panel: panel.ActualHeight);
        Assert.True(before.Button > 0);

        ((ITransformProvider)new GridSplitterAutomationPeer((GridSplitter)window.FindName("Splitter"))).Move(0, -60);
        Arrange(root);

        Assert.Equal(before.Table - 60, table.ActualHeight, 1.0);
        Assert.Equal(before.Button, button.ActualHeight, 1.0);
        Assert.Equal(before.Panel + 60, panel.ActualHeight, 1.0);
    });

    private static void Arrange(UIElement root)
    {
        root.Measure(new Size(1100, 720));
        root.Arrange(new Rect(0, 0, 1100, 720));
        root.UpdateLayout();
    }

    private static void RunSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() => error = Record.Exception(action));
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
    }
}

internal static class VisualTree
{
    public static IEnumerable<DependencyObject> Descendants(this DependencyObject parent)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var inner in child.Descendants())
            {
                yield return inner;
            }
        }
    }
}
