# win-app-diet Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 파일이 사라진 앱, 정상 삭제가 안 되는 앱, 목록에 없는 앱을 찾고 안전하게 정리하는 Windows GUI 앱을 만든다.

**Architecture:** `Core`가 검사·판정·백업·삭제를 맡고 Windows 접근은 인터페이스 뒤에 둔다. `App`은 WPF MVVM 화면이며, 같은 exe를 `--helper`로 다시 실행해 관리자 작업만 처리한다. 두 프로세스는 named pipe로 통신한다.

**Tech Stack:** C#, .NET 11 (`net11.0-windows`), WPF, WPF-UI 4.3.0, CommunityToolkit.Mvvm 8.4.2, Microsoft.Extensions.DependencyInjection 11.0.1, xUnit

**Spec:** `docs/superpowers/specs/2027-01-01-win-app-diet-design.md`

## Global Constraints

- 자동 테스트는 실제 설치된 앱과 실제 Uninstall 키를 건드리지 않는다. 레지스트리 통합 테스트는 `HKCU\Software\win-app-diet-tests\<GUID>`만 쓰고 끝나면 지운다.
- 백업에 성공하지 않으면 레지스트리 키를 지우지 않는다.
- 휴지통으로 보낼 수 없으면 영구 삭제하지 않고 실패 처리한다.
- Core는 사용자에게 보일 문구를 만들지 않고 enum과 값만 돌려준다.
- 화면 문구는 모두 `Strings.resx`(영어)와 `Strings.ko.resx`(한국어)에 둔다.
- 색상, 폰트, 크기, 간격은 설계 문서의 "폰트와 스타일" 값을 그대로 쓴다.
- 데이터 위치는 `%LOCALAPPDATA%\win-app-diet` 아래 `backups`, `logs`, `settings.json`, `attempts.json`이다.
- 각 작업은 `dotnet test`가 통과한 뒤 커밋한다.

## Review Focus

