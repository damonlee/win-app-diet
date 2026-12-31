using System.Globalization;
using System.Text;

namespace WinAppDiet.Core.Removal;

public enum LogKind { App, Check, Backup, Read, Delete, Verify, Run, Restore, Error }

public sealed record LogEntry(DateTime Time, LogKind Kind, string Detail, bool Failed = false)
{
    /// <summary>시각을 뺀 내용.</summary>
    public string Text => $"{Kind.ToString().ToUpperInvariant(),-7} {Detail}{(Failed ? " ... FAILED" : "")}";

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"[{Time:HH:mm:ss}] {Text}");
}

public interface IOperationLog
{
    void Write(LogKind kind, string detail, bool failed = false);
}

public sealed class FileOperationLog : IOperationLog, IDisposable
{
    private readonly StreamWriter _writer;
    private readonly Action<LogEntry> _onEntry;
    private readonly Lock _lock = new();

    public FileOperationLog(string directory, Action<LogEntry> onEntry)
    {
        Directory.CreateDirectory(directory);
        FilePath = Path.Combine(directory, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".log");
        _writer = new StreamWriter(new FileStream(FilePath, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false))
        {
            AutoFlush = true,
        };
        _onEntry = onEntry;
    }

    public string FilePath { get; }

    public void Write(LogKind kind, string detail, bool failed = false)
    {
        // 레지스트리 값의 줄바꿈이 가짜 로그 줄로 보이지 않게 한다.
        var oneLine = string.Concat(detail.Select(c => char.IsControl(c) ? ' ' : c));
        var entry = new LogEntry(DateTime.Now, kind, oneLine, failed);
        lock (_lock)
        {
            _writer.WriteLine(entry);
            _onEntry(entry);
        }
    }

    public void Dispose() => _writer.Dispose();
}
