namespace WinAppDiet.Core.Files;

public interface IRecycleBin
{
    /// <summary>폴더나 파일을 휴지통으로 보낸다. 영구 삭제로 바뀔 상황이면 지우지 않고 실패한다.</summary>
    /// <exception cref="UnauthorizedAccessException">관리자 권한이 필요하다.</exception>
    /// <exception cref="IOException">휴지통으로 보내지 못했다.</exception>
    void Send(string path);
}
