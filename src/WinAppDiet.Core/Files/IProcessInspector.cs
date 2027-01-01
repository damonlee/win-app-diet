namespace WinAppDiet.Core.Files;

public interface IProcessInspector
{
    /// <summary>폴더 안의 파일로 실행 중인 프로그램 이름.</summary>
    IReadOnlyList<string> FindRunning(string folder);
}
