# QuadDir — Zero-Dependency Secure Multi-Pane File Manager

> **Q-Dir 공급망 보안 이슈에 대응해 순수 .NET 8 WPF + Windows 기본 Shell API만으로 직접 설계·구현한 100% 오프라인 멀티패널 파일 탐색기**

<!-- 데모 캡처 추가 위치: 실행 화면 스크린샷 또는 10초 GIF를 docs/assets/demo.gif 에 저장 후 아래 주석 해제 -->
<!-- ![QuadDir Demo](./docs/assets/demo.gif) -->

---

## 1. 문제 배경 및 보안 설계 제약 (Why)

업무 환경에서 다중 폴더를 동시에 다루기 위해 널리 쓰이던 Q-Dir의 공급망 보안 이슈 이후, 폐쇄망/보안 PC 환경에서도 안심하고 쓸 수 있는 대체 탐색기가 필요했습니다.  
기존 오픈소스 탐색기들은 다수의 서드파티 NuGet 패키지나 자동 업데이트 모듈을 포함해 보안 검토를 통과하기 어려웠기 때문에, 처음부터 **검증 가능한 최소 신뢰 경계(Minimal Trusted Computing Base)**를 목표로 설계했습니다.

| 보안 원칙 | 구현 기준 |
| :--- | :--- |
| **네트워크 통신 0건** | `HttpClient`·`Socket`·자동 업데이트·텔레메트리 코드 없음 (100% 오프라인) |
| **외부 패키지 0개** | NuGet 서드파티 의존성 0개 (`QuadDir.csproj` 기준 순수 .NET 8 Windows Desktop SDK + Win32 P/Invoke) |
| **무설치 · 무레지스트리** | Windows 레지스트리 및 시스템 디렉토리 미기록, 단일 실행 파일(`QuadDir.exe`) 배포 |
| **투명한 로컬 설정** | `%APPDATA%\QuadDir\settings.json` 또는 포터블 모드 시 실행 파일 옆 `quaddir.settings.json` 평문 JSON 저장 |

---

## 2. 아키텍처 & 핵심 기술 결정 (Architecture & Engineering Decisions)

```mermaid
flowchart LR
    UI["WPF UI Layer\nMainWindow · ExplorerPane\nFolderTreePanel · PreviewPanel"]
    Tree["Layout Engine\nLayoutNode (Binary Split Tree)\n15 SnapLayoutPresets"]
    Svc["Core Services\nFileOperationsService\nIconCacheService\nColorCodingService · SettingsService"]
    Native["Win32 P/Invoke (Native/ShellInterop.cs)\nshell32.dll · shlwapi.dll · user32.dll"]
    OS["Windows OS\nShell · Clipboard · FileSystemWatcher"]

    UI --> Tree
    UI --> Svc
    Svc --> Native
    Native --> OS
```

### ① 재귀 이진 분할 트리 기반 N패널 레이아웃 (`Models/LayoutTree.cs`)
- 고정 4분할(2×2) 한계를 없애기 위해 `LayoutNode` 재귀 이진 트리(`Horizontal` / `Vertical`, `Ratio` 0.12~0.88 클램핑)로 레이아웃을 모델링했습니다.
- `SplitLeaf` / `RemoveLeaf` 연산으로 원하는 패널을 개수 제한 없이 중첩 분할·닫기 할 수 있으며, `GridSplitter` 드래그 비율이 트리 노드에 즉시 반영되어 JSON 및 작업공간(Workspace)으로 저장·복원됩니다.
- 1~6개 균등 및 비대칭 배열을 포함한 **15종 스냅 프리셋(`SnapLayoutPresets`)**을 선언형 트리 빌더로 구성했습니다.

### ② GDI 핸들 누수 방지 & 스레드 안전 아이콘 캐싱 (`Services/IconCacheService.cs`)
- `SHGetFileInfo`로 Windows 실제 셸 아이콘(`HICON`)과 파일 유형명을 추출한 뒤 WPF `BitmapSource`로 변환하고, **`bmp.Freeze()`**를 호출해 크로스 스레드 안전성과 렌더링 성능을 확보했습니다.
- 모든 `HICON`은 `finally` 블록에서 `user32.dll`의 `DestroyIcon`으로 즉시 해제해 장시간 실행 시 GDI 핸들 누수를 원천 차단했습니다.
- 일반 파일은 `SHGFI_USEFILEATTRIBUTES` 플래그로 디스크 I/O 없이 확장자 단위로 캐싱하고, `.exe`·`.ico`·`.lnk` 등 개별 아이콘 파일만 경로별로 분리 캐싱하며 상한(`MaxCacheSize = 2000`)을 둔 `ConcurrentDictionary`로 메모리를 제어합니다.

### ③ Windows 탐색기 네이티브 상호운용 (`Native/ShellInterop.cs`, `Services/FileOperationsService.cs`)
- 표준 `FileDropList`와 `Preferred DropEffect` 클립보드 스트림 포맷을 구현해 Windows 탐색기·바탕화면과의 `Ctrl+C`/`X`/`V` 및 드래그 앤 드롭을 완벽히 호환시켰습니다.
- `SHFileOperation`(`FOF_ALLOWUNDO`, `FOF_WANTNUKEWARNING`)으로 안전한 휴지통 삭제/복사/이동을 처리하고, `ShellExecuteEx("properties")`로 기본 파일 속성 창을 호출하며, `shlwapi.dll`의 `StrCmpLogicalW`로 Windows 표준 자연어 숫자 정렬을 구현했습니다.