1. 따옴표 없이 공백이 든 제거 명령(`C:\Program Files\A B\uninst.exe /S`): exe와 인수를 올바르게 나눈다. → Task 2
2. 경로 표기만 다른 같은 폴더(대소문자, 끝의 `\`, 따옴표, `..`, 환경 변수): 같은 폴더로 보고 보호한다. → Task 5
3. 문자열이 아닌 값이나 한글·줄바꿈이 든 값: 백업 후 복원하면 값과 형식이 같다. → Task 4
4. 검사 후 앱이 다시 설치되거나 항목이 바뀜: 지우지 않고 건너뛴다. → Task 6
5. UAC 거절 또는 도우미의 갑작스러운 종료: 멈춰 있지 않고, 남은 앱을 바꾸지 않은 채 끝난다. → Task 8

## File Structure

```
WinAppDiet.slnx, Directory.Build.props, .gitignore, THIRD-PARTY-NOTICES.md, LICENSE
src/WinAppDiet.Core/
  Model/       Types.cs
  Scanning/    CommandLine.cs, AppReader.cs, AppClassifier.cs, AppScanner.cs, UnlistedFinder.cs, AttemptStore.cs
  Registry/    IUninstallRegistry.cs, WindowsUninstallRegistry.cs, RegFile.cs, BackupStore.cs
  Files/       IFileSystem.cs, WindowsFileSystem.cs, FolderGuard.cs, IRecycleBin.cs, WindowsRecycleBin.cs,
               ShortcutFinder.cs, IProcessInspector.cs, WindowsProcessInspector.cs
  Msi/         IMsiCatalog.cs, WindowsMsiCatalog.cs
  Removal/     IRemovalOperation.cs, RemoveEntryOperation.cs, ForceRemoveOperation.cs, RunUninstallerOperation.cs, RemovalRunner.cs, OperationLog.cs
  Privileged/  IPrivilegedActions.cs, LocalPrivilegedActions.cs, HelperProtocol.cs, HelperServer.cs, ElevatedPrivilegedActions.cs, RoutingPrivilegedActions.cs
src/WinAppDiet.App/
  App.xaml(.cs), Program.cs, MainWindow.xaml(.cs), app.manifest
  ViewModels/   MainViewModel.cs, AppRowViewModel.cs, LogPanelViewModel.cs
  Localization/ Strings.resx, Strings.ko.resx, Localizer.cs, LocExtension.cs
  Settings/     AppSettings.cs
  Styles/       Tokens.xaml, GridSplitter.xaml
  Views/        AppTable.xaml(.cs), BottomPanel.xaml(.cs)
tests/WinAppDiet.Core.Tests/, tests/WinAppDiet.App.Tests/
```

---

### Task 1: 솔루션과 다크 테마 창

**Files:** Create: 솔루션, 프로젝트 4개, `Directory.Build.props`, `.gitignore`, `Program.cs`, `App.xaml`, `MainWindow.xaml`, `app.manifest`

**Interfaces:**
- Produces: `Program.Main(string[] args)`. `--helper <pipeName>`이면 창 없이 도우미로 실행한다(Task 8 전까지는 종료 코드 2).

- [ ] **Step 1:** `dotnet new`로 프로젝트를 만든다. 공통 속성은 `net11.0-windows`, `Nullable=enable`, `ImplicitUsings=enable`, `TreatWarningsAsErrors=true`다. `.gitignore`는 `dotnet new gitignore`로 만든다.
- [ ] **Step 2:** `App.xaml`에 `ui:ThemesDictionary Theme="Dark"`와 `ui:ControlsDictionary`를 넣고, `MainWindow`는 제목이 `win-app-diet`인 `ui:FluentWindow`(1100×720, 최소 800×500)로 만든다. manifest는 `asInvoker`, `PerMonitorV2`, `longPathAware`로 설정한다.
- [ ] **Step 3:** `dotnet build`가 경고 0, 오류 0인지, `dotnet run --project src/WinAppDiet.App`에서 어두운 창이 뜨는지 확인한다.
- [ ] **Step 4:** 커밋 `chore: scaffold solution`

### Task 2: 모델과 제거 명령 해석

**Files:** Create: `Model/Types.cs`, `Scanning/CommandLine.cs`, `Files/IFileSystem.cs`, `Files/WindowsFileSystem.cs` / Test: `CommandLineTests.cs`

**Interfaces — Produces:**

```csharp
public enum Hive { LocalMachine64, LocalMachine32, CurrentUser }
public readonly record struct AppKey(Hive Hive, string Name);   // Name은 Uninstall 바로 아래의 키 이름
public enum Verdict { Unknown, MissingFiles, Broken, Normal }
public enum Reason { None, DriveUnavailable, AccessDenied, UnparsableCommand, FolderAndUninstallerMissing,
                     UninstallerMissing, NoUninstallCommand, MsiNotRegistered, UninstallFailed, MissingOnExternalDrive }
public sealed record InstalledApp(AppKey Key, string DisplayName, string? InstallLocation,
    string? UninstallString, string? DisplayIcon, string Fingerprint);
public sealed record ScannedApp(InstalledApp App, Verdict Verdict, Reason Reason);

public enum PathState { Exists, Missing, MissingOnExternalDrive, DriveUnavailable, AccessDenied }
public interface IFileSystem {
    PathState GetState(string path);
    string? FindCommand(string fileName);              // PATH, App Paths
    IReadOnlyList<string> GetDirectories(string path);
    string? FindExe(string directory, int maxDepth);
    bool IsReparsePoint(string path);
}
public sealed record ParsedCommand(string Executable, string Arguments, string? MsiProductCode);
public static class CommandLine { public static ParsedCommand? Parse(string? text, IFileSystem fs); }
```

- [ ] **Step 1:** 실패하는 테스트를 쓴다.

| 입력 | Executable | Arguments / 코드 |
|---|---|---|
| `"C:\A B\un.exe" /S` | `C:\A B\un.exe` | `/S` |
| `C:\Program Files\A B\uninst.exe /S` | `C:\Program Files\A B\uninst.exe` | `/S` |
| `C:\my.exe.files\un.exe /S` (이 파일이 있음) | `C:\my.exe.files\un.exe` | `/S` |
| `MsiExec.exe /I{11111111-2222-3333-4444-555555555555}` | msiexec | 코드 = 해당 GUID |
| `winget uninstall --id X` | `winget` | `uninstall --id X` |
| `%ProgramFiles%\A\un.exe` | 환경 변수가 풀린 경로 | 빈 문자열 |
| `null`, 공백 | 결과가 `null` | |

- [ ] **Step 2:** 실패를 확인하고 구현한다. 따옴표가 없으면 `.exe/.cmd/.bat` 뒤가 공백이나 끝인 후보를 앞에서부터 보며 존재하는 파일을 고르고, 없으면 첫 후보를 쓴다.
- [ ] **Step 3:** `WindowsFileSystem`을 구현한다. 드라이브 루트가 준비되지 않았으면 `DriveUnavailable`, `UnauthorizedAccessException`이면 `AccessDenied`를 돌려준다. `File.Exists`만으로는 권한 오류를 구분할 수 없으므로 `File.GetAttributes`의 예외로 나눈다. 파일이 없을 때 드라이브가 `Removable`, `Network`이거나 `IOCTL_STORAGE_QUERY_PROPERTY`의 `BusType`이 USB, 1394, SD, MMC이면 `MissingOnExternalDrive`를 돌려준다.
- [ ] **Step 4:** `dotnet test` 통과 후 커밋 `feat: parse uninstall commands`

### Task 3: 검사와 판정

**Files:** Create: `Registry/IUninstallRegistry.cs`, `Registry/WindowsUninstallRegistry.cs`, `Msi/*`, `Scanning/AppReader.cs`, `AppClassifier.cs`, `AppScanner.cs`, `AttemptStore.cs` / Test: `AppReaderTests.cs`, `AppClassifierTests.cs`, `AttemptStoreTests.cs`, `Fakes.cs`

**Interfaces — Produces:**

```csharp
public sealed record RegValue(string Name, RegistryValueKind Kind, object Data);
public sealed record RegNode(string Name, IReadOnlyList<RegValue> Values, IReadOnlyList<RegNode> Children);
public interface IUninstallRegistry {
    IReadOnlyList<AppKey> List();
    RegNode? Read(AppKey key);            // 없으면 null, 환경 변수는 풀지 않음
    void Delete(AppKey key);
    void Create(AppKey key, RegNode node); // 이미 있으면 IOException
}
public interface IMsiCatalog { bool IsRegistered(string productCode); }
public static class AppReader { public static InstalledApp? Read(AppKey key, RegNode node); }
public sealed class AttemptStore(string path) {
    void MarkTried(InstalledApp app); bool WasTried(InstalledApp app); void Prune(IEnumerable<InstalledApp> current);
}
public sealed class AppClassifier(IFileSystem fs, IMsiCatalog msi, AttemptStore attempts) {
    public ScannedApp Classify(InstalledApp app);
}
public sealed class AppScanner { public Task<IReadOnlyList<ScannedApp>> ScanAsync(CancellationToken ct); }
```

- `Fingerprint`는 `RegNode` 전체를 정해진 순서로 직렬화한 SHA-256이다. `AttemptStore`는 `AppKey`와 `Fingerprint`가 모두 같을 때만 시도한 것으로 본다.
- `WindowsUninstallRegistry`는 테스트용으로 세 루트 경로를 생성자에서 바꿀 수 있다. `AppKey.Name`이 비었거나 `\`를 포함하면 `ArgumentException`을 던진다.
- `Fakes.cs`에 `FakeRegistry`, `FakeFileSystem`, `FakeMsiCatalog`를 둔다. 이후 작업도 이것을 쓴다.

- [ ] **Step 1:** `AppReader` 테스트: `DisplayName` 없음, `SystemComponent=1`, `ParentKeyName` 있음은 각각 `null`이다. `InstallLocation`의 바깥 따옴표와 공백은 제거된다.
- [ ] **Step 2:** `AppClassifier` 테스트:

| 상황 | 기대 |
|---|---|
| 폴더와 제거 프로그램 모두 없음 | `MissingFiles`, `FolderAndUninstallerMissing` |
| 설치 경로 값 없음, 제거 프로그램과 그 폴더 없음 | `MissingFiles`, `FolderAndUninstallerMissing` |
| 폴더는 있고 제거 프로그램 없음 | `Broken`, `UninstallerMissing` |
| 설치 경로 값 없음, 사라진 이전 버전 폴더의 제거 명령, `DisplayIcon` 파일은 있음 | `Broken`, `UninstallerMissing` |
| 제거 명령 없음, 폴더 있음 | `Broken`, `NoUninstallCommand` |
| 깨진 설치 경로(`?` 포함), 제거 프로그램 있음 | `Normal` |
| `winget ...`이고 `FindCommand`가 찾음 | `Normal` |
| 전체 경로가 아닌 명령을 찾지 못함 | `Unknown`, `UnparsableCommand` |
| 설치 경로의 드라이브가 연결되지 않음 | `Unknown`, `DriveUnavailable` |
| 폴더와 제거 프로그램이 외장 드라이브에 없음 | `Unknown`, `MissingOnExternalDrive` |
| MSI이고 폴더 없음, 등록됨 | `Normal` |
| MSI이고 미등록 | `Broken`, `MsiNotRegistered` |
| 정상 조건이지만 `WasTried`가 참 | `Broken`, `UninstallFailed` |

- [ ] **Step 3:** `AttemptStore` 테스트: 저장 후 새 인스턴스에서도 유지되고, `Fingerprint`가 바뀌면 거짓이며, 손상된 JSON은 빈 목록으로 읽는다.
- [ ] **Step 4:** 실패를 확인하고 구현한다. MSI 확인은 `msi.dll`의 `MsiQueryProductStateW`를 쓴다.
- [ ] **Step 5:** `dotnet test` 통과 후 커밋 `feat: scan and classify installed apps`

### Task 4: `.reg` 백업과 복원

**Files:** Create: `Registry/RegFile.cs`, `Registry/BackupStore.cs` / Test: `RegFileTests.cs`, `BackupStoreTests.cs`, `RegistryRoundTripTests.cs`

**Interfaces — Produces:**

```csharp
public static class RegFile {
    public static string Write(AppKey key, RegNode node);          // "Windows Registry Editor Version 5.00"
    public static (AppKey Key, RegNode Node) Parse(string text);   // 허용 범위를 벗어나면 FormatException
}
public sealed record BackupInfo(string Path, AppKey Key, string DisplayName, DateTime CreatedAt);
public sealed class BackupStore(string directory) {
    string Save(InstalledApp app, RegNode node); IReadOnlyList<BackupInfo> List(); (AppKey, RegNode) Load(string path);
}
```

- [ ] **Step 1:** `RegFile` 테스트: `REG_SZ`(한글, `"`, `\`, 줄바꿈, 빈 문자열), `REG_EXPAND_SZ`, `REG_MULTI_SZ`, `REG_DWORD`, `REG_QWORD`, `REG_BINARY`(빈 값 포함), 기본값, 하위 키를 쓰고 읽으면 값과 형식이 같다.
- [ ] **Step 2:** `Parse` 거부 테스트: Uninstall 밖의 키, Uninstall 루트 자체, 서로 다른 앱 키 두 개, `[-키]` 삭제 구문, `"값"=-` 삭제 구문은 모두 `FormatException`이다.
- [ ] **Step 3:** `BackupStore` 테스트: 앱 이름의 금지 문자(`:` 등)와 예약 이름(`CON`)도 저장되고, 같은 앱을 연속 저장해도 덮어쓰지 않는다. 형식이 `Unknown`인 값이 있으면 `NotSupportedException`이고 파일이 남지 않는다.
- [ ] **Step 4:** 구현한다. UTF-16 LE(BOM)로 저장하고, 제어 문자가 든 문자열은 `hex(1)`로 쓴다. `Save`는 임시 파일에 쓴 뒤 다시 읽어 원본과 같을 때만 최종 이름으로 바꾼다.
- [ ] **Step 5:** 통합 테스트: 테스트용 `HKCU` 키에서 생성 → 백업 → 삭제 → 복원한 `RegNode`가 처음과 같다. `Create`는 키가 이미 있으면 바꾸지 않고 실패한다.
- [ ] **Step 6:** `dotnet test` 통과 후 커밋 `feat: back up and restore uninstall entries`

### Task 5: 폴더 안전 조건, 휴지통, 바로가기, 실행 중 확인

**Files:** Create: `Files/FolderGuard.cs`, `Files/IRecycleBin.cs`, `Files/WindowsRecycleBin.cs`, `Files/ShortcutFinder.cs`, `Files/IProcessInspector.cs`, `Files/WindowsProcessInspector.cs` / Test: `FolderGuardTests.cs`, `RecycleBinTests.cs`, `ShortcutFinderTests.cs`, `ProcessInspectorTests.cs`

**Interfaces — Produces:**

```csharp
public enum GuardResult { Allowed, NotSpecified, InvalidPath, ProtectedFolder, UsedByOtherApp, ReparsePoint }
public sealed class FolderGuard(IFileSystem fs, IReadOnlyList<string> protectedFolders) {
    public static IReadOnlyList<string> SystemFolders();
    public GuardResult Check(InstalledApp target, IEnumerable<InstalledApp> allApps);
}
public interface IRecycleBin { void Send(string path); }  // 폴더 또는 .lnk, 실패하면 IOException
public sealed record Shortcut(string Path, string TargetPath, bool IsCommon);
public interface IShortcutSource { IReadOnlyList<Shortcut> List(); }   // 시작 메뉴와 바탕 화면, 사용자와 공용
public sealed class ShortcutFinder(IShortcutSource source, IFileSystem fs, FolderGuard guard) {
    public IReadOnlyList<Shortcut> FindBroken(InstalledApp app, IEnumerable<InstalledApp> allApps);
}
public interface IProcessInspector { IReadOnlyList<string> FindRunning(string folder); }
```

- [ ] **Step 1:** `FolderGuard` 테스트:

| `InstallLocation` | 기대 |
|---|---|
| 없음 | `NotSpecified` |
| 상대 경로, `\\server\share\x`, `\\?\` 경로 | `InvalidPath` |
| `D:\`, `C:\Program Files`, `c:\program files\`, `C:\Users`, 사용자 프로필, `%LOCALAPPDATA%\Programs` | `ProtectedFolder` |
| `C:\Windows\System32\X` | `ProtectedFolder` |
| `C:\Program Files\A\..` | `ProtectedFolder` |
| 다른 앱의 경로와 같음, 상위, 하위 (대소문자와 끝의 `\`가 다른 경우 포함) | `UsedByOtherApp` |
| `D:\Games\AB`이고 다른 앱은 `D:\Games\A` | `Allowed` |
| 대상 또는 상위 폴더가 정션 | `ReparsePoint` |
| `D:\Games\A` | `Allowed` |

- [ ] **Step 2:** 구현한다. 환경 변수를 풀고 `Path.GetFullPath`로 정리한 뒤 구분자 단위로 비교한다. Windows 폴더만 하위까지 막고, 나머지 보호 폴더는 자신과 상위를 막는다. 보호 목록에는 바탕 화면, 문서, 다운로드, `ProgramData`, `AppData`의 각 폴더, `Common Files`를 포함한다. 다른 앱의 경로는 `InstallLocation`과 제거 프로그램의 폴더를 모두 쓴다.
- [ ] **Step 3:** `WindowsRecycleBin`을 `IFileOperation`과 `FOFX_RECYCLEONDELETE | FOF_WANTNUKEWARNING | FOF_NO_UI`로 구현한다. 영구 삭제로 바뀔 상황은 progress sink의 `PreDeleteItem`에서 `TSF_DELETE_RECYCLE_IF_POSSIBLE`이 없으면 중단한다. 끝난 뒤 폴더가 남아 있거나 작업이 중단됐으면 `IOException`을 던진다.
- [ ] **Step 4:** 통합 테스트: 임시 폴더에 만든 작은 폴더를 보내면 원래 위치에서 사라지고 휴지통에 나타난다. 테스트가 만든 항목만 정리한다.
- [ ] **Step 5:** `ShortcutFinder` 테스트: 대상이 없고 설치 폴더 안이면 나온다. 대상이 있거나, 폴더 밖이거나(`D:\Games\AB`와 `D:\Games\A` 구분), 상태가 `Missing`이 아니거나, `InstallLocation`이 없거나, `FolderGuard`가 `Allowed`가 아니면 빠진다. `.lnk`는 `IShellLinkW`로 읽기만 하고 `Resolve`는 부르지 않는다.
- [ ] **Step 6:** `WindowsProcessInspector`는 `QueryFullProcessImageNameW`로 실행 경로를 얻어 폴더 안의 프로세스 이름을 돌려준다. 테스트는 임시 폴더에 복사한 실행 파일을 직접 띄워 확인하고, 띄운 프로세스만 종료한다.
- [ ] **Step 7:** `dotnet test` 통과 후 커밋 `feat: guard folders and find broken shortcuts`

### Task 6: 삭제 작업과 로그

**Files:** Create: `Removal/*`, `Privileged/IPrivilegedActions.cs`, `Privileged/LocalPrivilegedActions.cs` / Test: `RemoveEntryTests.cs`, `ForceRemoveTests.cs`, `RunUninstallerTests.cs`, `RemovalRunnerTests.cs`

**Interfaces — Produces:**

```csharp
public enum LogKind { App, Check, Backup, Read, Delete, Verify, Run, Restore, Error }
public sealed record LogEntry(DateTime Time, LogKind Kind, string Detail, bool Failed = false);
public interface IOperationLog { void Write(LogKind kind, string detail, bool failed = false); }
public sealed class FileOperationLog(string path, Action<LogEntry> onEntry) : IOperationLog, IDisposable;

public enum Outcome { Removed, Skipped, Failed, Cancelled, StillInstalled, RestartRequired, InUse, NeedsEntryOnlyConfirmation }
public sealed record OperationResult(Outcome Outcome, string? Detail = null);
public interface IPrivilegedActions {
    Task DeleteKeyAsync(AppKey key, string fingerprint, CancellationToken ct);
    Task RecycleFolderAsync(AppKey key, string fingerprint, CancellationToken ct); // 폴더는 키에서 직접 읽음
    Task RecycleShortcutAsync(AppKey key, string fingerprint, string shortcutPath, CancellationToken ct);
    Task RestoreAsync(string regText, CancellationToken ct);
}
public interface IRemovalOperation { Task<OperationResult> RunAsync(ScannedApp app, IOperationLog log, CancellationToken ct); }
public sealed class RemovalRunner {
    public event Action<AppKey, OperationResult?>? Progress;   // null = 처리 중
    public Task RunAsync(IReadOnlyList<ScannedApp> apps, IRemovalOperation operation, IOperationLog log, CancellationToken stop);
}
```

`RemoveEntryOperation(IReadOnlySet<string> excludedShortcuts)`, `ForceRemoveOperation(bool entryOnly)`, `RunUninstallerOperation`이 `IRemovalOperation`을 구현한다. `LocalPrivilegedActions`는 실행 직전에 `Fingerprint`를 다시 비교하고, 폴더는 `FolderGuard`도, 바로가기는 `ShortcutFinder` 결과에 있는지도 다시 검사한다.

- [ ] **Step 1:** `RemoveEntryOperation` 테스트
  - 성공하면 로그 종류의 순서는 `Check, Backup, Read…, Delete, Verify`이고 결과는 `Removed`다.
  - 백업이 실패하면 `Failed`이고 키가 남는다.
  - `Fingerprint`나 판정이 바뀌었으면 `Skipped`이고 키가 남는다.
  - 키가 이미 없으면 `Skipped`다.
  - 깨진 바로가기는 백업 뒤, 키 삭제 전에 휴지통으로 보낸다. 제외한 것은 남긴다. 바로가기 실패는 로그에 남기고 키는 지운다.
- [ ] **Step 2:** `ForceRemoveOperation` 테스트
  - 허용된 폴더는 휴지통으로 보낸 뒤 키를 지운다.
  - 폴더 안의 프로그램이 실행 중이면 `InUse`와 프로그램 이름을 돌려주고 아무것도 바꾸지 않는다.
  - `CurrentUser` 앱의 폴더가 권한 부족으로 실패하면 `NeedsEntryOnlyConfirmation`이고 키가 남는다.
  - 휴지통 이동이 실패하면 `Failed`이고 키가 남는다.
  - 폴더가 이미 없거나 `NotSpecified`면 키만 지운다.
  - 그 밖의 `GuardResult`는 `NeedsEntryOnlyConfirmation`이고 아무것도 바뀌지 않는다. `entryOnly: true`면 폴더를 두고 키만 지운다.
- [ ] **Step 3:** `RunUninstallerOperation` 테스트: 프로세스 실행은 `Func<ParsedCommand, CancellationToken, Task<int>>`로 주입한다. 3010과 1641은 `RestartRequired`, 키가 사라지면 `Removed`, 남으면 `StillInstalled`이며 `MarkTried`를 호출한다. MSI는 `/X{코드}`로 실행한다. UAC 거절(Win32 오류 1223)은 `Cancelled`이고 `MarkTried`를 호출하지 않는다.
- [ ] **Step 4:** `RemovalRunner` 테스트: 두 번째 앱이 예외를 던져도 세 번째를 처리한다. 첫 번째 처리 중 `stop`을 취소하면 첫 번째는 끝까지 마치고 나머지는 `Cancelled`다. `stop`은 개별 작업에 전달하지 않는다.
- [ ] **Step 5:** 실패를 확인하고 구현한다. 로그 파일은 `yyyyMMdd-HHmmss-fff.log`(UTF-8), 한 줄 형식은 `[HH:mm:ss] KIND    detail`이다.
- [ ] **Step 6:** `dotnet test` 통과 후 커밋 `feat: add removal operations with live log`

### Task 7: 목록에 없는 앱 찾기

**Files:** Create: `Scanning/UnlistedFinder.cs` / Test: `UnlistedFinderTests.cs`

**Interfaces — Produces:** `sealed record UnlistedFolder(string Path, string ExePath)`, `UnlistedFinder(IFileSystem fs, IReadOnlyList<string> roots).Find(IReadOnlyList<InstalledApp> all) : IReadOnlyList<UnlistedFolder>`

- [ ] **Step 1:** 테스트: 연결이 없는 `CrystalDiskMark8`은 나온다. 설치 경로, 제거 프로그램, 아이콘 중 하나가 폴더 안에 있으면 빠진다. 앱 이름이 폴더 이름을 포함하면 빠진다. exe가 없으면 빠진다. `Windows Defender`, `Common Files`, `dotnet`은 빠진다. `C:\Program Files\AB`의 앱이 `C:\Program Files\A`를 가리지 않는다.
- [ ] **Step 2:** 구현한다. 제외 이름은 다음과 같다: `Common Files, dotnet, Hyper-V, IIS Express, Internet Explorer, Microsoft SDKs, Microsoft Office, Microsoft Office 15, ModifiableWindowsApps, Reference Assemblies, Windows Defender, Windows Defender Advanced Threat Protection, Windows Kits, Windows Mail, Windows Media Player, Windows NT, Windows Photo Viewer, WindowsApps, WindowsPowerShell, WSL`. 검사할 때 `SystemComponent` 항목의 경로와 이름도 연결 대상으로 넣는다. 이를 위해 `AppReader`에 `includeHidden = false` 인수를 추가한다.
- [ ] **Step 3:** `dotnet test` 통과 후 커밋 `feat: find unlisted app folders`

### Task 8: 관리자 도우미

**Files:** Create: `Privileged/HelperProtocol.cs`, `HelperServer.cs`, `ElevatedPrivilegedActions.cs`, `RoutingPrivilegedActions.cs` / Modify: `Program.cs` / Test: `HelperProtocolTests.cs`, `HelperServerTests.cs`, `RoutingTests.cs`

**Interfaces — Produces:** `ElevatedPrivilegedActions : IPrivilegedActions, IAsyncDisposable`, `RoutingPrivilegedActions(IPrivilegedActions local, IPrivilegedActions elevated)`, `HelperServer.RunAsync(Stream pipe, IPrivilegedActions actions, CancellationToken ct)`

- 한 줄에 JSON 하나를 보낸다. 요청은 `{id, op: "delete"|"recycle"|"shortcut"|"restore", key?, fingerprint?, path?, regText?}`, 응답은 `{id, ok, error?}`이며 한 줄은 최대 4 MiB다.
- 메인 앱이 무작위 이름의 pipe 서버를 만들고, 현재 사용자와 Administrators만 접근하게 한다. 연결된 프로세스 ID가 직접 실행한 도우미와 다르면 끊는다.
- 한 번의 일괄 작업에서 도우미 하나를 재사용하므로 UAC는 한 번만 뜬다. pipe가 끊기면 도우미는 종료한다.

- [ ] **Step 1:** `HelperServer` 테스트(메모리 안의 pipe 사용): 허용된 키는 처리한다. `CurrentUser` 키, `\`가 든 키 이름, 모르는 `op`, 너무 긴 줄, 잘못된 JSON은 거부하고 레지스트리를 바꾸지 않는다. `restore`는 `RegFile.Parse`를 통과한 것만 적용한다.
- [ ] **Step 2:** `RoutingPrivilegedActions` 테스트: `CurrentUser` 키의 삭제와 복원은 항상 local, `LocalMachine*`은 elevated로 간다. 폴더와 바로가기는 local로 먼저 시도하고 `UnauthorizedAccessException`일 때만 elevated로 간다. `CurrentUser` 앱은 elevated로 보내지 않고 예외를 그대로 전달한다.
- [ ] **Step 3:** 실패 테스트: 도우미 실행이 1223으로 실패하면 `OperationCanceledException`이고, `RemovalRunner`는 남은 앱을 모두 `Cancelled`로 끝낸다. 요청 중 pipe가 끊기면 5초 안에 `IOException`이며 멈춰 있지 않는다.
- [ ] **Step 4:** 구현한다. 도우미는 `ProcessStartInfo { Verb = "runas", UseShellExecute = true }`로 실행한다. 도우미 계정의 SID가 메인 앱과 다르면 `recycle`과 `shortcut`을 거부한다. 다른 계정의 휴지통으로 들어가기 때문이다.
- [ ] **Step 5:** `dotnet test` 통과 후 커밋 `feat: run privileged actions in an elevated helper`

### Task 9: 다국어와 설정

**Files:** Create: `Localization/*`, `Settings/AppSettings.cs` / Test: `StringsTests.cs`, `LocalizerTests.cs`, `AppSettingsTests.cs`

**Interfaces — Produces:**

```csharp
public enum AppLanguage { Auto, English, Korean }
public sealed class Localizer : INotifyPropertyChanged {
    public static Localizer Instance { get; }
    public string this[string key] { get; }                 // 없는 키는 "!key!"
    public string Format(string key, params object[] args);
    public void SetLanguage(AppLanguage language, CultureInfo windowsUi);
}
// XAML: {loc:Loc Tab_Missing}
public sealed class AppSettings { AppLanguage Language; double PanelHeight = 240; static AppSettings Load(string path); void Save(string path); }
```

- [ ] **Step 1:** 테스트: 두 resx의 키가 같다. 키마다 `{0}` 같은 자리표시자가 같다. 빈 값이 없다. 모든 `Verdict`, `Reason`, `Outcome`, `GuardResult`에 `<Enum>_<값>` 키가 있다.
- [ ] **Step 2:** 테스트: `Auto`는 `ko-KR`에서 한국어, `en-US`와 `ja-JP`에서 영어다. 언어를 바꾸면 `PropertyChanged("Item[]")`가 발생한다. 손상된 설정 파일은 기본값으로 읽는다.
- [ ] **Step 3:** 구현한다. 핵심 문구는 다음과 같다.

| 키 | 영어 | 한국어 |
|---|---|---|
| `Tab_Missing` | Missing files | 파일 없음 |
| `Tab_Broken` | Can't uninstall | 삭제 불가 |
| `Tab_Unlisted` | Not listed | 목록에 없음 |
| `Tab_All` | All | 전체 |
| `Action_Rescan` | Rescan | 다시 검사 |
| `Action_RemoveEntry` | Remove from list | 목록에서 제거 |
| `Action_ForceRemove` | Force remove | 강제 삭제 |
| `Action_Uninstall` | Uninstall | 제거 실행 |
| `Action_Restore` | Restore backup | 백업 복원 |
| `Action_Stop` | Stop | 중지 |
| `Action_ShowAll` | Skip animation | 빠르게 보기 |
| `Panel_Log` | Log | 로그 |
| `Panel_Registry` | Registry | 레지스트리 |

- [ ] **Step 4:** `dotnet test` 통과 후 커밋 `feat: add English and Korean UI strings`

### Task 10: 메인 화면

**Files:** Create: `ViewModels/MainViewModel.cs`, `AppRowViewModel.cs`, `Views/AppTable.xaml`, `Styles/Tokens.xaml` / Modify: `App.xaml(.cs)`, `MainWindow.xaml` / Test: `MainViewModelTests.cs`

**Interfaces — Produces:** `MainViewModel`의 `ScanCommand`, `PrimaryActionCommand`, `RestoreCommand`, `OpenFolderCommand`, `StopCommand`, `SelectedTab`, `SearchText`, `Rows`, `FocusedRow`, `IsBusy`. 확인 창은 `IDialogs.ConfirmAsync(ConfirmRequest)`로 분리한다.

- [ ] **Step 1:** ViewModel 테스트
  - 검사 직후 선택된 항목이 없다.
  - 탭별 개수와 필터가 맞고, 검색은 이름과 경로에서 대소문자를 구분하지 않는다.
  - `Unknown` 항목은 선택할 수 없다.
  - 주 버튼은 파일 없음 → 제거, 삭제 불가 → 강제 삭제, 전체 → 제거 실행이며 목록에 없음에서는 숨는다. 전체 탭에서는 `Normal`만 선택할 수 있다.
  - 검색으로 가려진 항목은 선택되어 있어도 실행하지 않는다.
  - 확인을 거절하면 아무 작업도 시작하지 않는다.
  - 작업 중에는 검사, 실행, 복원이 비활성화되고 중지만 활성화된다.
  - `NeedsEntryOnlyConfirmation`이면 다시 묻고, 동의한 항목만 `entryOnly: true`로 실행한다.
- [ ] **Step 2:** 실패를 확인하고 구현한다. 검사는 UI 스레드 밖에서 하고, 새로 검사하면 이전 결과를 취소한다.
- [ ] **Step 3:** 화면을 만든다. 표는 행 가상화를 켜고 체크, 이름, 설치 경로, 판정 근거, 상태 열을 둔다. 확인 창에는 앱 이름, 레지스트리 키 전체 경로, 휴지통으로 보낼 폴더, 깨진 바로가기(체크를 풀어 제외 가능)를 스크롤 목록으로 보여 준다. 제목 표시줄에 언어 선택을 둔다. `Tokens.xaml`에 설계 문서의 폰트, 크기, 간격, 로그 색상을 둔다.
- [ ] **Step 4:** 앱을 실행해 **읽기 전용으로** 확인한다. 검사 결과가 조사 수치(파일 없음 27)와 맞고 winget 앱과 Steam 게임이 빠졌는지, 두 언어에서 잘리는 글자가 없는지 본다. 차이가 있으면 원인을 기록한다.
- [ ] **Step 5:** 커밋 `feat: add main window`

### Task 11: 내장 로그·레지스트리 패널

**Files:** Create: `ViewModels/LogPanelViewModel.cs`, `Views/BottomPanel.xaml(.cs)`, `Styles/GridSplitter.xaml`, `THIRD-PARTY-NOTICES.md` / Modify: `MainWindow.xaml` / Test: `LogPanelViewModelTests.cs`

**Interfaces — Produces:** `LogPanelViewModel`의 `Enqueue(LogEntry)`, `Tick()`, `ShowAllCommand`, `CopyCommand`, `OpenLogCommand`, `Lines`, `IsExpanded`, `RegistryText`

- [ ] **Step 1:** 테스트: `Tick()` 한 번에 한 줄이 나온다. 대기 줄이 200개를 넘으면 한 번에 `대기 수 / 100`줄을 낸다. `ShowAllCommand`는 순서대로 모두 내보낸다. 화면 줄 수는 최대 5,000이며 오래된 것부터 버린다(파일에는 모두 남는다). `CopyCommand`는 아직 표시되지 않은 줄도 포함한다. 작업이 시작되면 `IsExpanded`가 참이 된다.
- [ ] **Step 2:** 구현한다. `DispatcherTimer`가 40ms마다 `Tick()`을 부른다. 작업은 화면 출력을 기다리지 않는다. 가상화된 `ListBox`에 표시하고, 맨 아래에 있을 때만 자동 스크롤한다.
- [ ] **Step 3:** 레지스트리 탭은 `FocusedRow`의 `RegFile.Write` 결과를 읽기 전용으로 보여 준다. 키가 지워졌으면 백업 내용을 보여 준다.
- [ ] **Step 4:** Material Design의 `GridSplitter` 스타일을 가져와 색을 WPF UI 브러시로 바꾸고, 원본 저작권과 MIT 전문을 고지 파일에 적는다. 높이는 `AppSettings.PanelHeight`에 저장한다.
- [ ] **Step 5:** `dotnet test` 통과 후 커밋 `feat: add built-in log and registry panel`

### Task 12: 전체 확인과 배포 파일

**Files:** Modify: `README.md`

- [ ] **Step 1:** 테스트용 가짜 앱을 `HKCU` Uninstall에 하나 등록하고 화면에서 제거 → 로그 확인 → 백업 복원 → 다시 제거한다. 이 단계만 실제 Uninstall 위치를 쓰며, 만든 키만 지운다.
- [ ] **Step 2:** `HKLM` 항목 하나로 UAC 승인과 거절을 확인한다. **실제 항목이 지워지므로 대상을 사용자가 직접 고르고 승인한 뒤에만 한다.** 복원까지 확인한다.
- [ ] **Step 3:** `dotnet publish src/WinAppDiet.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true`로 만든 exe에서 창과 `--helper` 실행이 되는지 확인한다.
- [ ] **Step 4:** README에 기능, 빌드 방법, 백업과 로그 위치, 한계(Store 앱 제외)를 적는다. 커밋 `docs: describe usage and build`
