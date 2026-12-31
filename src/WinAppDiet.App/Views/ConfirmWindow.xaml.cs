using System.Windows;
using Wpf.Ui.Controls;
using WinAppDiet.App.Services;

namespace WinAppDiet.App.Views;

public partial class ConfirmWindow : FluentWindow
{
    private readonly List<ShortcutChoice> _choices;

    public ConfirmWindow(ConfirmRequest request)
    {
        InitializeComponent();
        Heading.Text = request.Title;
        Note.Text = request.Note;
        Proceed.Content = request.Action;
        Proceed.Appearance = request.IsDangerous ? ControlAppearance.Danger : ControlAppearance.Primary;
        Sections.ItemsSource = request.Sections;
        _choices = [.. request.Shortcuts.Select(s => new ShortcutChoice(s.Path))];
        Shortcuts.ItemsSource = _choices;
        ShortcutSection.Visibility = _choices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public ConfirmResult Result =>
        new(_choices.Where(c => !c.IsIncluded).Select(c => c.Path).ToHashSet(StringComparer.OrdinalIgnoreCase));

    private void OnProceed(object sender, RoutedEventArgs e) => DialogResult = true;

    private sealed class ShortcutChoice(string path)
    {
        public string Path => path;

        public bool IsIncluded { get; set; } = true;
    }
}
