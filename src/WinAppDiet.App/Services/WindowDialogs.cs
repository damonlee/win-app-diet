using System.Diagnostics;
using System.Windows;
using WinAppDiet.App.Views;
using WinAppDiet.Core.Registry;

namespace WinAppDiet.App.Services;

public sealed class WindowDialogs : IDialogs
{
    public Task<ConfirmResult?> ConfirmAsync(ConfirmRequest request)
    {
        var window = new ConfirmWindow(request) { Owner = Application.Current.MainWindow };
        return Task.FromResult(window.ShowDialog() == true ? window.Result : null);
    }

    public Task<BackupInfo?> PickBackupAsync(IReadOnlyList<BackupInfo> backups)
    {
        var window = new RestoreWindow(backups) { Owner = Application.Current.MainWindow };
        return Task.FromResult(window.ShowDialog() == true ? window.Selected : null);
    }

    public void OpenFolder(string path)
    {
        // 경로가 exe여도 실행되지 않도록 폴더만 연다.
        if (Directory.Exists(path))
        {
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { path } })?.Dispose();
        }
    }

    public void Copy(string text)
    {
        try
        {
            Clipboard.SetDataObject(text, copy: true);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // 다른 프로그램이 클립보드를 쓰고 있다. 다시 누르면 된다.
        }
    }
}
