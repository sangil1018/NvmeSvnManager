# NVMe 외장 SVN 서버 매니저 (`NvmeSvnManager`)

Windows 환경에서 20Gbps 외장 USB NVMe SSD를 SVN 서버로 안정적으로 운영하기 위한 C# (.NET 8 WinForms) 포터블 관리 도구입니다.

## 빠른 시작 (`D:\AI\MySVN`)

1. 압축을 `D:\AI\MySVN` 폴더에 해제합니다.
2. PowerShell을 열고 아래 명령을 실행하면 **복원 → 빌드 → 단위 테스트 검수 → 단일 `.exe` 생성**까지 자동으로 완료됩니다.

```powershell
cd D:\AI\MySVN
powershell -ExecutionPolicy Bypass -File .\scripts\build_and_verify.ps1
```

> 다른 PC에서도 .NET 8 Runtime 설치 없이 실행하려면 `-SelfContained` 옵션을 붙이세요.
> ```powershell
> powershell -ExecutionPolicy Bypass -File .\scripts\build_and_verify.ps1 -SelfContained
> ```

3. 완료 후 `D:\AI\MySVN\publish\NvmeSvnManager.exe`를 실행합니다(관리자 권한 자동 요청).

## 문서 및 가이드

- [사용자 매뉴얼 (Markdown)](docs/USER_MANUAL.md) · [PDF 다운로드](docs/NvmeSvnManager_UserManual.pdf)
- [실전 운영 시나리오 가이드 (Markdown)](docs/OPERATIONS_SCENARIO.md) · [PDF 다운로드](docs/NvmeSvnManager_OperationsScenario.pdf)
- [사양서 (SPEC.md)](SPEC.md)
