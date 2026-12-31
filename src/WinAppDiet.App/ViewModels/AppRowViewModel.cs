using CommunityToolkit.Mvvm.ComponentModel;
using WinAppDiet.App.Localization;
using WinAppDiet.Core;
using WinAppDiet.Core.Files;
using WinAppDiet.Core.Removal;
using WinAppDiet.Core.Scanning;

namespace WinAppDiet.App.ViewModels;

public enum RowState { Idle, Waiting, Running, Done }

public sealed class AppRowViewModel : ObservableObject
{
    private readonly Localizer _text;
    private readonly bool _isGuessed;
    private bool _isSelected, _isSuitable, _isLocked;
    private RowState _state;

    public AppRowViewModel(ScannedApp app, Localizer text)
    {
        (App, _text) = (app, text);
        (Name, Location) = (app.App.DisplayName, app.App.InstallLocation is { Length: > 0 } location ? location : app.GuessedFolder ?? "");
        _isGuessed = Location.Length > 0 && Location == app.GuessedFolder;
    }

    public AppRowViewModel(UnlistedFolder folder, Localizer text)
    {
        _text = text;
        (Name, Location) = (Path.GetFileName(folder.Path), folder.Path);
    }

    /// <summary>목록에 없는 폴더면 null.</summary>
    public ScannedApp? App { get; }

    public string Name { get; }

    /// <summary>등록된 설치 경로, 없으면 추정한 폴더. 표시와 열기에만 쓴다.</summary>
    public string Location { get; }

    public string LocationText => _isGuessed ? _text.Format("Location_Guessed", Location) : Location;

    /// <summary>열어 볼 폴더가 있을 때만 버튼을 보여 준다.</summary>
    public bool CanOpenFolder => Location.Length > 0 && App?.Verdict != Verdict.MissingFiles;

    public OperationResult? Result { get; private set; }

    public bool IsRemoved => Result?.Outcome == Outcome.Removed;

    public bool CanSelect => _isSuitable && !_isLocked;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (CanSelect)
            {
                SetProperty(ref _isSelected, value);
            }
        }
    }

    /// <param name="isSuitable">현재 탭의 동작을 적용할 수 있는 앱인지. 아니면 선택도 풀린다.</param>
    /// <param name="isLocked">작업 중이라 선택을 바꿀 수 없는지. 기존 선택은 유지된다.</param>
    public void SetSelectable(bool isSuitable, bool isLocked)
    {
        (_isSuitable, _isLocked) = (isSuitable, isLocked);
        OnPropertyChanged(nameof(CanSelect));
        if (!isSuitable)
        {
            Deselect();
        }
    }

    public void Deselect() => SetProperty(ref _isSelected, false, nameof(IsSelected));

    public string Finding => App is null ? _text["Unlisted_Candidate"] : _text.Of(App.Reason);

    public string Status => _state switch
    {
        RowState.Waiting => _text["Status_Waiting"],
        RowState.Running => _text["Status_Running"],
        RowState.Done => Describe(Result!),
        _ => "",
    };

    /// <summary>실패를 색으로도 구분하기 위한 값. 글자는 항상 함께 보인다.</summary>
    public bool HasProblem => _state == RowState.Done && Result!.Outcome is Outcome.Failed or Outcome.InUse
        or Outcome.StillInstalled or Outcome.NeedsEntryOnlyConfirmation;

    public void SetState(RowState state, OperationResult? result = null)
    {
        (_state, Result) = (state, result);
        if (state == RowState.Done)
        {
            Deselect();
        }

        Refresh();
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(LocationText));
        OnPropertyChanged(nameof(Finding));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(HasProblem));
    }

    public static string DescribeDetail(string detail, Localizer text)
    {
        // "3"처럼 숫자로 된 오류 문구가 enum으로 읽히지 않게 이름만 받는다.
        if (Enum.GetNames<GuardResult>().Contains(detail))
        {
            return text.Of(Enum.Parse<GuardResult>(detail));
        }

        return Enum.GetNames<Reason>().Contains(detail) ? text.Of(Enum.Parse<Reason>(detail)) : detail;
    }

    private string Describe(OperationResult result) => result.Detail is { Length: > 0 } detail
        ? $"{_text.Of(result.Outcome)}: {DescribeDetail(detail, _text)}"
        : _text.Of(result.Outcome);
}
