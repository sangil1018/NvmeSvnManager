# NVMe 외장 SVN 서버 매니저 (`NvmeSvnManager` v1.1)

Windows 환경에서 20Gbps 외장 USB NVMe SSD를 SVN(`svnserve`) 서버로 안정적으로 운영하기 위한 C# (.NET 8 WinForms) 포터블 관리 도구입니다.

## v1.1 주요 특징

- **이지 모드(기본) / 고급 모드 전환**: 상단 우측 토글 버튼으로 간편 원클릭 모드와 기존 5개 탭 전문가 모드를 자유롭게 전환합니다(`config.json`의 `UiMode`에 자동 저장).
- **원클릭 자동 연결 (`새 연결 / 자동 설정 및 시작`)**: 외장 USB SSD 자동 탐색 → NTFS 점검 → 추천 문자(`S:`) 고정 확인 → USB/디스크 절전 자동 해제 → `svnserve`/`svnadmin` 자동 탐지 → 서비스 등록/갱신 및 즉시 시작까지 한 번에 처리합니다.
- **원클릭 안전 해제 (`안전 해제: 백업 + 중지 + 분리`)**: 통합 팝업 한 번으로 로컬 `hotcopy`(+선택 `verify`) 백업, SVN 서비스 안전 중지, 외장 SSD 안전 제거(Eject / `hotplug.dll` 폴백)를 순차 실행합니다.
- **대시보드 & 컬러 로그 콘솔**: 상단 4-카드 실시간 상태 대시보드, 크기 조절 가능한 컬러 콘솔 로그(`INFO`/`WARN`/`ERROR`), 단일 인스턴스 실행 보호, 커스텀 트레이/창 아이콘을 제공합니다.
- **안정성 강화**: WMI/`ServiceController` 리소스 해제, `AppConfig` 원자적 저장 및 백그라운드 예약 백업(`--run-backup`) 결과 병합, `PerMonitorV2` DPI 일원화(빌드 경고 0 / 오류 0).

## 빠른 시작

1. 프로젝트를 로컬 폴더(예: `D:\AI\NvmeSvnManager`)에 준비합니다.
2. PowerShell을 열고 아래 명령을 실행하면 **복원 → 빌드 → 단위 테스트 검수(54개) → 단일 `.exe` 생성**까지 자동으로 완료됩니다.

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build_and_verify.ps1
```

> 다른 PC에서도 `.NET 8 Desktop Runtime` 설치 없이 실행하려면 `-SelfContained` 옵션을 붙이세요.
> ```powershell
> powershell -ExecutionPolicy Bypass -File .\scripts\build_and_verify.ps1 -SelfContained
> ```

3. 완료 후 `publish\NvmeSvnManager.exe`를 실행합니다(관리자 권한 자동 요청, 기본 **이지 모드** 실행).

## 문서 및 가이드

- [사용자 매뉴얼 (Markdown)](docs/USER_MANUAL.md) · [PDF 다운로드](docs/NvmeSvnManager_UserManual.pdf)
- [실전 운영 시나리오 가이드 (Markdown)](docs/OPERATIONS_SCENARIO.md) · [PDF 다운로드](docs/NvmeSvnManager_OperationsScenario.pdf)
- [사양서 (SPEC.md)](SPEC.md)
