using System.ComponentModel;
using System.Windows;
using System.Windows.Controls.Primitives;
using WinAppDiet.App.Settings;
using WinAppDiet.App.ViewModels;

namespace WinAppDiet.App;

public partial class MainWindow : Wpf.Ui.Controls.FluentWindow
{
    private const double CollapsedHeight = 44, MinExpandedHeight = 100;
    private readonly MainViewModel _model;
    private readonly AppSettings _settings;
    private readonly Action<AppSettings> _saveSettings;

    public MainWindow(MainViewModel model, AppSettings settings, Action<AppSettings> saveSettings, Action<AppTheme> applyTheme)
    {
        (_model, _settings, _saveSettings) = (model, settings, saveSettings);
        InitializeComponent();
        DataContext = model;
        model.Panel.PropertyChanged += OnPanelChanged;
        ApplyPanelHeight();
        Loaded += (_, _) =>
        {
            applyTheme(settings.Theme);
            model.ScanCommand.Execute(null);
        };
    }

    /// <summary>삭제 도중에 창을 닫아 앱 하나가 반쯤 처리된 채 남지 않게 한다.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (_model.IsRemoving)
        {
            _model.StopCommand.Execute(null);
            e.Cancel = true;
        }

        e.Cancel |= _model.IsRestoring;

        base.OnClosing(e);
    }

    private void OnPanelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LogPanelViewModel.IsExpanded))
        {
            ApplyPanelHeight();
        }
    }

    private void ApplyPanelHeight()
    {
        var expanded = _model.Panel.IsExpanded;
        PanelRow.MinHeight = expanded ? MinExpandedHeight : 0;
        PanelRow.Height = new GridLength(expanded ? _settings.PanelHeight : CollapsedHeight);
        Splitter.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
    }

	private void ListBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
	{

	}

	private void AppTable_Loaded(object sender, RoutedEventArgs e)
	{

	}

	private void OnSplitterDragCompleted(object sender, DragCompletedEventArgs e)
    {
        _settings.PanelHeight = PanelRow.ActualHeight;
        _saveSettings(_settings);
    }
}
