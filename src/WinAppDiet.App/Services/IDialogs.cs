using WinAppDiet.Core.Files;
using WinAppDiet.Core.Registry;

namespace WinAppDiet.App.Services;

public sealed record ConfirmSection(string Title, IReadOnlyList<string> Items);

public sealed record ConfirmRequest(
    string Title, string Note, string Action, bool IsDangerous,
    IReadOnlyList<ConfirmSection> Sections, IReadOnlyList<Shortcut> Shortcuts);

public sealed record ConfirmResult(IReadOnlySet<string> ApprovedShortcuts);

public interface IDialogs
{
    /// <summary>거절하면 null.</summary>
    Task<ConfirmResult?> ConfirmAsync(ConfirmRequest request);

    Task<BackupInfo?> PickBackupAsync(IReadOnlyList<BackupInfo> backups);

    void OpenFolder(string path);

    void Copy(string text);
}
