# Local Autonomous Build & Verification Guide

## 실행 절차
1. `scripts\build_and_verify.ps1` 실행으로 환경(.NET 8 SDK), 빌드, xUnit 단위 테스트, 단일 EXE 배포를 일괄 검증한다.
2. 빌드 오류나 테스트 실패 발생 시 원인 파일을 수정하고 통과할 때까지 루프를 반복한다.
3. `.NET 8 Desktop Runtime` 미설치 PC 배포가 필요하면 `scripts\build_and_verify.ps1 -SelfContained`로 빌드한다.

## 평가용 서브에이전트 검수 체크리스트
- [ ] `sc.exe create` 인자에 `-d` 대신 `--service`가 사용되었는가?
- [ ] `PublishSingleFile=true` 환경에서 `Assembly.Location` 대신 `AppContext.BaseDirectory`와 `Environment.ProcessPath`를 사용하는가?
- [ ] 한글 Windows OEM 코드페이지 인코딩이 등록되어 외부 명령 로그가 깨지지 않는가?
- [ ] 백업 실패 시 기존 백업 폴더가 삭제되지 않도록 보존 정리가 차단되는가?
- [ ] `NotifyIcon`에 아이콘이 지정되어 있고 종료 시 정상 `Dispose()` 되는가?
- [ ] `dotnet test` 전체 통과 및 `publish\NvmeSvnManager.exe` 최종 생성 확인
