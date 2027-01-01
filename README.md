# win-app-diet

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

Windows에 남은 앱 찌꺼기를 찾아 정리하는 도구입니다. 화면은 한국어와 영어, 라이트와 다크 테마를 지원합니다.

## 기능

| 탭 | 찾는 것 | 할 수 있는 일 |
|---|---|---|
| 파일 없음 | 앱 목록에는 있지만 설치 폴더와 제거 프로그램이 모두 없는 앱 | 목록에서 제거하고 깨진 바로가기 정리 |
| 삭제 불가 | 제거 프로그램이 없거나 제거에 실패한 앱 | 폴더를 휴지통으로 보내고 목록에서 제거 |
| 목록에 없음 | 앱 목록에 없는 프로그램 폴더 | 폴더 열기 |
| 전체 | 표시되는 모든 앱 | 앱의 제거 프로그램 실행 |

설치 경로를 등록하지 않은 앱은 추정한 폴더를 "추정"으로 표시하며, 이 폴더는 열어 보기에만 쓰고 삭제하지 않습니다. 열 제목을 누르면 이름, 설치 경로, 판정 근거, 상태, 폴더를 열 수 있는지로 정렬합니다. 작업 과정은 창 아래 로그 패널에, 선택한 앱의 레지스트리 값은 레지스트리 패널에 나옵니다.

## 안전 장치

- 레지스트리 항목은 지우기 전에 백업하고, 백업하지 못하면 지우지 않습니다. **백업 복원** 버튼으로 되돌릴 수 있습니다.
- 폴더와 바로가기는 휴지통으로 보냅니다. 휴지통을 쓸 수 없으면 지우지 않습니다.
- 시스템 폴더, 다른 앱과 함께 쓰는 폴더, 실행 중인 앱은 지우지 않습니다.
- 검사한 뒤 항목이 바뀌었으면 건너뜁니다.
- 모든 사용자용으로 설치된 앱을 정리할 때만 관리자 권한을 요청합니다.

## 저장 위치

`%LOCALAPPDATA%\win-app-diet`

- `backups`: 레지스트리 백업(`.reg`)
- `logs`: 작업 로그
- `settings.json`: 언어, 테마, 패널 높이
- `attempts.json`: 제거에 실패한 앱 기록

## 한계

- Microsoft Store 앱은 다루지 않습니다.
- 연결되지 않은 드라이브에 설치된 앱은 "확인 불가"로 두고 정리하지 않습니다.
- "목록에 없음"은 후보입니다. 설치하지 않고 쓰는 앱도 나올 수 있어 찾기만 합니다.
- 실행 파일에 코드 서명이 없어 Windows SmartScreen 경고가 나올 수 있습니다.

## 설치

배포 폴더를 통째로 `C:\Program Files` 아래에 두는 것을 권합니다. 이 앱은 필요할 때 관리자 권한으로 다시 실행되므로, 다른 프로그램이 파일을 바꿀 수 없는 곳에 두는 편이 안전합니다.

## 빌드

[.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0)가 필요합니다.

```powershell
dotnet test WinAppDiet.slnx
dotnet run --project src/WinAppDiet.App
dotnet run --project src/WinAppDiet.App -- --sample   # 가짜 앱 목록으로 실행(Debug 전용, 실제 앱은 건드리지 않음)
```

.NET 설치 없이 실행되는 배포 폴더 만들기(exe와 DLL을 함께 두어야 합니다):

```powershell
dotnet publish src/WinAppDiet.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

## 라이선스

이 프로젝트는 [MIT 라이선스](LICENSE)로 배포합니다. 저작권과 라이선스 문구를 유지하면 누구나 자유롭게 사용, 수정, 재배포할 수 있고, 보증은 제공하지 않습니다.

Copyright (c) 2027 damon lee

함께 사용한 오픈 소스 라이브러리의 라이선스는 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)에 있습니다.
