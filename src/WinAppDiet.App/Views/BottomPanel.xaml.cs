using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WinAppDiet.App.ViewModels;

namespace WinAppDiet.App.Views;

public partial class BottomPanel : UserControl
{
    private static readonly TimeSpan LineInterval = TimeSpan.FromMilliseconds(40);
    private readonly DispatcherTimer _timer = new() { Interval = LineInterval };
    private LogPanelViewModel? _panel;

    public BottomPanel()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        _timer.Tick += (_, _) => _panel?.Tick();
        Loaded += (_, _) => _timer.Start();
        Unloaded += (_, _) => _timer.Stop();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        _panel = (e.NewValue as MainViewModel)?.Panel;
        if (_panel is null)
        {
            return;
        }

        _panel.Lines.CollectionChanged += OnLinesChanged;
        _panel.PropertyChanged += OnPanelChanged;
        ShowPage(_panel.SelectedPage);
    }

    private void OnPanelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LogPanelViewModel.SelectedPage))
        {
            ShowPage(_panel!.SelectedPage);
        }
    }

    private void OnPageChecked(object sender, RoutedEventArgs e)
    {
        if (_panel is not null)
        {
            _panel.SelectedPage = sender == RegistryTab ? 1 : 0;
            _panel.IsExpanded = true;
        }
    }

    private void ShowPage(int page)
    {
        var expanded = _panel!.IsExpanded;
        (LogTab.IsChecked, RegistryTab.IsChecked) = (page == 0, page == 1);
        _panel.IsExpanded = expanded;
        LogList.Visibility = page == 0 ? Visibility.Visible : Visibility.Collapsed;
        RegistryPage.Visibility = page == 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>사용자가 위로 스크롤해 읽는 중이면 따라가지 않는다.</summary>
    private void OnLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add || FindScrollViewer(LogList) is not { } scroll)
        {
            return;
        }

        if (scroll.VerticalOffset >= scroll.ScrollableHeight - 1)
        {
            Dispatcher.BeginInvoke(scroll.ScrollToBottom, DispatcherPriority.Background);
        }
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as ScrollViewer ?? FindScrollViewer(child)) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