### ④ High-DPI & 런타임 동적 테마 / 단일 파일 배포
- `ApplicationHighDpiMode = PerMonitorV2`로 다중 모니터 DPI 혼용 환경에서 선명한 렌더링을 유지합니다.
- 6종 전체 테마(`Themes/*.xaml`)와 패널별 독립 색상/글꼴/컬럼/별칭 커스터마이징을 지원하며, `build-portable.ps1`로 경량(~350KB) 또는 런타임 포함 완전 독립형 단일 `QuadDir.exe`를 생성합니다.

---

## 3. 프로젝트 구조

```text
QuadDir/
├── App.xaml(.cs)                 # 애플리케이션 진입점 및 테마 리소스 초기화
├── MainWindow.xaml(.cs)          # 동적 레이아웃 트리 렌더링, 스냅 프리셋, 작업공간 관리
├── Controls/
│   ├── ExplorerPane.xaml(.cs)    # 개별 탐색 패널 (멀티 탭, 필터, FileSystemWatcher, DnD)
│   ├── FolderTreePanel.xaml(.cs) # 좌측 폴더 트리 사이드바 (Ctrl+E)
│   └── PreviewPanel.xaml(.cs)    # 우측 읽기 전용 미리보기 패널 (Alt+P, 텍스트/코드/이미지)
├── Dialogs/
│   ├── PaneCustomizeDialog.*     # 패널별 색상·별칭·홈 폴더·컬럼 실시간 커스터마이징
│   ├── SettingsDialog.*          # 테마, 확장자 컬러 필터, 포터블 모드 설정
│   └── InputDialog.*             # 이름 변경 / 새 폴더 / 작업공간명 입력
├── Models/
│   ├── LayoutTree.cs             # 재귀 이진 분할 트리(LayoutNode) & 15종 스냅 프리셋
│   ├── AppSettings.cs            # 앱/패널/작업공간 영속화 스키마
│   ├── FileSystemItem.cs         # 파일/폴더 항목 모델
│   └── PaneTabState.cs           # 패널별 탭 상태 및 탐색 히스토리
├── Services/
│   ├── FileOperationsService.cs  # 탐색기 호환 클립보드, 복사/이동/삭제, 터미널 실행
│   ├── IconCacheService.cs       # SHGetFileInfo 기반 HICON 추출·캐싱·GDI 해제
│   ├── ColorCodingService.cs     # 확장자별 컬러 필터 규칙 엔진
│   └── SettingsService.cs        # 로컬/포터블 JSON 설정 로드·저장
├── Native/
│   └── ShellInterop.cs           # shell32 / shlwapi / user32 P/Invoke 선언
├── Themes/                       # 6종 XAML ResourceDictionary 테마
├── tests/QuadDir.Tests/          # xUnit 단위 테스트 (앱 배포본과 분리, 29 tests)
├── QuadDir.sln                   # 앱 + 테스트 통합 솔루션
├── build-portable.ps1            # 단일 파일 배포 스크립트
└── USER_GUIDE.md                 # 상세 사용자 가이드 및 단축키 치트시트
```

---

## 4. 주요 기능 요약

- **15종 스냅 배열 + N개 자유 분할:** 1~6패널 균등/비대칭 프리셋, `◫`/`⬓` 무제한 중첩 분할, `GridSplitter` 비율 자동 기억
- **패널별 독립 커스터마이징:** 8종 색상 프리셋 + HEX 지정, 별칭(`1 · 업무`), 홈 폴더(`⌂`), 글꼴 크기, 컬럼/숨김 파일/확장자 컬러 개별 오버라이드
- **멀티 탭 & 작업공간(Workspace):** 패널별 탭(`Ctrl+T`/`W`/`Tab`), 전체 배열·비율·탭·색상을 이름별로 저장·복원
- **탐색기 완벽 호환 & 빠른 탐색:** 드래그 앤 드롭, 클립보드, 휴지통 삭제, 자연어 정렬(`StrCmpLogicalW`), 실시간 `FileSystemWatcher`, `Ctrl+F` 필터, 폴더 트리(`Ctrl+E`), 읽기 전용 미리보기(`Alt+P`)
- **6종 테마:** 라이트 / 다크 / 아이언맨 다크(Mark 85) / 사이버펑크 다크 / 매트릭스 다크 / 노드 다크

> 상세 기능 및 전체 단축키 표는 [USER_GUIDE.md](USER_GUIDE.md)를 참고하세요.

---

## 5. 빌드 및 실행 (Quick Start)

### 요구 사항
- Windows 10 / 11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### 개발 빌드, 테스트 및 실행
```powershell
dotnet build QuadDir.sln -c Release
dotnet test QuadDir.sln -c Release
dotnet run --project QuadDir.csproj -c Release
```
*(참고: 배포 대상인 `QuadDir.csproj`는 외부 NuGet 패키지 0개 원칙을 유지하며, 단위 테스트 의존성은 `tests/QuadDir.Tests`에만 격리되어 있습니다.)*

### 단일 실행 파일(`dist\QuadDir.exe`) 배포 빌드
```powershell
# 1) 경량 배포판 (~350KB, .NET 8 Desktop Runtime 설치 PC용)
.\build-portable.ps1

# 2) 완전 독립형 배포판 (.NET 런타임 미설치 PC에서도 즉시 실행)
.\build-portable.ps1 -SelfContained
```

---

## 6. 향후 개선 계획 (Roadmap)
- 대용량 디렉토리(수만 개 파일) 비동기 점진 로딩 및 가상화 벤치마크
- 데모 GIF / 주요 기능 스크린샷(`docs/assets/`) 추가
